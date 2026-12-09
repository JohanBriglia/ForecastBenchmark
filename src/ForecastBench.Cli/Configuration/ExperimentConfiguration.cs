namespace ForecastBench.Cli.Configuration;

/// <summary>Contenu de experiment.json. Chaque valeur a un défaut raisonnable.</summary>
public sealed class ExperimentConfiguration
{
    public DataConfiguration Data { get; init; } = new();

    public ExperimentSection Experiment { get; init; } = new();

    public List<ComponentDefinition> Forecasters { get; init; } = [];

    public EvaluationConfiguration Evaluation { get; init; } = new();

    public StatisticsConfiguration Statistics { get; init; } = new();

    public OutputConfiguration Output { get; init; } = new();
}

public sealed class DataConfiguration
{
    public string Directory { get; set; } = "data";

    public string FilePattern { get; init; } = "*.csv";

    public string Separator { get; init; } = ";";

    public string Culture { get; init; } = "fr-FR";

    public bool HasHeader { get; init; }

    public int IgnoredLeadingColumns { get; init; }

    public bool EmptyCellIsZero { get; init; } = true;
}

public sealed class ExperimentSection
{
    public int MinTrainingYears { get; init; } = 1;

    public string Baseline { get; init; } = "last-year";

    /// <summary>Tailles d'amorce : nombre de premiers mois de l'année cible révélés (0 = aucun).</summary>
    public List<int> PromptPeriods { get; init; } = [0];
}

public sealed class EvaluationConfiguration
{
    public List<string> Metrics { get; init; } = ["MAE", "RMSE", "WAPE", "sMAPE"];

    public string AccountLoss { get; init; } = "scaled-absolute";

    public string AccountScale { get; init; } = "mean-absolute";

    public List<string> LearningCurveScores { get; init; } = ["loss", "excess-loss"];
}

public sealed class StatisticsConfiguration
{
    public List<string> Tests { get; init; } = ["permutation", "wilcoxon"];

    public string Correction { get; init; } = "holm";

    public double Alpha { get; init; } = 0.05;

    public int PermutationIterations { get; init; } = 10_000;

    public int BootstrapIterations { get; init; } = 2_000;

    public double ConfidenceLevel { get; init; } = 0.95;

    public int Seed { get; init; } = 42;
}

public sealed class OutputConfiguration
{
    public string Directory { get; set; } = "results";

    public List<string> Formats { get; init; } = ["console", "csv", "markdown", "html"];

    /// <summary>Écrit predictions.csv (une ligne par compte × mois × point × prévisionniste : peut être volumineux).</summary>
    public bool IncludePredictions { get; init; } = true;

    /// <summary>Barre de progression dans le terminal (sur la sortie d'erreur ; journal tous les 10 % si elle est redirigée).</summary>
    public bool Progress { get; init; } = true;

    /// <summary>Crée un sous-dossier horodaté par exécution pour ne jamais écraser un résultat.</summary>
    public bool TimestampedSubdirectory { get; init; } = true;

    public string CsvSeparator { get; init; } = ";";

    public string CsvCulture { get; init; } = "fr-FR";
}
