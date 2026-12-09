using ForecastBench.Domain;

namespace ForecastBench.Application.Evaluation;

/// <summary>Base des métriques qui agrègent une erreur cellule par cellule.</summary>
public abstract class CellwiseMetric : IAccuracyMetric
{
    public abstract string Name { get; }

    public double Compute(AmountMatrix actual, AmountMatrix predicted)
    {
        if (!actual.HasSameShapeAs(predicted))
        {
            throw new ArgumentException("Réel et prévision n'ont pas la même forme.", nameof(predicted));
        }

        var cells = new List<(double Actual, double Predicted)>(actual.AccountCount * actual.PeriodCount);
        for (var account = 0; account < actual.AccountCount; account++)
        {
            for (var period = 0; period < actual.PeriodCount; period++)
            {
                cells.Add((actual[account, period], predicted[account, period]));
            }
        }

        return Aggregate(cells);
    }

    protected abstract double Aggregate(IReadOnlyList<(double Actual, double Predicted)> cells);
}

/// <summary>Erreur absolue moyenne (dans l'unité des montants).</summary>
public sealed class MeanAbsoluteError : CellwiseMetric
{
    public override string Name => "MAE";

    protected override double Aggregate(IReadOnlyList<(double Actual, double Predicted)> cells) =>
        cells.Average(c => Math.Abs(c.Actual - c.Predicted));
}

/// <summary>Racine de l'erreur quadratique moyenne : pénalise fortement les grosses erreurs.</summary>
public sealed class RootMeanSquaredError : CellwiseMetric
{
    public override string Name => "RMSE";

    protected override double Aggregate(IReadOnlyList<(double Actual, double Predicted)> cells) =>
        Math.Sqrt(cells.Average(c => Math.Pow(c.Actual - c.Predicted, 2)));
}

/// <summary>Weighted Absolute Percentage Error : Σ|erreur| / Σ|réel|. Robuste aux montants nuls.</summary>
public sealed class WeightedAbsolutePercentageError : CellwiseMetric
{
    public override string Name => "WAPE";

    protected override double Aggregate(IReadOnlyList<(double Actual, double Predicted)> cells)
    {
        var totalActual = cells.Sum(c => Math.Abs(c.Actual));
        var totalError = cells.Sum(c => Math.Abs(c.Actual - c.Predicted));
        return totalActual == 0 ? (totalError == 0 ? 0 : double.PositiveInfinity) : totalError / totalActual;
    }
}

/// <summary>sMAPE (0 à 2) : erreur relative symétrique ; une cellule 0/0 compte comme parfaite.</summary>
public sealed class SymmetricMeanAbsolutePercentageError : CellwiseMetric
{
    public override string Name => "sMAPE";

    protected override double Aggregate(IReadOnlyList<(double Actual, double Predicted)> cells) =>
        cells.Average(c =>
        {
            var denominator = (Math.Abs(c.Actual) + Math.Abs(c.Predicted)) / 2;
            return denominator == 0 ? 0 : Math.Abs(c.Actual - c.Predicted) / denominator;
        });
}
