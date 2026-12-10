using ForecastBench.Application.Experiment;

namespace ForecastBench.Application.Importing;

/// <summary>Port : d'où viennent les faits publiés d'une entreprise (API, cache, fichier de test…).</summary>
public interface ICompanyFactsSource
{
    /// <exception cref="CompanyFactsUnavailableException">Entreprise inconnue, réseau indisponible…</exception>
    CompanyFacts Fetch(CompanyProfile company);
}

/// <summary>Port : où écrire les jeux produits. Renvoie l'emplacement écrit.</summary>
public interface IDatasetWriter
{
    string Write(AssembledDataset dataset);
}

public sealed class CompanyFactsUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public sealed record ImportSettings(
    IReadOnlyList<CompanyProfile> Companies,
    IReadOnlyList<AccountDefinition> Accounts,
    IReadOnlyList<WindowSpec> Windows,
    int FromYear,
    int ToYear,
    bool PerCompany,
    int MinAccountsPerYear,
    RevisionPolicy Revisions);

public sealed record WrittenDataset(string Location, string Description, int YearCount, int RowCount, int CompanyCount);

/// <param name="Statements">Entreprises récupérées (pour le tableau de couverture).</param>
/// <param name="Failures">Entreprises non récupérées, avec la raison.</param>
public sealed record ImportSummary(
    IReadOnlyList<CompanyStatements> Statements,
    IReadOnlyList<string> Failures,
    IReadOnlyList<WrittenDataset> Datasets,
    IReadOnlyList<string> Notes);

public static class ImportPhases
{
    public const string Fetching = "Récupération des publications";
    public const string Assembling = "Assemblage des jeux";
}

/// <summary>
/// Cas d'usage « constituer des jeux d'essai à partir de publications d'entreprises » :
/// récupère chaque entreprise, reconstitue ses trimestres, puis écrit un jeu par entreprise et un jeu par fenêtre.
/// Une entreprise introuvable n'interrompt pas l'import : elle est signalée dans le bilan.
/// </summary>
public sealed class ImportCompaniesUseCase(ICompanyFactsSource source, IDatasetWriter writer, ImportSettings settings)
{
    public ImportSummary Execute(IProgress<ExperimentProgress>? progress = null)
    {
        var builder = new QuarterlyStatementBuilder(settings.Revisions);
        var statements = new List<CompanyStatements>();
        var failures = new List<string>();

        var fetching = new ProgressTracker(progress, ImportPhases.Fetching, settings.Companies.Count);
        foreach (var company in settings.Companies)
        {
            fetching.Starting($"{company.Id} · {company.Name}");
            try
            {
                var facts = source.Fetch(company);
                statements.Add(CompanyStatements.Build(company, facts, settings.Accounts, builder, settings.FromYear, settings.ToYear));
            }
            catch (CompanyFactsUnavailableException exception)
            {
                failures.Add($"{company.Id} (CIK {company.Cik}) : {exception.Message}");
            }

            fetching.Advance($"{company.Id} · {company.Name}");
        }

        var results = new List<AssemblyResult>();
        if (settings.PerCompany)
        {
            results.AddRange(statements.Select(s =>
                DatasetAssembler.Company(s, settings.Accounts, settings.MinAccountsPerYear, settings.FromYear, settings.ToYear)));
        }

        results.AddRange(settings.Windows.Select(w => DatasetAssembler.Window(w, statements, settings.Accounts)));

        ProgressTracker.Announce(progress, ImportPhases.Assembling);
        var written = results
            .Where(r => r.Dataset is not null)
            .Select(r => r.Dataset!)
            .Select(d => new WrittenDataset(
                writer.Write(d), d.Description, d.Years.Count, d.Rows.Count, d.Rows.Select(r => r.Company.Id).Distinct().Count()))
            .ToArray();

        ProgressTracker.Announce(progress, ExperimentPhases.Done);
        return new ImportSummary(statements, failures, written, results.SelectMany(r => r.Notes).ToArray());
    }
}
