using ForecastBench.Application.Evaluation;
using ForecastBench.Domain;

namespace ForecastBench.Tests.Evaluation;

public class MetricsTests
{
    private static readonly AmountMatrix Actual = AmountMatrix.FromRows([[100.0, 200.0], [0.0, 50.0]]);
    private static readonly AmountMatrix Predicted = AmountMatrix.FromRows([[110.0, 180.0], [0.0, 50.0]]);

    [Fact]
    public void Mae_averages_absolute_errors_over_all_cells() =>
        Assert.Equal(7.5, new MeanAbsoluteError().Compute(Actual, Predicted), 12);

    [Fact]
    public void Rmse_is_the_root_of_mean_squared_errors() =>
        Assert.Equal(Math.Sqrt(125), new RootMeanSquaredError().Compute(Actual, Predicted), 12);

    [Fact]
    public void Wape_divides_total_error_by_total_actual() =>
        Assert.Equal(30.0 / 350, new WeightedAbsolutePercentageError().Compute(Actual, Predicted), 12);

    [Fact]
    public void Smape_treats_zero_over_zero_as_perfect()
    {
        var expected = (10 / 105.0 + 20 / 190.0 + 0 + 0) / 4;

        Assert.Equal(expected, new SymmetricMeanAbsolutePercentageError().Compute(Actual, Predicted), 12);
    }

    [Fact]
    public void Scaled_absolute_loss_normalises_by_account_scale() =>
        Assert.Equal(0.15, new ScaledAbsoluteLoss().Compute([100, 200], [110, 180], scale: 100), 12);

    [Fact]
    public void Mean_absolute_scale_flags_all_zero_accounts_with_zero()
    {
        var history = TestData.History([[10, -10], [0, 0]], [[20, -20], [0, 0]]);

        var scales = new MeanAbsoluteAmountScale().Compute(history);

        Assert.Equal(15, scales[0], 12);
        Assert.Equal(0, scales[1]);
    }
}
