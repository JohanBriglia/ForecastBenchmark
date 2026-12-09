using ForecastBench.Application.Ports;
using ForecastBench.Application.Reporting;
using ForecastBench.Domain;

namespace ForecastBench.Tests;

internal static class TestData
{
    /// <summary>Construit un historique : years[année][compte][période].</summary>
    public static FiscalHistory History(params double[][][] years) =>
        new(years.Select((rows, index) => new FiscalYear($"Y{index + 1}", AmountMatrix.FromRows(rows))));

    /// <summary>Historique aléatoire reproductible : comptes non nuls, bruit autour d'un niveau stable.</summary>
    public static FiscalHistory RandomHistory(int years, int accounts, int periods, int seed = 1)
    {
        var random = new Random(seed);
        var levels = Enumerable.Range(0, accounts).Select(_ => 100 + 900 * random.NextDouble()).ToArray();
        return new FiscalHistory(Enumerable.Range(0, years).Select(year => new FiscalYear(
            $"Y{year + 1}",
            AmountMatrix.Create(accounts, periods, (account, _) => levels[account] * (1 + 0.2 * (random.NextDouble() - 0.5))))));
    }
}

/// <summary>Prévisionniste « oracle » : triche volontairement pour fournir un cas de prévision parfaite.</summary>
internal sealed class OracleForecaster(FiscalHistory fullHistory) : IForecaster
{
    public string Name => "oracle";

    public ForecastResult Forecast(ForecastRequest request) =>
        ForecastResult.Of(fullHistory.Years[request.History.Count].Amounts);
}

/// <summary>Espion : enregistre ce que voit le prévisionniste à chaque appel.</summary>
internal sealed class SpyForecaster : IForecaster
{
    public List<IReadOnlyList<string>> SeenYearLabels { get; } = [];

    public List<int> SeenPromptLengths { get; } = [];

    public string Name => "spy";

    public ForecastResult Forecast(ForecastRequest request)
    {
        SeenYearLabels.Add(request.History.Years.Select(y => y.Label).ToArray());
        SeenPromptLengths.Add(request.Prompt.KnownPeriodCount);
        return ForecastResult.Of(request.History.Latest.Amounts);
    }
}

internal sealed class InMemoryDataSource(FiscalHistory history) : IFiscalDataSource
{
    public FiscalHistory Load() => history;
}

/// <summary>Reçoit l'avancement de façon synchrone (contrairement à Progress&lt;T&gt;, qui passe par le pool de threads).</summary>
internal sealed class RecordingProgress : IProgress<ForecastBench.Application.Experiment.ExperimentProgress>
{
    private readonly object _gate = new();

    public List<ForecastBench.Application.Experiment.ExperimentProgress> Reports { get; } = [];

    public void Report(ForecastBench.Application.Experiment.ExperimentProgress value)
    {
        lock (_gate)
        {
            Reports.Add(value);
        }
    }
}

internal sealed class CapturingReporter : IExperimentReporter
{
    public ExperimentReport? Report { get; private set; }

    public void Publish(ExperimentReport report) => Report = report;
}
