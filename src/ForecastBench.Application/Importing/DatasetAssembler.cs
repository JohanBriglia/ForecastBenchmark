using System.Globalization;
using ForecastBench.Domain;

namespace ForecastBench.Application.Importing;

/// <summary>Une ligne du jeu produit : un compte d'une entreprise, présent et complet sur toutes les années du jeu.</summary>
/// <param name="Concepts">Concepts effectivement utilisés au fil des années (un changement d'étiquette est normal).</param>
public sealed record DatasetRow(CompanyProfile Company, string Account, IReadOnlyList<string> Concepts)
{
    public string Label => $"{Company.Id} · {Account}";
}

/// <summary>Un jeu prêt pour le banc d'essai : mêmes lignes, dans le même ordre, pour chaque exercice.</summary>
/// <param name="RelativePath">Emplacement relatif au dossier de sortie, ex. « fenetres/toutes-2014-2019 ».</param>
public sealed record AssembledDataset(
    string RelativePath,
    string Description,
    IReadOnlyList<DatasetRow> Rows,
    IReadOnlyList<FiscalYear> Years);

/// <summary>Résultat d'un assemblage : le jeu (s'il est utilisable) et ce qui a été écarté, avec la raison.</summary>
public sealed record AssemblyResult(AssembledDataset? Dataset, IReadOnlyList<string> Notes);

/// <summary>
/// Fenêtre d'années commune à plusieurs entreprises. Une entreprise n'y entre que si elle a des comptes complets
/// sur <em>toute</em> la fenêtre : choisir une fenêtre qui se termine avant une faillite permet d'y garder l'entreprise.
/// Listes vides = pas de filtre ; « * » dans <see cref="Companies"/> = toutes.
/// </summary>
public sealed record WindowSpec(
    string Name,
    int FromYear,
    int ToYear,
    IReadOnlyList<string> Companies,
    IReadOnlyList<string> Statuses,
    IReadOnlyList<string> Sizes,
    IReadOnlyList<string> Accounts)
{
    public bool Includes(CompanyProfile company) =>
        (Companies.Count == 0 || Companies.Contains("*") || Companies.Contains(company.Id, StringComparer.OrdinalIgnoreCase))
        && (Statuses.Count == 0 || Statuses.Contains(company.Status, StringComparer.OrdinalIgnoreCase))
        && (Sizes.Count == 0 || Sizes.Contains(company.Size, StringComparer.OrdinalIgnoreCase));
}

/// <summary>Transforme des comptes trimestriels d'entreprises en jeux au format du banc d'essai.</summary>
public static class DatasetAssembler
{
    public const string WindowsFolder = "fenetres";
    public const string CompaniesFolder = "entreprises";

    public static AssemblyResult Window(
        WindowSpec spec, IReadOnlyList<CompanyStatements> companies, IReadOnlyList<AccountDefinition> accounts)
    {
        var notes = new List<string>();
        var years = YearRange(spec.FromYear, spec.ToYear);
        var selectedAccounts = spec.Accounts.Count == 0
            ? accounts
            : accounts.Where(a => spec.Accounts.Contains(a.Name, StringComparer.OrdinalIgnoreCase)).ToArray();

        var rows = new List<(DatasetRow Row, CompanyStatements Source)>();
        foreach (var company in companies.Where(c => spec.Includes(c.Company)))
        {
            var companyRows = CompleteRows(company, selectedAccounts, years).ToArray();
            if (companyRows.Length == 0)
            {
                notes.Add($"{spec.Name} : {company.Company.Id} écartée ({ExplainGap(company, years)}).");
            }

            rows.AddRange(companyRows.Select(r => (r, company)));
        }

        var description = $"{spec.FromYear}–{spec.ToYear}, {rows.Select(r => r.Row.Company.Id).Distinct().Count()} entreprise(s)";
        return Finish(Path.Combine(WindowsFolder, spec.Name), description, years, rows, notes);
    }

    /// <summary>
    /// Jeu d'une seule entreprise : la plus longue suite d'exercices consécutifs (dans les bornes) sur laquelle
    /// au moins <paramref name="minAccounts"/> comptes sont complets ; à longueur égale, celle qui garde le plus de comptes.
    /// </summary>
    public static AssemblyResult Company(
        CompanyStatements company, IReadOnlyList<AccountDefinition> accounts, int minAccounts, int fromYear, int toYear)
    {
        var all = YearRange(fromYear, toYear);
        for (var length = all.Count; length >= 2; length--)
        {
            var candidates = Enumerable.Range(0, all.Count - length + 1)
                .Select(start => all.Skip(start).Take(length).ToArray())
                .Select(years => (Years: years, Rows: CompleteRows(company, accounts, years).ToArray()))
                .Where(c => c.Rows.Length >= minAccounts)
                .ToArray();

            if (candidates.Length > 0)
            {
                var best = candidates.MaxBy(c => c.Rows.Length);
                var description = $"{company.Company.Name}, {best.Years[0]}–{best.Years[^1]}";
                return Finish(
                    Path.Combine(CompaniesFolder, company.Company.Id), description, best.Years,
                    best.Rows.Select(r => (r, company)).ToList(), []);
            }
        }

        return new AssemblyResult(null, [$"{company.Company.Id} : moins de 2 exercices consécutifs avec au moins {minAccounts} comptes complets."]);
    }

    private static IEnumerable<DatasetRow> CompleteRows(
        CompanyStatements company, IReadOnlyList<AccountDefinition> accounts, IReadOnlyList<string> years)
    {
        foreach (var account in accounts)
        {
            var quarters = years.Select(y => company.Get(y, account.Name)).ToArray();
            if (quarters.All(q => q.IsComplete))
            {
                yield return new DatasetRow(company.Company, account.Name, quarters.Select(q => q.Concept!).Distinct().ToArray());
            }
        }
    }

    private static AssemblyResult Finish(
        string relativePath,
        string description,
        IReadOnlyList<string> years,
        IReadOnlyList<(DatasetRow Row, CompanyStatements Source)> rows,
        List<string> notes)
    {
        if (rows.Count == 0)
        {
            notes.Add($"{relativePath} : aucun compte complet, jeu non écrit.");
            return new AssemblyResult(null, notes);
        }

        var fiscalYears = years
            .Select(year => new FiscalYear(
                $"FY{year}",
                AmountMatrix.FromRows(rows.Select(r => r.Source.Get(year, r.Row.Account).Values.Select(v => v!.Value)))))
            .ToArray();

        return new AssemblyResult(new AssembledDataset(relativePath, description, rows.Select(r => r.Row).ToArray(), fiscalYears), notes);
    }

    private static string ExplainGap(CompanyStatements company, IReadOnlyList<string> years)
    {
        var known = company.Years.ToHashSet();
        var absent = years.Where(y => !known.Contains(y)).ToArray();
        return absent.Length > 0
            ? $"exercice(s) absent(s) : {Compact(absent)}"
            : "aucun compte complet sur toute la fenêtre";
    }

    private static string Compact(IReadOnlyList<string> years) =>
        years.Count <= 3 ? string.Join(", ", years) : $"{years[0]}…{years[^1]} ({years.Count})";

    private static IReadOnlyList<string> YearRange(int fromYear, int toYear) =>
        Enumerable.Range(fromYear, Math.Max(0, toYear - fromYear + 1))
            .Select(y => y.ToString("0000", CultureInfo.InvariantCulture))
            .ToArray();
}
