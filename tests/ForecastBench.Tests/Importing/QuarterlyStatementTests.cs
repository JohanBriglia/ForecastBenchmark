using ForecastBench.Application.Importing;
using static ForecastBench.Tests.Importing.SecFacts;

namespace ForecastBench.Tests.Importing;

public sealed class QuarterlyStatementTests
{
    private static readonly QuarterlyStatementBuilder Latest = new(RevisionPolicy.Latest);

    [Fact]
    public void Fourth_quarter_is_derived_from_the_annual_total_minus_nine_months()
    {
        var cuts = CalendarCuts(2015);

        var quarters = Latest.Flow(Flow(cuts, [10, 20, 30, 45]).ToArray(), CalendarPeriod(2015));

        Assert.Equal(new double?[] { 10, 20, 30, 45 }, quarters);
    }

    [Fact]
    public void Cash_flow_statements_publishing_only_cumulative_amounts_are_split_into_quarters()
    {
        var cuts = CalendarCuts(2015);

        var quarters = Latest.Flow(Flow(cuts, [-5, 12, 7, 30], discrete: false).ToArray(), CalendarPeriod(2015));

        Assert.Equal(new double?[] { -5, 12, 7, 30 }, quarters);
    }

    [Fact]
    public void A_first_quarter_known_only_through_six_months_minus_second_quarter_is_recovered()
    {
        // Cas des comparatifs de la première année XBRL : le 10-Q du T2 donne T2 et le cumul 6 mois, pas le T1.
        var cuts = CalendarCuts(2008);
        var start = cuts[0].AddDays(1);
        ReportedFact[] facts =
        [
            new(cuts[1].AddDays(1), cuts[2], 20, DefaultFiled),
            new(start, cuts[2], 30, DefaultFiled),
            new(cuts[2].AddDays(1), cuts[3], 25, DefaultFiled),
            new(start, cuts[4], 100, DefaultFiled),
            new(start, cuts[3], 55, DefaultFiled),
        ];

        var quarters = Latest.Flow(facts, CalendarPeriod(2008));

        Assert.Equal(new double?[] { 10, 20, 25, 45 }, quarters);
    }

    [Fact]
    public void Without_the_annual_report_the_fourth_quarter_stays_unknown()
    {
        var quarters = Latest.Flow(Flow(CalendarCuts(2015), [1, 2, 3, 4], annual: false).ToArray(), CalendarPeriod(2015));

        Assert.Equal(new double?[] { 1, 2, 3, null }, quarters);
    }

    [Fact]
    public void Facts_of_neighbouring_years_and_trailing_periods_are_ignored()
    {
        var facts = Flow(CalendarCuts(2014), [100, 100, 100, 100])
            .Concat(Flow(CalendarCuts(2015), [1, 2, 3, 4]))
            .Append(new ReportedFact(new DateOnly(2014, 7, 1), new DateOnly(2015, 6, 30), 999, DefaultFiled))
            .ToArray();

        Assert.Equal(new double?[] { 1, 2, 3, 4 }, Latest.Flow(facts, CalendarPeriod(2015)));
    }

    [Fact]
    public void Revision_policy_chooses_between_restated_and_originally_published_amounts()
    {
        var cuts = CalendarCuts(2015);
        var original = Flow(cuts, [1, 2, 3, 4], filed: new DateOnly(2016, 2, 1));
        var restated = Flow(cuts, [10, 20, 30, 40], filed: new DateOnly(2017, 2, 1));
        var facts = restated.Concat(original).ToArray();

        Assert.Equal(new double?[] { 10, 20, 30, 40 }, Latest.Flow(facts, CalendarPeriod(2015)));
        Assert.Equal(new double?[] { 1, 2, 3, 4 }, new QuarterlyStatementBuilder(RevisionPolicy.Original).Flow(facts, CalendarPeriod(2015)));
    }

