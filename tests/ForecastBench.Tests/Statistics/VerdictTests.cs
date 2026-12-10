using ForecastBench.Application.Reporting;
using ForecastBench.Application.Statistics;

namespace ForecastBench.Tests.Statistics;

public class VerdictTests
{
    [Fact]
    public void Each_test_reports_the_direction_of_the_effect()
    {
        double[] mostlyWorse = [.. Enumerable.Repeat(1.0, 40), -0.5, -0.5];

        Assert.Equal(1, new SignFlipPermutationTest(2000, 1).Run(mostlyWorse).Direction);
        Assert.Equal(1, new WilcoxonSignedRankTest().Run(mostlyWorse).Direction);
        Assert.Equal(-1, new WilcoxonSignedRankTest().Run(mostlyWorse.Select(d => -d).ToArray()).Direction);
    }

    [Fact]
    public void Mean_and_median_can_disagree_and_the_verdict_says_so()
    {
        // 150 comptes un peu moins bons (+0,1), 30 comptes beaucoup mieux (−5) :
        // mieux en moyenne, moins bien sur le compte typique.
        double[] differences = [.. Enumerable.Repeat(0.1, 150), .. Enumerable.Repeat(-5.0, 30)];
        var analyzer = new SignificanceAnalyzer(
            [new SignFlipPermutationTest(5000, 1), new WilcoxonSignedRankTest()], new NoCorrection(), 0.05);

        var outcomes = analyzer.AnalyzeFamily([differences])[0];

        Assert.True(outcomes.All(o => o.IsSignificant));
        Assert.Equal(-1, outcomes.Single(o => o.TestName == "permutation").Direction);
        Assert.Equal(1, outcomes.Single(o => o.TestName == "wilcoxon").Direction);
        Assert.Equal(Verdict.Mixed, ReportInterpretation.Classify(outcomes));
    }

    [Fact]
    public void Agreeing_significant_tests_give_a_clear_verdict()
    {
        TestOutcome Outcome(string name, int direction) => new(name, 0, 0.001, 0.001, 100, direction, true);

        Assert.Equal(Verdict.Better, ReportInterpretation.Classify([Outcome("a", -1), Outcome("b", -1)]));
        Assert.Equal(Verdict.Worse, ReportInterpretation.Classify([Outcome("a", 1), Outcome("b", 1)]));
        Assert.Equal(Verdict.NotSignificant, ReportInterpretation.Classify([Outcome("a", -1), Outcome("b", -1) with { IsSignificant = false }]));
    }
}
