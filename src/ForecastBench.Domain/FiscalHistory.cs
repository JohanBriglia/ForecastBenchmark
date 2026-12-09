namespace ForecastBench.Domain;

/// <summary>
/// Suite chronologique d'années fiscales de même forme : le compte de la ligne i
/// est le même compte pour toutes les années.
/// </summary>
public sealed class FiscalHistory
{
    private readonly FiscalYear[] _years;

    public FiscalHistory(IEnumerable<FiscalYear> years)
    {
        ArgumentNullException.ThrowIfNull(years);
        _years = years.ToArray();

        if (_years.Length == 0)
        {
            throw new DomainException("Un historique fiscal doit contenir au moins une année.");
        }

        EnsureAllYearsShareTheSameShape();
        EnsureLabelsAreUnique();
    }

    public IReadOnlyList<FiscalYear> Years => _years;

    public int Count => _years.Length;

    public int AccountCount => _years[0].Amounts.AccountCount;

    public int PeriodCount => _years[0].Amounts.PeriodCount;

    public FiscalYear Latest => _years[^1];

    /// <summary>Les <paramref name="count"/> premières années : c'est tout ce qu'un prévisionniste a le droit de voir.</summary>
    public FiscalHistory TakeFirst(int count)
    {
        if (count < 1 || count > Count)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, $"Doit être compris entre 1 et {Count}.");
        }

        return new FiscalHistory(_years.Take(count));
    }

    private void EnsureAllYearsShareTheSameShape()
    {
        var reference = _years[0];
        foreach (var year in _years.Skip(1))
        {
            if (!year.Amounts.HasSameShapeAs(reference.Amounts))
            {
                throw new DomainException(
                    $"L'année {year.Label} ({year.Amounts.AccountCount} comptes × {year.Amounts.PeriodCount} périodes) " +
                    $"n'a pas la même forme que {reference.Label} " +
                    $"({reference.Amounts.AccountCount} × {reference.Amounts.PeriodCount}).");
            }
        }
    }

    private void EnsureLabelsAreUnique()
    {
        var duplicate = _years.GroupBy(y => y.Label).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new DomainException($"Libellé d'année en double : {duplicate.Key}.");
        }
    }
}
