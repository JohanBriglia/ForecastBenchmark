using ForecastBench.Cli.Configuration;

namespace ForecastBench.Cli.Composition;

/// <summary>
/// Registre « nom dans la configuration → fabrique ». Ajouter un composant = une ligne Register,
/// sans toucher au reste du code (principe ouvert/fermé).
/// </summary>
public sealed class Catalog<T>(string kind)
{
    private readonly Dictionary<string, Func<ComponentDefinition, T>> _factories = new(StringComparer.OrdinalIgnoreCase);

    public string Kind => kind;

    public IEnumerable<string> Names => _factories.Keys.Order();

    public Catalog<T> Register(string type, Func<ComponentDefinition, T> factory)
    {
        _factories.Add(type, factory);
        return this;
    }

    public T Create(string type) => Create(ComponentDefinition.OfType(type));

    public T Create(ComponentDefinition definition) =>
        _factories.TryGetValue(definition.Type, out var factory)
            ? factory(definition)
            : throw new ConfigurationException(
                $"{kind} inconnu : « {definition.Type} ». Valeurs possibles : {string.Join(", ", Names)}.");
}
