using System.Globalization;
using System.Text.Json;

namespace ForecastBench.Cli.Configuration;

/// <summary>
/// Déclaration d'un composant dans la configuration :
/// { "type": "mean-of-years", "name": "moyenne-3-ans", "parameters": { "window": 3 } }.
/// </summary>
public sealed class ComponentDefinition
{
    public string Type { get; init; } = string.Empty;

    /// <summary>Nom affiché dans les rapports ; par défaut le type. Indispensable pour déclarer deux fois le même type.</summary>
    public string? Name { get; init; }

    public Dictionary<string, JsonElement> Parameters { get; init; } = [];

    public static ComponentDefinition OfType(string type) => new() { Type = type };

    public string NameOr(string fallback) => string.IsNullOrWhiteSpace(Name) ? fallback : Name;

    public string? StringParameter(string key) => Find(key) is { } element
        ? element.ValueKind == JsonValueKind.String ? element.GetString() : element.GetRawText()
        : null;

    public int? IntParameter(string key) => StringParameter(key) is { } text
        ? int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : throw Invalid(key, "un entier", text)
        : null;

    public double? DoubleParameter(string key) => StringParameter(key) is { } text
        ? double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : throw Invalid(key, "un nombre", text)
        : null;

    public bool? BoolParameter(string key) => StringParameter(key) is { } text
        ? bool.TryParse(text, out var value) ? value : throw Invalid(key, "true ou false", text)
        : null;

    public IReadOnlyList<int>? IntListParameter(string key)
    {
        if (Find(key) is not { } element)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Array || element.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.Number))
        {
            throw Invalid(key, "une liste d'entiers, ex. [3, 8]", element.GetRawText());
        }

        return element.EnumerateArray().Select(e => e.GetInt32()).ToArray();
    }

    private JsonElement? Find(string key)
    {
        var match = Parameters.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return match.Key is null ? null : match.Value;
    }

    private ConfigurationException Invalid(string key, string expected, string actual) =>
        new($"Paramètre « {key} » de « {Type} » : {expected} attendu, reçu « {actual} ».");
}
