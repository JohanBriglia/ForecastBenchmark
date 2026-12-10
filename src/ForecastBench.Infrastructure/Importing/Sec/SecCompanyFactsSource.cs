using System.Globalization;
using System.Net;
using ForecastBench.Application.Importing;

namespace ForecastBench.Infrastructure.Importing.Sec;

/// <param name="UserAgent">Exigé par la SEC : un nom et une adresse e-mail (« Prénom Nom prenom@exemple.fr »).</param>
/// <param name="CacheDirectory">Les réponses y sont gardées telles quelles : un nouvel import ne retélécharge rien.</param>
/// <param name="Offline">N'utilise que le cache (aucune requête réseau).</param>
/// <param name="RefreshAfterDays">Âge au-delà duquel une réponse en cache est retéléchargée (0 = toujours).</param>
/// <param name="Concepts">Concepts à extraire (tous les comptes de la configuration).</param>
public sealed record SecSourceOptions(
    string UserAgent,
    string CacheDirectory,
    bool Offline,
    int RefreshAfterDays,
    IReadOnlyCollection<string> Concepts)
{
    public Uri BaseAddress { get; init; } = new("https://data.sec.gov/api/xbrl/companyfacts/");

    /// <summary>La SEC tolère 10 requêtes par seconde ; on reste très en dessous.</summary>
    public TimeSpan MinimumDelay { get; init; } = TimeSpan.FromMilliseconds(250);

    public int MaxAttempts { get; init; } = 4;

    public TimeSpan FirstRetryDelay { get; init; } = TimeSpan.FromSeconds(2);
}

/// <summary>
/// Adaptateur de l'API XBRL « companyfacts » de la SEC (EDGAR) : gratuite, sans clé, mais
/// un User-Agent identifiant est obligatoire et le débit est limité. Les réponses sont mises en cache.
/// </summary>
public sealed class SecCompanyFactsSource : ICompanyFactsSource, IDisposable
{
    private readonly SecSourceOptions _options;
    private readonly HttpClient _http;
    private DateTime _lastRequest = DateTime.MinValue;

    public SecCompanyFactsSource(SecSourceOptions options, HttpMessageHandler? handler = null)
    {
        _options = options;
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            BaseAddress = options.BaseAddress,
            Timeout = TimeSpan.FromMinutes(2),
        };

        if (!options.Offline)
        {
            // Le format demandé par la SEC (« Nom adresse@domaine ») n'est pas un User-Agent « produit/version » valide pour .NET.
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", options.UserAgent);
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        }
    }

    public static string FileNameFor(long cik) => $"CIK{cik.ToString("D10", CultureInfo.InvariantCulture)}.json";

    public CompanyFacts Fetch(CompanyProfile company)
    {
        var cachePath = Path.Combine(_options.CacheDirectory, FileNameFor(company.Cik));
        var cached = File.Exists(cachePath);

        if (cached && (_options.Offline || IsFresh(cachePath)))
        {
            return Read(cachePath);
        }

        if (_options.Offline)
        {
            throw new CompanyFactsUnavailableException($"absente du cache {cachePath} (mode hors ligne).");
        }

        try
        {
            Download(company, cachePath);
        }
        catch (CompanyFactsUnavailableException) when (cached)
        {
            // Réseau ou SEC indisponible : une ancienne réponse vaut mieux que rien.
        }

        return Read(cachePath);
    }

    private bool IsFresh(string path) =>
        _options.RefreshAfterDays > 0
        && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromDays(_options.RefreshAfterDays);

    private CompanyFacts Read(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return CompanyFactsJsonParser.Parse(stream, _options.Concepts);
        }
        catch (System.Text.Json.JsonException exception)
        {
            throw new CompanyFactsUnavailableException($"réponse illisible dans {path} ({exception.Message}) ; supprimez le fichier pour la retélécharger.", exception);
        }
    }

    private void Download(CompanyProfile company, string cachePath)
    {
        var delay = _options.FirstRetryDelay;
        for (var attempt = 1; ; attempt++)
        {
            Throttle();
            HttpResponseMessage response;
            try
            {
                response = _http.Send(new HttpRequestMessage(HttpMethod.Get, FileNameFor(company.Cik)));
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                if (attempt < _options.MaxAttempts)
                {
                    Thread.Sleep(delay);
                    delay *= 2;
                    continue;
                }

                throw new CompanyFactsUnavailableException($"réseau indisponible ({exception.Message}).", exception);
            }

            using (response)
            {
                switch (response.StatusCode)
                {
                    case HttpStatusCode.OK:
                        Save(response, cachePath);
                        return;
                    case HttpStatusCode.NotFound:
                        throw new CompanyFactsUnavailableException("inconnue de l'API (CIK erroné, ou aucune donnée XBRL : dépôts antérieurs à 2009–2011).");
                    case HttpStatusCode.Forbidden:
                        throw new CompanyFactsUnavailableException(
                            "accès refusé par la SEC. Vérifiez « userAgent » (nom et adresse e-mail réels), puis réessayez dans quelques minutes.");
                    case HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError when attempt < _options.MaxAttempts:
                        Thread.Sleep(delay);
                        delay *= 2;
                        continue;
                    default:
                        throw new CompanyFactsUnavailableException($"réponse HTTP {(int)response.StatusCode} {response.ReasonPhrase}.");
                }
            }
        }
    }

    private static void Save(HttpResponseMessage response, string cachePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(cachePath))!);
        var temporary = cachePath + ".part";
        using (var file = File.Create(temporary))
        {
            response.Content.ReadAsStream().CopyTo(file);
        }

        File.Move(temporary, cachePath, overwrite: true);
    }

    private void Throttle()
    {
        var wait = _lastRequest + _options.MinimumDelay - DateTime.UtcNow;
        if (wait > TimeSpan.Zero)
        {
            Thread.Sleep(wait);
        }

        _lastRequest = DateTime.UtcNow;
    }

    public void Dispose() => _http.Dispose();
}
