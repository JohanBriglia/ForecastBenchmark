namespace ForecastBench.Application.Statistics;

/// <summary>
/// Correction des p-values quand une même question est testée plusieurs fois
/// (ex. « le modèle bat-il la référence ? » à chaque étape du walk-forward).
/// </summary>
public interface IMultipleTestingCorrection
{
    string Name { get; }

    IReadOnlyList<double> Adjust(IReadOnlyList<double> pValues);
}

public sealed class NoCorrection : IMultipleTestingCorrection
{
    public string Name => "none";

    public IReadOnlyList<double> Adjust(IReadOnlyList<double> pValues) => pValues.ToArray();
}

/// <summary>Holm–Bonferroni : contrôle le risque de tout faux positif (FWER), plus puissant que Bonferroni.</summary>
public sealed class HolmCorrection : IMultipleTestingCorrection
{
    public string Name => "holm";

    public IReadOnlyList<double> Adjust(IReadOnlyList<double> pValues)
    {
        var count = pValues.Count;
        var order = Enumerable.Range(0, count).OrderBy(i => pValues[i]).ToArray();
        var adjusted = new double[count];
        var runningMax = 0.0;
        for (var rank = 0; rank < count; rank++)
        {
            runningMax = Math.Max(runningMax, (count - rank) * pValues[order[rank]]);
            adjusted[order[rank]] = Math.Min(1, runningMax);
        }

        return adjusted;
    }
}

/// <summary>Benjamini–Hochberg : contrôle la proportion de fausses découvertes (FDR), moins conservateur.</summary>
public sealed class BenjaminiHochbergCorrection : IMultipleTestingCorrection
{
    public string Name => "benjamini-hochberg";

    public IReadOnlyList<double> Adjust(IReadOnlyList<double> pValues)
    {
        var count = pValues.Count;
        var order = Enumerable.Range(0, count).OrderBy(i => pValues[i]).ToArray();
        var adjusted = new double[count];
        var runningMin = 1.0;
        for (var rank = count - 1; rank >= 0; rank--)
        {
            runningMin = Math.Min(runningMin, count * pValues[order[rank]] / (rank + 1));
            adjusted[order[rank]] = runningMin;
        }

        return adjusted;
    }
}
