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

/// <param name="Direction">
/// Sens de l'effet mesuré par ce test : −1 si les différences penchent vers le négatif (perte qui baisse :
/// le prévisionniste fait mieux, ou la prévision s'améliore), +1 vers le positif, 0 si aucune.
/// Deux tests peuvent être significatifs en sens opposés (ex. mieux en moyenne mais moins bien sur le compte typique).
/// </param>
public sealed record TestStatistic(double Statistic, double PValue, int SampleSize, int Direction)
{
    public static TestStatistic NoEvidence(int sampleSize) => new(0, 1, sampleSize, 0);
}
