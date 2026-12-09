using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Infrastructure.Forecasting;

/// <summary>Naïf saisonnier : chaque mois de l'année prochaine = le même mois de la dernière année vue (ignore l'amorce).</summary>
public sealed class LastYearForecaster(string name = LastYearForecaster.DefaultName) : IForecaster
{
    public const string DefaultName = "last-year";

    public string Name => name;

    public ForecastResult Forecast(ForecastRequest request) => ForecastResult.Of(request.History.Latest.Amounts);
}
