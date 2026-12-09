namespace ForecastBench.Application.Experiment;

/// <summary>
/// Avancement d'une expérience, publié via <see cref="IProgress{T}"/> (le cœur ne sait rien de son affichage).
/// <see cref="Total"/> = 0 : étape annoncée sans mesure d'avancement (chargement, rapports…).
/// </summary>
/// <param name="Detail">Ce qui est en cours, ex. « athena · 3 ans vus → 2009 · amorce 6 mois ».</param>
public sealed record ExperimentProgress(string Phase, int Completed, int Total, string? Detail = null)
{
    public bool IsMeasurable => Total > 0;
}

public static class ExperimentPhases
{
    public const string Loading = "Chargement des données";
    public const string Forecasting = "Prévisions";
    public const string BaselineComparisons = "Comparaisons à la référence";
    public const string LearningCurves = "Courbes d'apprentissage";
    public const string Diagnostics = "Diagnostics internes";
    public const string Reporting = "Rapports";
    public const string Done = "Terminé";
}

/// <summary>Compteur d'une étape mesurable ; ne fait rien si personne n'écoute.</summary>
internal sealed class ProgressTracker(IProgress<ExperimentProgress>? progress, string phase, int total)
{
    private int _completed;

    public static void Announce(IProgress<ExperimentProgress>? progress, string phase) =>
        progress?.Report(new ExperimentProgress(phase, 0, 0));

    /// <summary>Signale ce qui démarre (utile quand un seul calcul dure longtemps).</summary>
    public void Starting(string? detail = null) =>
        progress?.Report(new ExperimentProgress(phase, Volatile.Read(ref _completed), total, detail));

    /// <summary>Sûr en parallèle (le récepteur doit l'être aussi : c'est le cas de la barre de progression).</summary>
    public void Advance(string? detail = null) =>
        progress?.Report(new ExperimentProgress(phase, Interlocked.Increment(ref _completed), total, detail));
}
