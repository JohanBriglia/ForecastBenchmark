using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Infrastructure.Forecasting;

/// <summary>Moyenne, mois par mois, des <c>window</c> dernières années vues (toutes si window est nul). Ignore l'amorce.</summary>
public sealed class MeanOfYearsForecaster(string name = MeanOfYearsForecaster.DefaultName, int? window = null) : IForecaster
{
    public const string DefaultName = "mean-of-years";

    public string Name => name;

    public ForecastResult Forecast(ForecastRequest request)
    {
        var history = request.History;
        var used = history.Years.TakeLast(window ?? history.Count).ToArray();
        return ForecastResult.Of(AmountMatrix.Create(
            history.AccountCount,
            history.PeriodCount,
            (account, period) => used.Average(year => year.Amounts[account, period])));
    }
}
