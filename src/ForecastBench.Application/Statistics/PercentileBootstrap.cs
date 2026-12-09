using ForecastBench.Application.Reporting;

namespace ForecastBench.Application.Statistics;

/// <summary>
/// Intervalle de confiance par bootstrap percentile : on rééchantillonne les comptes avec remise
/// et on recalcule la statistique. Reproductible grâce à la graine.
/// </summary>
public sealed class PercentileBootstrap(int iterations, double confidenceLevel, int seed)
{
    public double ConfidenceLevel => confidenceLevel;

    /// <param name="sampleSize">Nombre d'unités (comptes) à rééchantillonner.</param>
    /// <param name="statistic">Statistique calculée à partir des indices tirés.</param>
    public ConfidenceInterval Estimate(int sampleSize, Func<IReadOnlyList<int>, double> statistic)
    {
        if (sampleSize == 0)
        {
            return ConfidenceInterval.Undefined(confidenceLevel);
        }

        var random = new Random(seed);
        var draws = new int[sampleSize];
        var estimates = new List<double>(iterations);
        for (var iteration = 0; iteration < iterations; iteration++)
        {
            for (var i = 0; i < sampleSize; i++)
            {
                draws[i] = random.Next(sampleSize);
            }

            var estimate = statistic(draws);
            if (double.IsFinite(estimate))
            {
                estimates.Add(estimate);
            }
        }

        if (estimates.Count == 0)
        {
            return ConfidenceInterval.Undefined(confidenceLevel);
        }

        estimates.Sort();
        var tail = (1 - confidenceLevel) / 2;
        return new ConfidenceInterval(Quantile(estimates, tail), Quantile(estimates, 1 - tail), confidenceLevel);
    }

    private static double Quantile(List<double> sorted, double probability)
    {
        var position = probability * (sorted.Count - 1);
        var lower = (int)Math.Floor(position);
        var upper = Math.Min(lower + 1, sorted.Count - 1);
        return sorted[lower] + (position - lower) * (sorted[upper] - sorted[lower]);
    }
}
