using System.Globalization;
using System.Net;
using System.Text.Json;
using ForecastBench.Application.Importing.Monthly;

namespace ForecastBench.Infrastructure.Importing.Treasury;

/// <param name="CacheDirectory">Pages brutes de l'API, réutilisées tant qu'elles ont moins de <paramref name="RefreshAfterDays"/> jours.</param>
/// <param name="DataTypes">Types de lignes gardés : D = détail (défaut), T = total, S = titre de section (sans montant).</param>
public sealed record MtsSourceOptions(string CacheDirectory, bool Offline, int RefreshAfterDays, IReadOnlyCollection<string> DataTypes)
{
    public Uri BaseAddress { get; init; } = new("https://api.fiscaldata.treasury.gov/services/api/fiscal_service/v1/accounting/mts/");

    public int PageSize { get; init; } = 10000;

    public TimeSpan MinimumDelay { get; init; } = TimeSpan.FromMilliseconds(250);

    public int MaxAttempts { get; init; } = 4;

    public TimeSpan FirstRetryDelay { get; init; } = TimeSpan.FromSeconds(2);
}

/// <summary>
/// Adaptateur de l'API « Fiscal Data » du Trésor américain (relevé mensuel, MTS) : gratuite, sans clé.
/// Exercice fédéral : octobre → septembre (mois 1 = octobre). Les identifiants de ligne changent à chaque publication :
/// une ligne est reconnue par le chemin de ses libellés (« Section › Sous-section › Ligne »).
/// </summary>
public sealed class FiscalDataMtsSource : IMonthlyStatementSource, IDisposable
{
    private readonly MtsSourceOptions _options;
    private readonly HttpClient _http;
    private DateTime _lastRequest = DateTime.MinValue;

    public FiscalDataMtsSource(MtsSourceOptions options, HttpMessageHandler? handler = null)
    {
        _options = options;
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            BaseAddress = options.BaseAddress,
            Timeout = TimeSpan.FromMinutes(3),
        };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "ForecastBench (import-treasury)");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public IReadOnlyList<MonthlyObservation> Fetch(MonthlyTableSpec table, int fromFiscalYear, int toFiscalYear)
    {
        var from = new DateOnly(fromFiscalYear - 1, 10, 1);
        var to = new DateOnly(toFiscalYear, 9, 30);
        var directory = Path.Combine(_options.CacheDirectory, table.Endpoint, $"{from:yyyyMMdd}-{to:yyyyMMdd}");

        var pages = LoadPages(table, from, to, directory);
        try
        {
            return MtsJsonParser.Parse(pages, table, _options.DataTypes);
        }
        catch (JsonException exception)
        {
            throw new StatementSourceUnavailableException($"réponse illisible dans {directory} ({exception.Message}) ; supprimez le dossier pour retélécharger.", exception);
        }
    }

    private IReadOnlyList<string> LoadPages(MonthlyTableSpec table, DateOnly from, DateOnly to, string directory)
    {
        var first = PagePath(directory, 1);
        var cached = File.Exists(first);
        if (cached && (_options.Offline || IsFresh(first)))
        {
            return ReadCachedPages(directory);
        }

        if (_options.Offline)
        {
            throw new StatementSourceUnavailableException($"absente du cache {directory} (mode hors ligne).");
        }

        try
        {
            Directory.CreateDirectory(directory);
            foreach (var stale in Directory.GetFiles(directory, "page-*.json"))
            {
                File.Delete(stale);
            }

            var firstPage = Download(table, from, to, 1);
            File.WriteAllText(first, firstPage);
            var total = MtsJsonParser.TotalPages(firstPage);
            var pages = new List<string> { firstPage };
            for (var number = 2; number <= total; number++)
            {
                var page = Download(table, from, to, number);
                File.WriteAllText(PagePath(directory, number), page);
                pages.Add(page);
            }

            return pages;
        }
        catch (StatementSourceUnavailableException) when (cached && File.Exists(first))
        {
            return ReadCachedPages(directory);
        }
    }

    private static string PagePath(string directory, int number) =>
        Path.Combine(directory, $"page-{number.ToString("0000", CultureInfo.InvariantCulture)}.json");

    private static IReadOnlyList<string> ReadCachedPages(string directory) =>
        Directory.GetFiles(directory, "page-*.json").Order(StringComparer.Ordinal).Select(File.ReadAllText).ToArray();

    private bool IsFresh(string path) =>
        _options.RefreshAfterDays > 0
        && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromDays(_options.RefreshAfterDays);

    private string Download(MonthlyTableSpec table, DateOnly from, DateOnly to, int page)
    {
        var query = string.Create(CultureInfo.InvariantCulture,
            $"{table.Endpoint}?filter=record_date:gte:{from:yyyy-MM-dd},record_date:lte:{to:yyyy-MM-dd}&sort=record_date&page%5Bnumber%5D={page}&page%5Bsize%5D={_options.PageSize}");
        var delay = _options.FirstRetryDelay;
        for (var attempt = 1; ; attempt++)
        {
            Throttle();
            HttpResponseMessage response;
            try
            {
                response = _http.Send(new HttpRequestMessage(HttpMethod.Get, query));
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                if (attempt < _options.MaxAttempts)
                {
                    Thread.Sleep(delay);
                    delay *= 2;
                    continue;
                }

                throw new StatementSourceUnavailableException($"réseau indisponible ({exception.Message}).", exception);
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    using var reader = new StreamReader(response.Content.ReadAsStream());
                    return reader.ReadToEnd();
                }

                if ((response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500) && attempt < _options.MaxAttempts)
                {
                    Thread.Sleep(delay);
                    delay *= 2;
                    continue;
                }

                throw new StatementSourceUnavailableException(response.StatusCode == HttpStatusCode.NotFound
                    ? $"table « {table.Endpoint} » inconnue de l'API (vérifiez « endpoint »)."
                    : $"réponse HTTP {(int)response.StatusCode} {response.ReasonPhrase}.");
            }
        }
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

