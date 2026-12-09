using ForecastBench.Application.Reporting;
using ForecastBench.Application.Statistics;

namespace ForecastBench.Application.Experiment;

/// <summary>
/// À chaque étape, compare chaque prévisionniste à la référence, compte par compte :
/// indice de compétence (skill score) avec intervalle de confiance bootstrap,
/// et p-values des tests appariés (corrigées sur l'ensemble des points d'évaluation).
/// </summary>
public sealed class BaselineComparator(SignificanceAnalyzer significance, PercentileBootstrap bootstrap)
{
    public double ConfidenceLevel => bootstrap.ConfidenceLevel;

    public IReadOnlyList<BaselineComparison> Compare(
        IReadOnlyList<StepResult> steps, string baselineName, IProgress<ExperimentProgress>? progress = null)
    {
        var challengers = steps[0].Forecasters.Select(f => f.ForecasterName).Where(name => name != baselineName).ToArray();
        var tracker = new ProgressTracker(progress, ExperimentPhases.BaselineComparisons, challengers.Length * steps.Count);
        return challengers.SelectMany(challenger => CompareAcrossSteps(steps, challenger, baselineName, tracker)).ToArray();
    }

    private IEnumerable<BaselineComparison> CompareAcrossSteps(
        IReadOnlyList<StepResult> steps, string challenger, string baselineName, ProgressTracker tracker)
    {
        tracker.Starting($"{challenger} : tests sur tous les points");
        var differences = steps
            .Select(step => PairedAccounts.Differences(
                step.For(challenger).AccountLosses, step.For(baselineName).AccountLosses))
            .ToArray();
        var outcomes = significance.AnalyzeFamily(differences);

        for (var i = 0; i < steps.Count; i++)
        {
            var challengerLosses = steps[i].For(challenger).AccountLosses;
            var baselineLosses = steps[i].For(baselineName).AccountLosses;
            var validAccounts = PairedAccounts.CommonValidIndices(challengerLosses, baselineLosses);

            double SkillOf(IEnumerable<int> accounts) => SkillScore(accounts, challengerLosses, baselineLosses);

            var comparison = new BaselineComparison(
                challenger,
                baselineName,
                steps[i].TrainingYearCount,
                steps[i].PromptPeriodCount,
                steps[i].TargetYearLabel,
                SkillOf(validAccounts),
                bootstrap.Estimate(validAccounts.Count, draws => SkillOf(draws.Select(d => validAccounts[d]))),
                PairedAccounts.MeanOrNaN(differences[i]),
                outcomes[i]);
            tracker.Advance($"{challenger} · {steps[i].TrainingYearCount} an(s) vu(s) · amorce {steps[i].PromptPeriodCount} mois");
            yield return comparison;
        }
    }

    /// <summary>1 − Σ perte(modèle) / Σ perte(référence) sur les comptes donnés.</summary>
    public static double SkillScore(
        IEnumerable<int> accounts, IReadOnlyList<double> challengerLosses, IReadOnlyList<double> baselineLosses)
    {
        var challengerTotal = 0.0;
        var baselineTotal = 0.0;
        foreach (var account in accounts)
        {
            challengerTotal += challengerLosses[account];
            baselineTotal += baselineLosses[account];
        }

        return baselineTotal == 0 ? double.NaN : 1 - challengerTotal / baselineTotal;
    }
}
