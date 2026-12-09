using ForecastBench.Application.Evaluation;
using ForecastBench.Application.Experiment;
using ForecastBench.Application.Ports;
using ForecastBench.Application.Reporting;
using ForecastBench.Application.Statistics;
using ForecastBench.Domain;
using ForecastBench.Infrastructure.Forecasting;

namespace ForecastBench.Tests.Experiment;

public class WalkForwardExperimentTests
{
    [Fact]
    public void Each_step_only_sees_the_years_before_the_target()
    {
        var history = TestData.RandomHistory(years: 4, accounts: 5, periods: 12);
        var spy = new SpyForecaster();

        var result = Runner(spy).Run(history, minTrainingYears: 1, NoPrompt);

        Assert.Equal(3, result.Steps.Count);
        Assert.Equal(new[] { "Y1" }, spy.SeenYearLabels[0]);
        Assert.Equal(new[] { "Y1", "Y2" }, spy.SeenYearLabels[1]);
        Assert.Equal(new[] { "Y1", "Y2", "Y3" }, spy.SeenYearLabels[2]);
        Assert.Equal(new[] { "Y2", "Y3", "Y4" }, result.Steps.Select(s => s.TargetYearLabel));
    }

    [Fact]
    public void Min_training_years_skips_the_earliest_steps()
    {
        var history = TestData.RandomHistory(years: 5, accounts: 3, periods: 12);

        var result = Runner(new LastYearForecaster()).Run(history, minTrainingYears: 3, NoPrompt);

        Assert.Equal(new[] { 3, 4 }, result.Steps.Select(s => s.TrainingYearCount));
    }

    [Fact]
    public void A_perfect_forecaster_has_zero_loss()
    {
        var history = TestData.RandomHistory(years: 3, accounts: 4, periods: 12);

        var result = Runner(new OracleForecaster(history)).Run(history, minTrainingYears: 1, NoPrompt);

        Assert.True(result.Steps.All(step => step.For("oracle").AccountLosses.All(loss => loss == 0)));
    }

    [Fact]
    public void Forecast_with_wrong_shape_is_reported_with_context()
    {
        var history = TestData.RandomHistory(years: 3, accounts: 4, periods: 12);
        var broken = new BrokenForecaster();

        var exception = Assert.Throws<ForecasterFailureException>(() => Runner(broken).Run(history, 1, NoPrompt));

        Assert.Contains("broken", exception.Message);
        Assert.Contains("Y2", exception.Message);
    }

    [Fact]
    public void Full_experiment_rates_a_perfect_forecaster_as_significantly_better_than_the_baseline()
    {
        var history = TestData.RandomHistory(years: 4, accounts: 40, periods: 12, seed: 5);
        var reporter = new CapturingReporter();
        var useCase = UseCase(history, reporter, NoPrompt, new LastYearForecaster(), new OracleForecaster(history));

        var report = useCase.Execute();

        Assert.Same(report, reporter.Report);
        var comparisons = report.BaselineComparisons.Where(c => c.ForecasterName == "oracle").ToArray();
        Assert.Equal(3, comparisons.Length);
        Assert.True(comparisons.All(c => c.SkillScore == 1));
        Assert.True(comparisons.All(c => ReportInterpretation.Of(c) == Verdict.Better));
    }

    [Fact]
    public void Learning_curves_cover_every_score_and_transition()
    {
        var history = TestData.RandomHistory(years: 5, accounts: 20, periods: 12);
        var report = UseCase(history, new CapturingReporter(), NoPrompt, new LastYearForecaster(), new MeanOfYearsForecaster()).Execute();

        // « loss » pour les 2 prévisionnistes + « excess-loss » pour le seul challenger.
        Assert.Equal(3, report.LearningCurves.Count);
        Assert.True(report.LearningCurves.All(curve => curve.Transitions.Count == 3));
    }

    [Fact]
    public void Unknown_baseline_is_rejected_before_any_work()
    {
        var history = TestData.RandomHistory(years: 3, accounts: 3, periods: 12);
        var useCase = UseCase(history, new CapturingReporter(), NoPrompt, new MeanOfYearsForecaster());

        Assert.Throws<ExperimentConfigurationException>(() => useCase.Execute());
    }

    [Fact]
    public void Each_prompt_length_is_evaluated_for_each_number_of_years()
    {
        var history = TestData.RandomHistory(years: 3, accounts: 4, periods: 12);
        var spy = new SpyForecaster();

        var result = Runner(spy).Run(history, minTrainingYears: 1, [3, 0, 6]);

        Assert.Equal(6, result.Steps.Count);
        Assert.Equal(new[] { 0, 3, 6, 0, 3, 6 }, spy.SeenPromptLengths);
        Assert.Equal(new[] { 1, 1, 1, 2, 2, 2 }, result.Steps.Select(s => s.TrainingYearCount));
    }

    [Fact]
    public void Only_hidden_months_are_evaluated()
    {
        // Prévision exacte sur les mois cachés, absurde sur les mois révélés : la perte doit être nulle.
        var history = TestData.RandomHistory(years: 2, accounts: 3, periods: 12);
        var cheater = new HiddenMonthsOracle(history);

        var result = Runner(cheater).Run(history, minTrainingYears: 1, [4]);

        Assert.True(result.Steps[0].For(cheater.Name).AccountLosses.All(loss => loss == 0));
    }

    [Fact]
    public void A_prompt_that_reveals_the_whole_year_is_rejected()
    {
        var history = TestData.RandomHistory(years: 2, accounts: 3, periods: 12);

        Assert.Throws<ExperimentConfigurationException>(() => Runner(new LastYearForecaster()).Run(history, 1, [12]));
    }

