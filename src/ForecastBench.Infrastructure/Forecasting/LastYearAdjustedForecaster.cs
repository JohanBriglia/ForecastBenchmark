using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Infrastructure.Forecasting;

/// <summary>
/// Référence qui exploite l'amorce : la dernière année, décalée par compte de l'écart moyen observé
/// entre les mois révélés de l'année cible et les mêmes mois de la dernière année.
/// Sans amorce, équivaut au naïf « dernière année ». C'est la référence « honnête » face à un outil
/// qui reçoit lui aussi les premiers mois.
/// </summary>
public sealed class LastYearAdjustedForecaster(string name = LastYearAdjustedForecaster.DefaultName) : IForecaster
{
    public const string DefaultName = "last-year-adjusted";

    public string Name => name;

    public ForecastResult Forecast(ForecastRequest request)
    {
        var lastYear = request.History.Latest.Amounts;
        var prompt = request.Prompt;
        var offsets = Enumerable.Range(0, lastYear.AccountCount)
            .Select(account => MeanOffset(prompt, lastYear, account))
            .ToArray();

        return ForecastResult.Of(AmountMatrix.Create(
            lastYear.AccountCount,
            lastYear.PeriodCount,
            (account, period) => period < prompt.KnownPeriodCount
                ? prompt.Known(account, period)
                : lastYear[account, period] + offsets[account]));
    }

    private static double MeanOffset(PartialYear prompt, AmountMatrix lastYear, int account)
    {
        if (prompt.IsEmpty)
        {
            return 0;
        }

        var known = prompt.KnownAccount(account);
        var sum = 0.0;
        for (var period = 0; period < known.Length; period++)
        {
            sum += known[period] - lastYear[account, period];
        }

        return sum / known.Length;
    }
}
