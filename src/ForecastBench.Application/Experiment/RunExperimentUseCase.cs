using ForecastBench.Application.Ports;
using ForecastBench.Application.Reporting;
using ForecastBench.Application.Statistics;

namespace ForecastBench.Application.Experiment;

/// <summary>
/// Cas d'usage principal : charger les données, dérouler le walk-forward (années vues × amorce),
/// comparer à la référence, analyser les courbes d'apprentissage et les diagnostics internes, publier.
/// </summary>
public sealed class RunExperimentUseCase(
    IFiscalDataSource dataSource,
    WalkForwardRunner runner,
    BaselineComparator baselineComparator,
    LearningCurveAnalyzer learningCurveAnalyzer,
    DiagnosticCalibrationAnalyzer calibrationAnalyzer,
    SignificanceAnalyzer significance,
    IReadOnlyList<IExperimentReporter> reporters,
    ExperimentSettings settings)
{
    /// <param name="progress">Facultatif : reçoit l'avancement (barre de progression, journal…).</param>
    public ExperimentReport Execute(IProgress<ExperimentProgress>? progress = null)
    {
        EnsureForecastersAreConsistent();

        ProgressTracker.Announce(progress, ExperimentPhases.Loading);
        var history = dataSource.Load();
        var walkForward = runner.Run(history, settings.MinTrainingYears, settings.PromptPeriodCounts, progress);
        var steps = walkForward.Steps;
        var comparisons = baselineComparator.Compare(steps, settings.BaselineName, progress);
        var curves = learningCurveAnalyzer.Analyze(steps, progress);
        ProgressTracker.Announce(progress, ExperimentPhases.Diagnostics);
        var calibrations = calibrationAnalyzer.Analyze(steps);

        var report = new ExperimentReport(
            new DatasetSummary(
                history.Years.Select(y => y.Label).ToArray(),
                history.AccountCount,
                history.PeriodCount,
                walkForward.ExcludedAccountCount),
            new EvaluationProtocol(
                settings.BaselineName,
                settings.MinTrainingYears,
                steps.Select(s => s.PromptPeriodCount).Distinct().Order().ToArray(),
                runner.AccountLossName,
                runner.AccountScaleName,
                significance.TestNames,
                significance.CorrectionName,
                significance.Alpha,
                baselineComparator.ConfidenceLevel),
            steps,
            comparisons,
            curves,
            calibrations);

        ProgressTracker.Announce(progress, ExperimentPhases.Reporting);
        foreach (var reporter in reporters)
        {
            reporter.Publish(report);
        }

        ProgressTracker.Announce(progress, ExperimentPhases.Done);
        return report;
    }

    private void EnsureForecastersAreConsistent()
    {
        if (!runner.ForecasterNames.Contains(settings.BaselineName))
        {
            throw new ExperimentConfigurationException(
                $"La référence « {settings.BaselineName} » ne fait pas partie des prévisionnistes configurés " +
                $"({string.Join(", ", runner.ForecasterNames)}).");
        }

        var duplicate = runner.ForecasterNames.GroupBy(n => n).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new ExperimentConfigurationException(
                $"Deux prévisionnistes portent le nom « {duplicate.Key} » : donnez-leur un nom distinct.");
        }
    }
}
