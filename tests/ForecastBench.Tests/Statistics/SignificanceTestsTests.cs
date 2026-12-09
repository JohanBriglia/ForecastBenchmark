using ForecastBench.Application.Statistics;

namespace ForecastBench.Tests.Statistics;

public class SignificanceTestsTests
{
    [Fact]
    public void Wilcoxon_exact_p_value_matches_theory_when_all_differences_are_positive()
    {
        // n = 10, toutes positives : P = 2 × (1 / 2^10).
        var result = new WilcoxonSignedRankTest().Run(Enumerable.Range(1, 10).Select(i => (double)i).ToArray());

        Assert.Equal(2.0 / 1024, result.PValue, 10);
        Assert.Equal(55, result.Statistic);
    }

    [Fact]
    public void Wilcoxon_normal_approximation_detects_a_clear_shift()
    {
        var differences = Enumerable.Range(0, 60).Select(i => 1.0 + (i % 7) * 0.1).ToArray();

        var result = new WilcoxonSignedRankTest().Run(differences);

        Assert.True(result.PValue < 1e-6);
    }

    [Fact]
    public void Wilcoxon_stays_correct_on_large_samples()
    {
        // Régression : n(n+1)(2n+1) dépassait int.MaxValue au-delà de ~1 023 comptes et donnait p = 1.
        var differences = Enumerable.Range(1, 3000).Select(i => i % 3 == 0 ? -(double)i : i).ToArray();

        var result = new WilcoxonSignedRankTest().Run(differences);

        Assert.True(result.PValue < 1e-10);
    }

    [Fact]
    public void Wilcoxon_ignores_zero_differences()
    {
        var result = new WilcoxonSignedRankTest().Run([0, 0, 0]);

        Assert.Equal(1, result.PValue);
        Assert.Equal(0, result.SampleSize);
    }

    [Fact]
    public void Permutation_exact_p_value_enumerates_all_sign_flips()
    {
        // 8 combinaisons de signes ; seules (+,+,+) et (−,−,−) atteignent |somme| = 6.
        var result = new SignFlipPermutationTest(iterations: 1000, seed: 1).Run([1, 2, 3]);

        Assert.Equal(0.25, result.PValue, 12);
        Assert.Equal(2, result.Statistic, 12);
    }

    [Fact]
    public void Permutation_finds_no_evidence_for_symmetric_differences()
    {
        var result = new SignFlipPermutationTest(iterations: 1000, seed: 1).Run([-1, 1, -2, 2]);

        Assert.Equal(1, result.PValue, 12);
    }

    [Fact]
    public void Permutation_monte_carlo_is_reproducible_and_detects_a_shift()
    {
        var differences = Enumerable.Range(0, 50).Select(i => 0.5 + Math.Sin(i)).ToArray();
        var test = new SignFlipPermutationTest(iterations: 2000, seed: 7);

        var first = test.Run(differences);
        var second = test.Run(differences);

        Assert.Equal(first.PValue, second.PValue);
        Assert.True(first.PValue < 0.01);
    }

    [Fact]
    public void Normal_cdf_matches_reference_values()
    {
        Assert.Equal(0.975, NormalDistribution.Cdf(1.959964), 5);
        Assert.Equal(0.5, NormalDistribution.Cdf(0), 6);
        Assert.Equal(0.05, NormalDistribution.TwoSidedPValue(1.959964), 5);
    }
}
