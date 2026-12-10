using ForecastBench.Application.Importing.Monthly;

namespace ForecastBench.Cli.Commands;

/// <summary>Bilan d'un import du Trésor : lignes par exercice et par table, jeux écrits, éléments écartés.</summary>
public static class TreasurySummaryPrinter
{
    public static void Print(MonthlyImportSummary summary, TextWriter output)
    {
        if (summary.Coverage.Count > 0)
        {
            var years = summary.Coverage.SelectMany(c => c.LinesByYear.Keys).Distinct().Order().ToArray();
            output.WriteLine("Lignes publiées par exercice (* = exercice incomplet, moins de 12 mois) :");
            output.WriteLine($"  {"",-10}{string.Concat(years.Select(y => $"{y,7}"))}");
            foreach (var coverage in summary.Coverage)
            {
                var cells = years.Select(y => coverage.LinesByYear.TryGetValue(y, out var lines)
                    ? $"{lines,6}{(coverage.CompleteYears.Contains(y) ? " " : "*")}"
                    : $"{"",7}");
                output.WriteLine($"  {coverage.Table,-10}{string.Concat(cells)}");
            }
        }

        output.WriteLine();
        output.WriteLine($"Jeux écrits ({summary.Datasets.Count}) :");
        foreach (var dataset in summary.Datasets)
        {
            output.WriteLine($"  {Path.GetRelativePath(Environment.CurrentDirectory, dataset.Location),-40} {dataset.YearCount,2} exercices · {dataset.RowCount,4} lignes · {dataset.Description}");
        }

        Section(output, "Tables non récupérées :", summary.Failures, "✗");
        Section(output, "Écarté :", summary.Notes, "-");
    }

    private static void Section(TextWriter output, string title, IReadOnlyList<string> lines, string bullet)
    {
        if (lines.Count == 0)
        {
            return;
        }

        output.WriteLine();
        output.WriteLine(title);
        foreach (var line in lines)
        {
            output.WriteLine($"  {bullet} {line}");
        }
    }
}
