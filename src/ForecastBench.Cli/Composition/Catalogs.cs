using ForecastBench.Adapters.Athena;
using ForecastBench.Adapters.Athena.Encoding;
using ForecastBench.Adapters.Athena.Engine;
using ForecastBench.Application.Evaluation;
using ForecastBench.Application.Experiment;
using ForecastBench.Application.Ports;
using ForecastBench.Application.Statistics;
using ForecastBench.Cli.Configuration;
using ForecastBench.Infrastructure.Csv;
using ForecastBench.Infrastructure.Forecasting;
using ForecastBench.Infrastructure.Reporting;

namespace ForecastBench.Cli.Composition;

/// <summary>
/// Tous les composants interchangeables disponibles depuis experiment.json.
/// C'est ici, et seulement ici, qu'on enregistre un nouveau prévisionniste, une métrique, un test…
/// </summary>
public static class Catalogs
{
    public static Catalog<IForecaster> Forecasters() => new Catalog<IForecaster>("Prévisionniste")
        .Register(LastYearForecaster.DefaultName, d => new LastYearForecaster(d.NameOr(LastYearForecaster.DefaultName)))
        .Register(MeanOfYearsForecaster.DefaultName, d => new MeanOfYearsForecaster(d.NameOr(MeanOfYearsForecaster.DefaultName), d.IntParameter("window")))
        .Register(LastYearAdjustedForecaster.DefaultName, d => new LastYearAdjustedForecaster(d.NameOr(LastYearAdjustedForecaster.DefaultName)))
        .Register(LinearTrendForecaster.DefaultName, d => new LinearTrendForecaster(d.NameOr(LinearTrendForecaster.DefaultName)))
        .Register(HoltWintersForecaster.DefaultName, d => new HoltWintersForecaster(d.NameOr(HoltWintersForecaster.DefaultName), d.BoolParameter("damped") ?? true))
        .Register(YearToDateRatioForecaster.DefaultName, d => new YearToDateRatioForecaster(d.NameOr(YearToDateRatioForecaster.DefaultName), d.DoubleParameter("maxRatio") ?? 4))
        .Register(ShrinkToMeanForecaster.DefaultName, CreateShrink)
        .Register(AthenaForecaster.DefaultName, CreateAthena);

    /// <summary>Paramètres : target (account-mean | period-mean, défaut account-mean), lambda (fixe ; sinon appris sur les années vues).</summary>
    private static IForecaster CreateShrink(ComponentDefinition definition)
    {
        try
        {
            return new ShrinkToMeanForecaster(
                definition.NameOr(ShrinkToMeanForecaster.DefaultName),
                ShrinkToMeanForecaster.ParseTarget(definition.StringParameter("target")),
                definition.DoubleParameter("lambda"));
        }
        catch (ArgumentException exception)
        {
            throw new ConfigurationException(exception.Message, exception);
        }
    }

    /// <summary>
    /// Paramètres : initArgs (2 entiers passés à Athena.Initialize, défaut [3, 8]), scaling (zscore | tanh | max-abs),
    /// scaleFactor (σ ramenés à ±1 pour zscore/tanh, marge pour max-abs), isolateEachTest (défaut true).
    /// </summary>
    private static IForecaster CreateAthena(ComponentDefinition definition)
    {
        var initArgs = definition.IntListParameter("initArgs") ?? [3, 8];
        if (initArgs.Count != 2)
        {
            throw new ConfigurationException("Paramètre « initArgs » d'athena : exactement deux entiers attendus, ex. [3, 8].");
        }

        IAthenaEncoding encoding;
        try
        {
            encoding = AthenaEncodings.Create(definition.StringParameter("scaling") ?? "zscore", definition.DoubleParameter("scaleFactor"));
        }
        catch (ArgumentException exception)
        {
            throw new ConfigurationException(exception.Message, exception);
        }

        return new AthenaForecaster(
            definition.NameOr(AthenaForecaster.DefaultName),
            new AthenaC2DEngine(initArgs),
            encoding,
            definition.BoolParameter("isolateEachTest") ?? true);
    }

    public static Catalog<IAccuracyMetric> Metrics() => new Catalog<IAccuracyMetric>("Métrique")
        .Register("MAE", _ => new MeanAbsoluteError())
        .Register("RMSE", _ => new RootMeanSquaredError())
        .Register("WAPE", _ => new WeightedAbsolutePercentageError())
        .Register("sMAPE", _ => new SymmetricMeanAbsolutePercentageError());

    public static Catalog<IAccountLoss> AccountLosses() => new Catalog<IAccountLoss>("Perte par compte")
        .Register("scaled-absolute", _ => new ScaledAbsoluteLoss())
        .Register("scaled-squared", _ => new ScaledSquaredLoss());

    public static Catalog<IAccountScale> AccountScales() => new Catalog<IAccountScale>("Échelle de compte")
        .Register("mean-absolute", _ => new MeanAbsoluteAmountScale())
        .Register("none", _ => new UnitScale());

    public static Catalog<IAccountScore> LearningCurveScores(string baselineName) => new Catalog<IAccountScore>("Score de courbe d'apprentissage")
        .Register("loss", _ => new NormalizedLossScore())
        .Register("excess-loss", _ => new ExcessLossOverBaselineScore(baselineName));

    public static Catalog<ISignificanceTest> SignificanceTests(StatisticsConfiguration statistics) => new Catalog<ISignificanceTest>("Test statistique")
        .Register("permutation", _ => new SignFlipPermutationTest(statistics.PermutationIterations, statistics.Seed))
        .Register("wilcoxon", _ => new WilcoxonSignedRankTest());

    public static Catalog<IMultipleTestingCorrection> Corrections() => new Catalog<IMultipleTestingCorrection>("Correction")
        .Register("holm", _ => new HolmCorrection())
        .Register("benjamini-hochberg", _ => new BenjaminiHochbergCorrection())
        .Register("none", _ => new NoCorrection());

    public static Catalog<IExperimentReporter> Reporters(OutputConfiguration output, string runDirectory, TextWriter console) =>
        new Catalog<IExperimentReporter>("Format de sortie")
            .Register("console", _ => new ConsoleReporter(console))
            .Register("csv", _ => new CsvReporter(runDirectory, output.CsvSeparator[0], AmountParser.ResolveCulture(output.CsvCulture), output.IncludePredictions))
            .Register("markdown", _ => new MarkdownReporter(Path.Combine(runDirectory, "report.md")))
            .Register("html", _ => new HtmlChartReporter(Path.Combine(runDirectory, "report.html")));
}
