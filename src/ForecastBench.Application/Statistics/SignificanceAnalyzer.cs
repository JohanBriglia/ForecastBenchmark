using ForecastBench.Application.Reporting;

namespace ForecastBench.Application.Statistics;

/// <summary>
/// Applique la batterie de tests configurée à une « famille » d'échantillons
/// (ex. une comparaison par étape), puis corrige les p-values au sein de la famille, test par test.
/// </summary>
public sealed class SignificanceAnalyzer(
    IReadOnlyList<ISignificanceTest> tests,
    IMultipleTestingCorrection correction,
    double alpha)
{
    public IReadOnlyList<string> TestNames => tests.Select(t => t.Name).ToArray();

    public string CorrectionName => correction.Name;

    public double Alpha => alpha;

    /// <returns>Pour chaque échantillon de la famille, un résultat par test.</returns>
    public IReadOnlyList<IReadOnlyList<TestOutcome>> AnalyzeFamily(IReadOnlyList<IReadOnlyList<double>> samples)
    {
        var outcomes = samples.Select(_ => new List<TestOutcome>()).ToArray();

        foreach (var test in tests)
        {
            // Échantillons indépendants : calculés en parallèle, résultats dans l'ordre (chaque test a sa propre graine).
            var raw = samples.AsParallel().AsOrdered().Select(test.Run).ToArray();
            var adjusted = correction.Adjust(raw.Select(r => r.PValue).ToArray());
            for (var i = 0; i < samples.Count; i++)
            {
                outcomes[i].Add(new TestOutcome(
                    test.Name,
                    raw[i].Statistic,
                    raw[i].PValue,
                    adjusted[i],
                    raw[i].SampleSize,
                    raw[i].Direction,
                    adjusted[i] < alpha));
            }
        }

        return outcomes;
    }
}
