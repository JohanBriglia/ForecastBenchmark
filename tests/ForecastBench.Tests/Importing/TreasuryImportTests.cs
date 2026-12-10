using System.Globalization;
using System.Net;
using System.Text;
using ForecastBench.Application.Importing;
using ForecastBench.Application.Importing.Monthly;
using ForecastBench.Infrastructure.Importing.Treasury;

namespace ForecastBench.Tests.Importing;

/// <summary>Fabrique des pages de l'API MTS : un titre de section, deux lignes de détail (dont une homonyme ailleurs), un total.</summary>
internal static class MtsPages
{
    public static readonly MonthlyTableSpec Receipts = new("REC", "mts_table_4", ["current_month_net_rcpt_amt", "current_month_gross_rcpt_amt"]);

    /// <summary>Un mois publié : les identifiants changent d'un mois à l'autre, comme dans l'API.</summary>
    public static string Month(int calendarYear, int calendarMonth, double withheld, double adjustments, int idBase)
    {
        var fiscalYear = calendarMonth >= 10 ? calendarYear + 1 : calendarYear;
        var date = new DateOnly(calendarYear, calendarMonth, 1).AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string Row(int id, int? parent, string desc, string? net, string? gross, string type, int order) => $$"""
            { "record_date": "{{date}}", "classification_id": "{{id}}", "parent_id": "{{(parent is null ? "null" : parent.ToString())}}",
              "classification_desc": "{{desc}}", "current_month_net_rcpt_amt": "{{net ?? "null"}}", "current_month_gross_rcpt_amt": "{{gross ?? "null"}}",
              "data_type_cd": "{{type}}", "record_calendar_month": "{{calendarMonth:00}}", "record_fiscal_year": "{{fiscalYear}}", "print_order_nbr": "{{order}}" }
            """;
        var rows = new[]
        {
            Row(idBase, null, "Individual Income Taxes:", null, null, "S", 1),
            Row(idBase + 1, idBase, "Withheld", null, withheld.ToString(CultureInfo.InvariantCulture), "D", 2),
            Row(idBase + 2, idBase, "Adjustments  Attributable to Prior Years", adjustments.ToString(CultureInfo.InvariantCulture), null, "D", 3),
            Row(idBase + 3, null, "Social Insurance:", null, null, "S", 4),
            Row(idBase + 4, idBase + 3, "Adjustments  Attributable to Prior Years", "7", null, "D", 5),
            Row(idBase + 5, null, "Total -- Receipts", "999", "999", "T", 6),
        };
        return string.Join(",", rows);
    }

    public static string Page(IEnumerable<string> months, int totalPages) =>
        $$"""{ "data": [ {{string.Join(",", months)}} ], "meta": { "total-pages": {{totalPages}} } }""";

    /// <summary>Exercice fédéral complet (octobre de l'année précédente → septembre).</summary>
    public static IEnumerable<string> FiscalYear(int fiscalYear, double level, double adjustments = 1)
    {
        for (var i = 0; i < 12; i++)
        {
            var month = (i + 9) % 12 + 1;
            var year = month >= 10 ? fiscalYear - 1 : fiscalYear;
            yield return Month(year, month, level + i, adjustments, 1000 * fiscalYear + 10 * i);
        }
    }
}

public sealed class MtsJsonParserTests
{
    [Theory]
    [InlineData(10, 1)]
    [InlineData(12, 3)]
    [InlineData(1, 4)]
    [InlineData(9, 12)]
    public void Federal_fiscal_months_start_in_october(int calendarMonth, int fiscalMonth) =>
        Assert.Equal(fiscalMonth, MtsJsonParser.FiscalMonthOf(calendarMonth));

    [Fact]
    public void Detail_lines_are_named_by_their_label_path_and_take_net_else_gross()
    {
        var page = MtsPages.Page([MtsPages.Month(2015, 10, withheld: 100, adjustments: 3, idBase: 1)], 1);

        var observations = MtsJsonParser.Parse([page], MtsPages.Receipts, ["D"]);

        Assert.Equal(
            new[] { "Individual Income Taxes › Withheld", "Individual Income Taxes › Adjustments Attributable to Prior Years", "Social Insurance › Adjustments Attributable to Prior Years" },
            observations.Select(o => o.Key));
        Assert.Equal(new[] { 100.0, 3, 7 }, observations.Select(o => o.Amount));   // Withheld n'a que le brut
        Assert.All(observations, o => Assert.Equal((2016, 1), (o.FiscalYear, o.FiscalMonth)));
    }

    [Fact]
    public void The_same_line_keeps_its_name_although_its_identifiers_change_every_month()
    {
        var page = MtsPages.Page([MtsPages.Month(2015, 10, 100, 3, idBase: 1), MtsPages.Month(2015, 11, 110, 4, idBase: 500)], 1);

        var withheld = MtsJsonParser.Parse([page], MtsPages.Receipts, ["D"]).Where(o => o.Key.EndsWith("Withheld")).ToArray();

        Assert.Equal(new[] { 1, 2 }, withheld.Select(o => o.FiscalMonth));
        Assert.Single(withheld.Select(o => o.Key).Distinct());
    }
}

