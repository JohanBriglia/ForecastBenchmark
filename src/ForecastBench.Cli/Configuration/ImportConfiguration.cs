using System.Text.Json;
using ForecastBench.Application.Importing;

namespace ForecastBench.Cli.Configuration;

/// <summary>Contenu de import-sec.json.</summary>
public sealed class ImportConfiguration
{
    /// <summary>Exigé par la SEC : un nom et une adresse e-mail réels.</summary>
    public string UserAgent { get; init; } = "";

    public string CacheDirectory { get; set; } = "data/raw/sec";

    public string OutputDirectory { get; set; } = "data/sec";

    public int RefreshAfterDays { get; init; } = 30;

    /// <summary>« original » (premiers chiffres publiés, défaut) ou « latest » (chiffres retraités).</summary>
    public string Revisions { get; init; } = "original";

    public int FromYear { get; init; } = 2000;

    public int ToYear { get; init; } = 2025;

    public bool PerCompany { get; init; } = true;

    public int MinAccountsPerYear { get; init; } = 8;

    public List<CompanyEntry> Companies { get; init; } = [];

    public List<AccountEntry> Accounts { get; init; } = [];

    public List<WindowEntry> Windows { get; init; } = [];

    public ImportSettings ToSettings() => new(
        Companies.Select(c => new CompanyProfile(c.Id, c.Cik, c.Name, c.Size, c.Status, c.Note)).ToArray(),
        Accounts.Select(a => new AccountDefinition(a.Name, a.Concepts)).ToArray(),
        Windows.Select(w => new WindowSpec(w.Name, w.From, w.To, w.Companies, w.Statuses, w.Sizes, w.Accounts)).ToArray(),
        FromYear,
        ToYear,
        PerCompany,
        MinAccountsPerYear,
        ParseRevisions(Revisions));

    public static RevisionPolicy ParseRevisions(string text) => text.ToLowerInvariant() switch
    {
        "latest" => RevisionPolicy.Latest,
        "original" => RevisionPolicy.Original,
        _ => throw new ConfigurationException($"revisions : « {text} » inconnu (latest | original)."),
    };
}

public sealed class CompanyEntry
{
    public string Id { get; init; } = "";

    public long Cik { get; init; }

    public string Name { get; init; } = "";

    public string Size { get; init; } = "";

    public string Status { get; init; } = "";

    public string Note { get; init; } = "";
}

public sealed class AccountEntry
{
    public string Name { get; init; } = "";

    public List<string> Concepts { get; init; } = [];
}

public sealed class WindowEntry
{
    public string Name { get; init; } = "";

    public int From { get; init; }

    public int To { get; init; }

    public List<string> Companies { get; init; } = ["*"];

    public List<string> Statuses { get; init; } = [];

    public List<string> Sizes { get; init; } = [];

    public List<string> Accounts { get; init; } = [];
}

/// <summary>Lit et valide import-sec.json ; les chemins relatifs partent du fichier.</summary>
public static class ImportConfigurationLoader
{
    public static ImportConfiguration Load(string path, bool offline)
    {
        if (!File.Exists(path))
        {
            throw new ConfigurationException($"Fichier de configuration introuvable : {Path.GetFullPath(path)}");
        }

        ImportConfiguration configuration;
        try
        {
            configuration = JsonSerializer.Deserialize<ImportConfiguration>(File.ReadAllText(path), ConfigurationLoader.JsonOptions)
                            ?? throw new ConfigurationException("Configuration vide.");
        }
        catch (JsonException exception)
        {
            throw new ConfigurationException($"JSON invalide dans {path} : {exception.Message}", exception);
        }

        var baseDirectory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        configuration.CacheDirectory = Path.GetFullPath(configuration.CacheDirectory, baseDirectory);
        configuration.OutputDirectory = Path.GetFullPath(configuration.OutputDirectory, baseDirectory);

        Validate(configuration, offline);
        return configuration;
    }

    private static void Validate(ImportConfiguration configuration, bool offline)
    {
        var errors = new List<string>();

        if (!offline && (!configuration.UserAgent.Contains('@') || configuration.UserAgent.Contains("exemple", StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add("userAgent doit contenir votre nom et votre adresse e-mail réels (exigence de la SEC), ex. « Marie Durand marie.durand@laposte.net ».");
        }

        if (configuration.ToYear < configuration.FromYear + 1)
        {
            errors.Add("toYear doit dépasser fromYear d'au moins un an.");
        }

        try
        {
            ImportConfiguration.ParseRevisions(configuration.Revisions);
        }
        catch (ConfigurationException exception)
        {
            errors.Add(exception.Message);
        }

        var ids = configuration.Companies.Select(c => c.Id).ToArray();
        errors.AddRange(configuration.Companies
            .Where(c => string.IsNullOrWhiteSpace(c.Id) || c.Cik <= 0)
            .Select(c => $"entreprise « {c.Name} » : id et cik (> 0) sont obligatoires."));
        errors.AddRange(ids.GroupBy(id => id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .Select(g => $"identifiant d'entreprise en double : {g.Key}."));
        errors.AddRange(ids.Where(id => id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains(' '))
            .Select(id => $"identifiant « {id} » : pas d'espace ni de caractère interdit dans un nom de fichier."));

        if (configuration.Companies.Count == 0)
        {
            errors.Add("au moins une entreprise doit être déclarée dans « companies ».");
        }

        if (configuration.Accounts.Count == 0 || configuration.Accounts.Any(a => string.IsNullOrWhiteSpace(a.Name) || a.Concepts.Count == 0))
        {
            errors.Add("« accounts » : chaque compte doit avoir un nom et au moins un concept.");
        }

        var accountNames = configuration.Accounts.Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var window in configuration.Windows)
        {
            if (string.IsNullOrWhiteSpace(window.Name) || window.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                errors.Add($"fenêtre « {window.Name} » : nom vide ou invalide pour un dossier.");
            }

            if (window.To < window.From + 1)
            {
                errors.Add($"fenêtre « {window.Name} » : il faut au moins deux exercices (from < to).");
            }

            errors.AddRange(window.Companies.Where(c => c != "*" && !ids.Contains(c, StringComparer.OrdinalIgnoreCase))
                .Select(c => $"fenêtre « {window.Name} » : entreprise inconnue « {c} »."));
            errors.AddRange(window.Accounts.Where(a => !accountNames.Contains(a))
                .Select(a => $"fenêtre « {window.Name} » : compte inconnu « {a} »."));
        }

        errors.AddRange(configuration.Windows.GroupBy(w => w.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .Select(g => $"nom de fenêtre en double : {g.Key}."));

        if (errors.Count > 0)
        {
            throw new ConfigurationException("Configuration invalide :" + string.Concat(errors.Select(e => $"{Environment.NewLine}  - {e}")));
        }
    }
}
