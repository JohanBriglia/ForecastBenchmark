using ForecastBench.Application.Reporting;
using ForecastBench.Application.Statistics;

namespace ForecastBench.Application.Experiment;

/// <summary>
/// Répond, sur chaque axe, à « la prévision s'améliore-t-elle quand on en sait plus ? » :
/// - axe années vues : N → N+1 années, amorce fixée ;
/// - axe amorce : m → m' mois révélés, années vues fixées.
/// Pour chaque courbe : tests appariés par compte entre points consécutifs, et test de tendance
/// sur la pente par compte du score le long de l'axe.
/// </summary>
public sealed class LearningCurveAnalyzer(SignificanceAnalyzer significance, IReadOnlyList<IAccountScore> scores)
{
    public IReadOnlyList<LearningCurve> Analyze(IReadOnlyList<StepResult> steps, IProgress<ExperimentProgress>? progress = null)
    {
        if (steps.Count == 0)
        {
            return [];
        }

        var forecasterNames = steps[0].Forecasters.Select(f => f.ForecasterName).ToArray();
        var work = Enum.GetValues<ProgressionAxis>()
            .SelectMany(axis => CurvesAlong(axis, steps))
            .SelectMany(curve => scores.SelectMany(score => forecasterNames
                .Where(score.AppliesTo)
                .Select(name => (curve.Points, Score: score, Name: name, curve.Axis, curve.FixedValue))))
            .ToArray();

        var tracker = new ProgressTracker(progress, ExperimentPhases.LearningCurves, work.Length);
        return work.AsParallel().AsOrdered().Select(item =>
        {
            var curve = Analyze(item.Points, item.Score, item.Name, item.Axis, item.FixedValue);
            tracker.Advance($"{item.Name} · {item.Score.Name} · {AxisLabel(item.Axis)}");
            return curve;
        }).ToArray();
    }

    private static string AxisLabel(ProgressionAxis axis) =>
        axis == ProgressionAxis.TrainingYears ? "selon les années vues" : "selon l'amorce";

    public static int ValueOn(ProgressionAxis axis, StepResult step) =>
        axis == ProgressionAxis.TrainingYears ? step.TrainingYearCount : step.PromptPeriodCount;

    private static int FixedValueFor(ProgressionAxis axis, StepResult step) =>
        axis == ProgressionAxis.TrainingYears ? step.PromptPeriodCount : step.TrainingYearCount;

    private static IEnumerable<(ProgressionAxis Axis, int FixedValue, StepResult[] Points)> CurvesAlong(
        ProgressionAxis axis, IReadOnlyList<StepResult> steps) =>
        steps
            .GroupBy(step => FixedValueFor(axis, step))
            .OrderBy(group => group.Key)
            .Select(group => (axis, group.Key, group.OrderBy(step => ValueOn(axis, step)).ToArray()))
            .Where(curve => curve.Item3.Length >= 2);

    private LearningCurve Analyze(
        StepResult[] points, IAccountScore score, string forecasterName, ProgressionAxis axis, int fixedValue)
    {
        var series = points.Select(point => score.Compute(point, forecasterName)).ToArray();
        return new LearningCurve(
            forecasterName,
            score.Name,
            score.Description,
            axis,
            fixedValue,
            Transitions(points, series, axis),
            Trend(points, series, axis));
    }

    private IReadOnlyList<StepTransition> Transitions(StepResult[] points, IReadOnlyList<double>[] series, ProgressionAxis axis)
    {
        var changes = Enumerable.Range(0, points.Length - 1)
            .Select(k => PairedAccounts.Differences(series[k + 1], series[k]))
            .ToArray();
        var outcomes = significance.AnalyzeFamily(changes);

        return Enumerable.Range(0, changes.Length)
            .Select(k => new StepTransition(
                ValueOn(axis, points[k]),
                ValueOn(axis, points[k + 1]),
                points[k].TargetYearLabel,
                points[k + 1].TargetYearLabel,
                PairedAccounts.MeanOrNaN(changes[k]),
                outcomes[k]))
            .ToArray();
    }

    private TrendResult Trend(StepResult[] points, IReadOnlyList<double>[] series, ProgressionAxis axis)
    {
        var x = points.Select(point => (double)ValueOn(axis, point)).ToArray();
        var accountCount = series[0].Count;
        var slopes = new List<double>(accountCount);
        for (var account = 0; account < accountCount; account++)
        {
            var y = series.Select(values => values[account]).ToArray();
            if (y.All(double.IsFinite))
            {
                slopes.Add(LeastSquaresSlope(x, y));
            }
        }

        var outcome = significance.AnalyzeFamily([slopes])[0];
        return new TrendResult(PairedAccounts.MeanOrNaN(slopes), outcome);
    }

    private static double LeastSquaresSlope(double[] x, double[] y)
    {
        var meanX = x.Average();
        var meanY = y.Average();
        var covariance = 0.0;
        var varianceX = 0.0;
        for (var i = 0; i < x.Length; i++)
        {
            covariance += (x[i] - meanX) * (y[i] - meanY);
            varianceX += (x[i] - meanX) * (x[i] - meanX);
        }

        return covariance / varianceX;
    }
}
