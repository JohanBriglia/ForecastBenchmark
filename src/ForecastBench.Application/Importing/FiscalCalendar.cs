namespace ForecastBench.Application.Importing;

/// <summary>
/// Un exercice fiscal et ses quatre trimestres, décrits par cinq « coupures » : le jour qui précède l'exercice,
/// puis le dernier jour de chaque trimestre. Un flux couvre l'intervalle entre deux coupures ; un solde se lit sur une coupure.
/// </summary>
public sealed record FiscalPeriod(string Label, IReadOnlyList<DateOnly> Cuts)
{
    public const int QuarterCount = 4;

    public DateOnly Start => Cuts[0].AddDays(1);

    public DateOnly End => Cuts[QuarterCount];

    /// <summary>
    /// Année de l'exercice : celle où il se termine, sauf s'il se termine entre janvier et mars
    /// (la convention des distributeurs : l'exercice clos fin janvier 2020 est « 2019 »).
    /// </summary>
    public static string LabelFor(DateOnly end) => (end.Month <= 3 ? end.Year - 1 : end.Year).ToString("0000");
}

/// <summary>
/// Retrouve les exercices fiscaux d'une entreprise à partir de ses publications :
/// toute période d'environ un an est un exercice candidat, et les fins de trimestre sont les dates
/// de coupure les plus fréquentes autour de chaque quart d'exercice (gère les années de 52/53 semaines).
/// </summary>
public static class FiscalCalendar
{
    private const int MinAnnualDays = 340;
    private const int MaxAnnualDays = 385;
    private const int SameEndToleranceDays = 7;
    private const int QuarterSearchDays = 20;

    public static IReadOnlyList<FiscalPeriod> Detect(CompanyFacts facts)
    {
        var durations = facts.All.Where(f => f.IsDuration).ToArray();
        var cutFrequency = CountCuts(facts.All);

        var annual = durations
            .Where(f => f.Days is >= MinAnnualDays and <= MaxAnnualDays)
            .GroupBy(f => (Start: f.Start!.Value, f.End))
            .Select(g => (g.Key.Start, g.Key.End, Weight: g.Count()))
            .OrderBy(p => p.End)
            .ToList();

        var periods = new List<(DateOnly Start, DateOnly End, int Weight)>();
        foreach (var candidate in annual)
        {
            if (periods.Count > 0 && Overlaps(periods[^1], candidate))
            {
                // Même exercice publié avec des bornes légèrement différentes, ou exercice de transition : on garde le plus cité.
                if (candidate.Weight > periods[^1].Weight)
                {
                    periods[^1] = candidate;
                }

                continue;
            }

            periods.Add(candidate);
        }

        return periods
            .Select(p => Describe(p.Start, p.End, cutFrequency))
            .GroupBy(p => p.Label)
            .Select(g => g.MaxBy(p => p.End)!)
            .OrderBy(p => p.End)
            .ToArray();
    }

    private static bool Overlaps((DateOnly Start, DateOnly End, int Weight) previous, (DateOnly Start, DateOnly End, int Weight) next) =>
        next.Start.DayNumber < previous.End.DayNumber - SameEndToleranceDays
        || Math.Abs(next.End.DayNumber - previous.End.DayNumber) <= SameEndToleranceDays;

    private static Dictionary<DateOnly, int> CountCuts(IEnumerable<ReportedFact> facts)
    {
        var counts = new Dictionary<DateOnly, int>();
        foreach (var fact in facts)
        {
            Increment(counts, fact.End);
            if (fact.DayBefore is { } before)
            {
                Increment(counts, before);
            }
        }

        return counts;
    }

    private static void Increment(Dictionary<DateOnly, int> counts, DateOnly date) =>
        counts[date] = counts.GetValueOrDefault(date) + 1;

    private static FiscalPeriod Describe(DateOnly start, DateOnly end, Dictionary<DateOnly, int> cutFrequency)
    {
        var first = start.AddDays(-1);
        var length = end.DayNumber - first.DayNumber;
        var cuts = new DateOnly[FiscalPeriod.QuarterCount + 1];
        cuts[0] = first;
        cuts[FiscalPeriod.QuarterCount] = end;

        for (var quarter = 1; quarter < FiscalPeriod.QuarterCount; quarter++)
        {
            var nominal = first.AddDays((int)Math.Round(length * quarter / (double)FiscalPeriod.QuarterCount));
            cuts[quarter] = MostFrequentNear(nominal, cutFrequency);
        }

        return new FiscalPeriod(FiscalPeriod.LabelFor(end), cuts);
    }

    private static DateOnly MostFrequentNear(DateOnly nominal, Dictionary<DateOnly, int> cutFrequency)
    {
        var best = nominal;
        var bestCount = 0;
        for (var offset = -QuarterSearchDays; offset <= QuarterSearchDays; offset++)
        {
            var date = nominal.AddDays(offset);
            var count = cutFrequency.GetValueOrDefault(date);
            if (count > bestCount || (count == bestCount && count > 0 && Math.Abs(offset) < Math.Abs(best.DayNumber - nominal.DayNumber)))
            {
                best = date;
                bestCount = count;
            }
        }

        return best;
    }
}
