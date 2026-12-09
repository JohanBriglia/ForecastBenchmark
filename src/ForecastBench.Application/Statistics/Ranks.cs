namespace ForecastBench.Application.Statistics;

/// <summary>Rangs moyens (1 = plus petite valeur), les ex-æquo recevant la moyenne de leurs rangs.</summary>
public static class Ranks
{
    public static (double[] Ranks, IReadOnlyList<int> TieGroupSizes) Average(IReadOnlyList<double> values)
    {
        var order = Enumerable.Range(0, values.Count).OrderBy(i => values[i]).ToArray();
        var ranks = new double[values.Count];
        var tieGroupSizes = new List<int>();

        var start = 0;
        while (start < order.Length)
        {
            var end = start;
            while (end + 1 < order.Length && values[order[end + 1]] == values[order[start]])
            {
                end++;
            }

            var averageRank = (start + end + 2) / 2.0;
            for (var k = start; k <= end; k++)
            {
                ranks[order[k]] = averageRank;
            }

            tieGroupSizes.Add(end - start + 1);
            start = end + 1;
        }

        return (ranks, tieGroupSizes);
    }
}
