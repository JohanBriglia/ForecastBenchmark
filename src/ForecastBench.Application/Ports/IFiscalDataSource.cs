using ForecastBench.Domain;

namespace ForecastBench.Application.Ports;

/// <summary>Port d'entrée des données fiscales (CSV aujourd'hui, base de données ou API demain).</summary>
public interface IFiscalDataSource
{
    FiscalHistory Load();
}
