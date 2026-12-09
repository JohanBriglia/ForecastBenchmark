using System.Globalization;

namespace ForecastBench.Infrastructure.Csv;

/// <summary>
/// Lit un montant tel qu'exporté par un logiciel comptable :
/// séparateurs de milliers (espaces, espaces insécables), guillemets, négatifs entre parenthèses « (1 234,56) ».
/// </summary>
public sealed class AmountParser(CultureInfo culture, bool emptyIsZero)
{
    private static readonly char[] Spaces = [' ', ' ', ' ', '\t'];

    public static CultureInfo ResolveCulture(string name) =>
        string.IsNullOrWhiteSpace(name) || name.Equals("invariant", StringComparison.OrdinalIgnoreCase)
            ? CultureInfo.InvariantCulture
            : CultureInfo.GetCultureInfo(name);

    public bool TryParse(string raw, out double amount)
    {
        var text = Normalize(raw);
        if (text.Length == 0)
        {
            amount = 0;
            return emptyIsZero;
        }

        var negative = text.StartsWith('(') && text.EndsWith(')');
        if (negative)
        {
            text = text[1..^1];
        }

        if (!double.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, culture, out amount))
        {
            return false;
        }

        amount = negative ? -amount : amount;
        return double.IsFinite(amount);
    }

    private static string Normalize(string raw)
    {
        var text = raw.Trim().Trim('"');
        foreach (var space in Spaces)
        {
            text = text.Replace(space.ToString(), string.Empty, StringComparison.Ordinal);
        }

        return text;
    }
}
