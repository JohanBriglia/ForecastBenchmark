using System.Globalization;
using System.Text;
using ForecastBench.Application.Importing;

namespace ForecastBench.Infrastructure.Csv;

/// <summary>
/// Écrit un jeu au format lu par <see cref="CsvFiscalDataSource"/> : un fichier FY&lt;année&gt;.csv par exercice,
/// une ligne d'en-tête, puis une ligne par compte (libellé en première colonne, puis une colonne par période).
/// À côté : comptes.tsv (d'où vient chaque ligne) et LISEZMOI.txt. Ces deux fichiers ne correspondent pas au motif « FY*.csv ».
/// </summary>
public sealed class CsvDatasetWriter(string rootDirectory, char separator = ';', CultureInfo? culture = null) : IDatasetWriter
{
    public const string YearFilePattern = "FY*.csv";
    public const string ManifestFileName = "comptes.tsv";

    private readonly CultureInfo _culture = culture ?? CultureInfo.InvariantCulture;

    public string Write(AssembledDataset dataset)
    {
        var directory = Path.GetFullPath(Path.Combine(rootDirectory, dataset.RelativePath));
        Directory.CreateDirectory(directory);

        // Un import précédent avec une autre fenêtre a pu laisser d'autres années : elles fausseraient l'expérience.
        foreach (var stale in Directory.GetFiles(directory, YearFilePattern))
        {
            File.Delete(stale);
        }

        var periodCount = dataset.Years[0].Amounts.PeriodCount;
        var prefix = PeriodPrefix(periodCount);
        var header = string.Join(separator, new[] { "compte" }.Concat(Enumerable.Range(1, periodCount).Select(p => $"{prefix}{p}")));
        foreach (var year in dataset.Years)
        {
            var lines = new List<string> { header };
            for (var row = 0; row < dataset.Rows.Count; row++)
            {
                var cells = new List<string> { Clean(dataset.Rows[row].Label) };
                for (var period = 0; period < periodCount; period++)
                {
                    cells.Add(Format(year.Amounts[row, period]));
                }

                lines.Add(string.Join(separator, cells));
            }

            File.WriteAllLines(Path.Combine(directory, $"{year.Label}.csv"), lines, Encoding.UTF8);
        }

        WriteManifest(directory, dataset);
        WriteReadme(directory, dataset);
        return directory;
    }

    /// <summary>T1..T4 pour des trimestres, M1..M12 pour des mois, P1..Pn sinon.</summary>
    private static string PeriodPrefix(int periodCount) => periodCount switch { 4 => "T", 12 => "M", _ => "P" };

    private static string PeriodText(int periodCount) => periodCount switch
    {
        4 => "colonnes T1..T4 = trimestres de l'exercice",
        12 => "colonnes M1..M12 = mois de l'exercice",
        _ => $"colonnes P1..P{periodCount} = périodes de l'exercice",
    };

    private string Format(double value) =>
        value == Math.Floor(value) && Math.Abs(value) < 1e15
            ? value.ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.####", _culture);

    private string Clean(string label) => label.Replace(separator, ',').Replace('\n', ' ').Replace('\r', ' ');

    private static void WriteManifest(string directory, AssembledDataset dataset)
    {
        var lines = new List<string> { "ligne\tlibelle\tentreprise\tcik\tnom\ttaille\tstatut\tcompte\tconcepts\tnote" };
        lines.AddRange(dataset.Rows.Select((row, index) => string.Join('\t',
            (index + 1).ToString(CultureInfo.InvariantCulture),
            row.Label,
            row.Company.Id,
            row.Company.Cik.ToString(CultureInfo.InvariantCulture),
            row.Company.Name,
            row.Company.Size,
            row.Company.Status,
            row.Account,
            string.Join(" > ", row.Concepts),
            row.Company.Note)));
        File.WriteAllLines(Path.Combine(directory, ManifestFileName), lines, Encoding.UTF8);
    }

    private static void WriteReadme(string directory, AssembledDataset dataset)
    {
        var companies = dataset.Rows.GroupBy(r => r.Company)
            .Select(g => $"  {g.Key.Id,-6} {g.Key.Name}{(g.Key.Size.Length + g.Key.Status.Length > 0 ? $" ({g.Key.Size}, {g.Key.Status})" : "")} : {g.Count()} ligne(s)");
        var text = $"""
            Jeu généré par « forecastbench import-sec » le {DateTime.Now:yyyy-MM-dd HH:mm}.
            {dataset.Description}
            Exercices : {dataset.Years[0].Label} → {dataset.Years[^1].Label} ({dataset.Years.Count}), {dataset.Rows.Count} lignes, {PeriodText(dataset.Years[0].Amounts.PeriodCount)}.
            Montants en dollars US tels que publiés.
            Origine de chaque ligne : {ManifestFileName}

            Lancer l'expérience sur ce jeu (experiment.sec.json pour des trimestres, experiment.treasury.json pour des mois) :
              dotnet run --project src/ForecastBench.Cli -- run --config experiment.sec.json --data "{directory}"

            Origines :
            {string.Join(Environment.NewLine, companies)}
            """;
        File.WriteAllText(Path.Combine(directory, "LISEZMOI.txt"), text, Encoding.UTF8);
    }
}
