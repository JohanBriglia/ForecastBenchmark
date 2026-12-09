using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Infrastructure.Csv;

/// <summary>Adaptateur : un dossier de CSV (un par année) → <see cref="FiscalHistory"/>.</summary>
public sealed class CsvFiscalDataSource(CsvDataSourceOptions options) : IFiscalDataSource
{
    private readonly AmountParser _parser = new(AmountParser.ResolveCulture(options.Culture), options.EmptyCellIsZero);

    public FiscalHistory Load()
    {
        if (!Directory.Exists(options.Directory))
        {
            throw new DataSourceException($"Dossier de données introuvable : {options.Directory}");
        }

        var files = Directory.GetFiles(options.Directory, options.FilePattern)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)
            .ToArray();

        if (files.Length < 2)
        {
            throw new DataSourceException(
                $"Au moins deux années sont nécessaires ; {files.Length} fichier(s) « {options.FilePattern} » trouvé(s) dans {options.Directory}.");
        }

        try
        {
            return new FiscalHistory(files.Select(ReadYear));
        }
        catch (DomainException exception)
        {
            throw new DataSourceException($"Données incohérentes : {exception.Message}", exception);
        }
    }

    private FiscalYear ReadYear(string path)
    {
        var lines = File.ReadAllLines(path);
        var lastNonBlank = Array.FindLastIndex(lines, line => !string.IsNullOrWhiteSpace(line));
        var firstDataLine = options.HasHeader ? 1 : 0;

        var rows = new List<double[]>();
        for (var index = firstDataLine; index <= lastNonBlank; index++)
        {
            rows.Add(ParseRow(path, lines[index], index + 1));
        }

        if (rows.Count == 0)
        {
            throw new DataSourceException($"{path} ne contient aucune ligne de données.");
        }

        try
        {
            return new FiscalYear(Path.GetFileNameWithoutExtension(path), AmountMatrix.FromRows(rows));
        }
        catch (DomainException exception)
        {
            throw new DataSourceException($"{path} : {exception.Message}", exception);
        }
    }

    private double[] ParseRow(string path, string line, int lineNumber)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            throw new DataSourceException(
                $"{path}, ligne {lineNumber} : ligne vide au milieu des données (décalerait les comptes). " +
                "Remplacez-la par des zéros.");
        }

        var cells = line.Split(options.Separator).Skip(options.IgnoredLeadingColumns).ToArray();
        var amounts = new double[cells.Length];
        for (var column = 0; column < cells.Length; column++)
        {
            if (!_parser.TryParse(cells[column], out amounts[column]))
            {
                throw new DataSourceException(
                    $"{path}, ligne {lineNumber}, colonne {column + 1 + options.IgnoredLeadingColumns} : " +
                    $"montant illisible « {cells[column]} » (culture {options.Culture}, séparateur « {options.Separator} »).");
            }
        }

        return amounts;
    }
}
