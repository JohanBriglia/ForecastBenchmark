using System.Net;
using System.Text;
using ForecastBench.Application.Importing;
using ForecastBench.Domain;
using ForecastBench.Infrastructure.Csv;
using ForecastBench.Infrastructure.Importing.Sec;

namespace ForecastBench.Tests.Importing;

public sealed class CompanyFactsJsonParserTests
{
    internal const string Sample = """
        {
          "cik": 33533,
          "entityName": "ESPEY MFG & ELECTRONICS CORP",
          "facts": {
            "dei": { "EntityCommonStockSharesOutstanding": { "units": { "shares": [ { "end": "2012-06-30", "val": 2300000, "filed": "2012-09-13" } ] } } },
            "us-gaap": {
              "NetIncomeLoss": { "label": "Net Income", "units": { "USD": [
                { "start": "2011-07-01", "end": "2011-09-30", "val": 926904, "accn": "x", "fy": 2012, "fp": "Q1", "form": "10-Q", "filed": "2011-11-09" },
                { "start": "2011-07-01", "end": "2012-06-30", "val": 4390268.5, "fy": 2013, "fp": "FY", "form": "10-K", "filed": "2013-09-12", "frame": "CY2012" },
                { "start": "2011-07-01", "end": "pas une date", "val": 1, "filed": "2013-09-12" }
              ] } },
              "Assets": { "units": { "USD": [ { "end": "2011-06-30", "val": 31868624, "fy": 2012, "fp": "Q1", "form": "10-Q", "filed": "2011-11-09" } ] } },
              "EarningsPerShareBasic": { "units": { "USD/shares": [ { "start": "2011-07-01", "end": "2011-09-30", "val": 0.4, "filed": "2011-11-09" } ] } }
            },
            "ifrs-full": { "Revenue": { "units": { "USD": [ { "start": "2011-01-01", "end": "2011-12-31", "val": 7, "filed": "2012-03-01" } ] } } }
          }
        }
        """;

    private static CompanyFacts Parse(params string[] concepts) =>
        CompanyFactsJsonParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(Sample)), concepts);

    [Fact]
    public void Durations_instants_and_entity_name_are_read_and_malformed_facts_skipped()
    {
        var facts = Parse("NetIncomeLoss", "Assets");

        Assert.Equal("ESPEY MFG & ELECTRONICS CORP", facts.EntityName);
        var income = facts.Of("NetIncomeLoss");
        Assert.Equal(2, income.Count);
        Assert.Equal(new ReportedFact(new DateOnly(2011, 7, 1), new DateOnly(2012, 6, 30), 4390268.5, new DateOnly(2013, 9, 12)), income[1]);
        var asset = Assert.Single(facts.Of("Assets"));
        Assert.False(asset.IsDuration);
    }

    [Fact]
    public void Only_requested_concepts_in_dollars_are_kept_and_taxonomy_prefixes_are_honoured()
    {
        var facts = Parse("EarningsPerShareBasic", "ifrs-full:Revenue", "Absent");

        Assert.Equal("ifrs-full:Revenue", Assert.Single(facts.Concepts.Keys));
        Assert.Equal(7.0, Assert.Single(facts.Of("ifrs-full:Revenue")).Value);
    }
}

public sealed class SecCompanyFactsSourceTests : IDisposable
{
    private readonly string _cache = Path.Combine(Path.GetTempPath(), "fb-sec-" + Guid.NewGuid().ToString("N"));
    private static readonly CompanyProfile Espey = new("ESP", 33533, "Espey", "petite", "active");

    public void Dispose()
    {
        if (Directory.Exists(_cache))
        {
            Directory.Delete(_cache, recursive: true);
        }
    }

    private SecCompanyFactsSource Source(FakeHandler handler, bool offline = false) => new(
        new SecSourceOptions("Test Testeur test@exemple.org", _cache, offline, RefreshAfterDays: 30, ["NetIncomeLoss"])
        {
            MinimumDelay = TimeSpan.Zero,
            FirstRetryDelay = TimeSpan.FromMilliseconds(1),
        },
        handler);

