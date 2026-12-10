namespace ForecastBench.Application.Importing;

/// <summary>Les quatre trimestres d'un compte pour un exercice ; <c>null</c> = trimestre impossible à établir.</summary>
/// <param name="Concept">Concept retenu (le premier de la liste qui donne l'exercice complet), ou <c>null</c> si aucun.</param>
public sealed record AccountQuarters(string? Concept, IReadOnlyList<double?> Values)
{
    public static AccountQuarters Missing { get; } = new(null, new double?[FiscalPeriod.QuarterCount]);

    public bool IsComplete => Values.All(v => v.HasValue);

    public int KnownCount => Values.Count(v => v.HasValue);
}

/// <summary>
/// Reconstitue des trimestres à partir de ce que publient les entreprises, qui ne donnent presque jamais
/// les quatre trimestres directement :
/// <list type="bullet">
/// <item>flux (compte de résultat, flux de trésorerie) : les rapports trimestriels donnent souvent des cumuls depuis le début
/// de l'exercice (6 mois, 9 mois), et le rapport annuel le total de l'année. Chaque montant publié relie deux coupures
/// (« cumul à la coupure j − cumul à la coupure i = montant ») ; on propage ces relations depuis le début de l'exercice
/// (cumul nul), puis chaque trimestre = différence de deux cumuls. Le 4e trimestre sort ainsi de « année − 9 mois ».</item>
/// <item>soldes (bilan) : la valeur publiée à chaque fin de trimestre.</item>
/// </list>
/// </summary>
public sealed class QuarterlyStatementBuilder(RevisionPolicy revisions, int toleranceDays = 7)
{
    /// <summary>Premier concept de la liste qui donne l'exercice complet ; à défaut, celui qui en donne le plus.</summary>
    public AccountQuarters Build(CompanyFacts facts, AccountDefinition account, FiscalPeriod period)
    {
        var best = AccountQuarters.Missing;
        foreach (var concept in account.Concepts)
        {
            var reported = facts.Of(concept);
            if (reported.Count == 0)
            {
                continue;
            }

            var values = reported[0].IsDuration ? Flow(reported, period) : Stock(reported, period);
            var candidate = new AccountQuarters(concept, values);
            if (candidate.IsComplete)
            {
                return candidate;
            }

            if (candidate.KnownCount > best.KnownCount)
            {
                best = candidate;
            }
        }

        return best.KnownCount == 0 ? AccountQuarters.Missing : best;
    }

    public double?[] Flow(IReadOnlyList<ReportedFact> facts, FiscalPeriod period)
    {
        var links = new Dictionary<(int From, int To), ReportedFact>();
        foreach (var fact in facts)
        {
            if (fact.DayBefore is not { } before
                || CutIndex(before, period) is not { } from
                || CutIndex(fact.End, period) is not { } to
                || from >= to)
            {
                continue;
            }

            links[(from, to)] = links.TryGetValue((from, to), out var kept) ? Prefer(kept, fact) : fact;
        }

        var cumulative = new double?[FiscalPeriod.QuarterCount + 1];
        cumulative[0] = 0;
        var ordered = links.OrderBy(l => l.Key.From).ThenBy(l => l.Key.To).ToArray();
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var ((from, to), fact) in ordered)
            {
                if (cumulative[from] is { } known && cumulative[to] is null)
                {
                    cumulative[to] = known + fact.Value;
                    changed = true;
                }
                else if (cumulative[to] is { } later && cumulative[from] is null)
                {
                    cumulative[from] = later - fact.Value;
                    changed = true;
                }
            }
        }

        var quarters = new double?[FiscalPeriod.QuarterCount];
        for (var quarter = 0; quarter < FiscalPeriod.QuarterCount; quarter++)
        {
            quarters[quarter] = cumulative[quarter + 1] - cumulative[quarter];
        }

        return quarters;
    }

    public double?[] Stock(IReadOnlyList<ReportedFact> facts, FiscalPeriod period)
    {
        var chosen = new ReportedFact?[FiscalPeriod.QuarterCount];
        foreach (var fact in facts)
        {
            if (fact.IsDuration || CutIndex(fact.End, period) is not ({ } cut and > 0))
            {
                continue;
            }

            chosen[cut - 1] = chosen[cut - 1] is { } kept ? Prefer(kept, fact) : fact;
        }

        return chosen.Select(f => f?.Value).ToArray();
    }

    private ReportedFact Prefer(ReportedFact kept, ReportedFact candidate) => revisions switch
    {
        RevisionPolicy.Latest => candidate.Filed > kept.Filed ? candidate : kept,
        RevisionPolicy.Original => candidate.Filed < kept.Filed ? candidate : kept,
        _ => throw new ArgumentOutOfRangeException(nameof(revisions)),
    };

    private int? CutIndex(DateOnly date, FiscalPeriod period)
    {
        int? best = null;
        var bestDistance = int.MaxValue;
        for (var index = 0; index < period.Cuts.Count; index++)
        {
            var distance = Math.Abs(date.DayNumber - period.Cuts[index].DayNumber);
            if (distance <= toleranceDays && distance < bestDistance)
            {
                best = index;
                bestDistance = distance;
            }
        }

        return best;
    }
}
