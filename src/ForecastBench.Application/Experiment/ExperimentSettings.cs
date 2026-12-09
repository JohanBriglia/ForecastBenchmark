namespace ForecastBench.Application.Experiment;

/// <param name="MinTrainingYears">Nombre d'années vues à la première étape (1 = prévoir l'année 2 avec l'année 1).</param>
/// <param name="BaselineName">Prévisionniste de référence auquel les autres sont comparés.</param>
/// <param name="PromptPeriodCounts">
/// Tailles d'amorce à tester : nombre de premiers mois de l'année cible révélés au prévisionniste
/// (0 = aucune amorce, prévision de l'année entière).
/// </param>
public sealed record ExperimentSettings(int MinTrainingYears, string BaselineName, IReadOnlyList<int> PromptPeriodCounts);
