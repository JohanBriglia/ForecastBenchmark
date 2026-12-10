namespace ForecastBench.Application.Statistics;

/// <summary>
/// Test des rangs signés de Wilcoxon (H0 : médiane des différences nulle).
/// Peu sensible aux comptes extrêmes. Les différences nulles sont écartées.
/// Distribution exacte si n ≤ seuil et sans ex-æquo, sinon approximation normale
/// avec correction des ex-æquo et de continuité. Statistique rapportée : W+.
/// </summary>
public sealed class WilcoxonSignedRankTest(int exactThreshold = 30) : ISignificanceTest
{
    public string Name => "wilcoxon";

    public TestStatistic Run(IReadOnlyList<double> pairedDifferences)
    {
        var differences = pairedDifferences.Where(d => double.IsFinite(d) && d != 0).ToArray();
        var n = differences.Length;
        if (n == 0)
        {
            return TestStatistic.NoEvidence(0);
        }

        var (ranks, tieGroupSizes) = Ranks.Average(differences.Select(Math.Abs).ToArray());
        var positiveRankSum = Enumerable.Range(0, n).Where(i => differences[i] > 0).Sum(i => ranks[i]);
        var hasTies = tieGroupSizes.Any(size => size > 1);

        var pValue = !hasTies && n <= exactThreshold
            ? ExactPValue(n, (int)Math.Round(positiveRankSum))
            : NormalApproximationPValue(n, positiveRankSum, tieGroupSizes);

        // W+ au-dessus de son espérance n(n+1)/4 : les différences positives dominent.
        var direction = Math.Sign(positiveRankSum - n * (n + 1.0) / 4.0);
        return new TestStatistic(positiveRankSum, pValue, n, direction);
    }

    private static double ExactPValue(int n, int positiveRankSum)
    {
        var maxSum = n * (n + 1) / 2;
        var counts = new double[maxSum + 1];
        counts[0] = 1;
        for (var rank = 1; rank <= n; rank++)
        {
            for (var sum = maxSum; sum >= rank; sum--)
            {
                counts[sum] += counts[sum - rank];
            }
        }

        var total = Math.Pow(2, n);
        var lowerTail = counts.Take(positiveRankSum + 1).Sum() / total;
        var upperTail = counts.Skip(positiveRankSum).Sum() / total;
        return Math.Min(1, 2 * Math.Min(lowerTail, upperTail));
    }

    private static double NormalApproximationPValue(int n, double positiveRankSum, IEnumerable<int> tieGroupSizes)
    {
        double size = n; // en double : n(n+1)(2n+1) dépasse int.MaxValue dès n ≈ 1024
        var mean = size * (size + 1) / 4.0;
        var tieCorrection = tieGroupSizes.Sum(t => (double)t * t * t - t) / 48.0;
        var variance = size * (size + 1) * (2 * size + 1) / 24.0 - tieCorrection;
        if (variance <= 0)
        {
            return 1;
        }

        var z = Math.Max(0, Math.Abs(positiveRankSum - mean) - 0.5) / Math.Sqrt(variance);
        return NormalDistribution.TwoSidedPValue(z);
    }
}
