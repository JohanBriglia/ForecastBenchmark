namespace ForecastBench.Domain;

/// <summary>
/// Début d'une année cible déjà connu au moment de prévoir (l'« amorce ») : les <see cref="KnownPeriodCount"/>
/// premières périodes de chaque compte. Seules ces valeurs sont copiées : un prévisionniste ne peut
/// physiquement pas lire les périodes qu'on lui demande de prévoir.
/// </summary>
public sealed class PartialYear
{
    private readonly double[][] _known;

    private PartialYear(int accountCount, int periodCount, int knownPeriodCount, double[][] known)
    {
        AccountCount = accountCount;
        PeriodCount = periodCount;
        KnownPeriodCount = knownPeriodCount;
        _known = known;
    }

    public int AccountCount { get; }

    public int PeriodCount { get; }

    public int KnownPeriodCount { get; }

    public bool IsEmpty => KnownPeriodCount == 0;

    /// <summary>Révèle les <paramref name="knownPeriodCount"/> premières périodes ; il doit rester au moins une période à prévoir.</summary>
    public static PartialYear Reveal(AmountMatrix fullYear, int knownPeriodCount)
    {
        if (knownPeriodCount < 0 || knownPeriodCount >= fullYear.PeriodCount)
        {
            throw new DomainException(
                $"Une amorce doit révéler entre 0 et {fullYear.PeriodCount - 1} périodes (reçu {knownPeriodCount}).");
        }

        var known = Enumerable.Range(0, fullYear.AccountCount)
            .Select(account => fullYear.Account(account)[..knownPeriodCount].ToArray())
            .ToArray();
        return new PartialYear(fullYear.AccountCount, fullYear.PeriodCount, knownPeriodCount, known);
    }

    public static PartialYear Nothing(int accountCount, int periodCount) =>
        new(accountCount, periodCount, 0, Enumerable.Range(0, accountCount).Select(_ => Array.Empty<double>()).ToArray());

    public double Known(int account, int period)
    {
        if (period >= KnownPeriodCount)
        {
            throw new DomainException($"La période {period + 1} n'est pas révélée (amorce de {KnownPeriodCount} période(s)).");
        }

        return _known[account][period];
    }

    public ReadOnlySpan<double> KnownAccount(int account) => _known[account];
}
