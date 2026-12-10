namespace ForecastBench.Application.Importing;

/// <summary>
/// Un montant publié par une entreprise pour une période.
/// Durée (<see cref="Start"/> renseigné) : un flux, ex. chiffre d'affaires du 1er janvier au 31 mars.
/// Instant (<see cref="Start"/> nul) : un solde à une date, ex. trésorerie au 31 mars.
/// </summary>
/// <param name="Filed">Date de dépôt du document qui le contient (sert à choisir entre version initiale et retraitée).</param>
public sealed record ReportedFact(DateOnly? Start, DateOnly End, double Value, DateOnly Filed)
{
    public bool IsDuration => Start is not null;

    /// <summary>Nombre de jours entre le début et la fin (90 à 92 pour un trimestre, 364 à 366 pour un an).</summary>
    public int Days => Start is { } start ? End.DayNumber - start.DayNumber : 0;

    /// <summary>Dernier jour <em>avant</em> la période : c'est là qu'elle « se branche » sur la précédente.</summary>
    public DateOnly? DayBefore => Start?.AddDays(-1);
}

/// <summary>Tous les faits publiés par une entreprise, regroupés par concept (ex. « Revenues »).</summary>
public sealed class CompanyFacts(string entityName, IReadOnlyDictionary<string, IReadOnlyList<ReportedFact>> concepts)
{
    public string EntityName { get; } = entityName;

    public IReadOnlyDictionary<string, IReadOnlyList<ReportedFact>> Concepts { get; } = concepts;

    public IReadOnlyList<ReportedFact> Of(string concept) =>
        Concepts.TryGetValue(concept, out var facts) ? facts : [];

    public IEnumerable<ReportedFact> All => Concepts.Values.SelectMany(facts => facts);
}

/// <summary>Une entreprise de l'échantillon, telle que décrite dans la configuration.</summary>
/// <param name="Id">Identifiant court et unique (ticker historique), utilisé dans les noms de fichiers et de comptes.</param>
/// <param name="Size">Catégorie libre, ex. « grande », « moyenne », « petite ».</param>
/// <param name="Status">Catégorie libre, ex. « active », « faillite », « restructurée ».</param>
public sealed record CompanyProfile(string Id, long Cik, string Name, string Size, string Status, string Note = "");

/// <summary>
/// Un compte du jeu produit et les concepts qui peuvent le porter, par ordre de préférence
/// (les entreprises et les normes changent d'étiquette : SalesRevenueNet → RevenueFromContractWithCustomer… en 2018).
/// </summary>
public sealed record AccountDefinition(string Name, IReadOnlyList<string> Concepts);

/// <summary>Quand un même montant a été publié plusieurs fois (comparatifs, retraitements) : lequel garder.</summary>
public enum RevisionPolicy
{
    /// <summary>Le plus récent : chiffres retraités, cohérents d'une année sur l'autre.</summary>
    Latest,

    /// <summary>Le premier publié : ce qu'on savait à l'époque.</summary>
    Original,
}
