namespace ForecastBench.Domain;

/// <summary>
/// Matrice immuable de montants : une ligne par compte (anonyme), une colonne par période fiscale.
/// Sert aussi bien pour les montants réels d'une année que pour une prévision.
/// </summary>
public sealed class AmountMatrix
{
    private readonly double[][] _rows;

    private AmountMatrix(double[][] rows)
    {
        if (rows.Length == 0)
        {
            throw new DomainException("Une matrice de montants doit contenir au moins un compte.");
        }

        PeriodCount = rows[0].Length;
        if (PeriodCount == 0)
        {
            throw new DomainException("Une matrice de montants doit contenir au moins une période.");
        }

        for (var account = 0; account < rows.Length; account++)
        {
            EnsureRowIsValid(rows[account], account);
        }

        _rows = rows;
    }

    public int AccountCount => _rows.Length;

    public int PeriodCount { get; }

    public double this[int account, int period] => _rows[account][period];

    public static AmountMatrix FromRows(IEnumerable<IEnumerable<double>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return new AmountMatrix(rows.Select(row => row.ToArray()).ToArray());
    }

    public static AmountMatrix Create(int accountCount, int periodCount, Func<int, int, double> valueAt)
    {
        ArgumentNullException.ThrowIfNull(valueAt);
        var rows = new double[accountCount][];
        for (var account = 0; account < accountCount; account++)
        {
            rows[account] = new double[periodCount];
            for (var period = 0; period < periodCount; period++)
            {
                rows[account][period] = valueAt(account, period);
            }
        }

        return new AmountMatrix(rows);
    }

    public ReadOnlySpan<double> Account(int account) => _rows[account];

    /// <summary>Les périodes à partir de <paramref name="firstPeriod"/> (ex. les mois restant à prévoir).</summary>
    public AmountMatrix SlicePeriods(int firstPeriod)
    {
        if (firstPeriod < 0 || firstPeriod >= PeriodCount)
        {
            throw new ArgumentOutOfRangeException(nameof(firstPeriod), firstPeriod, $"Doit être compris entre 0 et {PeriodCount - 1}.");
        }

        return firstPeriod == 0 ? this : new AmountMatrix(_rows.Select(row => row[firstPeriod..]).ToArray());
    }

    public bool HasSameShapeAs(AmountMatrix other) =>
        other.AccountCount == AccountCount && other.PeriodCount == PeriodCount;

    private void EnsureRowIsValid(double[] row, int account)
    {
        if (row.Length != PeriodCount)
        {
            throw new DomainException(
                $"Le compte de la ligne {account + 1} a {row.Length} périodes au lieu de {PeriodCount}.");
        }

        for (var period = 0; period < row.Length; period++)
        {
            if (!double.IsFinite(row[period]))
            {
                throw new DomainException(
                    $"Montant non fini (NaN/infini) au compte {account + 1}, période {period + 1}.");
            }
        }
    }
}
