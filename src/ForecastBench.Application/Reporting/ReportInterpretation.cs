namespace ForecastBench.Application.Reporting;

public enum Verdict
{
    NotSignificant,
    Better,
    Worse,
}

/// <summary>
/// Règles d'interprétation partagées par tous les formats de sortie.
/// Choix conservateur : un écart n'est déclaré significatif que si TOUS les tests configurés le sont
/// (après correction des tests multiples).
/// </summary>
public static class ReportInterpretation
{
    public static bool IsSignificant(IReadOnlyList<TestOutcome> tests) =>
        tests.Count > 0 && tests.All(t => t.IsSignificant);

    /// <summary>Skill score &gt; 0 : le prévisionniste fait mieux que la référence.</summary>
    public static Verdict Of(BaselineComparison comparison) =>
        Classify(comparison.Tests, improvement: comparison.SkillScore);

    /// <summary>Score qui baisse : la prévision s'améliore avec une année de plus.</summary>
    public static Verdict Of(StepTransition transition) =>
        Classify(transition.Tests, improvement: -transition.MeanScoreChange);

    public static Verdict Of(TrendResult trend) =>
        Classify(trend.Tests, improvement: -trend.MeanSlope);

    public static double MeanFiniteLoss(ForecasterStepResult result)
    {
        var finite = result.AccountLosses.Where(double.IsFinite).ToArray();
        return finite.Length == 0 ? double.NaN : finite.Average();
    }

    private static Verdict Classify(IReadOnlyList<TestOutcome> tests, double improvement) =>
        !IsSignificant(tests) || !double.IsFinite(improvement) || improvement == 0
            ? Verdict.NotSignificant
            : improvement > 0 ? Verdict.Better : Verdict.Worse;
}