    [Fact]
    public void Balances_are_read_at_each_quarter_end_within_a_few_days_and_not_at_the_opening()
    {
        var cuts = CalendarCuts(2015);
        var facts = Stock(cuts, [1, 2, 3, 4])
            .Append(new ReportedFact(null, new DateOnly(2015, 5, 15), 999, DefaultFiled))
            .Select(f => f.End == cuts[2] ? f with { End = cuts[2].AddDays(2) } : f)
            .ToArray();

        Assert.Equal(new double?[] { 1, 2, 3, 4 }, Latest.Stock(facts, CalendarPeriod(2015)));
    }

    [Fact]
    public void The_first_concept_giving_a_complete_year_wins_and_is_reported()
    {
        var cuts = CalendarCuts(2018);
        var facts = Company(
            "X",
            ("Revenues", Flow(cuts, [1, 2, 3, 4], annual: false)),
            ("RevenueFromContractWithCustomerExcludingAssessedTax", Flow(cuts, [5, 6, 7, 8])),
            ("SalesRevenueNet", Flow(cuts, [9, 9, 9, 9])));
        var account = new AccountDefinition("CA", ["Revenues", "RevenueFromContractWithCustomerExcludingAssessedTax", "SalesRevenueNet"]);

        var result = Latest.Build(facts, account, CalendarPeriod(2018));

        Assert.Equal("RevenueFromContractWithCustomerExcludingAssessedTax", result.Concept);
        Assert.Equal(new double?[] { 5, 6, 7, 8 }, result.Values);
    }

    [Fact]
    public void An_account_without_any_fact_is_missing()
    {
        var result = Latest.Build(Company("X"), new AccountDefinition("CA", ["Revenues"]), CalendarPeriod(2018));

        Assert.False(result.IsComplete);
        Assert.Null(result.Concept);
    }
}

public sealed class FiscalCalendarTests
{
    [Theory]
    [InlineData(2019, 12, 31, "2019")]
    [InlineData(2019, 9, 28, "2019")]
    [InlineData(2019, 6, 30, "2019")]
    [InlineData(2020, 2, 1, "2019")]
    [InlineData(2023, 3, 2, "2022")]
    public void Fiscal_years_ending_in_the_first_quarter_take_the_previous_year_label(int year, int month, int day, string expected) =>
        Assert.Equal(expected, FiscalPeriod.LabelFor(new DateOnly(year, month, day)));

    [Fact]
    public void Retail_years_of_52_weeks_get_their_actual_quarter_ends()
    {
        DateOnly[] cuts = [new(2019, 2, 2), new(2019, 5, 4), new(2019, 8, 3), new(2019, 11, 2), new(2020, 2, 1)];
        var facts = SecFacts.Company("Détaillant", ("Revenues", SecFacts.Flow(cuts, [1, 2, 3, 4])), ("Cash", SecFacts.Stock(cuts, [1, 1, 1, 1])));

        var period = Assert.Single(FiscalCalendar.Detect(facts));

        Assert.Equal("2019", period.Label);
        Assert.Equal(cuts, period.Cuts);
        Assert.Equal(new double?[] { 1, 2, 3, 4 }, new QuarterlyStatementBuilder(RevisionPolicy.Latest).Flow(facts.Of("Revenues"), period));
    }

    [Fact]
    public void An_annual_period_republished_as_a_comparative_is_a_single_fiscal_year()
    {
        var facts = SecFacts.Company(
            "X",
            ("Revenues", SecFacts.Flow(SecFacts.CalendarCuts(2015), [1, 2, 3, 4], filed: new DateOnly(2016, 2, 1))
                .Concat(SecFacts.Flow(SecFacts.CalendarCuts(2015), [1, 2, 3, 4], filed: new DateOnly(2017, 2, 1)))
                .Concat(SecFacts.Flow(SecFacts.CalendarCuts(2016), [1, 2, 3, 4]))));

        var periods = FiscalCalendar.Detect(facts);

        Assert.Equal(new[] { "2015", "2016" }, periods.Select(p => p.Label));
    }
}
