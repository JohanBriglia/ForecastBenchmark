using System.Globalization;
using System.Text.Json;
using ForecastBench.Application.Importing;

namespace ForecastBench.Infrastructure.Importing.Sec;

/// <summary>
/// Lit la réponse de l'API « companyfacts » de la SEC :
/// <c>{ "entityName": …, "facts": { "us-gaap": { "Revenues": { "units": { "USD": [ { "start", "end", "val", "filed", … } ] } } } } }</c>.
/// Seuls les concepts demandés sont gardés (le fichier d'une grande entreprise pèse plusieurs dizaines de Mo).
/// Les champs <c>fy</c>/<c>fp</c> décrivent le document déposé et non la période du montant : ils sont ignorés.
/// </summary>
public static class CompanyFactsJsonParser
{
    public const string DefaultTaxonomy = "us-gaap";

    /// <param name="concepts">Noms de concepts, éventuellement préfixés par leur taxonomie (« ifrs-full:Revenue ») ; us-gaap par défaut.</param>
    public static CompanyFacts Parse(Stream json, IEnumerable<string> concepts, string unit = "USD")
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var entityName = root.TryGetProperty("entityName", out var name) ? name.GetString() ?? "" : "";

        var result = new Dictionary<string, IReadOnlyList<ReportedFact>>(StringComparer.Ordinal);
        if (!root.TryGetProperty("facts", out var facts))
        {
            return new CompanyFacts(entityName, result);
        }

        foreach (var concept in concepts.Distinct(StringComparer.Ordinal))
        {
            var (taxonomy, localName) = Split(concept);
            if (facts.TryGetProperty(taxonomy, out var taxonomyFacts)
                && taxonomyFacts.TryGetProperty(localName, out var conceptFacts)
                && conceptFacts.TryGetProperty("units", out var units)
                && units.TryGetProperty(unit, out var values)
                && values.ValueKind == JsonValueKind.Array)
            {
                result[concept] = values.EnumerateArray().Select(ParseFact).OfType<ReportedFact>().ToArray();
            }
        }

        return new CompanyFacts(entityName, result);
    }

    private static (string Taxonomy, string LocalName) Split(string concept)
    {
        var colon = concept.IndexOf(':');
        return colon < 0 ? (DefaultTaxonomy, concept) : (concept[..colon], concept[(colon + 1)..]);
    }

    private static ReportedFact? ParseFact(JsonElement fact)
    {
        if (!TryDate(fact, "end", out var end) || !TryDate(fact, "filed", out var filed)
            || !fact.TryGetProperty("val", out var value) || value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        DateOnly? start = TryDate(fact, "start", out var parsedStart) ? parsedStart : null;
        return new ReportedFact(start, end, value.GetDouble(), filed);
    }

    private static bool TryDate(JsonElement fact, string property, out DateOnly date)
    {
        date = default;
        return fact.TryGetProperty(property, out var text)
               && text.ValueKind == JsonValueKind.String
               && DateOnly.TryParseExact(text.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }
}
