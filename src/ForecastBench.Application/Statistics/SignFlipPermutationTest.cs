namespace ForecastBench.Application.Statistics;

/// <summary>
/// Test de permutation par inversion de signe sur la moyenne des différences appariées.
/// Sans hypothèse de normalité : adapté aux erreurs comptables, souvent asymétriques et à queues lourdes.
/// Exact (énumération des 2^n signes) pour les petits échantillons, Monte-Carlo reproductible sinon.
/// Statistique rapportée : la moyenne des différences.
/// </summary>
public sealed class SignFlipPermutationTest(int iterations, int seed, int exactThreshold = 16) : ISignificanceTest
{
    public string Name => "permutation";

    public TestStatistic Run(IReadOnlyList<double> pairedDifferences)
    {
        var differences = pairedDifferences.Where(double.IsFinite).ToArray();
        if (differences.Length == 0)
        {
            return TestStatistic.NoEvidence(0);
        }

        var observed = Math.Abs(differences.Sum());
        var tolerance = 1e-12 * Math.Max(1, differences.Sum(Math.Abs));
        var pValue = differences.Length <= exactThreshold
            ? ExactPValue(differences, observed - tolerance)
            : MonteCarloPValue(differences, observed - tolerance);

        var mean = differences.Average();
        return new TestStatistic(mean, pValue, differences.Length, Math.Sign(mean));
    }

    private static double ExactPValue(double[] differences, double threshold)
    {
        var combinations = 1L << differences.Length;
        var extreme = 0L;
        for (var mask = 0L; mask < combinations; mask++)
        {
            var sum = 0.0;
            for (var i = 0; i < differences.Length; i++)
            {
                sum += (mask & (1L << i)) == 0 ? differences[i] : -differences[i];
            }

            if (Math.Abs(sum) >= threshold)
            {
                extreme++;
            }
        }

        return (double)extreme / combinations;
    }

    private double MonteCarloPValue(double[] differences, double threshold)
    {
        const int BitsPerDraw = 63; // NextInt64 fournit 63 bits aléatoires : un tirage pour 63 signes
        var random = new Random(seed);
        var extreme = 0;
        for (var iteration = 0; iteration < iterations; iteration++)
        {
            var sum = 0.0;
            var bits = 0L;
            for (var i = 0; i < differences.Length; i++)
            {
                if (i % BitsPerDraw == 0)
                {
                    bits = random.NextInt64();
                }

                sum += (bits & 1) == 0 ? differences[i] : -differences[i];
                bits >>= 1;
            }

            if (Math.Abs(sum) >= threshold)
            {
                extreme++;
            }
        }

        // Correction de Phipson & Smyth : jamais de p-value nulle avec un Monte-Carlo.
        return (extreme + 1.0) / (iterations + 1.0);
    }
}
