using ForecastBench.Application.Importing;

namespace ForecastBench.Tests.Importing;

/// <summary>Fabrique des publications réalistes : ce qu'un 10-Q et un 10-K contiennent pour un exercice.</summary>
internal static class SecFacts
{
    public static readonly DateOnly DefaultFiled = new(2030, 1, 1);

    /// <summary>Coupures d'un exercice calendaire : 31/12 de l'année précédente, puis fins de trimestre.</summary>
    public static DateOnly[] CalendarCuts(int year) =>
    [
        new(year - 1, 12, 31), new(year, 3, 31), new(year, 6, 30), new(year, 9, 30), new(year, 12, 31),
    ];

    public static FiscalPeriod CalendarPeriod(int year) => new(year.ToString("0000"), CalendarCuts(year));

    /// <summary>
    /// Flux publié comme le font les entreprises : trimestres 1 à 3 isolés (compte de résultat), cumuls 6 et 9 mois,
    /// total annuel ; jamais le 4e trimestre seul. <paramref name="discrete"/> = false imite un tableau de flux de trésorerie
    /// (cumuls seulement).
    /// </summary>
    public static IEnumerable<ReportedFact> Flow(DateOnly[] cuts, double[] quarters, bool discrete = true, bool annual = true, DateOnly? filed = null)
    {
        var date = filed ?? DefaultFiled;
        var start = cuts[0].AddDays(1);
        yield return new ReportedFact(start, cuts[1], quarters[0], date);

        for (var quarter = 1; quarter < 3; quarter++)
        {
            if (discrete)
            {
                yield return new ReportedFact(cuts[quarter].AddDays(1), cuts[quarter + 1], quarters[quarter], date);
            }

            yield return new ReportedFact(start, cuts[quarter + 1], quarters.Take(quarter + 1).Sum(), date);
        }

        if (annual)
        {
            yield return new ReportedFact(start, cuts[4], quarters.Sum(), date);
        }
    }

    /// <summary>Soldes de fin de trimestre, plus le solde d'ouverture (publié en comparatif) qui ne doit pas être pris.</summary>
    public static IEnumerable<ReportedFact> Stock(DateOnly[] cuts, double[] balances, DateOnly? filed = null)
    {
        var date = filed ?? DefaultFiled;
        yield return new ReportedFact(null, cuts[0], -1, date);
        for (var quarter = 0; quarter < 4; quarter++)
        {
            yield return new ReportedFact(null, cuts[quarter + 1], balances[quarter], date);
        }
    }

    public static CompanyFacts Company(string name, params (string Concept, IEnumerable<ReportedFact> Facts)[] concepts) =>
        new(name, concepts
            .GroupBy(c => c.Concept)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ReportedFact>)g.SelectMany(c => c.Facts).ToArray()));

    public static CompanyProfile Profile(string id, string size = "grande", string status = "active") =>
        new(id, Math.Abs(id.GetHashCode()) % 100000 + 1, id, size, status);

    /// <summary>Une entreprise calendaire avec un chiffre d'affaires et une trésorerie complets sur les années données.</summary>
    public static CompanyFacts CalendarCompany(string name, IEnumerable<int> years, double level = 100)
    {
        var yearList = years.ToArray();
        return Company(
            name,
            ("Revenues", yearList.SelectMany(y => Flow(CalendarCuts(y), [level + y, level + y + 1, level + y + 2, level + y + 3]))),
            ("Cash", yearList.SelectMany(y => Stock(CalendarCuts(y), [level * 2 + y, level * 2 + y, level * 2 + y, level * 2 + y]))));
    }

    public static readonly IReadOnlyList<AccountDefinition> RevenueAndCash =
    [
        new("CA", ["Revenues"]),
        new("Trésorerie", ["Cash"]),
    ];
}
