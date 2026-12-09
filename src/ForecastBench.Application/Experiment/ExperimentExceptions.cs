namespace ForecastBench.Application.Experiment;

/// <summary>Paramétrage d'expérience incohérent (référence inconnue, trop peu d'années…).</summary>
public sealed class ExperimentConfigurationException(string message) : Exception(message);

/// <summary>Un prévisionniste a échoué ou n'a pas respecté le contrat de <see cref="Ports.IForecaster"/>.</summary>
public sealed class ForecasterFailureException(string forecasterName, string targetYearLabel, string reason, Exception? inner = null)
    : Exception($"Le prévisionniste « {forecasterName} » a échoué pour l'année {targetYearLabel} : {reason}", inner);
