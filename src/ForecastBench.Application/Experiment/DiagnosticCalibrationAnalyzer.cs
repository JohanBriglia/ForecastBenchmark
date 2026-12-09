using ForecastBench.Application.Reporting;
using ForecastBench.Application.Statistics;

namespace ForecastBench.Application.Experiment;

/// <summary>
/// Confronte chaque diagnostic interne d'un prévisionniste (ex. la « fluency » d'Athena) à l'erreur réellement
/// mesurée : un bon indicateur de confiance devrait être corrélé (négativement s'il monte quand la prévision est bonne).
/// Un point = un point d'évaluation (années vues × amorce).
/// </summary>
public sealed class DiagnosticCalibrationAnalyzer(SpearmanCorrelation correlation)
{
    public IReadOnlyList<DiagnosticCalibration> Analyze(IReadOnlyList<StepResult> steps)
    {
        var observations = steps.SelectMany(step => step.Forecasters.SelectMany(result =>
            result.Diagnostics.Select(diagnostic => (
                result.ForecasterName,
                DiagnosticName: diagnostic.Key,
                Point: new CalibrationPoint(
                    step.TrainingYearCount,
                    step.PromptPeriodCount,
                    step.TargetYearLabel,
                    diagnostic.Value,
                    ReportInterpretation.MeanFiniteLoss(result))))));

        return observations
            .Where(o => double.IsFinite(o.Point.DiagnosticValue) && double.IsFinite(o.Point.MeanLoss))
            .GroupBy(o => (o.ForecasterName, o.DiagnosticName))
            .Select(group =>
            {
                var points = group.Select(o => o.Point).ToArray();
                var (rho, pValue) = correlation.Compute(
                    points.Select(p => p.DiagnosticValue).ToArray(),
                    points.Select(p => p.MeanLoss).ToArray());
                return new DiagnosticCalibration(group.Key.ForecasterName, group.Key.DiagnosticName, points, rho, pValue);
            })
            .ToArray();
    }
}
