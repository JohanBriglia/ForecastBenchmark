namespace ForecastBench.Application.Statistics;

/// <summary>
/// Corrélation de rangs de Spearman et sa p-value bilatérale par permutation (reproductible) :
/// mesure si deux grandeurs évoluent dans le même sens, sans supposer de relation linéaire.
/// </summary>
public sealed class SpearmanCorrelation(int iterations, int seed)
{
    public (double Rho, double PValue) Compute(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        if (x.Count != y.Count)
        {
            throw new ArgumentException("Les deux séries doivent avoir la même longueur.");
        }

        if (x.Count < 3)
        {
            return (double.NaN, double.NaN);
        }

        var rankX = Ranks.Average(x).Ranks;
        var rankY = Ranks.Average(y).Ranks;
        var rho = Pearson(rankX, rankY);
        if (!double.IsFinite(rho))
        {
            return (double.NaN, double.NaN);
        }

        var random = new Random(seed);
        var shuffled = rankY.ToArray();
        var extreme = 0;
        for (var iteration = 0; iteration < iterations; iteration++)
        {
            random.Shuffle(shuffled);
            if (Math.Abs(Pearson(rankX, shuffled)) >= Math.Abs(rho) - 1e-12)
            {
                extreme++;
            }
        }

        return (rho, (extreme + 1.0) / (iterations + 1.0));
    }

    private static double Pearson(double[] x, double[] y)
    {
        var meanX = x.Average();
        var meanY = y.Average();
        double covariance = 0, varianceX = 0, varianceY = 0;
        for (var i = 0; i < x.Length; i++)
        {
            covariance += (x[i] - meanX) * (y[i] - meanY);
            varianceX += (x[i] - meanX) * (x[i] - meanX);
            varianceY += (y[i] - meanY) * (y[i] - meanY);
        }

        return covariance / Math.Sqrt(varianceX * varianceY);
    }
}
