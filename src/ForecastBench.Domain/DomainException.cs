namespace ForecastBench.Domain;

/// <summary>Violation d'un invariant du modèle fiscal.</summary>
public sealed class DomainException(string message) : Exception(message);
