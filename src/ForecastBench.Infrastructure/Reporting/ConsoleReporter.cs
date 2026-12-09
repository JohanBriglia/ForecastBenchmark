using ForecastBench.Application.Ports;
using ForecastBench.Application.Reporting;

namespace ForecastBench.Infrastructure.Reporting;

/// <summary>Résumé lisible dans le terminal.</summary>
public sealed class ConsoleReporter(TextWriter output) : IExperimentReporter
{
    public void Publish(ExperimentReport report)
    {
        output.WriteLine();
        output.WriteLine("=== ForecastBench — validation walk-forward ===");
        output.WriteLine($"Données   : {ReportTables.DatasetLine(report)}");
        output.WriteLine($"Protocole : {ReportTables.ProtocolLine(report)}");

        foreach (var table in ReportTables.All(report))
        {
            Render(table);
        }
    }

    private void Render(Table table)
    {
        output.WriteLine();
        output.WriteLine(table.Title);
        if (table.Note is not null)
        {
            output.WriteLine($"   {table.Note}");
        }

        var widths = table.Headers
            .Select((header, column) => table.Rows.Select(row => row[column].Length).Prepend(header.Length).Max())
            .ToArray();

        WriteRow(table.Headers, widths, table);
        output.WriteLine("  " + string.Join("  ", widths.Select(w => new string('-', w))));
        foreach (var row in table.Rows)
        {
            WriteRow(row, widths, table);
        }
    }

    private void WriteRow(IReadOnlyList<string> cells, int[] widths, Table table)
    {
        var padded = cells.Select((cell, column) =>
            column < table.LeftAlignedColumns || (table.LastColumnLeftAligned && column == cells.Count - 1)
                ? cell.PadRight(widths[column])
                : cell.PadLeft(widths[column]));
        output.WriteLine("  " + string.Join("  ", padded).TrimEnd());
    }
}
