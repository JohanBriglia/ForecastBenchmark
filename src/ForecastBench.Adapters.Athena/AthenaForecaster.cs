using ForecastBench.Adapters.Athena.Encoding;
using ForecastBench.Adapters.Athena.Engine;
using ForecastBench.Adapters.Athena.Scaling;
using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Adapters.Athena;

/// <summary>
/// Prévisionniste Athena. Pour un point (N années vues, m mois révélés) :
///   1. apprend l'encodage sur les N années (normalisation [-1 ; 1], et pour yoy les variations d'une année sur l'autre) ;
///   2. Initialize(premier vecteur), puis Learn(vecteurs suivants) ;
///   3. Test(amorce) : les m premiers mois de l'année N+1 encodés, les autres à 0 ;
///   4. décode l'Echo en montants ; renvoie aussi la fluency et la part de valeurs écrêtées en diagnostics.
/// Si l'encodage demande plus d'années que l'historique n'en contient, Athena n'est pas interrogée et la prévision
/// reprend l'an dernier (sans diagnostic).
/// </summary>
/// <param name="isolateEachTest">
/// true (prudent) : nouvelle instance pour chaque Test, au cas où Test modifierait l'état d'Athena.
/// false (rapide) : une instance par nombre d'années vues, réutilisée pour toutes les tailles d'amorce.
/// </param>
public sealed class AthenaForecaster(string name, IAthenaEngine engine, IAthenaEncoding encoding, bool isolateEachTest) : IForecaster
{
    public const string DefaultName = "athena";
    public const string FluencyDiagnostic = "fluency";
    public const string ClippedShareDiagnostic = "clipped-share";

    private TrainedAthena? _reusable;

    /// <summary>Encodage en niveaux avec la normalisation donnée (comportement historique).</summary>
    public AthenaForecaster(string name, IAthenaEngine engine, IValueScaler scaler, bool isolateEachTest)
        : this(name, engine, new LevelEncoding(scaler), isolateEachTest)
    {
    }

    public string Name => name;

    public ForecastResult Forecast(ForecastRequest request)
    {
        if (request.History.Count < encoding.MinimumTrainingYears)
        {
            return ForecastResult.Of(request.History.Latest.Amounts);
        }

        var trained = isolateEachTest ? Train(request.History) : TrainOrReuse(request.History);

        var clippedBefore = trained.Encoding.ClippedCount;
        var encodedBefore = trained.Encoding.EncodedCount;
        var prompt = trained.Encoding.EncodePrompt(request.Prompt);
        var answer = trained.Session.Test(prompt);
        var predicted = trained.Encoding.Decode(answer.Echo);

        // Part écrêtée de ce point : apprentissage + cette question (les questions précédentes d'une instance réutilisée ne comptent pas).
        var clipped = trained.TrainingClipped + trained.Encoding.ClippedCount - clippedBefore;
        var encoded = trained.TrainingEncoded + trained.Encoding.EncodedCount - encodedBefore;

        var diagnostics = new Dictionary<string, double>();
        if (answer.Fluency is { } fluency && double.IsFinite(fluency))
        {
            diagnostics[FluencyDiagnostic] = fluency;
        }

        diagnostics[ClippedShareDiagnostic] = encoded == 0 ? 0 : (double)clipped / encoded;
        return new ForecastResult(predicted, diagnostics);
    }

    private TrainedAthena TrainOrReuse(FiscalHistory history)
    {
        var key = string.Join('|', history.Years.Select(y => y.Label));
        if (_reusable is null || _reusable.Key != key)
        {
            _reusable = Train(history);
        }

        return _reusable;
    }

    private TrainedAthena Train(FiscalHistory history)
    {
        var fitted = encoding.Fit(history);
        var vectors = fitted.TrainingVectors;

        var session = engine.Initialize(vectors[0]);
        foreach (var vector in vectors.Skip(1))
        {
            session.Learn(vector);
        }

        return new TrainedAthena(
            string.Join('|', history.Years.Select(y => y.Label)),
            session,
            fitted,
            fitted.ClippedCount,
            fitted.EncodedCount);
    }

    private sealed record TrainedAthena(string Key, IAthenaSession Session, FittedEncoding Encoding, int TrainingClipped, int TrainingEncoded);
}
