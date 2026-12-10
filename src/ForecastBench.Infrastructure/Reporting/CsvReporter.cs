using System.Globalization;
using ForecastBench.Application.Ports;
using ForecastBench.Application.Reporting;

namespace ForecastBench.Infrastructure.Reporting;

/// <summary>
/// Exporte les résultats bruts en CSV (format « long ») pour analyse dans un tableur, R ou Python.
/// Chaque ligne est repérée par (training_years, prompt_months) : années vues et mois révélés de l'année cible.
/// </summary>
public sealed class CsvReporter(string outputDirectory, char separator, CultureInfo culture, bool includePredictions = true) : IExperimentReporter
{
    public void Publish(ExperimentReport report)
    {
        Directory.CreateDirectory(outputDirectory);
        WriteStepMetrics(report);
        WriteBaselineComparisons(report);
        WriteLearningCurves(report);
        WriteAccountLosses(report);
        WriteDiagnostics(report);
        WriteDiagnosticCalibration(report);
        if (includePredictions)
        {
            WritePredictions(report);
        }
    }

    private void WriteStepMetrics(ExperimentReport report)
    {
        var metricNames = report.Steps[0].Forecasters[0].Metrics.Select(m => m.Name);
        Write("step_metrics.csv",
            new[] { "training_years", "prompt_months", "first_training_year", "last_training_year", "target_year", "forecaster" }
                .Concat(metricNames).Append("mean_account_loss"),
            report.Steps.SelectMany(step => step.Forecasters.Select(result =>
                new[]
                    {
                        Int(step.TrainingYearCount), Int(step.PromptPeriodCount), step.FirstTrainingYearLabel,
                        step.LastTrainingYearLabel, step.TargetYearLabel, result.ForecasterName,
                    }
                    .Concat(result.Metrics.Select(m => Num(m.Value)))
                    .Append(Num(ReportInterpretation.MeanFiniteLoss(result))))));
    }

    private void WriteBaselineComparisons(ExperimentReport report)
    {
        Write("baseline_comparisons.csv",
            new[]
                {
                    "forecaster", "baseline", "training_years", "prompt_months", "target_year", "skill_score",
                    "ci_lower", "ci_upper", "ci_level", "mean_loss_difference",
                }
                .Concat(TestHeaders(report)).Append("verdict"),
            report.BaselineComparisons.Select(c =>
                new[]
                    {
                        c.ForecasterName, c.BaselineName, Int(c.TrainingYearCount), Int(c.PromptPeriodCount), c.TargetYearLabel,
                        Num(c.SkillScore), Num(c.SkillScoreInterval.Lower), Num(c.SkillScoreInterval.Upper),
                        Num(c.SkillScoreInterval.Level), Num(c.MeanLossDifference),
                    }
                    .Concat(TestCells(c.Tests))
                    .Append(ReportInterpretation.Of(c).ToString())));
    }

    private void WriteLearningCurves(ExperimentReport report)
    {
        var rows = report.LearningCurves.SelectMany(curve =>
            curve.Transitions.Select(t =>
                    new[]
                        {
                            curve.ForecasterName, curve.ScoreName, AxisName(curve.Axis), Int(curve.FixedValue), "transition",
                            Int(t.FromValue), Int(t.ToValue), t.FromTargetYearLabel, t.ToTargetYearLabel, Num(t.MeanScoreChange),
                        }
                        .Concat(TestCells(t.Tests))
                        .Append(ReportInterpretation.Of(t).ToString()))
                .Append(new[]
                    {
                        curve.ForecasterName, curve.ScoreName, AxisName(curve.Axis), Int(curve.FixedValue), "trend",
                        "", "", "", "", Num(curve.Trend.MeanSlope),
                    }
                    .Concat(TestCells(curve.Trend.Tests))
                    .Append(ReportInterpretation.Of(curve.Trend).ToString())));

        Write("learning_curves.csv",
            new[]
                {
                    "forecaster", "score", "axis", "fixed_value", "kind", "from_value", "to_value",
                    "from_target_year", "to_target_year", "mean_change",
                }
                .Concat(TestHeaders(report)).Append("verdict"),
            rows);
    }

