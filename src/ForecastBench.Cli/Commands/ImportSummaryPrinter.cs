using System.Globalization;
using ForecastBench.Application.Importing;

namespace ForecastBench.Cli.Commands;

/// <summary>
/// Bilan d'un import, lisible dans un terminal : identité des entreprises (pour repérer un CIK erroné),
/// carte de couverture entreprise × exercice (pour choisir ses fenêtres), jeux écrits, éléments écartés.
/// </summary>
public static class ImportSummaryPrinter
{
    private const char Full = '█';
    private const char Partial = '▒';
    private const char Empty = '·';

    public static void Print(ImportSummary summary, int minAccounts, TextWriter output)
    {
        PrintIdentities(summary, output);
        PrintCoverage(summary, minAccounts, output);
        PrintDatasets(summary, output);

        if (summary.Failures.Count > 0)
        {
            output.WriteLine();
            output.WriteLine("Entreprises non récupérées :");
            foreach (var failure in summary.Failures)
            {
                output.WriteLine($"  ✗ {failure}");
            }
        }

        if (summary.Notes.Count > 0)
        {
            output.WriteLine();
            output.WriteLine("Écarté :");
            foreach (var note in summary.Notes)
            {
                output.WriteLine($"  - {note}");
            }
        }
    }

    private static void PrintIdentities(ImportSummary summary, TextWriter output)
    {
        output.WriteLine("Entreprises récupérées (raison sociale déclarée à la SEC) :");
        foreach (var statements in summary.Statements)
        {
            var company = statements.Company;
            var warning = NamesMatch(company.Name, statements.EntityName)
                ? ""
                : "   ⚠ nom différent : vérifiez le CIK (normal après une faillite ou un changement de nom)";
            output.WriteLine($"  {company.Id,-6} CIK {company.Cik,-8} {statements.EntityName}{warning}");
        }
    }

    private static void PrintCoverage(ImportSummary summary, int minAccounts, TextWriter output)
    {
        var years = summary.Statements
            .SelectMany(s => s.Years.Where(y => s.CompleteAccountCount(y) > 0))
            .Select(y => int.Parse(y, CultureInfo.InvariantCulture))
            .ToArray();
        if (years.Length == 0)
        {
            return;
        }

        var first = years.Min();
        var last = years.Max();
        output.WriteLine();
        output.WriteLine($"Couverture : {Full} ≥ {minAccounts} comptes complets   {Partial} moins   {Empty} exercice sans trimestre complet   (vide) absent");
        output.WriteLine($"{"",-26}{string.Concat(Enumerable.Range(first, last - first + 1).Select(y => (y % 100).ToString("00", CultureInfo.InvariantCulture) + " "))}");
        foreach (var statements in summary.Statements)
        {
            var known = statements.Years.ToHashSet();
            var cells = Enumerable.Range(first, last - first + 1).Select(year =>
            {
                var label = year.ToString("0000", CultureInfo.InvariantCulture);
                var complete = statements.CompleteAccountCount(label);
                var symbol = !known.Contains(label) ? ' ' : complete >= minAccounts ? Full : complete > 0 ? Partial : Empty;
                return new string(symbol, 2) + " ";
            });
            var company = statements.Company;
            output.WriteLine($"  {company.Id,-6} {Truncate(company.Size, 7),-7} {Truncate(company.Status, 9),-9}{string.Concat(cells)}");
        }
    }

    private static void PrintDatasets(ImportSummary summary, TextWriter output)
    {
        output.WriteLine();
        output.WriteLine($"Jeux écrits ({summary.Datasets.Count}) :");
        foreach (var dataset in summary.Datasets)
        {
            output.WriteLine(
                $"  {Path.GetRelativePath(Environment.CurrentDirectory, dataset.Location),-44} {dataset.YearCount,2} exercices · {dataset.RowCount,4} lignes · {dataset.CompanyCount,2} entreprise(s) · {dataset.Description}");
        }
    }

    private static bool NamesMatch(string configured, string declared)
    {
        static IEnumerable<string> Words(string name) =>
            name.ToUpperInvariant().Split([' ', ',', '.', '&', '-', '/', '\''], StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length >= 3 && w is not ("INC" or "CORP" or "THE" or "CO" or "COMPANY" or "HOLDINGS" or "GROUP"));

        return Words(configured).Intersect(Words(declared)).Any();
    }

    private static string Truncate(string text, int length) => text.Length <= length ? text : text[..length];
}
