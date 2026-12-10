using System.Globalization;
using ForecastBench.Application.Experiment;
using ForecastBench.Domain;

namespace ForecastBench.Application.Importing.Monthly;

/// <summary>
/// Un montant mensuel d'une ligne d'un état publié (ex. une ligne du relevé mensuel du Trésor américain).
/// La ligne est identifiée par <see cref="Key"/>, stable d'une publication à l'autre (ex. le chemin de ses libellés).
/// </summary>
/// <param name="FiscalMonth">1 = premier mois de l'exercice … 12 = dernier.</param>
public sealed record MonthlyObservation(string Table, string Key, int FiscalYear, int FiscalMonth, double Amount);

/// <summary>Une table à importer : identifiant court (préfixe des lignes), nom de la source, champs de montant par ordre de préférence.</summary>
public sealed record MonthlyTableSpec(string Id, string Endpoint, IReadOnlyList<string> AmountFields);

/// <summary>Fenêtre d'exercices ; liste de tables vide = toutes.</summary>
public sealed record MonthlyWindowSpec(string Name, int FromYear, int ToYear, IReadOnlyList<string> Tables);

/// <summary>Port : d'où viennent les observations mensuelles d'une table (API, cache…).</summary>
public interface IMonthlyStatementSource
{
    /// <exception cref="StatementSourceUnavailableException">Réseau, réponse illisible, cache absent hors ligne…</exception>
    IReadOnlyList<MonthlyObservation> Fetch(MonthlyTableSpec table, int fromFiscalYear, int toFiscalYear);
}

public sealed class StatementSourceUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Ce qu'on sait d'une table une fois récupérée : lignes par exercice, et exercices complets (12 mois publiés).</summary>
public sealed record MonthlyTableCoverage(string Table, IReadOnlyDictionary<int, int> LinesByYear, IReadOnlySet<int> CompleteYears);

/// <summary>
/// Transforme des observations mensuelles en jeux pour le banc d'essai : un exercice = 12 colonnes,
/// une ligne = une ligne publiée présente dans <em>tous</em> les exercices de la fenêtre.
/// Un mois sans publication pour une ligne présente vaut 0 ; une ligne toujours nulle sur la fenêtre est écartée.
/// </summary>
public static class MonthlyDatasetAssembler
{
    public const int MonthsPerYear = 12;

    public static MonthlyTableCoverage Coverage(string table, IReadOnlyList<MonthlyObservation> observations)
    {
        var byYear = observations.GroupBy(o => o.FiscalYear).ToDictionary(
            g => g.Key,
            g => (Lines: g.Select(o => o.Key).Distinct().Count(), Months: g.Select(o => o.FiscalMonth).Distinct().Count()));
        return new MonthlyTableCoverage(
            table,
            byYear.ToDictionary(p => p.Key, p => p.Value.Lines),
            byYear.Where(p => p.Value.Months == MonthsPerYear).Select(p => p.Key).ToHashSet());
    }

