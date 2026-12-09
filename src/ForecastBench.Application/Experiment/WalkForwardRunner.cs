using ForecastBench.Application.Evaluation;
using ForecastBench.Application.Ports;
using ForecastBench.Application.Reporting;
using ForecastBench.Domain;

namespace ForecastBench.Application.Experiment;

/// <summary>
/// Validation « walk-forward » à fenêtre croissante, sur deux axes :
/// pour N = min…(total−1) années vues, et pour chaque taille d'amorce m,
/// chaque prévisionniste voit les N premières années et les m premiers mois de l'année N+1 (et rien d'autre),
/// puis est évalué sur les mois restants de l'année N+1.
/// </summary>
public sealed class WalkForwardRunner(
    IReadOnlyList<IForecaster> forecasters,
    IReadOnlyList<IAccuracyMetric> metrics,
    IAccountLoss accountLoss,
    IAccountScale accountScale)
{
    public string AccountLossName => accountLoss.Name;

    public string AccountScaleName => accountScale.Name;

    public IReadOnlyList<string> ForecasterNames => forecasters.Select(f => f.Name).ToArray();

    public WalkForwardResult Run(
        FiscalHistory history,
        int minTrainingYears,
        IReadOnlyList<int> promptPeriodCounts,
        IProgress<ExperimentProgress>? progress = null)
    {
        var prompts = ValidatePrompts(promptPeriodCounts, history.PeriodCount);
        if (minTrainingYears < 1 || minTrainingYears >= history.Count)
        {
            throw new ExperimentConfigurationException(
                $"minTrainingYears doit être entre 1 et {history.Count - 1} (le jeu contient {history.Count} années).");
        }

        var scales = accountScale.Compute(history);
        var tracker = new ProgressTracker(
            progress,
            ExperimentPhases.Forecasting,
            (history.Count - minTrainingYears) * prompts.Length * forecasters.Count);

        var steps = new List<StepResult>();
        for (var trainingYearCount = minTrainingYears; trainingYearCount < history.Count; trainingYearCount++)
        {
            var training = history.TakeFirst(trainingYearCount);
            var target = history.Years[trainingYearCount];
            steps.AddRange(prompts.Select(prompt => RunStep(training, target, prompt, scales, tracker)));
        }

        var excludedAccounts = scales.Count(scale => !IsUsableScale(scale));
        return new WalkForwardResult(steps, excludedAccounts);
    }

    private static int[] ValidatePrompts(IReadOnlyList<int> promptPeriodCounts, int periodCount)
    {
        var prompts = promptPeriodCounts.Distinct().Order().ToArray();
        if (prompts.Length == 0 || prompts[0] < 0 || prompts[^1] >= periodCount)
        {
            throw new ExperimentConfigurationException(
                $"Les tailles d'amorce doivent être entre 0 et {periodCount - 1} (il doit rester au moins un mois à prévoir).");
        }

        return prompts;
    }

    private StepResult RunStep(
        FiscalHistory training, FiscalYear target, int promptPeriodCount, IReadOnlyList<double> scales, ProgressTracker tracker)
    {
        var request = new ForecastRequest(training, PartialYear.Reveal(target.Amounts, promptPeriodCount));
        var results = forecasters.Select(forecaster =>
        {
            var detail = $"{forecaster.Name} · {training.Count} an(s) vu(s) → {target.Label} · amorce {promptPeriodCount} mois";
            tracker.Starting(detail);
            var result = Evaluate(forecaster, request, target, scales);
            tracker.Advance(detail);
            return result;
        }).ToArray();
        return new StepResult(
            training.Count,
            promptPeriodCount,
            training.Years[0].Label,
            training.Latest.Label,
            target.Label,
            target.Amounts,
            results);
    }

    private ForecasterStepResult Evaluate(
        IForecaster forecaster, ForecastRequest request, FiscalYear target, IReadOnlyList<double> scales)
    {
        var result = ForecastSafely(forecaster, request, target);
        var firstHiddenPeriod = request.Prompt.KnownPeriodCount;
        var actual = target.Amounts.SlicePeriods(firstHiddenPeriod);
        var predicted = result.Predicted.SlicePeriods(firstHiddenPeriod);

        var metricValues = metrics.Select(m => new MetricValue(m.Name, m.Compute(actual, predicted))).ToArray();
        var losses = new double[actual.AccountCount];
        for (var account = 0; account < losses.Length; account++)
        {
            losses[account] = IsUsableScale(scales[account])
                ? accountLoss.Compute(actual.Account(account), predicted.Account(account), scales[account])
                : double.NaN;
        }

        return new ForecasterStepResult(forecaster.Name, metricValues, losses, result.Predicted, result.Diagnostics);
    }

    private static ForecastResult ForecastSafely(IForecaster forecaster, ForecastRequest request, FiscalYear target)
    {
        ForecastResult? result;
        try
        {
            result = forecaster.Forecast(request);
        }
        catch (Exception exception)
        {
            throw new ForecasterFailureException(forecaster.Name, target.Label, exception.Message, exception);
        }

        if (result?.Predicted is null || !result.Predicted.HasSameShapeAs(target.Amounts))
        {
            throw new ForecasterFailureException(forecaster.Name, target.Label,
                $"la prévision doit faire {target.Amounts.AccountCount} comptes × {target.Amounts.PeriodCount} périodes.");
        }

        return result;
    }

    private static bool IsUsableScale(double scale) => double.IsFinite(scale) && scale > 0;
}

public sealed record WalkForwardResult(IReadOnlyList<StepResult> Steps, int ExcludedAccountCount);
