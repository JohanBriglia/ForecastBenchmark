using ForecastBench.Application.Experiment;
using ForecastBench.Application.Statistics;
using ForecastBench.Cli.Configuration;
using ForecastBench.Infrastructure.Csv;

namespace ForecastBench.Cli.Composition;

/// <summary>Seul endroit qui assemble les couches : configuration → objets concrets → cas d'usage.</summary>
public static class CompositionRoot
{
    public static RunExperimentUseCase Build(ExperimentConfiguration configuration, string runDirectory, TextWriter console)
    {
        var statistics = configuration.Statistics;
        var evaluation = configuration.Evaluation;
        var baselineName = configuration.Experiment.Baseline;

        var forecasterCatalog = Catalogs.Forecasters();
        var runner = new WalkForwardRunner(
            configuration.Forecasters.Select(forecasterCatalog.Create).ToArray(),
            evaluation.Metrics.Select(Catalogs.Metrics().Create).ToArray(),
            Catalogs.AccountLosses().Create(evaluation.AccountLoss),
            Catalogs.AccountScales().Create(evaluation.AccountScale));

        var testCatalog = Catalogs.SignificanceTests(statistics);
        var significance = new SignificanceAnalyzer(
            statistics.Tests.Select(testCatalog.Create).ToArray(),
            Catalogs.Corrections().Create(statistics.Correction),
            statistics.Alpha);

        var scoreCatalog = Catalogs.LearningCurveScores(baselineName);
        var reporterCatalog = Catalogs.Reporters(configuration.Output, runDirectory, console);

        return new RunExperimentUseCase(
            new CsvFiscalDataSource(ToCsvOptions(configuration.Data)),
            runner,
            new BaselineComparator(significance, new PercentileBootstrap(statistics.BootstrapIterations, statistics.ConfidenceLevel, statistics.Seed)),
            new LearningCurveAnalyzer(significance, evaluation.LearningCurveScores.Select(scoreCatalog.Create).ToArray()),
            new DiagnosticCalibrationAnalyzer(new SpearmanCorrelation(statistics.PermutationIterations, statistics.Seed)),
            significance,
            configuration.Output.Formats.Select(reporterCatalog.Create).ToArray(),
            new ExperimentSettings(configuration.Experiment.MinTrainingYears, baselineName, configuration.Experiment.PromptPeriods));
    }

    private static CsvDataSourceOptions ToCsvOptions(DataConfiguration data) => new()
    {
        Directory = data.Directory,
        FilePattern = data.FilePattern,
        Separator = data.Separator[0],
        Culture = data.Culture,
        HasHeader = data.HasHeader,
        IgnoredLeadingColumns = data.IgnoredLeadingColumns,
        EmptyCellIsZero = data.EmptyCellIsZero,
    };
}