public sealed class FiscalDataMtsSourceTests : IDisposable
{
    private readonly string _cache = Path.Combine(Path.GetTempPath(), "fb-mts-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cache))
        {
            Directory.Delete(_cache, recursive: true);
        }
    }

    private FiscalDataMtsSource Source(PagedHandler handler, bool offline = false) =>
        new(new MtsSourceOptions(_cache, offline, RefreshAfterDays: 30, ["D"]) { MinimumDelay = TimeSpan.Zero, FirstRetryDelay = TimeSpan.FromMilliseconds(1) }, handler);

    [Fact]
    public void Every_page_is_downloaded_once_with_a_fiscal_date_filter_then_served_from_the_cache()
    {
        var handler = new PagedHandler(
            MtsPages.Page(MtsPages.FiscalYear(2016, 100).Take(6), totalPages: 2),
            MtsPages.Page(MtsPages.FiscalYear(2016, 100).Skip(6), totalPages: 2));
        using var source = Source(handler);

        var first = source.Fetch(MtsPages.Receipts, 2016, 2016);
        var second = source.Fetch(MtsPages.Receipts, 2016, 2016);

        Assert.Equal(2, handler.Requests.Count);
        var query = Uri.UnescapeDataString(handler.Requests[0].Query);
        Assert.Contains("record_date:gte:2015-10-01,record_date:lte:2016-09-30", query);
        Assert.Contains("page[number]=1", query);
        Assert.Equal(36, first.Count);   // 12 mois × 3 lignes de détail
        Assert.Equal(first.Count, second.Count);
    }

    [Fact]
    public void Offline_mode_without_cache_reports_it_and_stays_offline()
    {
        var handler = new PagedHandler(MtsPages.Page([], 1));
        using var source = Source(handler, offline: true);

        var error = Assert.Throws<StatementSourceUnavailableException>(() => source.Fetch(MtsPages.Receipts, 2016, 2017));

        Assert.Contains("hors ligne", error.Message);
        Assert.Empty(handler.Requests);
    }

    private sealed class PagedHandler(params string[] pages) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            var number = int.Parse(System.Text.RegularExpressions.Regex.Match(Uri.UnescapeDataString(request.RequestUri!.Query), @"page\[number\]=(\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(pages[number - 1], Encoding.UTF8, "application/json") };
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Send(request, cancellationToken));
    }
}

public sealed class MonthlyDatasetAssemblerTests
{
    private static readonly CompanyProfile Owner = new("", 0, "Trésor", "", "");

    private static IReadOnlyList<MonthlyObservation> Parse(params int[] fiscalYears) =>
        MtsJsonParser.Parse([MtsPages.Page(fiscalYears.SelectMany(y => MtsPages.FiscalYear(y, 100 * y)), 1)], MtsPages.Receipts, ["D"]);

    private static AssemblyResult Window(int from, int to, IReadOnlyList<MonthlyObservation> observations) =>
        MonthlyDatasetAssembler.Window(
            new MonthlyWindowSpec("fenetre", from, to, []),
            [MtsPages.Receipts],
            new Dictionary<string, IReadOnlyList<MonthlyObservation>> { ["REC"] = observations },
            Owner);

    [Fact]
    public void A_window_has_one_twelve_month_matrix_per_fiscal_year_with_lines_in_publication_order()
    {
        var dataset = Window(2016, 2017, Parse(2016, 2017)).Dataset!;

        Assert.Equal(new[] { "FY2016", "FY2017" }, dataset.Years.Select(y => y.Label));
        Assert.Equal(12, dataset.Years[0].Amounts.PeriodCount);
        Assert.Equal("REC · Individual Income Taxes › Withheld", dataset.Rows[0].Label);
        Assert.Equal(201600 + 11, dataset.Years[0].Amounts[0, 11], 6);   // septembre 2016 = 12e mois de l'exercice 2016
    }

    [Fact]
    public void Lines_missing_in_one_year_are_dropped_and_incomplete_years_reject_the_window()
    {
        var observations = Parse(2016, 2017)
            .Where(o => !(o.FiscalYear == 2017 && o.Key.StartsWith("Social")))
            .ToArray();
        var partial = observations.Where(o => !(o.FiscalYear == 2017 && o.FiscalMonth == 12)).ToArray();

        var dropped = Window(2016, 2017, observations);
        var rejected = Window(2016, 2017, partial);

        Assert.Equal(2, dropped.Dataset!.Rows.Count);
        Assert.Contains(dropped.Notes, n => n.Contains("1 ligne(s) absente(s)"));
        Assert.Null(rejected.Dataset);
        Assert.Contains(rejected.Notes, n => n.Contains("incomplet") && n.Contains("2017"));
    }

    [Fact]
    public void Lines_that_are_always_zero_are_dropped()
    {
        var observations = Parse(2016, 2017).Select(o => o.Key.StartsWith("Social") ? o with { Amount = 0 } : o).ToArray();

        var result = Window(2016, 2017, observations);

        Assert.Equal(2, result.Dataset!.Rows.Count);
        Assert.Contains(result.Notes, n => n.Contains("toujours nulle"));
    }
}
