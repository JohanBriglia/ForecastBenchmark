using ForecastBench.Domain;

namespace ForecastBench.Tests.Domain;

public class FiscalHistoryTests
{
    [Fact]
    public void TakeFirst_returns_only_the_earliest_years()
    {
        var history = TestData.RandomHistory(years: 4, accounts: 3, periods: 12);

        var firstTwo = history.TakeFirst(2);

        Assert.Equal(2, firstTwo.Count);
        Assert.Equal("Y2", firstTwo.Latest.Label);
    }

    [Fact]
    public void Years_with_different_account_counts_are_rejected()
    {
        var exception = Assert.Throws<DomainException>(() => TestData.History(
            [[1, 2], [3, 4]],
            [[1, 2]]));

        Assert.Contains("même forme", exception.Message);
    }

    [Fact]
    public void Duplicate_year_labels_are_rejected()
    {
        var amounts = AmountMatrix.FromRows([[1.0]]);

        Assert.Throws<DomainException>(() => new FiscalHistory([new FiscalYear("2020", amounts), new FiscalYear("2020", amounts)]));
    }

    [Fact]
    public void Ragged_rows_are_rejected()
    {
        Assert.Throws<DomainException>(() => AmountMatrix.FromRows([[1.0, 2.0], [3.0]]));
    }

    [Fact]
    public void Non_finite_amounts_are_rejected()
    {
        Assert.Throws<DomainException>(() => AmountMatrix.FromRows([[1.0, double.NaN]]));
    }

    [Fact]
    public void A_prompt_only_exposes_the_revealed_periods()
    {
        var year = AmountMatrix.FromRows([[1.0, 2.0, 3.0], [4.0, 5.0, 6.0]]);

        var prompt = PartialYear.Reveal(year, knownPeriodCount: 2);

        Assert.Equal(5, prompt.Known(1, 1));
        Assert.Equal(2, prompt.KnownAccount(0).Length);
        Assert.Throws<DomainException>(() => prompt.Known(0, 2));
    }

    [Fact]
    public void A_prompt_must_leave_at_least_one_period_to_forecast()
    {
        var year = AmountMatrix.FromRows([[1.0, 2.0]]);

        Assert.Throws<DomainException>(() => PartialYear.Reveal(year, knownPeriodCount: 2));
    }
}
