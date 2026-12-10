using ForecastBench.Application.Experiment;
using ForecastBench.Application.Importing;
using static ForecastBench.Tests.Importing.SecFacts;

namespace ForecastBench.Tests.Importing;

public sealed class DatasetAssemblerTests
{
    private static readonly QuarterlyStatementBuilder Builder = new(RevisionPolicy.Latest);

    private static CompanyStatements Statements(string id, IEnumerable<int> years, string status = "active", string size = "grande", double level = 100) =>
        CompanyStatements.Build(Profile(id, size, status), CalendarCompany(id, years, level), RevenueAndCash, Builder, 2000, 2030);

    private static WindowSpec Window(int from, int to, string[]? statuses = null, string[]? accounts = null) =>
        new("fenetre", from, to, ["*"], statuses ?? [], [], accounts ?? []);

    [Fact]
    public void A_window_keeps_companies_complete_on_every_year_and_explains_the_others()
    {
        var survivor = Statements("SURV", Enumerable.Range(2010, 10));
        var failed = Statements("FAIL", Enumerable.Range(2010, 4), status: "faillite");

        var result = DatasetAssembler.Window(Window(2010, 2015), [survivor, failed], RevenueAndCash);

        var dataset = result.Dataset!;
        Assert.Equal(new[] { "SURV · CA", "SURV · Trésorerie" }, dataset.Rows.Select(r => r.Label));
        Assert.Equal(new[] { "FY2010", "FY2011", "FY2012", "FY2013", "FY2014", "FY2015" }, dataset.Years.Select(y => y.Label));
        Assert.Contains("FAIL écartée", Assert.Single(result.Notes));
        Assert.Contains("2014", result.Notes[0]);
    }

    [Fact]
    public void Ending_the_window_before_the_failure_keeps_the_failed_company()
    {
        var survivor = Statements("SURV", Enumerable.Range(2010, 10));
        var failed = Statements("FAIL", Enumerable.Range(2010, 4), status: "faillite", level: 500);

        var dataset = DatasetAssembler.Window(Window(2010, 2013), [survivor, failed], RevenueAndCash).Dataset!;

        Assert.Equal(4, dataset.Rows.Count);
        Assert.Equal(new[] { "SURV", "SURV", "FAIL", "FAIL" }, dataset.Rows.Select(r => r.Company.Id));
        // FAIL · CA en 2012 : niveau 500 + 2012, puis +1, +2, +3 par trimestre.
        var fy2012 = dataset.Years.Single(y => y.Label == "FY2012").Amounts;
        Assert.Equal(new[] { 2512.0, 2513, 2514, 2515 }, fy2012.Account(2).ToArray());
    }

    [Fact]
    public void Window_filters_select_companies_and_accounts()
    {
        var survivor = Statements("SURV", Enumerable.Range(2010, 10));
        var failed = Statements("FAIL", Enumerable.Range(2010, 10), status: "faillite");

        var dataset = DatasetAssembler.Window(Window(2010, 2012, statuses: ["active"], accounts: ["CA"]), [survivor, failed], RevenueAndCash).Dataset!;

        Assert.Equal("SURV · CA", Assert.Single(dataset.Rows).Label);
    }

    [Fact]
    public void A_company_dataset_takes_the_longest_run_of_usable_years()
    {
        // Trou en 2014 : 2010–2013 (4 ans) et 2015–2020 (6 ans) → la seconde suite.
        var statements = Statements("X", Enumerable.Range(2010, 4).Concat(Enumerable.Range(2015, 6)));

        var dataset = DatasetAssembler.Company(statements, RevenueAndCash, minAccounts: 2, 2000, 2030).Dataset!;

        Assert.Equal("FY2015", dataset.Years[0].Label);
        Assert.Equal("FY2020", dataset.Years[^1].Label);
        Assert.Equal(Path.Combine("entreprises", statements.Company.Id), dataset.RelativePath);
    }

    [Fact]
    public void Use_case_reports_unavailable_companies_and_writes_the_rest()
    {
        var source = new InMemoryFactsSource(new Dictionary<string, CompanyFacts>
        {
            ["A"] = CalendarCompany("A", Enumerable.Range(2012, 5)),
            ["B"] = CalendarCompany("B", Enumerable.Range(2012, 5)),
        });
        var writer = new CapturingDatasetWriter();
        var settings = new ImportSettings(
            [Profile("A"), Profile("B"), Profile("C")], RevenueAndCash, [Window(2012, 2016)], 2000, 2030,
            PerCompany: true, MinAccountsPerYear: 2, RevisionPolicy.Latest);
        var progress = new RecordingProgress();

        var summary = new ImportCompaniesUseCase(source, writer, settings).Execute(progress);

        Assert.Contains("C (CIK", Assert.Single(summary.Failures));
        Assert.Equal(3, writer.Written.Count);
        Assert.Equal(4, writer.Written.Single(d => d.RelativePath.StartsWith(DatasetAssembler.WindowsFolder)).Rows.Count);
        Assert.Contains(progress.Reports, r => r.Phase == ImportPhases.Fetching && r.Completed == 3);
    }

    private sealed class InMemoryFactsSource(IReadOnlyDictionary<string, CompanyFacts> facts) : ICompanyFactsSource
    {
        public CompanyFacts Fetch(CompanyProfile company) =>
            facts.TryGetValue(company.Id, out var found) ? found : throw new CompanyFactsUnavailableException("inconnue");
    }

    private sealed class CapturingDatasetWriter : IDatasetWriter
    {
        public List<AssembledDataset> Written { get; } = [];

        public string Write(AssembledDataset dataset)
        {
            Written.Add(dataset);
            return dataset.RelativePath;
        }
    }

    private sealed class RecordingProgress : IProgress<ExperimentProgress>
    {
        public List<ExperimentProgress> Reports { get; } = [];

        public void Report(ExperimentProgress value) => Reports.Add(value);
    }
}
