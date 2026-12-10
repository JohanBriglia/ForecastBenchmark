using ForecastBench.Adapters.Athena.Scaling;
using ForecastBench.Domain;

namespace ForecastBench.Adapters.Athena.Encoding;

/// <summary>
/// Ce qu'on montre à Athena et comment on relit sa réponse : les vecteurs d'apprentissage (le premier pour Initialize,
/// les suivants pour Learn), la question (amorce) et le décodage de l'Echo en montants.
/// </summary>
public interface IAthenaEncoding
{
    string Name { get; }

    /// <summary>Nombre d'années vues en dessous duquel Athena n'est pas interrogée (la prévision reprend alors l'an dernier).</summary>
    int MinimumTrainingYears { get; }

    FittedEncoding Fit(FiscalHistory training);
}

/// <summary>Encodage appris sur les années d'apprentissage (aucune fuite du futur).</summary>
public abstract class FittedEncoding
{
    public abstract IReadOnlyList<float[]> TrainingVectors { get; }

    public abstract float[] EncodePrompt(PartialYear prompt);

    public abstract AmountMatrix Decode(IReadOnlyList<double> echo);

    /// <summary>Valeurs écrêtées à ±1 depuis la création (apprentissage puis questions).</summary>
    public int ClippedCount { get; protected set; }

    /// <summary>Valeurs encodées depuis la création (apprentissage puis questions).</summary>
    public int EncodedCount { get; protected set; }

    protected float Clip(double raw)
    {
        EncodedCount++;
        if (Math.Abs(raw) > 1)
        {
            ClippedCount++;
        }

        return (float)Math.Clamp(raw, -1, 1);
    }

    protected static void CheckEchoLength(IReadOnlyList<double> echo, int accountCount, int periodCount)
    {
        if (echo.Count != accountCount * periodCount)
        {
            throw new InvalidOperationException(
                $"Athena a renvoyé {echo.Count} valeurs au lieu de {accountCount * periodCount} ({accountCount} comptes × {periodCount} périodes).");
        }
    }
}

/// <summary>
/// Encodage historique : chaque année est montrée en niveaux, normalisés compte par compte (zscore, tanh, max-abs).
/// Avec zscore et tanh, le 0 des mois à prévoir vaut la <em>moyenne historique</em> du compte : quand Athena ne remplit pas
/// une case, la prévision retombe sur cette moyenne (d'où un biais « pessimiste » sur des comptes en croissance).
/// </summary>
public sealed class LevelEncoding(IValueScaler scaler) : IAthenaEncoding
{
    public string Name => scaler.Name;

    public int MinimumTrainingYears => 1;

    public FittedEncoding Fit(FiscalHistory training) => new Fitted(training, scaler.Fit(training));

    private sealed class Fitted : FittedEncoding
    {
        private readonly FittedScaling _scaling;
        private readonly int _accounts;
        private readonly int _periods;

        public Fitted(FiscalHistory training, FittedScaling scaling)
        {
            _scaling = scaling;
            _accounts = training.AccountCount;
            _periods = training.PeriodCount;
            TrainingVectors = training.Years.Select(year => Vector((a, p) => year.Amounts[a, p])).ToArray();
        }

        public override IReadOnlyList<float[]> TrainingVectors { get; }

        public override float[] EncodePrompt(PartialYear prompt) =>
            Vector((a, p) => p < prompt.KnownPeriodCount ? prompt.Known(a, p) : null);

        public override AmountMatrix Decode(IReadOnlyList<double> echo)
        {
            CheckEchoLength(echo, _accounts, _periods);
            return AmountMatrix.Create(_accounts, _periods,
                (a, p) => _scaling.Inverse(a, echo[AthenaVectorLayout.IndexOf(a, p, _periods)]));
        }

        private float[] Vector(Func<int, int, double?> amountAt)
        {
            var vector = new float[_accounts * _periods];
            for (var a = 0; a < _accounts; a++)
            {
                for (var p = 0; p < _periods; p++)
                {
                    if (amountAt(a, p) is { } amount)
                    {
                        vector[AthenaVectorLayout.IndexOf(a, p, _periods)] = Clip(_scaling.ForwardUnclipped(a, amount));
                    }
                }
            }

            return vector;
        }
    }
}

