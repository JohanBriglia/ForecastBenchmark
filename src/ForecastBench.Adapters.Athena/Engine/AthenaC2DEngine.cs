using System.Globalization;
#if ATHENA_AVAILABLE
// ↓ Seule ligne à adapter si la classe Athena est dans un autre espace de noms que « AthenaC2D ».
using AthenaLibrary = AthenaC2D.Athena;
#endif

namespace ForecastBench.Adapters.Athena.Engine;

#if ATHENA_AVAILABLE

/// <summary>Seul point de contact avec lib/AthenaC2D.dll. À ajuster ici si l'API de la bibliothèque évolue.</summary>
public sealed class AthenaC2DEngine(IReadOnlyList<int> initializationArguments) : IAthenaEngine
{
    public IAthenaSession Initialize(float[] firstYear) =>
        new Session(AthenaLibrary.Initialize(firstYear, initializationArguments[0], initializationArguments[1]));

    private sealed class Session(AthenaLibrary athena) : IAthenaSession
    {
        public void Learn(float[] year) => athena.Learn(year);

        public AthenaAnswer Test(float[] prompt)
        {
            var result = athena.Test(prompt);
            var echo = result.Echo.Select(value => (double)value).ToArray();
            return new AthenaAnswer(echo, ToNumber(result.Fluency));
        }
    }

    private static double? ToNumber(object? value)
    {
        try
        {
            return value is null ? null : Convert.ToDouble(value, CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (exception is InvalidCastException or FormatException or OverflowException)
        {
            return null;
        }
    }
}

#else

/// <summary>Remplaçant compilé quand lib/AthenaC2D.dll est absente : échoue avec un message clair à l'usage.</summary>
public sealed class AthenaC2DEngine : IAthenaEngine
{
    public AthenaC2DEngine(IReadOnlyList<int> initializationArguments)
    {
        ArgumentNullException.ThrowIfNull(initializationArguments);
        _ = CultureInfo.InvariantCulture;
    }

    public IAthenaSession Initialize(float[] firstYear) =>
        throw new InvalidOperationException(
            "lib/AthenaC2D.dll était absente à la compilation : copiez la DLL dans le dossier lib/ à la racine, puis recompilez.");
}

#endif