    public static AssemblyResult Window(
        MonthlyWindowSpec spec,
        IReadOnlyList<MonthlyTableSpec> tables,
        IReadOnlyDictionary<string, IReadOnlyList<MonthlyObservation>> observationsByTable,
        CompanyProfile owner)
    {
        var notes = new List<string>();
        var years = Enumerable.Range(spec.FromYear, spec.ToYear - spec.FromYear + 1).ToArray();
        var rows = new List<(DatasetRow Row, double[][] Values)>();

        foreach (var table in tables.Where(t => spec.Tables.Count == 0 || spec.Tables.Contains(t.Id, StringComparer.OrdinalIgnoreCase)))
        {
            if (!observationsByTable.TryGetValue(table.Id, out var observations))
            {
                notes.Add($"{spec.Name} : table {table.Id} non récupérée.");
                continue;
            }

            var coverage = Coverage(table.Id, observations);
            var incomplete = years.Where(y => !coverage.CompleteYears.Contains(y)).ToArray();
            if (incomplete.Length > 0)
            {
                notes.Add($"{spec.Name} : table {table.Id} écartée, exercice(s) incomplet(s) ou absent(s) : {string.Join(", ", incomplete)}.");
                continue;
            }

            var inWindow = observations.Where(o => o.FiscalYear >= spec.FromYear && o.FiscalYear <= spec.ToYear).ToArray();
            var keys = inWindow.Select(o => o.Key).Distinct().ToArray();   // ordre de première apparition = ordre de publication
            var presentEverywhere = inWindow.GroupBy(o => o.Key)
                .Where(g => g.Select(o => o.FiscalYear).Distinct().Count() == years.Length)
                .Select(g => g.Key)
                .ToHashSet();

            var missing = keys.Where(k => !presentEverywhere.Contains(k)).ToArray();
            if (missing.Length > 0)
            {
                notes.Add($"{spec.Name} : {table.Id}, {missing.Length} ligne(s) absente(s) certaines années (créées, supprimées ou renommées), ex. « {missing[0]} ».");
            }

            var values = keys.Where(presentEverywhere.Contains).ToDictionary(
                k => k,
                _ => years.Select(_ => new double[MonthsPerYear]).ToArray());
            foreach (var o in inWindow.Where(o => values.ContainsKey(o.Key)))
            {
                values[o.Key][o.FiscalYear - spec.FromYear][o.FiscalMonth - 1] += o.Amount;
            }

            var zero = 0;
            foreach (var key in keys.Where(values.ContainsKey))
            {
                if (values[key].All(year => year.All(v => v == 0)))
                {
                    zero++;
                    continue;
                }

                var company = owner with { Id = table.Id };
                rows.Add((new DatasetRow(company, key, [table.Endpoint]), values[key]));
            }

            if (zero > 0)
            {
                notes.Add($"{spec.Name} : {table.Id}, {zero} ligne(s) toujours nulle(s) écartée(s).");
            }
        }

        if (rows.Count == 0)
        {
            notes.Add($"{spec.Name} : aucune ligne utilisable, jeu non écrit.");
            return new AssemblyResult(null, notes);
        }

        var fiscalYears = years.Select((year, index) => new FiscalYear(
                $"FY{year.ToString("0000", CultureInfo.InvariantCulture)}",
                AmountMatrix.FromRows(rows.Select(r => r.Values[index]))))
            .ToArray();
        var description = $"{owner.Name}, exercices {spec.FromYear}–{spec.ToYear}, {rows.Count} lignes de détail";
        return new AssemblyResult(new AssembledDataset(spec.Name, description, rows.Select(r => r.Row).ToArray(), fiscalYears), notes);
    }
}

public sealed record MonthlyImportSettings(
    IReadOnlyList<MonthlyTableSpec> Tables,
    IReadOnlyList<MonthlyWindowSpec> Windows,
    int FromFiscalYear,
    int ToFiscalYear,
    CompanyProfile Owner);

public sealed record MonthlyImportSummary(
    IReadOnlyList<MonthlyTableCoverage> Coverage,
    IReadOnlyList<string> Failures,
    IReadOnlyList<WrittenDataset> Datasets,
    IReadOnlyList<string> Notes);

/// <summary>Cas d'usage « importer un état mensuel publié » : récupère chaque table, puis écrit un jeu par fenêtre.</summary>
public sealed class ImportMonthlyStatementsUseCase(IMonthlyStatementSource source, IDatasetWriter writer, MonthlyImportSettings settings)
{
    public MonthlyImportSummary Execute(IProgress<ExperimentProgress>? progress = null)
    {
        var observations = new Dictionary<string, IReadOnlyList<MonthlyObservation>>(StringComparer.OrdinalIgnoreCase);
        var failures = new List<string>();
        var fetching = new ProgressTracker(progress, ImportPhases.Fetching, settings.Tables.Count);
        foreach (var table in settings.Tables)
        {
            fetching.Starting(table.Endpoint);
            try
            {
                observations[table.Id] = source.Fetch(table, settings.FromFiscalYear, settings.ToFiscalYear);
            }
            catch (StatementSourceUnavailableException exception)
            {
                failures.Add($"{table.Id} ({table.Endpoint}) : {exception.Message}");
            }

            fetching.Advance(table.Endpoint);
        }

        ProgressTracker.Announce(progress, ImportPhases.Assembling);
        var results = settings.Windows.Select(w => MonthlyDatasetAssembler.Window(w, settings.Tables, observations, settings.Owner)).ToArray();
        var written = results.Where(r => r.Dataset is not null).Select(r => r.Dataset!)
            .Select(d => new WrittenDataset(writer.Write(d), d.Description, d.Years.Count, d.Rows.Count, d.Rows.Select(r => r.Company.Id).Distinct().Count()))
            .ToArray();

        ProgressTracker.Announce(progress, ExperimentPhases.Done);
        return new MonthlyImportSummary(
            settings.Tables.Where(t => observations.ContainsKey(t.Id)).Select(t => MonthlyDatasetAssembler.Coverage(t.Id, observations[t.Id])).ToArray(),
            failures,
            written,
            results.SelectMany(r => r.Notes).ToArray());
    }
}
