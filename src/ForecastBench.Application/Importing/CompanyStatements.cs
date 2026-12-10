namespace ForecastBench.Application.Importing;

/// <summary>Les comptes trimestriels d'une entreprise, exercice par exercice.</summary>
public sealed class CompanyStatements
{
    private readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, AccountQuarters>> _byYear;

    public CompanyStatements(
        CompanyProfile company,
        string entityName,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, AccountQuarters>> byYear)
    {
        Company = company;
        EntityName = entityName;
        _byYear = byYear;
    }

    public CompanyProfile Company { get; }

    /// <summary>Raison sociale déclarée à la SEC (permet de vérifier que le CIK est le bon).</summary>
    public string EntityName { get; }

    public IEnumerable<string> Years => _byYear.Keys.Order(StringComparer.Ordinal);

    public AccountQuarters Get(string year, string account) =>
        _byYear.TryGetValue(year, out var accounts) && accounts.TryGetValue(account, out var quarters)
            ? quarters
            : AccountQuarters.Missing;

    public int CompleteAccountCount(string year) =>
        _byYear.TryGetValue(year, out var accounts) ? accounts.Values.Count(a => a.IsComplete) : 0;

    /// <summary>Construit les comptes des exercices compris entre <paramref name="fromYear"/> et <paramref name="toYear"/>.</summary>
    public static CompanyStatements Build(
        CompanyProfile company,
        CompanyFacts facts,
        IReadOnlyList<AccountDefinition> accounts,
        QuarterlyStatementBuilder builder,
        int fromYear,
        int toYear)
    {
        var byYear = new Dictionary<string, IReadOnlyDictionary<string, AccountQuarters>>();
        foreach (var period in FiscalCalendar.Detect(facts))
        {
            var year = int.Parse(period.Label, System.Globalization.CultureInfo.InvariantCulture);
            if (year < fromYear || year > toYear)
            {
                continue;
            }

            byYear[period.Label] = accounts.ToDictionary(a => a.Name, a => builder.Build(facts, a, period));
        }

        return new CompanyStatements(company, facts.EntityName, byYear);
    }
}
