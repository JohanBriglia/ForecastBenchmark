using System.Text.Json;

namespace ForecastBench.Cli.Configuration;

/// <summary>Lit et valide experiment.json ; les chemins relatifs sont résolus par rapport au fichier de configuration.</summary>
public static class ConfigurationLoader
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static ExperimentConfiguration Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new ConfigurationException($"Fichier de configuration introuvable : {Path.GetFullPath(path)}");
        }

        ExperimentConfiguration configuration;
        try
        {
            configuration = JsonSerializer.Deserialize<ExperimentConfiguration>(File.ReadAllText(path), JsonOptions)
                            ?? throw new ConfigurationException("Configuration vide.");
        }
        catch (JsonException exception)
        {
            throw new ConfigurationException($"JSON invalide dans {path} : {exception.Message}", exception);
        }

        var baseDirectory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        configuration.Data.Directory = Path.GetFullPath(configuration.Data.Directory, baseDirectory);
        configuration.Output.Directory = Path.GetFullPath(configuration.Output.Directory, baseDirectory);

        Validate(configuration);
        return configuration;
    }

    private static void Validate(ExperimentConfiguration configuration)
    {
        var errors = new List<string>();
        var statistics = configuration.Statistics;

        if (configuration.Forecasters.Count == 0)
        {
            errors.Add("au moins un prévisionniste doit être déclaré dans « forecasters ».");
        }

        if (configuration.Data.Separator.Length != 1)
        {
            errors.Add("data.separator doit être un seul caractère.");
        }

        if (configuration.Output.CsvSeparator.Length != 1)
        {
            errors.Add("output.csvSeparator doit être un seul caractère.");
        }

        if (statistics.Alpha is <= 0 or >= 1)
        {
            errors.Add("statistics.alpha doit être strictement entre 0 et 1.");
        }

        if (statistics.ConfidenceLevel is <= 0 or >= 1)
        {
            errors.Add("statistics.confidenceLevel doit être strictement entre 0 et 1.");
        }

        if (statistics.PermutationIterations < 1 || statistics.BootstrapIterations < 1)
        {
            errors.Add("les nombres d'itérations doivent être positifs.");
        }

        if (configuration.Experiment.PromptPeriods.Count == 0 || configuration.Experiment.PromptPeriods.Any(m => m < 0))
        {
            errors.Add("experiment.promptPeriods doit contenir au moins une valeur ≥ 0 (0 = pas d'amorce).");
        }

        if (statistics.Tests.Count == 0)
        {
            errors.Add("au moins un test statistique doit être déclaré dans « statistics.tests ».");
        }

        if (errors.Count > 0)
        {
            throw new ConfigurationException("Configuration invalide :" + string.Concat(errors.Select(e => $"{Environment.NewLine}  - {e}")));
        }
    }
}
