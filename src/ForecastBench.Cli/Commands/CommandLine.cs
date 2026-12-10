using ForecastBench.Application.Experiment;
using ForecastBench.Application.Importing;
using ForecastBench.Application.Importing.Monthly;
using ForecastBench.Cli.Composition;
using ForecastBench.Cli.Configuration;
using ForecastBench.Domain;
using ForecastBench.Infrastructure.Csv;
using ForecastBench.Infrastructure.Reporting;
using ForecastBench.Infrastructure.Sample;

namespace ForecastBench.Cli.Commands;

/// <summary>Point d'entrée : aiguille vers la commande et traduit les erreurs connues en messages clairs.</summary>
public static class CommandLine
{
    private const int Success = 0;
    private const int KnownError = 1;
    private const int UsageError = 2;

    private const string Help = """
        ForecastBench — banc d'essai walk-forward pour un outil de prévision comptable

        Commandes :
          run     [--config experiment.json] [--data dossier] Lance l'expérience décrite par la configuration
                                                             (--data remplace data.directory, ex. un jeu importé)
          import-sec [--config import-sec.json]
                  [--offline true]                           Télécharge les publications SEC des entreprises listées
                                                             et écrit des jeux trimestriels (par entreprise, par fenêtre)
          import-treasury [--config import-treasury.json]
                  [--offline true]                           Télécharge le relevé mensuel du Trésor américain (MTS)
                                                             et écrit des jeux mensuels (exercices octobre → septembre)
          sample  [--output data/sample] [--years 6]
                  [--accounts 60] [--seed 42]                Génère un jeu de CSV fictif pour essayer l'outil
          list                                               Liste les composants utilisables dans la configuration
        """;

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        try
        {
            var arguments = CommandArguments.Parse(args);
            switch (arguments.Command.ToLowerInvariant())
            {
                case "run":
                    RunExperiment(arguments, output, error);
                    return Success;
                case "import-sec":
                    ImportSec(arguments, output, error);
                    return Success;
                case "import-treasury":
                    ImportTreasury(arguments, output, error);
                    return Success;
                case "sample":
                    GenerateSample(arguments, output);
                    return Success;
                case "list":
                    ListComponents(output);
                    return Success;
                case "help" or "--help" or "-h":
                    output.WriteLine(Help);
                    return Success;
                default:
                    throw new UsageException($"Commande inconnue : « {arguments.Command} ».");
            }
        }
        catch (UsageException exception)
        {
            error.WriteLine($"Erreur : {exception.Message}{Environment.NewLine}{Environment.NewLine}{Help}");
            return UsageError;
        }
        catch (Exception exception) when (exception is ConfigurationException or DataSourceException
                                              or ExperimentConfigurationException or ForecasterFailureException
                                              or DomainException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"Erreur : {exception.Message}");
            return KnownError;
        }
    }

    private static void RunExperiment(CommandArguments arguments, TextWriter output, TextWriter error)
    {
        var configuration = ConfigurationLoader.Load(arguments.Get("config", "experiment.json"));
        var dataOverride = arguments.Get("data", "");
        if (dataOverride.Length > 0)
        {
            configuration.Data.Directory = Path.GetFullPath(dataOverride);
        }

        // Avec --data, le nom du jeu suit l'horodatage : on retrouve facilement quel dossier de résultats va avec quel jeu.
        var suffix = dataOverride.Length > 0 ? "_" + new DirectoryInfo(configuration.Data.Directory).Name : "";
        var runDirectory = configuration.Output.TimestampedSubdirectory
            ? Path.Combine(configuration.Output.Directory, DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + suffix)
            : configuration.Output.Directory;

        var useCase = CompositionRoot.Build(configuration, runDirectory, output);
        using (var progress = configuration.Output.Progress ? CreateProgressBar(error) : null)
        {
            useCase.Execute(progress);
        }

        if (configuration.Output.Formats.Any(f => !f.Equals("console", StringComparison.OrdinalIgnoreCase)))
        {
            output.WriteLine();
            output.WriteLine($"Résultats écrits dans : {runDirectory}");
        }
    }

    /// <summary>Barre animée si la sortie d'erreur est un terminal, sinon journal tous les 10 %.</summary>
    private static ConsoleProgressBar CreateProgressBar(TextWriter error) =>
        new(error, interactive: ReferenceEquals(error, Console.Error) && !Console.IsErrorRedirected);

    private static void ImportSec(CommandArguments arguments, TextWriter output, TextWriter error)
    {
        var offline = arguments.GetBool("offline", false);
        var configuration = ImportConfigurationLoader.Load(arguments.Get("config", "import-sec.json"), offline);
        var (useCase, resources) = ImportComposition.Build(configuration, offline);

        ImportSummary summary;
        using (resources)
        using (var progress = CreateProgressBar(error))
        {
            summary = useCase.Execute(progress);
        }

        ImportSummaryPrinter.Print(summary, configuration.MinAccountsPerYear, output);
        if (summary.Datasets.Count > 0)
        {
            output.WriteLine();
            output.WriteLine("Lancer l'expérience sur un jeu :");
            output.WriteLine($"  dotnet run --project src/ForecastBench.Cli -- run --config experiment.sec.json --data {Path.GetRelativePath(Environment.CurrentDirectory, summary.Datasets[^1].Location)}");
        }
    }

    private static void ImportTreasury(CommandArguments arguments, TextWriter output, TextWriter error)
    {
        var offline = arguments.GetBool("offline", false);
        var configuration = TreasuryConfigurationLoader.Load(arguments.Get("config", "import-treasury.json"));
        var (useCase, resources) = TreasuryComposition.Build(configuration, offline);

        MonthlyImportSummary summary;
        using (resources)
        using (var progress = CreateProgressBar(error))
        {
            summary = useCase.Execute(progress);
        }

        TreasurySummaryPrinter.Print(summary, output);
        if (summary.Datasets.Count > 0)
        {
            output.WriteLine();
            output.WriteLine("Lancer l'expérience sur un jeu :");
            output.WriteLine($"  dotnet run --project src/ForecastBench.Cli -- run --config experiment.treasury.json --data {Path.GetRelativePath(Environment.CurrentDirectory, summary.Datasets[0].Location)}");
        }
    }

    private static void GenerateSample(CommandArguments arguments, TextWriter output)
    {
        var settings = new SyntheticDatasetGenerator.Settings(
            Years: arguments.GetInt("years", 6),
            Accounts: arguments.GetInt("accounts", 60));
        var directory = Path.GetFullPath(arguments.Get("output", Path.Combine("data", "sample")));

        var files = new SyntheticDatasetGenerator(arguments.GetInt("seed", 42)).Generate(directory, settings);
        output.WriteLine($"{files.Count} fichiers générés dans {directory}");
    }

    private static void ListComponents(TextWriter output)
    {
        var statistics = new StatisticsConfiguration();
        void Print<T>(string key, Catalog<T> catalog) =>
            output.WriteLine($"{catalog.Kind,-34} {key,-32} {string.Join(", ", catalog.Names)}");

        output.WriteLine($"{"Composant",-34} {"Clé de configuration",-32} Valeurs");
        Print("forecasters[].type", Catalogs.Forecasters());
        Print("evaluation.metrics", Catalogs.Metrics());
        Print("evaluation.accountLoss", Catalogs.AccountLosses());
        Print("evaluation.accountScale", Catalogs.AccountScales());
        Print("evaluation.learningCurveScores", Catalogs.LearningCurveScores("baseline"));
        Print("statistics.tests", Catalogs.SignificanceTests(statistics));
        Print("statistics.correction", Catalogs.Corrections());
        Print("output.formats", Catalogs.Reporters(new OutputConfiguration(), ".", output));
    }
}
