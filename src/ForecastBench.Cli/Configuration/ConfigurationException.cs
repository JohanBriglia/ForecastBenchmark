namespace ForecastBench.Cli.Configuration;

public sealed class ConfigurationException(string message, Exception? inner = null) : Exception(message, inner);
