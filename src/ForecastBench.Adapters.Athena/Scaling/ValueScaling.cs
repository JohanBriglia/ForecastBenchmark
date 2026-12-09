using ForecastBench.Domain;

namespace ForecastBench.Adapters.Athena.Scaling;

/// <summary>
/// Stratégie de passage des montants à l'intervalle [-1 ; 1] exigé par Athena, et retour.
/// Les paramètres sont appris compte par compte sur les seules années d'apprentissage (aucune fuite du futur).
/// </summary>
public interface IValueScaler
{
    string Name { get; }

    FittedScaling Fit(FiscalHistory training);
}

/// <summary>Normalisation apprise, prête à encoder (montant → [-1 ; 1]) et décoder (sortie d'Athena → montant).</summary>
public abstract class FittedScaling
{
    /// <summary>Valeur avant écrêtage : au-delà de ±1, elle sera écrêtée par <see cref="Forward"/>.</summary>
    public abstract double ForwardUnclipped(int account, double amount);

    public abstract double Inverse(int account, double scaled);

    public double Forward(int account, double amount) => Math.Clamp(ForwardUnclipped(account, amount), -1, 1);
}

/// <summary>Moyenne, écart-type et maximum absolu de chaque compte sur les années d'apprentissage.</summary>
internal sealed record AccountStatistics(double[] Mean, double[] StandardDeviation, double[] MaxAbsolute)
{
    public static AccountStatistics Of(FiscalHistory training)
    {
        var accounts = training.AccountCount;
        var mean = new double[accounts];
        var deviation = new double[accounts];
        var maxAbsolute = new double[accounts];
        for (var account = 0; account < accounts; account++)
        {
            var values = training.Years.SelectMany(year => year.Amounts.Account(account).ToArray()).ToArray();
            mean[account] = values.Average();
            var m = mean[account];
            deviation[account] = Math.Sqrt(values.Average(v => (v - m) * (v - m)));
            maxAbsolute[account] = values.Max(Math.Abs);
        }

        return new AccountStatistics(mean, deviation, maxAbsolute);
    }

    /// <summary>Écart-type utilisable : un compte constant reçoit une échelle de repli (|moyenne| ou 1).</summary>
    public double SafeDeviation(int account) =>
        StandardDeviation[account] > 0 ? StandardDeviation[account]
        : Math.Abs(Mean[account]) > 0 ? Math.Abs(Mean[account])
        : 1;
}

/// <summary>
/// Centrée-réduite par compte, puis divisée par <c>factor</c> : ±factor écarts-types ↦ ±1, au-delà écrêté.
/// Un 0 en entrée d'Athena correspond ici à la moyenne du compte.
/// </summary>
public sealed class ZScoreScaler(double factor = ZScoreScaler.DefaultFactor) : IValueScaler
{
    public const double DefaultFactor = 3;

    public string Name => $"zscore(×{factor}σ)";

    public FittedScaling Fit(FiscalHistory training) => new Fitted(AccountStatistics.Of(training), factor);

    private sealed class Fitted(AccountStatistics statistics, double factor) : FittedScaling
    {
        public override double ForwardUnclipped(int account, double amount) =>
            (amount - statistics.Mean[account]) / (factor * statistics.SafeDeviation(account));

        public override double Inverse(int account, double scaled) =>
            statistics.Mean[account] + factor * statistics.SafeDeviation(account) * Math.Clamp(scaled, -1, 1);
    }
}

/// <summary>
/// Centrée-réduite puis compressée par tanh : jamais d'écrêtage brutal, mais les valeurs extrêmes sont tassées
/// (et amplifiées au décodage). Un 0 en entrée correspond à la moyenne du compte.
/// </summary>
public sealed class TanhScaler(double factor = TanhScaler.DefaultFactor) : IValueScaler
{
    public const double DefaultFactor = 2;
    private const double MaxDecodable = 0.999;

    public string Name => $"tanh(z/{factor})";

    public FittedScaling Fit(FiscalHistory training) => new Fitted(AccountStatistics.Of(training), factor);

    private sealed class Fitted(AccountStatistics statistics, double factor) : FittedScaling
    {
        public override double ForwardUnclipped(int account, double amount) =>
            Math.Tanh((amount - statistics.Mean[account]) / (factor * statistics.SafeDeviation(account)));

        public override double Inverse(int account, double scaled) =>
            statistics.Mean[account] + factor * statistics.SafeDeviation(account) * Math.Atanh(Math.Clamp(scaled, -MaxDecodable, MaxDecodable));
    }
}

/// <summary>
/// Division par le maximum absolu du compte × <c>factor</c> (marge pour les années plus fortes) : non centrée,
/// un 0 en entrée d'Athena est un vrai montant nul.
/// </summary>
public sealed class MaxAbsScaler(double factor = MaxAbsScaler.DefaultFactor) : IValueScaler
{
    public const double DefaultFactor = 1.2;

    public string Name => $"max-abs(×{factor})";

    public FittedScaling Fit(FiscalHistory training) => new Fitted(AccountStatistics.Of(training), factor);

    private sealed class Fitted(AccountStatistics statistics, double factor) : FittedScaling
    {
        private double Scale(int account) =>
            statistics.MaxAbsolute[account] > 0 ? factor * statistics.MaxAbsolute[account] : 1;

        public override double ForwardUnclipped(int account, double amount) => amount / Scale(account);

        public override double Inverse(int account, double scaled) => Scale(account) * Math.Clamp(scaled, -1, 1);
    }
}

/// <summary>Fabrique à partir du nom utilisé dans la configuration.</summary>
public static class ValueScalers
{
    public static readonly IReadOnlyList<string> Names = ["zscore", "tanh", "max-abs"];

    public static IValueScaler Create(string name, double? factor) => name.ToLowerInvariant() switch
    {
        "zscore" => new ZScoreScaler(factor ?? ZScoreScaler.DefaultFactor),
        "tanh" => new TanhScaler(factor ?? TanhScaler.DefaultFactor),
        "max-abs" => new MaxAbsScaler(factor ?? MaxAbsScaler.DefaultFactor),
        _ => throw new ArgumentException($"Normalisation inconnue « {name} ». Valeurs possibles : {string.Join(", ", Names)}."),
    };
}
