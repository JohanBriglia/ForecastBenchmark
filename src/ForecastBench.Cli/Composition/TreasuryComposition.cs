using ForecastBench.Application.Importing.Monthly;
using ForecastBench.Cli.Configuration;
using ForecastBench.Infrastructure.Csv;
using ForecastBench.Infrastructure.Importing.Treasury;

namespace ForecastBench.Cli.Composition;

/// <summary>Assemble l'import du Trésor : configuration → source (API Fiscal Data + cache) → écrivain CSV → cas d'usage.</summary>
public static class TreasuryComposition
{
    public static (ImportMonthlyStatementsUseCase UseCase, IDisposable Resources) Build(TreasuryConfiguration configuration, bool offline)
    {
        var source = new FiscalDataMtsSource(
            new MtsSourceOptions(configuration.CacheDirectory, offline, configuration.RefreshAfterDays, configuration.DataTypes)
            {
                PageSize = configuration.PageSize,
            });
        var writer = new CsvDatasetWriter(configuration.OutputDirectory);
        return (new ImportMonthlyStatementsUseCase(source, writer, configuration.ToSettings()), source);
    }
}
