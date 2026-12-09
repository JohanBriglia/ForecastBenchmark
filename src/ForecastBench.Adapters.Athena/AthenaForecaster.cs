using ForecastBench.Adapters.Athena.Engine;
using ForecastBench.Adapters.Athena.Scaling;
using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Adapters.Athena;

/// <summary>
/// Prévisionniste Athena. Pour un point (N années vues, m mois révélés) :
///   1. apprend la normalisation [-1 ; 1] sur les N années ;
///   2. Initialize(année 1), puis Learn(année 2) … Learn(année N) ;
///   3. Test(amorce) : les m premiers mois de l'année N+1 normalisés, les autres à 0 ;
///   4. décode l'Echo en montants ; renvoie aussi la fluency et la part de valeurs écrêtées en diagnostics.
/// </summary>
/// <param name="isolateEachTest">
/// true (prudent) : nouvelle instance pour chaque Test, au cas où Test modifierait l'état d'Athena.
/// false (rapide) : une instance par nombre d'années vues, réutilisée pour toutes les tailles d'amorce.
/// </param>
public sealed class AthenaForecaster(string name, IAthenaEngine engine, IValueScaler scaler, bool isolateEachTest) : IForecaster
{
    public const string DefaultName = "athena";
    public const string FluencyDiagnostic = "fluency";
    public const string ClippedShareDiagnostic = "clipped-share";

    private TrainedAthena? _reusable;

    public string Name => name;

    public ForecastResult Forecast(ForecastRequest request)
    {
        var trained = isolateEachTest ? Train(request.History) : TrainOrReuse(request.History);

        var clippedCount = trained.ClippedCount;
        var prompt = AthenaVectorLayout.EncodePrompt(request.Prompt, trained.Scaling, ref clippedCount);
        var answer = trained.Session.Test(prompt);
        var predicted = AthenaVectorLayout.Decode(answer.Echo, request.History.AccountCount, request.History.PeriodCount, trained.Scaling);

        var encodedCount = trained.EncodedCount + request.Prompt.AccountCount * request.Prompt.KnownPeriodCount;
        var diagnostics = new Dictionary<string, double>();
        if (answer.Fluency is { } fluency && double.IsFinite(fluency))
        {
            diagnostics[FluencyDiagnostic] = fluency;
        }

        diagnostics[ClippedShareDiagnostic] = (double)clippedCount / encodedCount;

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
        var scaling = scaler.Fit(history);
        var clippedCount = 0;

        var session = engine.Initialize(AthenaVectorLayout.Encode(history.Years[0].Amounts, scaling, ref clippedCount));
        foreach (var year in history.Years.Skip(1))
        {
            session.Learn(AthenaVectorLayout.Encode(year.Amounts, scaling, ref clippedCount));
        }

        return new TrainedAthena(
            string.Join('|', history.Years.Select(y => y.Label)),
            session,
            scaling,
            clippedCount,
            history.Count * history.AccountCount * history.PeriodCount);
    }

    private sealed record TrainedAthena(string Key, IAthenaSession Session, FittedScaling Scaling, int ClippedCount, int EncodedCount);
}
