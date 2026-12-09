using ForecastBench.Application.Ports;
using ForecastBench.Domain;
using ForecastBench.Infrastructure.Forecasting.Optimization;

namespace ForecastBench.Infrastructure.Forecasting;

/// <summary>
/// Lissage exponentiel de Holt-Winters (ETS additif : niveau, tendance amortie, saisonnalité),
/// la référence statistique standard en prévision financière, de la même famille que PREVISION.ETS d'Excel.
///
/// Pour chaque compte, la série est la suite des mois des années vues, prolongée par les mois révélés de l'année
/// cible (l'amorce) ; le modèle prévoit les mois restants. Les paramètres (α niveau, β tendance, γ saison,
/// φ amortissement) sont ajustés compte par compte en minimisant l'erreur de prévision à un pas.
/// Additif plutôt que multiplicatif : les comptes peuvent être nuls ou négatifs.
/// Avec moins de deux saisons complètes, les paramètres ne sont pas ajustés (valeurs par défaut prudentes) ;
/// avec une seule année et sans amorce, la prévision revient à « dernière année ».
/// </summary>
public sealed class HoltWintersForecaster(string name = HoltWintersForecaster.DefaultName, bool damped = true) : IForecaster
{
    public const string DefaultName = "ets";

    // α, β, γ, φ
    private static readonly double[] DefaultParameters = [0.3, 0.05, 0.1, 0.9];
    private static readonly double[] Lower = [0.01, 0.0001, 0.0001, 0.8];
    private static readonly double[] Upper = [0.99, 0.5, 0.99, 0.98];

    public string Name => name;

    public ForecastResult Forecast(ForecastRequest request)
    {
        var history = request.History;
        var prompt = request.Prompt;
        var season = history.PeriodCount;

        return ForecastResult.Of(AmountMatrix.FromRows(Enumerable.Range(0, history.AccountCount).Select(account =>
        {
            var series = history.Years.SelectMany(year => year.Amounts.Account(account).ToArray())
                .Concat(prompt.KnownAccount(account).ToArray())
                .ToArray();
            var forecast = ForecastSeries(series, season, season - prompt.KnownPeriodCount);
            return prompt.KnownAccount(account).ToArray().Concat(forecast);
        })));
    }

    /// <summary>Prévoit <paramref name="horizon"/> valeurs après <paramref name="series"/> (au moins une saison).</summary>
    public double[] ForecastSeries(double[] series, int season, int horizon)
    {
        if (series.All(v => v == 0))
        {
            return new double[horizon];
        }

        var parameters = series.Length >= 2 * season ? Fit(series, season) : DefaultParameters;
        return Run(series, season, parameters, horizon).Forecast;
    }

    private double[] Fit(double[] series, int season)
    {
        var lower = (double[])Lower.Clone();
        var upper = (double[])Upper.Clone();
        if (!damped)
        {
            lower[3] = upper[3] = 1;
        }

        var start = (double[])DefaultParameters.Clone();
        start[3] = damped ? DefaultParameters[3] : 1;
        return NelderMead.Minimize(p => Run(series, season, p, 0).SquaredError, start, lower, upper);
    }

    /// <summary>Filtre la série (erreurs à un pas) puis prolonge sur l'horizon demandé.</summary>
    private static (double SquaredError, double[] Forecast) Run(double[] y, int season, double[] parameters, int horizon)
    {
        var (alpha, beta, gamma, phi) = (parameters[0], parameters[1], parameters[2], parameters[3]);
        var (level, trend, seasonal) = Initialize(y, season);

        var squaredError = 0.0;
        for (var t = season; t < y.Length; t++)
        {
            var seasonIndex = t % season;
            var oneStep = level + phi * trend + seasonal[seasonIndex];
            var error = y[t] - oneStep;
            squaredError += error * error;

            var (previousLevel, previousTrend) = (level, trend);
            level = alpha * (y[t] - seasonal[seasonIndex]) + (1 - alpha) * (previousLevel + phi * previousTrend);
            trend = beta * (level - previousLevel) + (1 - beta) * phi * previousTrend;
            seasonal[seasonIndex] = gamma * (y[t] - previousLevel - phi * previousTrend) + (1 - gamma) * seasonal[seasonIndex];
        }

        var forecast = new double[horizon];
        var dampedSum = 0.0;
        for (var h = 1; h <= horizon; h++)
        {
            dampedSum += Math.Pow(phi, h);
            forecast[h - 1] = level + dampedSum * trend + seasonal[(y.Length + h - 1) % season];
        }

        return (squaredError, forecast);
    }

    /// <summary>
    /// État initial classique : niveau = moyenne de la première saison, tendance = écart moyen entre les deux
    /// premières saisons (nulle s'il n'y en a qu'une), saisonnalité = écarts de la première saison à son niveau.
    /// </summary>
    private static (double Level, double Trend, double[] Seasonal) Initialize(double[] y, int season)
    {
        var firstSeason = y.Take(season).ToArray();
        var mean = firstSeason.Average();
        var trend = y.Length >= 2 * season ? (y.Skip(season).Take(season).Average() - mean) / season : 0;

        // La moyenne correspond au milieu de la saison : on retire la tendance pour isoler la saisonnalité,
        // puis on place le niveau en fin de première saison, point de départ du filtrage.
        var middle = (season - 1) / 2.0;
        var seasonal = firstSeason.Select((v, i) => v - (mean + trend * (i - middle))).ToArray();
        var level = mean + trend * middle;
        return (level, trend, seasonal);
    }
}
