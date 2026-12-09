namespace ForecastBench.Infrastructure.Csv;

/// <summary>Données d'entrée illisibles ou mal formées (message avec fichier et ligne).</summary>
public sealed class DataSourceException(string message, Exception? inner = null) : Exception(message, inner);