/// <summary>
/// Lit les pages de l'API MTS : <c>{ "data": [ { "record_date", "classification_id", "parent_id", "classification_desc",
/// "data_type_cd", "record_calendar_month", "record_fiscal_year", &lt;montants&gt; … } ], "meta": { "total-pages" } }</c>.
/// Les valeurs sont des chaînes ; une valeur absente est la chaîne « null ».
/// </summary>
public static class MtsJsonParser
{
    private const string PathSeparator = " › ";

    public static int TotalPages(string page)
    {
        using var document = JsonDocument.Parse(page);
        return document.RootElement.TryGetProperty("meta", out var meta) && meta.TryGetProperty("total-pages", out var total)
            && total.TryGetInt32(out var value) ? Math.Max(1, value) : 1;
    }

    public static IReadOnlyList<MonthlyObservation> Parse(IEnumerable<string> pages, MonthlyTableSpec table, IReadOnlyCollection<string> dataTypes)
    {
        var records = new List<Record>();
        foreach (var page in pages)
        {
            using var document = JsonDocument.Parse(page);
            if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            records.AddRange(data.EnumerateArray().Select(element => Read(element, table.AmountFields)).OfType<Record>());
        }

        var observations = new List<MonthlyObservation>();
        foreach (var publication in records.GroupBy(r => r.Date).OrderBy(g => g.Key))
        {
            var byId = publication.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var record in publication.OrderBy(r => r.Order))
            {
                var path = PathOf(record, byId);
                seen[path] = seen.GetValueOrDefault(path) + 1;
                if (seen[path] > 1)
                {
                    path += $" ({seen[path]})";   // deux lignes identiques dans la même section : on les distingue par leur rang
                }

                if (record.Amount is { } amount && dataTypes.Contains(record.DataType, StringComparer.OrdinalIgnoreCase))
                {
                    observations.Add(new MonthlyObservation(table.Id, path, record.FiscalYear, FiscalMonthOf(record.CalendarMonth), amount));
                }
            }
        }

        return observations;
    }

    /// <summary>Octobre = 1 … septembre = 12.</summary>
    public static int FiscalMonthOf(int calendarMonth) => (calendarMonth + 2) % 12 + 1;

    private static string PathOf(Record record, IReadOnlyDictionary<string, Record> byId)
    {
        var parts = new List<string> { record.Description };
        var current = record;
        for (var guard = 0; guard < 20 && current.ParentId is { } parent && byId.TryGetValue(parent, out var next); guard++)
        {
            parts.Add(next.Description);
            current = next;
        }

        parts.Reverse();
        return string.Join(PathSeparator, parts);
    }

    private static Record? Read(JsonElement element, IReadOnlyList<string> amountFields)
    {
        var date = Text(element, "record_date");
        var id = Text(element, "classification_id");
        if (date is null || id is null
            || !int.TryParse(Text(element, "record_calendar_month"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var month)
            || !int.TryParse(Text(element, "record_fiscal_year"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fiscalYear))
        {
            return null;
        }

        double? amount = null;
        foreach (var field in amountFields)
        {
            if (double.TryParse(Text(element, field), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                amount = value;
                break;
            }
        }

        _ = int.TryParse(Text(element, "print_order_nbr") ?? Text(element, "src_line_nbr"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var order);
        return new Record(date, id, Text(element, "parent_id"), Normalize(Text(element, "classification_desc") ?? ""),
            Text(element, "data_type_cd") ?? "", month, fiscalYear, amount, order);
    }

    private static string? Text(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value))
        {
            return null;
        }

        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
        return text is null || text.Equals("null", StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    private static string Normalize(string description) =>
        string.Join(' ', description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd(':').Trim();

    private sealed record Record(string Date, string Id, string? ParentId, string Description, string DataType, int CalendarMonth, int FiscalYear, double? Amount, int Order);
}
