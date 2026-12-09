namespace ForecastBench.Application.Experiment;

/// <summary>Appariement par compte de deux séries de valeurs indexées par ligne, en ignorant les NaN.</summary>
internal static class PairedAccounts
{
    public static IReadOnlyList<int> CommonValidIndices(IReadOnlyList<double> left, IReadOnlyList<double> right) =>
        Enumerable.Range(0, left.Count)
            .Where(i => double.IsFinite(left[i]) && double.IsFinite(right[i]))
            .ToArray();

    public static IReadOnlyList<double> Differences(IReadOnlyList<double> left, IReadOnlyList<double> right) =>
        CommonValidIndices(left, right).Select(i => left[i] - right[i]).ToArray();

    public static double MeanOrNaN(IReadOnlyList<double> values) => values.Count == 0 ? double.NaN : values.Average();
}
