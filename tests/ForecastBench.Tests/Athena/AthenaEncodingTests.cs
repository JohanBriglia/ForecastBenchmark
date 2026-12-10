using ForecastBench.Adapters.Athena;
using ForecastBench.Adapters.Athena.Encoding;
using ForecastBench.Adapters.Athena.Engine;
using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Tests.Athena;

public class AthenaEncodingTests
{
    // Un compte, deux périodes ; variations d'une année sur l'autre : (+10, -10) puis (+10, +10) → écart quadratique moyen 10.
    private static FiscalHistory ThreeYears() => TestData.History([[100.0, 50.0]], [[110.0, 40.0]], [[120.0, 50.0]]);

    [Fact]
    public void Yoy_shows_athena_the_yearly_changes_scaled_by_their_typical_size()
    {
        var fitted = new YearOverYearEncoding(factor: 2).Fit(ThreeYears());

        Assert.Equal(2, fitted.TrainingVectors.Count);
        Assert.Equal(new float[] { 0.5f, -0.5f }, fitted.TrainingVectors[0]);   // ±10 / (2 × 10)
        Assert.Equal(new float[] { 0.5f, 0.5f }, fitted.TrainingVectors[1]);
    }

    [Fact]
    public void Yoy_question_holds_the_revealed_change_and_a_zero_meaning_same_as_last_year()
    {
        var fitted = new YearOverYearEncoding(factor: 2).Fit(ThreeYears());
        var target = AmountMatrix.FromRows([[130.0, 999.0]]);

        var prompt = fitted.EncodePrompt(PartialYear.Reveal(target, 1));
        var unchanged = fitted.Decode([0.0, 0.0]);
        var extreme = fitted.Decode([1.0, -3.0]);

        Assert.Equal(new float[] { 0.5f, 0f }, prompt);                        // (130 − 120) / 20
        Assert.Equal(new[] { 120.0, 50.0 }, unchanged.Account(0).ToArray());   // 0 ↦ même mois l'an dernier
        Assert.Equal(new[] { 140.0, 30.0 }, extreme.Account(0).ToArray());     // ±1 ↦ ±2 × 10, au-delà écrêté
    }

    [Fact]
    public void Forecaster_with_yoy_learns_changes_and_falls_back_to_last_year_when_athena_echoes_the_question()
    {
        var engine = new EchoEngine();
        var forecaster = new AthenaForecaster("athena", engine, new YearOverYearEncoding(factor: 2), isolateEachTest: true);
        var target = AmountMatrix.FromRows([[130.0, 999.0]]);

        var result = forecaster.Forecast(new ForecastRequest(ThreeYears(), PartialYear.Reveal(target, 1)));

        Assert.Equal(new[] { "init", "learn", "test" }, engine.Calls);
        Assert.Equal(130, result.Predicted[0, 0], 6);   // mois révélé restitué
        Assert.Equal(50, result.Predicted[0, 1], 6);    // mois caché laissé à 0 → l'an dernier, pas la moyenne
        Assert.Equal(0.42, result.Diagnostics[AthenaForecaster.FluencyDiagnostic], 10);
    }

    [Fact]
    public void With_a_single_year_yoy_does_not_call_athena_and_repeats_last_year()
    {
        var engine = new EchoEngine();
        var forecaster = new AthenaForecaster("athena", engine, new YearOverYearEncoding(), isolateEachTest: true);
        var history = TestData.History([[7.0, 8.0]]);

        var result = forecaster.Forecast(ForecastRequest.WithoutPrompt(history));

        Assert.Empty(engine.Calls);
        Assert.Equal(new[] { 7.0, 8.0 }, result.Predicted.Account(0).ToArray());
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Clipped_share_is_measured_per_point_even_when_athena_is_reused()
    {
        var forecaster = new AthenaForecaster("athena", new EchoEngine(), new YearOverYearEncoding(factor: 1), isolateEachTest: false);
        var wild = AmountMatrix.FromRows([[1000.0, 50.0]]);
        var calm = AmountMatrix.FromRows([[120.0, 50.0]]);

        var first = forecaster.Forecast(new ForecastRequest(ThreeYears(), PartialYear.Reveal(wild, 1)));
        var second = forecaster.Forecast(new ForecastRequest(ThreeYears(), PartialYear.Reveal(calm, 1)));

        Assert.Equal(1 / 5.0, first.Diagnostics[AthenaForecaster.ClippedShareDiagnostic], 10);   // 4 valeurs apprises + 1 révélée
        Assert.Equal(0, second.Diagnostics[AthenaForecaster.ClippedShareDiagnostic]);
    }

    [Fact]
    public void Configuration_names_select_the_encoding_and_unknown_names_list_the_choices()
    {
        Assert.IsType<YearOverYearEncoding>(AthenaEncodings.Create("yoy", null));
        Assert.IsType<LevelEncoding>(AthenaEncodings.Create("zscore", null));

        var error = Assert.Throws<ArgumentException>(() => AthenaEncodings.Create("rank", null));

        Assert.Contains("yoy", error.Message);
    }

    /// <summary>Fausse Athena : Test renvoie la question comme Echo (aucune case remplie) et une fluency fixe.</summary>
    private sealed class EchoEngine : IAthenaEngine
    {
        public List<string> Calls { get; } = [];

        public IAthenaSession Initialize(float[] firstYear)
        {
            Calls.Add("init");
            return new Session(this);
        }

        private sealed class Session(EchoEngine engine) : IAthenaSession
        {
            public void Learn(float[] year) => engine.Calls.Add("learn");

            public AthenaAnswer Test(float[] prompt)
            {
                engine.Calls.Add("test");
                return new AthenaAnswer(prompt.Select(v => (double)v).ToArray(), 0.42);
            }
        }
    }
}
