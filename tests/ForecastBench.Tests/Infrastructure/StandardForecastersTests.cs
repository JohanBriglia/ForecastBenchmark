using ForecastBench.Application.Ports;
using ForecastBench.Domain;
using ForecastBench.Infrastructure.Forecasting;

namespace ForecastBench.Tests.Infrastructure;

public class StandardForecastersTests
{
    private static readonly double[] Season = [5, -3, 8, 0, -6, 2, 9, -4, 1, 3, -7, -8];

    [Fact]
    public void Holt_winters_recovers_a_trend_plus_seasonality()
    {
        // y = 100 + 2t + saison, sur 4 ans : la prévision de l'année 5 doit être quasi exacte.
        var series = Enumerable.Range(0, 48).Select(t => 100 + 2.0 * t + Season[t % 12]).ToArray();

        var forecast = new HoltWintersForecaster(damped: false).ForecastSeries(series, season: 12, horizon: 12);

        for (var h = 0; h < 12; h++)
        {
            Assert.InRange(forecast[h], 100 + 2.0 * (48 + h) + Season[h] - 1, 100 + 2.0 * (48 + h) + Season[h] + 1);
        }
    }

    [Fact]
    public void Holt_winters_with_a_single_year_and_no_prompt_repeats_last_year()
    {
        var history = TestData.History([Season]);

        var predicted = new HoltWintersForecaster().Forecast(ForecastRequest.WithoutPrompt(history)).Predicted;

        for (var period = 0; period < 12; period++)
        {
            Assert.Equal(Season[period], predicted[0, period], 9);
        }
    }

    [Fact]
    public void Holt_winters_follows_a_level_shift_seen_in_the_prompt()
    {
        var history = TestData.History([Season], [Season]);
        var target = AmountMatrix.FromRows([Season.Select(v => v + 50)]);

        var predicted = new HoltWintersForecaster().Forecast(new ForecastRequest(history, PartialYear.Reveal(target, 6))).Predicted;

        Assert.Equal(Season[0] + 50, predicted[0, 0], 9);           // mois révélé recopié
        Assert.True(predicted[0, 11] > Season[11] + 10);            // la hausse de niveau est répercutée
    }

    [Fact]
    public void Holt_winters_keeps_all_zero_accounts_at_zero()
    {
        var history = TestData.History([new double[12]], [new double[12]]);

        var predicted = new HoltWintersForecaster().Forecast(ForecastRequest.WithoutPrompt(history)).Predicted;

        Assert.True(Enumerable.Range(0, 12).All(p => predicted[0, p] == 0));
    }

    [Fact]
    public void Year_to_date_ratio_scales_last_year_by_the_observed_pace()
    {
        var history = TestData.History([[10.0, 20.0, 30.0]]);
        var target = AmountMatrix.FromRows([[20.0, 40.0, 999.0]]);

        var predicted = new YearToDateRatioForecaster().Forecast(new ForecastRequest(history, PartialYear.Reveal(target, 2))).Predicted;

        Assert.Equal(60, predicted[0, 2], 9);   // cumul 60 / 30 = ×2
    }

    [Theory]
    [InlineData(-5.0, -10.0, 30.0)]   // ratio négatif → 1
    [InlineData(0.0, 0.0, 30.0)]      // cumul N-1 nul → 1
    [InlineData(1000.0, 1000.0, 120.0)] // ratio 66,7 borné à 4
    public void Year_to_date_ratio_has_guard_rails(double month1, double month2, double expected)
    {
        var history = TestData.History([[month1 == 0 ? 0.0 : 10.0, month2 == 0 ? 0.0 : 20.0, 30.0]]);
        var target = AmountMatrix.FromRows([[month1, month2, 0.0]]);

        var predicted = new YearToDateRatioForecaster().Forecast(new ForecastRequest(history, PartialYear.Reveal(target, 2))).Predicted;

        Assert.Equal(expected, predicted[0, 2], 9);
    }
}