/// <summary>
/// Encodage « écart à l'an dernier » : chaque année d'apprentissage est montrée comme sa variation par rapport à l'année
/// précédente (même compte, même période), divisée par <c>factor</c> × l'écart quadratique moyen de ces variations
/// pour le compte. La question contient l'écart des mois révélés au même mois de la dernière année vue, et des 0 ailleurs.
/// <para>Le 0 signifie donc « comme l'an dernier » : une case qu'Athena ne remplit pas retombe sur la référence naïve
/// (même mois l'an dernier) au lieu de la moyenne historique, et la saisonnalité n'est plus aplatie.</para>
/// Il faut deux années pour obtenir une variation : avec une seule année vue, la prévision reprend l'an dernier.
/// </summary>
public sealed class YearOverYearEncoding(double factor = YearOverYearEncoding.DefaultFactor) : IAthenaEncoding
{
    public const double DefaultFactor = 3;

    public string Name => $"yoy(×{factor}σΔ)";

    public int MinimumTrainingYears => 2;

    public FittedEncoding Fit(FiscalHistory training)
    {
        if (training.Count < MinimumTrainingYears)
        {
            throw new InvalidOperationException("L'encodage yoy demande au moins deux années vues.");
        }

        return new Fitted(training, factor);
    }

    private sealed class Fitted : FittedEncoding
    {
        private readonly AmountMatrix _reference;
        private readonly double[] _scale;
        private readonly int _accounts;
        private readonly int _periods;

        public Fitted(FiscalHistory training, double factor)
        {
            _accounts = training.AccountCount;
            _periods = training.PeriodCount;
            _reference = training.Latest.Amounts;
            _scale = Enumerable.Range(0, _accounts).Select(a => factor * ChangeScale(training, a)).ToArray();

            TrainingVectors = Enumerable.Range(1, training.Count - 1)
                .Select(y => Vector((a, p) => training.Years[y].Amounts[a, p] - training.Years[y - 1].Amounts[a, p]))
                .ToArray();
        }

        public override IReadOnlyList<float[]> TrainingVectors { get; }

        public override float[] EncodePrompt(PartialYear prompt) =>
            Vector((a, p) => p < prompt.KnownPeriodCount ? prompt.Known(a, p) - _reference[a, p] : null);

        public override AmountMatrix Decode(IReadOnlyList<double> echo)
        {
            CheckEchoLength(echo, _accounts, _periods);
            return AmountMatrix.Create(_accounts, _periods,
                (a, p) => _reference[a, p] + _scale[a] * Math.Clamp(echo[AthenaVectorLayout.IndexOf(a, p, _periods)], -1, 1));
        }

        private float[] Vector(Func<int, int, double?> changeAt)
        {
            var vector = new float[_accounts * _periods];
            for (var a = 0; a < _accounts; a++)
            {
                for (var p = 0; p < _periods; p++)
                {
                    if (changeAt(a, p) is { } change)
                    {
                        vector[AthenaVectorLayout.IndexOf(a, p, _periods)] = Clip(change / _scale[a]);
                    }
                }
            }

            return vector;
        }

        /// <summary>
        /// Écart quadratique moyen des variations d'une année sur l'autre ; repli pour un compte qui ne varie jamais :
        /// 5 % de son niveau moyen, ou 1 s'il est toujours nul.
        /// </summary>
        private static double ChangeScale(FiscalHistory training, int account)
        {
            var changes = new List<double>();
            for (var y = 1; y < training.Count; y++)
            {
                for (var p = 0; p < training.PeriodCount; p++)
                {
                    changes.Add(training.Years[y].Amounts[account, p] - training.Years[y - 1].Amounts[account, p]);
                }
            }

            var rms = Math.Sqrt(changes.Average(c => c * c));
            if (rms > 0)
            {
                return rms;
            }

            var level = training.Years.Average(year => year.Amounts.Account(account).ToArray().Average(Math.Abs));
            return level > 0 ? 0.05 * level : 1;
        }
    }
}

/// <summary>Fabrique à partir du paramètre « scaling » de la configuration.</summary>
public static class AthenaEncodings
{
    public const string YearOverYear = "yoy";

    public static IReadOnlyList<string> Names => [.. ValueScalers.Names, YearOverYear];

    public static IAthenaEncoding Create(string name, double? factor)
    {
        if (name.Equals(YearOverYear, StringComparison.OrdinalIgnoreCase))
        {
            return new YearOverYearEncoding(factor ?? YearOverYearEncoding.DefaultFactor);
        }

        if (!ValueScalers.Names.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Normalisation inconnue « {name} ». Valeurs possibles : {string.Join(", ", Names)}.");
        }

        return new LevelEncoding(ValueScalers.Create(name, factor));
    }
}
