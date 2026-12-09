namespace ForecastBench.Application.Statistics;

/// <summary>
/// Test bilatéral sur un échantillon de différences appariées (une différence par compte).
/// H0 : la différence est centrée sur zéro.
/// </summary>
public interface ISignificanceTest
{
    string Name { get; }

    TestStatistic Run(IReadOnlyList<double> pairedDifferences);
}

public sealed record TestStatistic(double Statistic, double PValue, int SampleSize)
{
    public static TestStatistic NoEvidence(int sampleSize) => new(0, 1, sampleSize);
}
