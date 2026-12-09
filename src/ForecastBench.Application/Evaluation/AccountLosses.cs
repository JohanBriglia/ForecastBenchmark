namespace ForecastBench.Application.Evaluation;

/// <summary>
/// Perte d'un compte sur une année prévue, rendue comparable entre comptes grâce à une échelle propre au compte.
/// C'est l'unité statistique des tests : un compte = une observation appariée.
/// </summary>
public interface IAccountLoss
{
    string Name { get; }

    double Compute(ReadOnlySpan<double> actual, ReadOnlySpan<double> predicted, double scale);
}

/// <summary>Moyenne des |erreur| / échelle du compte (par défaut).</summary>
public sealed class ScaledAbsoluteLoss : IAccountLoss
{
    public string Name => "scaled-absolute";

    public double Compute(ReadOnlySpan<double> actual, ReadOnlySpan<double> predicted, double scale)
    {
        var sum = 0.0;
        for (var period = 0; period < actual.Length; period++)
        {
            sum += Math.Abs(actual[period] - predicted[period]);
        }

        return sum / actual.Length / scale;
    }
}

/// <summary>Racine de la moyenne des erreurs² / échelle du compte : sensible aux mois très ratés.</summary>
public sealed class ScaledSquaredLoss : IAccountLoss
{
    public string Name => "scaled-squared";

    public double Compute(ReadOnlySpan<double> actual, ReadOnlySpan<double> predicted, double scale)
    {
        var sum = 0.0;
        for (var period = 0; period < actual.Length; period++)
        {
            var error = actual[period] - predicted[period];
            sum += error * error;
        }

        return Math.Sqrt(sum / actual.Length) / scale;
    }
}
