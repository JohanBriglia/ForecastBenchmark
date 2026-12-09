using ForecastBench.Application.Statistics;

namespace ForecastBench.Tests.Statistics;

public class CorrectionAndBootstrapTests
{
    [Fact]
    public void Holm_adjusts_p_values_step_down()
    {
        var adjusted = new HolmCorrection().Adjust([0.01, 0.04, 0.03]);

        Assert.Equal(0.03, adjusted[0], 12);
        Assert.Equal(0.06, adjusted[1], 12);
        Assert.Equal(0.06, adjusted[2], 12);
    }

    [Fact]
    public void Benjamini_hochberg_adjusts_p_values_step_up()
    {
        var adjusted = new BenjaminiHochbergCorrection().Adjust([0.01, 0.04, 0.03]);

        Assert.Equal(0.03, adjusted[0], 12);
        Assert.Equal(0.04, adjusted[1], 12);
        Assert.Equal(0.04, adjusted[2], 12);
    }

    [Fact]
    public void Adjusted_p_values_never_exceed_one()
    {
        var adjusted = new HolmCorrection().Adjust([0.5, 0.6, 0.9]);

        Assert.True(adjusted.All(p => p <= 1));
    }

    [Fact]
    public void Bootstrap_interval_contains_the_estimate_and_is_degenerate_for_a_constant()
    {
        var values = Enumerable.Range(0, 100).Select(i => (double)i).ToArray();
        var bootstrap = new PercentileBootstrap(iterations: 500, confidenceLevel: 0.95, seed: 3);

        var meanInterval = bootstrap.Estimate(values.Length, draws => draws.Average(d => values[d]));
        var constantInterval = bootstrap.Estimate(values.Length, _ => 42);

        Assert.InRange(values.Average(), meanInterval.Lower, meanInterval.Upper);
        Assert.Equal(42, constantInterval.Lower);
        Assert.Equal(42, constantInterval.Upper);
    }

    [Fact]
    public void Spearman_detects_a_monotonic_but_non_linear_relation()
    {
        var x = Enumerable.Range(1, 20).Select(i => (double)i).ToArray();
        var y = x.Select(v => -Math.Exp(v / 3)).ToArray();

        var (rho, pValue) = new SpearmanCorrelation(iterations: 2000, seed: 1).Compute(x, y);

        Assert.Equal(-1, rho, 10);
        Assert.True(pValue < 0.001);
    }

    [Fact]
    public void Spearman_is_undefined_for_a_constant_series()
    {
        var (rho, _) = new SpearmanCorrelation(100, 1).Compute([1, 2, 3, 4], [5, 5, 5, 5]);

        Assert.True(double.IsNaN(rho));
    }
}
