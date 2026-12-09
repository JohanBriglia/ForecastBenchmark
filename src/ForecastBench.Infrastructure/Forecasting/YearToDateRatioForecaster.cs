using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Infrastructure.Forecasting;

/// <summary>
/// Méthode d'« atterrissage » des contrôleurs de gestion : réalisé + reste à faire, où le reste à faire est
/// le même mois de N-1 multiplié par le rythme observé depuis le début de l'exercice (cumul N / cumul N-1).
/// Garde-fous : sans amorce, cumul N-1 quasi nul ou ratio négatif → ratio 1 ; ratio borné à [1/maxRatio ; maxRatio].
/// </summary>
public sealed class YearToDateRatioForecaster(string name = YearToDateRatioForecaster.DefaultName, double maxRatio = 4) : IForecaster
{
    public const string DefaultName = "ytd-ratio";

    public string Name => name;

    public ForecastResult Forecast(ForecastRequest request)
    {
        var lastYear = request.History.Latest.Amounts;
        var prompt = request.Prompt;

        return ForecastResult.Of(AmountMatrix.FromRows(Enumerable.Range(0, lastYear.AccountCount).Select(account =>
        {
            var ratio = Ratio(prompt.KnownAccount(account), lastYear.Account(account)[..prompt.KnownPeriodCount]);
            var known = prompt.KnownAccount(account).ToArray();
            var rest = lastYear.Account(account)[prompt.KnownPeriodCount..].ToArray().Select(v => v * ratio);
            return known.Concat(rest);
        })));
    }

    private double Ratio(ReadOnlySpan<double> currentYearToDate, ReadOnlySpan<double> lastYearToDate)
    {
        if (currentYearToDate.IsEmpty)
        {
            return 1;
        }

        double current = 0, previous = 0, scale = 0;
        for (var i = 0; i < currentYearToDate.Length; i++)
        {
            current += currentYearToDate[i];
            previous += lastYearToDate[i];
            scale += Math.Abs(lastYearToDate[i]);
        }

        if (Math.Abs(previous) <= 1e-9 * Math.Max(1, scale))
        {
            return 1;
        }

        var ratio = current / previous;
        return ratio <= 0 ? 1 : Math.Clamp(ratio, 1 / maxRatio, maxRatio);
    }
}
