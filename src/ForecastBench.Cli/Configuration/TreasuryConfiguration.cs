using System.Text.Json;
using ForecastBench.Application.Importing;
using ForecastBench.Application.Importing.Monthly;

namespace ForecastBench.Cli.Configuration;

/// <summary>Contenu de import-treasury.json.</summary>
public sealed class TreasuryConfiguration
{
    public string CacheDirectory { get; set; } = "data/raw/treasury";

    public string OutputDirectory { get; set; } = "data/treasury";

    public int RefreshAfterDays { get; init; } = 30;

    public int FromFiscalYear { get; init; } = 2016;

    public int ToFiscalYear { get; init; } = 2026;

    public int PageSize { get; init; } = 10000;

    /// <summary>Types de lignes : D = détail, T = total, S = titre de section.</summary>
    public List<string> DataTypes { get; init; } = ["D"];

    public List<TreasuryTableEntry> Tables { get; init; } = [];

    public List<TreasuryWindowEntry> Windows { get; init; } = [];

    public MonthlyImportSettings ToSettings() => new(
        Tables.Select(t => new MonthlyTableSpec(t.Id, t.Endpoint, t.AmountFields)).ToArray(),
        Windows.Select(w => new MonthlyWindowSpec(w.Name, w.From, w.To, w.Tables)).ToArray(),
        FromFiscalYear,
        ToFiscalYear,
        new CompanyProfile("", 0, "Trésor américain, relevé mensuel (MTS)", "", ""));
}

public sealed class TreasuryTableEntry
{
    public string Id { get; init; } = "";

    public string Endpoint { get; init; } = "";

    public List<string> AmountFields { get; init; } = [];
}

public sealed class TreasuryWindowEntry
{
    public string Name { get; init; } = "";

    public int From { get; init; }

    public int To { get; init; }

    public List<string> Tables { get; init; } = [];
}

/// <summary>Lit et valide import-treasury.json ; les chemins relatifs partent du fichier.</summary>
public static class TreasuryConfigurationLoader
{
    public static TreasuryConfiguration Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new ConfigurationException($"Fichier de configuration introuvable : {Path.GetFullPath(path)}");
        }

        TreasuryConfiguration configuration;
        try
        {
            configuration = JsonSerializer.Deserialize<TreasuryConfiguration>(File.ReadAllText(path), ConfigurationLoader.JsonOptions)
                            ?? throw new ConfigurationException("Configuration vide.");
        }
        catch (JsonException exception)
        {
            throw new ConfigurationException($"JSON invalide dans {path} : {exception.Message}", exception);
        }

        var baseDirectory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        configuration.CacheDirectory = Path.GetFullPath(configuration.CacheDirectory, baseDirectory);
        configuration.OutputDirectory = Path.GetFullPath(configuration.OutputDirectory, baseDirectory);
        Validate(configuration);
        return configuration;
    }

    private static void Validate(TreasuryConfiguration configuration)
    {
        var errors = new List<string>();
        if (configuration.ToFiscalYear < configuration.FromFiscalYear + 1)
        {
            errors.Add("toFiscalYear doit dépasser fromFiscalYear d'au moins un an.");
        }

        if (configuration.PageSize < 1)
        {
            errors.Add("pageSize doit être positif.");
        }

        if (configuration.Tables.Count == 0)
        {
            errors.Add("au moins une table doit être déclarée dans « tables ».");
        }

        var ids = configuration.Tables.Select(t => t.Id).ToArray();
        errors.AddRange(configuration.Tables
            .Where(t => string.IsNullOrWhiteSpace(t.Id) || string.IsNullOrWhiteSpace(t.Endpoint) || t.AmountFields.Count == 0)
            .Select(t => $"table « {t.Id} » : id, endpoint et amountFields sont obligatoires."));
        errors.AddRange(ids.GroupBy(id => id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
            .Select(g => $"identifiant de table en double : {g.Key}."));
        errors.AddRange(ids.Where(id => id.Contains(' ') || id.Contains(';')).Select(id => $"identifiant de table « {id} » : ni espace ni « ; »."));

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

            if (window.From < configuration.FromFiscalYear || window.To > configuration.ToFiscalYear)
            {
                errors.Add($"fenêtre « {window.Name} » : hors de fromFiscalYear–toFiscalYear.");
            }

            errors.AddRange(window.Tables.Where(t => !ids.Contains(t, StringComparer.OrdinalIgnoreCase))
                .Select(t => $"fenêtre « {window.Name} » : table inconnue « {t} »."));
        }

        if (configuration.Windows.Count == 0)
        {
            errors.Add("au moins une fenêtre doit être déclarée dans « windows ».");
        }

        if (errors.Count > 0)
        {
            throw new ConfigurationException("Configuration invalide :" + string.Concat(errors.Select(e => $"{Environment.NewLine}  - {e}")));
        }
    }
}
