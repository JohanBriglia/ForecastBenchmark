using ForecastBench.Adapters.Athena.Scaling;
using ForecastBench.Domain;

namespace ForecastBench.Adapters.Athena;

/// <summary>
/// Format d'échange avec Athena : un float[] où les lignes (comptes) sont concaténées,
/// soit l'index <c>compte × nbPériodes + période</c>, toujours dans le même ordre.
/// </summary>
public static class AthenaVectorLayout
{
    public static int IndexOf(int account, int period, int periodCount) => account * periodCount + period;

    /// <summary>Encode une année complète. <paramref name="clippedCount"/> compte les valeurs écrêtées à ±1.</summary>
    public static float[] Encode(AmountMatrix amounts, FittedScaling scaling, ref int clippedCount)
    {
        var vector = new float[amounts.AccountCount * amounts.PeriodCount];
        for (var account = 0; account < amounts.AccountCount; account++)
        {
            for (var period = 0; period < amounts.PeriodCount; period++)
            {
                vector[IndexOf(account, period, amounts.PeriodCount)] =
                    EncodeValue(scaling, account, amounts[account, period], ref clippedCount);
            }
        }

        return vector;
    }

    /// <summary>Encode la question : mois révélés normalisés, mois à prévoir à 0.</summary>
    public static float[] EncodePrompt(PartialYear prompt, FittedScaling scaling, ref int clippedCount)
    {
        var vector = new float[prompt.AccountCount * prompt.PeriodCount];
        for (var account = 0; account < prompt.AccountCount; account++)
        {
            for (var period = 0; period < prompt.KnownPeriodCount; period++)
            {
                vector[IndexOf(account, period, prompt.PeriodCount)] =
                    EncodeValue(scaling, account, prompt.Known(account, period), ref clippedCount);
            }
        }

        return vector;
    }

    /// <summary>Reconvertit l'Echo d'Athena en montants.</summary>
    public static AmountMatrix Decode(IReadOnlyList<double> echo, int accountCount, int periodCount, FittedScaling scaling)
    {
        if (echo.Count != accountCount * periodCount)
        {
            throw new InvalidOperationException(
                $"Athena a renvoyé {echo.Count} valeurs au lieu de {accountCount * periodCount} ({accountCount} comptes × {periodCount} périodes).");
        }

        return AmountMatrix.Create(accountCount, periodCount,
            (account, period) => scaling.Inverse(account, echo[IndexOf(account, period, periodCount)]));
    }

    private static float EncodeValue(FittedScaling scaling, int account, double amount, ref int clippedCount)
    {
        var raw = scaling.ForwardUnclipped(account, amount);
        if (Math.Abs(raw) > 1)
        {
            clippedCount++;
        }

        return (float)Math.Clamp(raw, -1, 1);
    }
}
