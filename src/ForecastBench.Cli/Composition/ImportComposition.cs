using ForecastBench.Application.Importing;
using ForecastBench.Cli.Configuration;
using ForecastBench.Infrastructure.Csv;
using ForecastBench.Infrastructure.Importing.Sec;

namespace ForecastBench.Cli.Composition;

/// <summary>Assemble l'import SEC : configuration → source (API + cache) → écrivain CSV → cas d'usage.</summary>
public static class ImportComposition
{
    /// <returns>Le cas d'usage, et la source à libérer après usage (client HTTP).</returns>
    public static (ImportCompaniesUseCase UseCase, IDisposable Resources) Build(ImportConfiguration configuration, bool offline)
    {
        var source = new SecCompanyFactsSource(new SecSourceOptions(
            configuration.UserAgent,
            configuration.CacheDirectory,
            offline,
            configuration.RefreshAfterDays,
            configuration.Accounts.SelectMany(a => a.Concepts).Distinct().ToArray()));

        var writer = new CsvDatasetWriter(configuration.OutputDirectory);
        return (new ImportCompaniesUseCase(source, writer, configuration.ToSettings()), source);
    }
}