    private void WriteAccountLosses(ExperimentReport report) =>
        Write("account_losses.csv",
            ["training_years", "prompt_months", "target_year", "forecaster", "account_row", "loss"],
            report.Steps.SelectMany(step => step.Forecasters.SelectMany(result =>
                result.AccountLosses.Select((loss, account) => new[]
                {
                    Int(step.TrainingYearCount), Int(step.PromptPeriodCount), step.TargetYearLabel,
                    result.ForecasterName, Int(account + 1), Num(loss),
                }))));

    private void WriteDiagnostics(ExperimentReport report) =>
        Write("diagnostics.csv",
            ["training_years", "prompt_months", "target_year", "forecaster", "diagnostic", "value", "mean_account_loss"],
            report.Steps.SelectMany(step => step.Forecasters.SelectMany(result =>
                result.Diagnostics.Select(diagnostic => new[]
                {
                    Int(step.TrainingYearCount), Int(step.PromptPeriodCount), step.TargetYearLabel, result.ForecasterName,
                    diagnostic.Key, Num(diagnostic.Value), Num(ReportInterpretation.MeanFiniteLoss(result)),
                }))));

    private void WriteDiagnosticCalibration(ExperimentReport report) =>
        Write("diagnostic_calibration.csv",
            ["forecaster", "diagnostic", "points", "spearman_rho", "p_value"],
            report.DiagnosticCalibrations.Select(c => new[]
            {
                c.ForecasterName, c.DiagnosticName, Int(c.Points.Count), Num(c.SpearmanRho), Num(c.PValue),
            }));

    private void WritePredictions(ExperimentReport report) =>
        Write("predictions.csv",
            ["training_years", "prompt_months", "target_year", "forecaster", "account_row", "period", "revealed", "actual", "predicted"],
            report.Steps.SelectMany(step => step.Forecasters.SelectMany(result =>
                Enumerable.Range(0, step.Actual.AccountCount).SelectMany(account =>
                    Enumerable.Range(0, step.Actual.PeriodCount).Select(period => new[]
                    {
                        Int(step.TrainingYearCount), Int(step.PromptPeriodCount), step.TargetYearLabel, result.ForecasterName,
                        Int(account + 1), Int(period + 1), period < step.PromptPeriodCount ? "1" : "0",
                        Num(step.Actual[account, period]), Num(result.Predicted[account, period]),
                    })))));

    private static string AxisName(ProgressionAxis axis) =>
        axis == ProgressionAxis.TrainingYears ? "training_years" : "prompt_months";

    private static IEnumerable<string> TestHeaders(ExperimentReport report) =>
        report.Protocol.TestNames.SelectMany(name =>
            new[] { $"{name}_statistic", $"{name}_p", $"{name}_p_adjusted", $"{name}_n", $"{name}_direction", $"{name}_significant" });

    private IEnumerable<string> TestCells(IEnumerable<TestOutcome> tests) =>
        tests.SelectMany(t => new[] { Num(t.Statistic), Num(t.PValue), Num(t.AdjustedPValue), Int(t.SampleSize), Int(t.Direction), t.IsSignificant ? "1" : "0" });

    private string Num(double value) => double.IsNaN(value) ? string.Empty : value.ToString("G10", culture);

    private string Int(int value) => value.ToString(culture);

    private void Write(string fileName, IEnumerable<string> headers, IEnumerable<IEnumerable<string>> rows)
    {
        using var writer = new StreamWriter(Path.Combine(outputDirectory, fileName));
        writer.WriteLine(Line(headers));
        foreach (var row in rows)
        {
            writer.WriteLine(Line(row));
        }
    }

    private string Line(IEnumerable<string> cells) => string.Join(separator, cells.Select(Escape));

    private string Escape(string cell) =>
        cell.IndexOfAny([separator, '"', '\n', '\r']) >= 0 ? $"\"{cell.Replace("\"", "\"\"")}\"" : cell;
}
