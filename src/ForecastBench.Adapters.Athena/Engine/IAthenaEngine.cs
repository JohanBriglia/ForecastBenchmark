namespace ForecastBench.Adapters.Athena.Engine;

/// <summary>
/// Vue minimale d'Athena dont l'adaptateur a besoin. Seule <see cref="AthenaC2DEngine"/> parle à la vraie DLL :
/// le reste de l'adaptateur (normalisation, amorce, décodage) est ainsi testable sans elle.
/// </summary>
public interface IAthenaEngine
{
    /// <summary>Équivaut à <c>Athena.Initialize(values, …)</c> : crée une instance à partir de la première année.</summary>
    IAthenaSession Initialize(float[] firstYear);
}

public interface IAthenaSession
{
    /// <summary>Équivaut à <c>athena.Learn(values)</c>.</summary>
    void Learn(float[] year);

    /// <summary>Équivaut à <c>athena.Test(values)</c> ; les valeurs à prévoir sont à 0.</summary>
    AthenaAnswer Test(float[] prompt);
}

/// <param name="Echo">Valeurs prévues, dans le même ordre que l'entrée, dans l'espace normalisé [-1 ; 1].</param>
/// <param name="Fluency">Estimation interne de la fluidité de la prédiction (null si non convertible en nombre).</param>
public sealed record AthenaAnswer(IReadOnlyList<double> Echo, double? Fluency);
