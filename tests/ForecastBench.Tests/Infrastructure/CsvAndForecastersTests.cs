using System.Globalization;
using ForecastBench.Infrastructure.Csv;
using ForecastBench.Application.Ports;
using ForecastBench.Domain;
using ForecastBench.Infrastructure.Forecasting;

namespace ForecastBench.Tests.Infrastructure;

public class CsvAndForecastersTests
{
    [Theory]
    [InlineData("1 234,56", 1234.56)]
    [InlineData("\"-12,5\"", -12.5)]
    [InlineData("(1 000,00)", -1000)]
    [InlineData("", 0)]
    public void Amount_parser_reads_french_accounting_formats(string raw, double expected)
    {
        var parser = new AmountParser(CultureInfo.GetCultureInfo("fr-FR"), emptyIsZero: true);

        Assert.True(parser.TryParse(raw, out var amount));
        Assert.Equal(expected, amount, 10);
    }

    [Fact]
    public void Amount_parser_rejects_text()
    {
        var parser = new AmountParser(CultureInfo.InvariantCulture, emptyIsZero: false);

        Assert.False(parser.TryParse("n/a", out _));
        Assert.False(parser.TryParse("", out _));
    }

    [Fact]
    public void Csv_source_loads_years_in_file_name_order()
    {
        var directory = Directory.CreateTempSubdirectory("forecastbench-").FullName;
        try
        {
            File.WriteAllLines(Path.Combine(directory, "FY2021.csv"), ["id;3;4", "id;30;40"]);
            File.WriteAllLines(Path.Combine(directory, "FY2020.csv"), ["id;1;2", "id;10;20", ""]);
            var source = new CsvFiscalDataSource(new CsvDataSourceOptions { Directory = directory, IgnoredLeadingColumns = 1 });

            var history = source.Load();

            Assert.Equal(new[] { "FY2020", "FY2021" }, history.Years.Select(y => y.Label));
            Assert.Equal(2, history.AccountCount);
            Assert.Equal(40, history.Years[1].Amounts[1, 1]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Csv_source_points_to_the_faulty_cell()
    {
        var directory = Directory.CreateTempSubdirectory("forecastbench-").FullName;
        try
        {
            File.WriteAllLines(Path.Combine(directory, "A.csv"), ["1;2"]);
            File.WriteAllLines(Path.Combine(directory, "B.csv"), ["1;abc"]);
            var source = new CsvFiscalDataSource(new CsvDataSourceOptions { Directory = directory });

            var exception = Assert.Throws<DataSourceException>(() => source.Load());

            Assert.Contains("ligne 1, colonne 2", exception.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Linear_trend_extrapolates_one_year_ahead()
    {
        var history = TestData.History([[10.0]], [[20.0]], [[30.0]]);

        Assert.Equal(40, Forecast(new LinearTrendForecaster(), history)[0, 0], 10);
    }

    [Fact]
    public void Mean_of_years_respects_the_window()
    {
        var history = TestData.History([[10.0]], [[20.0]], [[60.0]]);

        Assert.Equal(30, Forecast(new MeanOfYearsForecaster(), history)[0, 0], 10);
        Assert.Equal(40, Forecast(new MeanOfYearsForecaster(window: 2), history)[0, 0], 10);
    }

    [Fact]
    public void Last_year_adjusted_shifts_last_year_by_the_offset_seen_in_the_prompt()
    {
        var history = TestData.History([[10.0, 20.0, 30.0]]);
        var target = AmountMatrix.FromRows([[14.0, 26.0, 999.0]]);
        var request = new ForecastRequest(history, PartialYear.Reveal(target, knownPeriodCount: 2));

        var predicted = new LastYearAdjustedForecaster().Forecast(request).Predicted;

        // Écart moyen observé : ((14−10) + (26−20)) / 2 = 5 → mois 3 = 30 + 5.
        Assert.Equal(35, predicted[0, 2], 10);
    }

    [Fact]
    public void Last_year_adjusted_without_prompt_is_last_year()
    {
        var history = TestData.History([[10.0, 20.0]]);

        Assert.Equal(20, Forecast(new LastYearAdjustedForecaster(), history)[0, 1], 10);
    }

    private static AmountMatrix Forecast(ForecastBench.Application.Ports.IForecaster forecaster, ForecastBench.Domain.FiscalHistory history) =>
        forecaster.Forecast(ForecastRequest.WithoutPrompt(history)).Predicted;
}
