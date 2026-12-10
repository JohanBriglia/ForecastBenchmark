using ForecastBench.Domain;

namespace ForecastBench.Application.Reporting;

/// <summary>Résultat complet d'une expérience, indépendant de tout format de sortie.</summary>
public sealed record ExperimentReport(
    DatasetSummary Dataset,
    EvaluationProtocol Protocol,
    IReadOnlyList<StepResult> Steps,
    IReadOnlyList<BaselineComparison> BaselineComparisons,
    IReadOnlyList<LearningCurve> LearningCurves,
    IReadOnlyList<DiagnosticCalibration> DiagnosticCalibrations)
{
    public IReadOnlyList<string> ForecasterNames => Steps[0].Forecasters.Select(f => f.ForecasterName).ToArray();

    public IReadOnlyList<int> TrainingYearCounts => Steps.Select(s => s.TrainingYearCount).Distinct().Order().ToArray();
}

public sealed record DatasetSummary(
    IReadOnlyList<string> YearLabels,
    int AccountCount,
    int PeriodCount,
    int ExcludedAccountCount);

/// <summary>Rappel des choix méthodologiques, pour que chaque rapport soit auto-explicatif.</summary>
public sealed record EvaluationProtocol(
    string BaselineName,
    int MinTrainingYears,
    IReadOnlyList<int> PromptPeriodCounts,
    string AccountLossName,
    string AccountScaleName,
    IReadOnlyList<string> TestNames,
    string CorrectionName,
    double Alpha,
    double ConfidenceLevel);

/// <summary>
/// Un point d'évaluation : apprentissage sur N années, prévision de l'année N+1
/// dont les <see cref="PromptPeriodCount"/> premiers mois sont révélés. Seuls les mois suivants sont évalués.
/// </summary>
public sealed record StepResult(
    int TrainingYearCount,
    int PromptPeriodCount,
    string FirstTrainingYearLabel,
    string LastTrainingYearLabel,
    string TargetYearLabel,
    AmountMatrix Actual,
    IReadOnlyList<ForecasterStepResult> Forecasters)
{
    public ForecasterStepResult For(string forecasterName) =>
        Forecasters.FirstOrDefault(f => f.ForecasterName == forecasterName)
        ?? throw new KeyNotFoundException($"Aucun résultat pour le prévisionniste « {forecasterName} ».");
}

/// <param name="AccountLosses">Perte normalisée par compte sur les mois non révélés (indexée par ligne) ; NaN pour un compte exclu.</param>
/// <param name="Metrics">Métriques globales calculées sur les mois non révélés.</param>
/// <param name="Diagnostics">Indicateurs internes rendus par le prévisionniste (ex. fluency).</param>
public sealed record ForecasterStepResult(
    string ForecasterName,
    IReadOnlyList<MetricValue> Metrics,
    IReadOnlyList<double> AccountLosses,
    AmountMatrix Predicted,
    IReadOnlyDictionary<string, double> Diagnostics);

public sealed record MetricValue(string Name, double Value);

/// <summary>
/// Comparaison d'un prévisionniste à la référence sur un point d'évaluation.
/// SkillScore = 1 − Σ perte(modèle) / Σ perte(référence) : &gt; 0 si le modèle fait mieux, 1 = parfait.
/// MeanLossDifference = moyenne par compte de perte(modèle) − perte(référence) : négatif = modèle meilleur.
/// </summary>
public sealed record BaselineComparison(
    string ForecasterName,
    string BaselineName,
    int TrainingYearCount,
    int PromptPeriodCount,
    string TargetYearLabel,
    double SkillScore,
    ConfidenceInterval SkillScoreInterval,
    double MeanLossDifference,
    IReadOnlyList<TestOutcome> Tests);

public sealed record ConfidenceInterval(double Lower, double Upper, double Level)
{
    public static ConfidenceInterval Undefined(double level) => new(double.NaN, double.NaN, level);
}

/// <summary>
/// Résultat d'un test d'hypothèse (H0 : aucune différence), avec p-value brute et corrigée.
/// <see cref="Direction"/> : −1 = différences plutôt négatives (mieux / amélioration), +1 = plutôt positives.
/// </summary>
public sealed record TestOutcome(
    string TestName,
    double Statistic,
    double PValue,
    double AdjustedPValue,
    int SampleSize,
    int Direction,
    bool IsSignificant);

/// <summary>Axe le long duquel on observe l'évolution de la précision.</summary>
public enum ProgressionAxis
{
    /// <summary>Nombre d'années fiscales vues (amorce fixée).</summary>
    TrainingYears,

    /// <summary>Nombre de mois révélés de l'année cible (années vues fixées).</summary>
    PromptPeriods,
}

/// <summary>
/// Évolution d'un score par compte le long d'un axe (années vues ou mois révélés), l'autre axe étant fixé à <see cref="FixedValue"/>.
/// Une variation négative (perte qui baisse) signifie que la prévision s'améliore.
/// </summary>
public sealed record LearningCurve(
    string ForecasterName,
    string ScoreName,
    string ScoreDescription,
    ProgressionAxis Axis,
    int FixedValue,
    IReadOnlyList<StepTransition> Transitions,
    TrendResult Trend);

public sealed record StepTransition(
    int FromValue,
    int ToValue,
    string FromTargetYearLabel,
    string ToTargetYearLabel,
    double MeanScoreChange,
    IReadOnlyList<TestOutcome> Tests);

/// <summary>Pente moyenne (par compte) du score par unité de l'axe (une année vue, ou un mois révélé, de plus).</summary>
public sealed record TrendResult(double MeanSlope, IReadOnlyList<TestOutcome> Tests);

/// <summary>
/// Le diagnostic interne d'un prévisionniste (ex. fluency) suit-il l'erreur réellement observée ?
/// Corrélation de Spearman entre diagnostic et perte moyenne, sur tous les points d'évaluation.
/// </summary>
public sealed record DiagnosticCalibration(
    string ForecasterName,
    string DiagnosticName,
    IReadOnlyList<CalibrationPoint> Points,
    double SpearmanRho,
    double PValue);

public sealed record CalibrationPoint(
    int TrainingYearCount,
    int PromptPeriodCount,
    string TargetYearLabel,
    double DiagnosticValue,
    double MeanLoss);
