using ForecastBench.Domain;

namespace ForecastBench.Application.Evaluation;

/// <summary>
/// Échelle de normalisation de chaque compte, pour que les gros comptes ne dominent pas les tests.
/// Calculée une seule fois sur tout le jeu de données : elle ne sert qu'à l'évaluation,
/// jamais aux prévisionnistes (aucune fuite d'information future dans les prévisions).
/// Une échelle nulle signifie « compte inutilisable » : il est exclu des comparaisons.
/// </summary>
public interface IAccountScale
{
    string Name { get; }

    IReadOnlyList<double> Compute(FiscalHistory fullHistory);
}

/// <summary>Moyenne des montants absolus du compte sur toutes les années et périodes.</summary>
public sealed class MeanAbsoluteAmountScale : IAccountScale
{
    public string Name => "mean-absolute";

    public IReadOnlyList<double> Compute(FiscalHistory fullHistory)
    {
        var scales = new double[fullHistory.AccountCount];
        for (var account = 0; account < scales.Length; account++)
        {
            var sum = 0.0;
            foreach (var year in fullHistory.Years)
            {
                foreach (var amount in year.Amounts.Account(account))
                {
                    sum += Math.Abs(amount);
                }
            }

            scales[account] = sum / (fullHistory.Count * fullHistory.PeriodCount);
        }

        return scales;
    }
}

/// <summary>Pas de normalisation : les comptes pèsent selon leurs montants (les comptes nuls restent exclus).</summary>
public sealed class UnitScale : IAccountScale
{
    public string Name => "none";

    public IReadOnlyList<double> Compute(FiscalHistory fullHistory)
    {
        var meanAbsolute = new MeanAbsoluteAmountScale().Compute(fullHistory);
        return meanAbsolute.Select(scale => scale > 0 ? 1.0 : 0.0).ToArray();
    }
}
