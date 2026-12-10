using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Infrastructure.Forecasting;

/// <summary>Vers quelle moyenne tirer la prévision.</summary>
public enum ShrinkTarget
{
    /// <summary>Moyenne de tous les mois des années vues : le « niveau habituel » du compte (aplatit la saisonnalité,
    /// comme le 0 d'Athena en zscore).</summary>
    AccountMean,

    /// <summary>Moyenne du même mois sur les années vues (garde la saisonnalité ; λ = 1 donne mean-of-years).</summary>
    PeriodMean,
}

/// <summary>
/// Référence « prudente » : l'an dernier, tiré vers la moyenne du compte d'une fraction λ.
/// <c>prévision = an dernier + λ × (moyenne − an dernier)</c> ; λ = 0 redonne last-year.
/// <para>
/// Sert à juger Athena, dont les prévisions se comportent ainsi (retour vers la moyenne lié à la fluency) :
/// un modèle qui ne bat pas cette référence n'apporte rien de plus que de la prudence.
/// </para>
/// λ est appris sans regarder l'année prévue : sur les années vues, on rejoue « prévoir l'année y à partir des années
/// précédentes » et on garde le λ (grille de 0 à 1 par pas de 0,05) qui minimise l'erreur absolue rapportée à la taille
/// de chaque compte, comme la perte du banc d'essai. Avec une seule année vue, rien à rejouer : λ = 0.
/// Ignore l'amorce.
/// </summary>
public sealed class ShrinkToMeanForecaster(
    string name = ShrinkToMeanForecaster.DefaultName,
    ShrinkTarget target = ShrinkTarget.AccountMean,
    double? fixedLambda = null) : IForecaster
{
    public const string DefaultName = "shrink-to-mean";
    public const string LambdaDiagnostic = "lambda";
    private const int GridSteps = 20;

    public string Name => name;

    public ForecastResult Forecast(ForecastRequest request)
    {
        var history = request.History;
        var lambda = fixedLambda ?? LearnLambda(history);
        var latest = history.Latest.Amounts;
        var targets = Targets(history.Years);

        var predicted = AmountMatrix.Create(history.AccountCount, history.PeriodCount,
            (a, p) => latest[a, p] + lambda * (targets[a][p] - latest[a, p]));
        return new ForecastResult(predicted, new Dictionary<string, double> { [LambdaDiagnostic] = lambda });
    }

    private double LearnLambda(FiscalHistory history)
    {
        if (history.Count < 2)
        {
            return 0;
        }

        var scales = AccountScales(history);
        var errors = new double[GridSteps + 1];
        for (var y = 1; y < history.Count; y++)
        {
            var seen = history.Years.Take(y).ToArray();
            var last = seen[^1].Amounts;
            var actual = history.Years[y].Amounts;
            var targets = Targets(seen);
            for (var a = 0; a < history.AccountCount; a++)
            {
                if (scales[a] <= 0)
                {
                    continue;
                }

                for (var p = 0; p < history.PeriodCount; p++)
                {
                    var gap = targets[a][p] - last[a, p];
                    for (var step = 0; step <= GridSteps; step++)
                    {
                        errors[step] += Math.Abs(last[a, p] + step / (double)GridSteps * gap - actual[a, p]) / scales[a];
                    }
                }
            }
        }

        var best = 0;
        for (var step = 1; step <= GridSteps; step++)
        {
            if (errors[step] < errors[best] - 1e-12)
            {
                best = step;
            }
        }

        return best / (double)GridSteps;
    }

    private double[][] Targets(IReadOnlyList<FiscalYear> seen)
    {
        var accounts = seen[0].Amounts.AccountCount;
        var periods = seen[0].Amounts.PeriodCount;
        var targets = new double[accounts][];
        for (var a = 0; a < accounts; a++)
        {
            targets[a] = new double[periods];
            if (target == ShrinkTarget.AccountMean)
            {
                var mean = seen.Average(year => year.Amounts.Account(a).ToArray().Average());
                Array.Fill(targets[a], mean);
            }
            else
            {
                for (var p = 0; p < periods; p++)
                {
                    targets[a][p] = seen.Average(year => year.Amounts[a, p]);
                }
            }
        }

        return targets;
    }

    private static double[] AccountScales(FiscalHistory history) =>
        Enumerable.Range(0, history.AccountCount)
            .Select(a => history.Years.Average(year => year.Amounts.Account(a).ToArray().Average(Math.Abs)))
            .ToArray();

    public static ShrinkTarget ParseTarget(string? text) => (text ?? "account-mean").ToLowerInvariant() switch
    {
        "account-mean" => ShrinkTarget.AccountMean,
        "period-mean" => ShrinkTarget.PeriodMean,
        _ => throw new ArgumentException($"target : « {text} » inconnu (account-mean | period-mean)."),
    };
}