    [Fact]
    public void Downloads_once_with_an_identifying_user_agent_then_serves_the_cache()
    {
        var handler = new FakeHandler(HttpStatusCode.OK);
        using var source = Source(handler);

        var first = source.Fetch(Espey);
        var second = source.Fetch(Espey);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("CIK0000033533.json", request.RequestUri!.Segments[^1]);
        Assert.Contains("test@exemple.org", request.Headers.UserAgent.ToString());
        Assert.Equal(2, first.Of("NetIncomeLoss").Count);
        Assert.Equal(first.EntityName, second.EntityName);
        Assert.True(File.Exists(Path.Combine(_cache, "CIK0000033533.json")));
    }

    [Fact]
    public void Transient_errors_are_retried()
    {
        var handler = new FakeHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.TooManyRequests, HttpStatusCode.OK);
        using var source = Source(handler);

        Assert.Equal(2, source.Fetch(Espey).Of("NetIncomeLoss").Count);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "CIK erroné")]
    [InlineData(HttpStatusCode.Forbidden, "userAgent")]
    public void Definitive_errors_explain_what_to_check(HttpStatusCode status, string hint)
    {
        using var source = Source(new FakeHandler(status));

        var error = Assert.Throws<CompanyFactsUnavailableException>(() => source.Fetch(Espey));

        Assert.Contains(hint, error.Message);
    }

    [Fact]
    public void Offline_mode_never_touches_the_network()
    {
        var handler = new FakeHandler(HttpStatusCode.OK);
        using var source = Source(handler, offline: true);

        var error = Assert.Throws<CompanyFactsUnavailableException>(() => source.Fetch(Espey));

        Assert.Contains("hors ligne", error.Message);
        Assert.Empty(handler.Requests);
    }

    private sealed class FakeHandler(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var status = statuses[Math.Min(Requests.Count - 1, statuses.Length - 1)];
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(status == HttpStatusCode.OK ? CompanyFactsJsonParserTests.Sample : "{}"),
            };
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Send(request, cancellationToken));
    }
}

public sealed class CsvDatasetWriterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fb-out-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Written_datasets_are_read_back_identically_by_the_bench_and_stale_years_are_removed()
    {
        var company = new CompanyProfile("ACME", 1, "Acme; Inc", "petite", "faillite");
        var dataset = new AssembledDataset(
            Path.Combine("fenetres", "essai"),
            "essai",
            [new DatasetRow(company, "CA", ["Revenues"]), new DatasetRow(company, "Trésorerie", ["Cash"])],
            [
                new FiscalYear("FY2011", AmountMatrix.FromRows([[1_234_567_890, -2, 3, 4], [5.25, 6, 7, 8]])),
                new FiscalYear("FY2012", AmountMatrix.FromRows([[9, 10, 11, 12], [13, 14, 15, 16]])),
            ]);
        var directory = Path.Combine(_root, "fenetres", "essai");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "FY2009.csv"), "reste d'un ancien import");

        new CsvDatasetWriter(_root).Write(dataset);
        var history = new CsvFiscalDataSource(new CsvDataSourceOptions
        {
            Directory = directory,
            FilePattern = CsvDatasetWriter.YearFilePattern,
            Culture = "invariant",
            HasHeader = true,
            IgnoredLeadingColumns = 1,
        }).Load();

        Assert.Equal(new[] { "FY2011", "FY2012" }, history.Years.Select(y => y.Label));
        Assert.Equal(new[] { 1_234_567_890.0, -2, 3, 4 }, history.Years[0].Amounts.Account(0).ToArray());
        Assert.Equal(5.25, history.Years[0].Amounts[1, 0], 6);
        Assert.Contains("ACME · Trésorerie", File.ReadAllText(Path.Combine(directory, CsvDatasetWriter.ManifestFileName)));
        Assert.StartsWith("compte;T1;T2;T3;T4", File.ReadAllText(Path.Combine(directory, "FY2012.csv")));
    }
}
