using ForecastBench.Application.Ports;
using ForecastBench.Infrastructure.Forecasting;

namespace ForecastBench.Tests.Infrastructure;

public class ShrinkToMeanForecasterTests
{
    private static ForecastResult Forecast(ShrinkToMeanForecaster forecaster, params double[][][] years) =>
        forecaster.Forecast(ForecastRequest.WithoutPrompt(TestData.History(years)));

    [Fact]
    public void With_a_single_year_nothing_can_be_replayed_and_it_repeats_last_year()
    {
        var result = Forecast(new ShrinkToMeanForecaster(), [[10.0, 30.0]]);

        Assert.Equal(new[] { 10.0, 30.0 }, result.Predicted.Account(0).ToArray());
        Assert.Equal(0, result.Diagnostics[ShrinkToMeanForecaster.LambdaDiagnostic]);
    }

    [Fact]
    public void Accounts_that_bounce_back_to_their_level_teach_a_full_return_to_the_mean()
    {
        // 100 → 140 → 100 : rejouer « prévoir l'an 3 » montre qu'il fallait revenir entièrement à la moyenne (λ = 1).
        var result = Forecast(new ShrinkToMeanForecaster(), [[100.0, 100.0]], [[140.0, 140.0]], [[100.0, 100.0]]);

        Assert.Equal(1, result.Diagnostics[ShrinkToMeanForecaster.LambdaDiagnostic]);
        Assert.Equal(340 / 3.0, result.Predicted[0, 0], 9);   // moyenne des trois années
    }

    [Fact]
    public void Steadily_growing_accounts_teach_to_stick_to_last_year()
    {
        var result = Forecast(new ShrinkToMeanForecaster(), [[100.0]], [[110.0]], [[120.0]]);

        Assert.Equal(0, result.Diagnostics[ShrinkToMeanForecaster.LambdaDiagnostic]);
        Assert.Equal(120, result.Predicted[0, 0], 9);
    }

    [Fact]
    public void The_account_mean_flattens_the_seasons_while_the_period_mean_keeps_them()
    {
        double[][][] years = [[[10.0, 30.0]], [[10.0, 30.0]]];

        var flat = Forecast(new ShrinkToMeanForecaster(target: ShrinkTarget.AccountMean, fixedLambda: 1), years);
        var seasonal = Forecast(new ShrinkToMeanForecaster(target: ShrinkTarget.PeriodMean, fixedLambda: 1), years);
        var half = Forecast(new ShrinkToMeanForecaster(fixedLambda: 0.5), years);

        Assert.Equal(new[] { 20.0, 20.0 }, flat.Predicted.Account(0).ToArray());
        Assert.Equal(new[] { 10.0, 30.0 }, seasonal.Predicted.Account(0).ToArray());
        Assert.Equal(new[] { 15.0, 25.0 }, half.Predicted.Account(0).ToArray());
    }
}
