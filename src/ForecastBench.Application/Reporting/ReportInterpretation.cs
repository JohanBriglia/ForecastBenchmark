namespace ForecastBench.Application.Reporting;

public enum Verdict
{
    NotSignificant,
    Better,
    Worse,

    /// <summary>Tous les tests sont significatifs mais en sens opposés (ex. mieux en moyenne, moins bien sur le compte typique).</summary>
    Mixed,
}

/// <summary>
/// Règles d'interprétation partagées par tous les formats de sortie.
/// Choix conservateur : un écart n'est déclaré que si TOUS les tests configurés sont significatifs
/// (après correction des tests multiples) ET concluent dans le même sens.
/// Les différences sont toujours « nouveau − référence » (ou « après − avant ») : négatif = mieux.
/// </summary>
public static class ReportInterpretation
{
    public static Verdict Of(BaselineComparison comparison) => Classify(comparison.Tests);

    public static Verdict Of(StepTransition transition) => Classify(transition.Tests);

    public static Verdict Of(TrendResult trend) => Classify(trend.Tests);

    public static double MeanFiniteLoss(ForecasterStepResult result)
    {
        var finite = result.AccountLosses.Where(double.IsFinite).ToArray();
        return finite.Length == 0 ? double.NaN : finite.Average();
    }

    public static Verdict Classify(IReadOnlyList<TestOutcome> tests)
    {
        if (tests.Count == 0 || !tests.All(t => t.IsSignificant))
        {
            return Verdict.NotSignificant;
        }

        var directions = tests.Select(t => t.Direction).Distinct().ToArray();
        return directions switch
        {
            [-1] => Verdict.Better,
            [1] => Verdict.Worse,
            [0] => Verdict.NotSignificant,
            _ => Verdict.Mixed,
        };
    }
}