    [Fact]
    public void Learning_curves_are_built_along_both_axes()
    {
        var history = TestData.RandomHistory(years: 4, accounts: 20, periods: 12);
        var report = UseCase(history, new CapturingReporter(), [1, 6], new LastYearForecaster(), new MeanOfYearsForecaster()).Execute();

        var alongYears = report.LearningCurves.Where(c => c.Axis == ProgressionAxis.TrainingYears).ToArray();
        var alongPrompt = report.LearningCurves.Where(c => c.Axis == ProgressionAxis.PromptPeriods).ToArray();

        // 2 amorces × 3 courbes (loss ×2 prévisionnistes + excess-loss), puis 3 années vues × 3 courbes.
        Assert.Equal(6, alongYears.Length);
        Assert.Equal(9, alongPrompt.Length);
        Assert.True(alongPrompt.All(c => c.Transitions.Single().FromValue == 1 && c.Transitions.Single().ToValue == 6));
    }

    [Fact]
    public void Diagnostics_are_correlated_with_the_observed_loss()
    {
        var history = TestData.RandomHistory(years: 5, accounts: 10, periods: 12);
        var report = UseCase(history, new CapturingReporter(), [0, 3, 6, 9], new LastYearForecaster(), new SelfAwareForecaster()).Execute();

        var calibration = report.DiagnosticCalibrations.Single();

        Assert.Equal("confidence", calibration.DiagnosticName);
        Assert.Equal(16, calibration.Points.Count);
        Assert.Equal(-1, calibration.SpearmanRho, 10);
        Assert.True(calibration.PValue < 0.01);
    }

    [Fact]
    public void Progress_covers_every_phase_and_counts_every_forecast()
    {
        var history = TestData.RandomHistory(years: 4, accounts: 10, periods: 12);
        var progress = new RecordingProgress();

        UseCase(history, new CapturingReporter(), [1, 6], new LastYearForecaster(), new MeanOfYearsForecaster()).Execute(progress);

        var phases = progress.Reports.Select(r => r.Phase).Distinct().ToArray();
        Assert.Equal(
            new[]
            {
                ExperimentPhases.Loading, ExperimentPhases.Forecasting, ExperimentPhases.BaselineComparisons,
                ExperimentPhases.LearningCurves, ExperimentPhases.Diagnostics, ExperimentPhases.Reporting, ExperimentPhases.Done,
            },
            phases);

        var forecasting = progress.Reports.Where(r => r.Phase == ExperimentPhases.Forecasting).ToArray();
        Assert.Equal(12, forecasting[^1].Total);   // 3 étapes × 2 amorces × 2 prévisionnistes
        Assert.Equal(12, forecasting[^1].Completed);
        // Le calcul en cours est annoncé avant de démarrer (utile quand un seul appel dure longtemps).
        Assert.Contains(forecasting, r => r.Completed == 1 && r.Detail!.StartsWith("mean-of-years", StringComparison.Ordinal));
    }

    private static readonly int[] NoPrompt = [0];

    private static WalkForwardRunner Runner(params IForecaster[] forecasters) =>
        new(forecasters, [new MeanAbsoluteError()], new ScaledAbsoluteLoss(), new MeanAbsoluteAmountScale());

    private static RunExperimentUseCase UseCase(
        ForecastBench.Domain.FiscalHistory history, IExperimentReporter reporter, int[] prompts, params IForecaster[] forecasters)
    {
        var significance = new SignificanceAnalyzer(
            [new SignFlipPermutationTest(2000, 1), new WilcoxonSignedRankTest()], new HolmCorrection(), 0.05);
        return new RunExperimentUseCase(
            new InMemoryDataSource(history),
            Runner(forecasters),
            new BaselineComparator(significance, new PercentileBootstrap(200, 0.95, 1)),
            new LearningCurveAnalyzer(significance, [new NormalizedLossScore(), new ExcessLossOverBaselineScore(LastYearForecaster.DefaultName)]),
            new DiagnosticCalibrationAnalyzer(new SpearmanCorrelation(2000, 1)),
            significance,
            [reporter],
            new ExperimentSettings(1, LastYearForecaster.DefaultName, prompts));
    }

    private sealed class BrokenForecaster : IForecaster
    {
        public string Name => "broken";

        public ForecastResult Forecast(ForecastRequest request) => ForecastResult.Of(AmountMatrix.FromRows([[1.0]]));
    }

    /// <summary>Exact sur les mois cachés, faux (×1000) sur les mois révélés.</summary>
    private sealed class HiddenMonthsOracle(FiscalHistory fullHistory) : IForecaster
    {
        public string Name => "hidden-oracle";

        public ForecastResult Forecast(ForecastRequest request)
        {
            var target = fullHistory.Years[request.History.Count].Amounts;
            var known = request.Prompt.KnownPeriodCount;
            return ForecastResult.Of(AmountMatrix.Create(target.AccountCount, target.PeriodCount,
                (account, period) => period < known ? target[account, period] * 1000 : target[account, period]));
        }
    }

    /// <summary>Prévision délibérément dégradée selon le point, avec un diagnostic qui baisse quand l'erreur monte.</summary>
    private sealed class SelfAwareForecaster : IForecaster
    {
        public string Name => "self-aware";

        public ForecastResult Forecast(ForecastRequest request)
        {
            var noise = 1 + 0.5 * request.History.Count + 0.05 * request.Prompt.KnownPeriodCount;
            var last = request.History.Latest.Amounts;
            var predicted = AmountMatrix.Create(last.AccountCount, last.PeriodCount, (a, p) => last[a, p] * noise);
            return new ForecastResult(predicted, new Dictionary<string, double> { ["confidence"] = -noise });
        }
    }
}
