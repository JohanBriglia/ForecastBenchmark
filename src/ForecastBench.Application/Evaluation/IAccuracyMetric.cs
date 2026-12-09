using ForecastBench.Domain;

namespace ForecastBench.Application.Evaluation;

/// <summary>Métrique de précision globale calculée sur toutes les cellules (comptes × périodes) d'une année.</summary>
public interface IAccuracyMetric
{
    string Name { get; }

    double Compute(AmountMatrix actual, AmountMatrix predicted);
}
