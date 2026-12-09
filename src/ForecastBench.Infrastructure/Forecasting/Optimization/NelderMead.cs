namespace ForecastBench.Infrastructure.Forecasting.Optimization;

/// <summary>
/// Minimisation sans dérivée (simplexe de Nelder–Mead) dans une boîte [lower ; upper].
/// Déterministe : même point de départ, même résultat.
/// </summary>
internal static class NelderMead
{
    public static double[] Minimize(
        Func<double[], double> objective,
        double[] start,
        double[] lower,
        double[] upper,
        int maxEvaluations = 300,
        double tolerance = 1e-8)
    {
        var dimension = start.Length;
        double[] Clamp(double[] point) => point.Select((v, i) => Math.Clamp(v, lower[i], upper[i])).ToArray();
        double Evaluate(double[] point) => objective(point) is var value && double.IsFinite(value) ? value : double.MaxValue;

        var simplex = new double[dimension + 1][];
        simplex[0] = Clamp(start);
        for (var i = 0; i < dimension; i++)
        {
            var vertex = (double[])simplex[0].Clone();
            vertex[i] += 0.1 * (upper[i] - lower[i]);
            if (vertex[i] > upper[i])
            {
                vertex[i] = simplex[0][i] - 0.1 * (upper[i] - lower[i]);
            }

            simplex[i + 1] = Clamp(vertex);
        }

        var values = simplex.Select(Evaluate).ToArray();
        var evaluations = values.Length;

        while (evaluations < maxEvaluations)
        {
            var order = Enumerable.Range(0, dimension + 1).OrderBy(i => values[i]).ToArray();
            simplex = order.Select(i => simplex[i]).ToArray();
            values = order.Select(i => values[i]).ToArray();
            if (Math.Abs(values[^1] - values[0]) <= tolerance * (Math.Abs(values[0]) + tolerance))
            {
                break;
            }

            var centroid = new double[dimension];
            for (var i = 0; i < dimension; i++)
            {
                centroid[i] = simplex.Take(dimension).Average(vertex => vertex[i]);
            }

            double[] Toward(double factor) =>
                Clamp(centroid.Select((c, i) => c + factor * (simplex[^1][i] - c)).ToArray());

            var reflected = Toward(-1);
            var reflectedValue = Evaluate(reflected);
            evaluations++;

            if (reflectedValue < values[0])
            {
                var expanded = Toward(-2);
                var expandedValue = Evaluate(expanded);
                evaluations++;
                (simplex[^1], values[^1]) = expandedValue < reflectedValue ? (expanded, expandedValue) : (reflected, reflectedValue);
            }
            else if (reflectedValue < values[^2])
            {
                (simplex[^1], values[^1]) = (reflected, reflectedValue);
            }
            else
            {
                var contracted = Toward(0.5);
                var contractedValue = Evaluate(contracted);
                evaluations++;
                if (contractedValue < values[^1])
                {
                    (simplex[^1], values[^1]) = (contracted, contractedValue);
                }
                else
                {
                    for (var v = 1; v <= dimension; v++)
                    {
                        simplex[v] = Clamp(simplex[v].Select((x, i) => simplex[0][i] + 0.5 * (x - simplex[0][i])).ToArray());
                        values[v] = Evaluate(simplex[v]);
                        evaluations++;
                    }
                }
            }
        }

        var best = Enumerable.Range(0, dimension + 1).MinBy(i => values[i]);
        return simplex[best];
    }
}
