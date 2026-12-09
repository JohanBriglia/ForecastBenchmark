using ForecastBench.Application.Reporting;

namespace ForecastBench.Application.Experiment;

/// <summary>
/// Score par compte suivi d'une étape à l'autre pour tracer la courbe d'apprentissage.
/// Ajouter un nouveau point de vue = ajouter une implémentation.
/// </summary>
public interface IAccountScore
{
    string Name { get; }

    string Description { get; }

    bool AppliesTo(string forecasterName);

    IReadOnlyList<double> Compute(StepResult step, string forecasterName);
}

/// <summary>Perte normalisée brute. Attention : mélange l'effet « plus d'années » et la difficulté propre à chaque année cible.</summary>
public sealed class NormalizedLossScore : IAccountScore
{
    public string Name => "loss";

    public string Description => "Perte normalisée par compte (négatif = s'améliore).";

    public bool AppliesTo(string forecasterName) => true;

    public IReadOnlyList<double> Compute(StepResult step, string forecasterName) =>
        step.For(forecasterName).AccountLosses;
}

/// <summary>
/// Perte du modèle moins perte de la référence. La référence absorbe la difficulté propre à chaque année :
/// une baisse signifie que l'avantage du modèle grandit avec l'historique.
/// </summary>
public sealed class ExcessLossOverBaselineScore(string baselineName) : IAccountScore
{
    public string Name => "excess-loss";

    public string Description => $"Perte du modèle − perte de « {baselineName} » (négatif = l'écart se creuse en faveur du modèle).";

    public bool AppliesTo(string forecasterName) => forecasterName != baselineName;

    public IReadOnlyList<double> Compute(StepResult step, string forecasterName)
    {
        var model = step.For(forecasterName).AccountLosses;
        var baseline = step.For(baselineName).AccountLosses;
        return model.Select((loss, account) => loss - baseline[account]).ToArray();
    }
}
