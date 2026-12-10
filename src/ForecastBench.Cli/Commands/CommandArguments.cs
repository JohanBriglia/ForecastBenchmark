using System.Globalization;

namespace ForecastBench.Cli.Commands;

/// <summary>Arguments « commande --option valeur » minimalistes.</summary>
public sealed class CommandArguments
{
    private readonly Dictionary<string, string> _options = new(StringComparer.OrdinalIgnoreCase);

    private CommandArguments(string command) => Command = command;

    public string Command { get; }

    public static CommandArguments Parse(IReadOnlyList<string> args)
    {
        var parsed = new CommandArguments(args.Count > 0 ? args[0] : "help");
        for (var i = 1; i < args.Count; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Count)
            {
                throw new UsageException($"Argument inattendu : « {args[i]} » (format attendu : --option valeur).");
            }

            parsed._options[args[i][2..]] = args[++i];
        }

        return parsed;
    }

    public string Get(string option, string fallback) => _options.GetValueOrDefault(option, fallback);

    public int GetInt(string option, int fallback) =>
        !_options.TryGetValue(option, out var text) ? fallback
        : int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value
        : throw new UsageException($"--{option} attend un entier, reçu « {text} ».");

    public bool GetBool(string option, bool fallback) =>
        !_options.TryGetValue(option, out var text) ? fallback
        : text.ToLowerInvariant() switch
        {
            "true" or "oui" or "yes" or "1" => true,
            "false" or "non" or "no" or "0" => false,
            _ => throw new UsageException($"--{option} attend true ou false, reçu « {text} »."),
        };
}

public sealed class UsageException(string message) : Exception(message);
