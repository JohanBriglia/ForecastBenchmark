using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Infrastructure.Forecasting;

/// <summary>
/// Tendance linéaire par cellule (compte, mois) ajustée par moindres carrés sur les années vues,
/// extrapolée d'un an. Avec une seule année, équivaut au naïf « dernière année ». Ignore l'amorce.
/// </summary>
public sealed class LinearTrendForecaster(string name = LinearTrendForecaster.DefaultName) : IForecaster
{
    public const string DefaultName = "linear-trend";

    public string Name => name;

    public ForecastResult Forecast(ForecastRequest request)
    {
        var history = request.History;
        if (history.Count == 1)
        {
            return ForecastResult.Of(history.Latest.Amounts);
        }

        var n = history.Count;
        var meanX = (n - 1) / 2.0;
        var varianceX = Enumerable.Range(0, n).Sum(x => (x - meanX) * (x - meanX));

        return ForecastResult.Of(AmountMatrix.Create(history.AccountCount, history.PeriodCount, (account, period) =>
        {
            var meanY = history.Years.Average(year => year.Amounts[account, period]);
            var covariance = Enumerable.Range(0, n)
                .Sum(x => (x - meanX) * (history.Years[x].Amounts[account, period] - meanY));
            var slope = covariance / varianceX;
            return meanY + slope * (n - meanX);
        }));
    }
}
