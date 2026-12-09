using ForecastBench.Domain;

namespace ForecastBench.Application.Ports;

/// <summary>
/// Port de sortie vers un outil de prévision. L'outil réel, comme les modèles de référence,
/// est branché derrière cette interface par un adaptateur.
/// </summary>
public interface IForecaster
{
    /// <summary>Nom unique utilisé dans les rapports et la configuration.</summary>
    string Name { get; }

    /// <summary>
    /// Prévoit l'année qui suit immédiatement l'historique, en connaissant éventuellement ses premiers mois (l'amorce).
    /// La prévision couvre toute l'année ; seuls les mois non révélés sont évalués.
    /// </summary>
    ForecastResult Forecast(ForecastRequest request);
}

/// <summary>Ce qu'un prévisionniste a le droit de voir : les années passées et l'amorce de l'année cible.</summary>
public sealed class ForecastRequest
{
    public ForecastRequest(FiscalHistory history, PartialYear prompt)
    {
        if (prompt.AccountCount != history.AccountCount || prompt.PeriodCount != history.PeriodCount)
        {
            throw new DomainException("L'amorce n'a pas la même forme que l'historique.");
        }

        History = history;
        Prompt = prompt;
    }

    public FiscalHistory History { get; }

    public PartialYear Prompt { get; }

    public static ForecastRequest WithoutPrompt(FiscalHistory history) =>
        new(history, PartialYear.Nothing(history.AccountCount, history.PeriodCount));
}

/// <summary>
/// Prévision pour toute l'année (comptes × périodes) et diagnostics internes facultatifs
/// (ex. « fluency » d'Athena), confrontés ensuite à l'erreur réelle.
/// </summary>
public sealed record ForecastResult(AmountMatrix Predicted, IReadOnlyDictionary<string, double> Diagnostics)
{
    private static readonly IReadOnlyDictionary<string, double> NoDiagnostics = new Dictionary<string, double>();

    public static ForecastResult Of(AmountMatrix predicted) => new(predicted, NoDiagnostics);
}
