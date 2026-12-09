using ForecastBench.Adapters.Athena;
using ForecastBench.Adapters.Athena.Engine;
using ForecastBench.Adapters.Athena.Scaling;
using ForecastBench.Application.Ports;
using ForecastBench.Domain;

namespace ForecastBench.Tests.Athena;

public class AthenaAdapterTests
{
    [Theory]
    [InlineData("zscore")]
    [InlineData("tanh")]
    [InlineData("max-abs")]
    public void Scalers_round_trip_training_values_and_stay_within_bounds(string name)
    {
        var history = TestData.History([[100.0, 200.0, -50.0]], [[120.0, 180.0, -40.0]]);
        var scaling = ValueScalers.Create(name, factor: null).Fit(history);

        foreach (var amount in new[] { 100.0, 200.0, -50.0, 120.0 })
        {
            var scaled = scaling.Forward(0, amount);
            Assert.InRange(scaled, -1, 1);
            Assert.Equal(amount, scaling.Inverse(0, scaled), 6);
        }
    }

    [Fact]
    public void Zscore_clips_values_beyond_the_chosen_number_of_standard_deviations()
    {
        var history = TestData.History([[-1.0, 1.0]]); // moyenne 0, écart-type 1
        var scaling = new ZScoreScaler(factor: 3).Fit(history);

        Assert.Equal(0.5, scaling.Forward(0, 1.5), 10);
        Assert.Equal(1, scaling.Forward(0, 10), 10);
        Assert.Equal(10 / 3.0, scaling.ForwardUnclipped(0, 10), 10);
    }

    [Fact]
    public void Max_abs_keeps_zero_as_a_real_zero()
    {
        var scaling = new MaxAbsScaler().Fit(TestData.History([[10.0, -20.0]]));

        Assert.Equal(0, scaling.Forward(0, 0));
    }

    [Fact]
    public void Prompt_vector_concatenates_rows_and_leaves_hidden_months_at_zero()
    {
        var year = AmountMatrix.FromRows([[1.0, 2.0, 3.0], [4.0, 5.0, 6.0]]);
        var scaling = new IdentityScaler().Fit(TestData.History([[0.0, 0.0, 0.0], [0.0, 0.0, 0.0]]));
        var clipped = 0;

        var vector = AthenaVectorLayout.EncodePrompt(PartialYear.Reveal(year, 1), scaling, ref clipped);

        Assert.Equal(new float[] { 0.1f, 0, 0, 0.4f, 0, 0 }, vector);
    }

    [Fact]
    public void Forecaster_initializes_on_year_one_learns_the_others_then_tests_the_prompt()
    {
        var history = TestData.History([[1.0, 2.0]], [[3.0, 4.0]], [[5.0, 6.0]]);
        var engine = new RecordingEngine();
        var forecaster = new AthenaForecaster("athena", engine, new IdentityScaler(), isolateEachTest: true);
        var target = AmountMatrix.FromRows([[7.0, 8.0]]);

        var result = forecaster.Forecast(new ForecastRequest(history, PartialYear.Reveal(target, 1)));

        Assert.Equal(new[] { "init:0.1,0.2", "learn:0.3,0.4", "learn:0.5,0.6", "test:0.7,0" }, engine.Calls);
        Assert.Equal(7, result.Predicted[0, 0], 5);   // Echo = entrée → montant d'origine
        Assert.Equal(0.42, result.Diagnostics[AthenaForecaster.FluencyDiagnostic], 10);
        Assert.Equal(0, result.Diagnostics[AthenaForecaster.ClippedShareDiagnostic]);
    }

    [Fact]
    public void Isolated_tests_rebuild_athena_while_shared_mode_reuses_it_for_the_same_years()
    {
        var history = TestData.History([[1.0, 2.0]], [[3.0, 4.0]]);
        var target = AmountMatrix.FromRows([[5.0, 6.0]]);

        int InitializationsFor(bool isolate)
        {
            var engine = new RecordingEngine();
            var forecaster = new AthenaForecaster("athena", engine, new IdentityScaler(), isolate);
            forecaster.Forecast(new ForecastRequest(history, PartialYear.Reveal(target, 0)));
            forecaster.Forecast(new ForecastRequest(history, PartialYear.Reveal(target, 1)));
            return engine.Calls.Count(c => c.StartsWith("init"));
        }

        Assert.Equal(2, InitializationsFor(isolate: true));
        Assert.Equal(1, InitializationsFor(isolate: false));
    }

    [Fact]
    public void An_echo_of_the_wrong_length_is_reported()
    {
        var history = TestData.History([[1.0, 2.0]]);
        var forecaster = new AthenaForecaster("athena", new RecordingEngine(echoLength: 3), new IdentityScaler(), true);

        var exception = Assert.Throws<InvalidOperationException>(() => forecaster.Forecast(ForecastRequest.WithoutPrompt(history)));

        Assert.Contains("3 valeurs au lieu de 2", exception.Message);
    }

    /// <summary>Normalisation triviale (÷10) pour lire facilement les vecteurs échangés.</summary>
    private sealed class IdentityScaler : IValueScaler
    {
        public string Name => "÷10";

        public FittedScaling Fit(FiscalHistory training) => new Fitted();

        private sealed class Fitted : FittedScaling
        {
            public override double ForwardUnclipped(int account, double amount) => amount / 10;

            public override double Inverse(int account, double scaled) => scaled * 10;
        }
    }

    /// <summary>Fausse Athena : journalise les appels ; Test renvoie l'entrée comme Echo et une fluency fixe.</summary>
    private sealed class RecordingEngine(int? echoLength = null) : IAthenaEngine
    {
        public List<string> Calls { get; } = [];

        public IAthenaSession Initialize(float[] firstYear)
        {
            Calls.Add("init:" + Format(firstYear));
            return new Session(this, echoLength);
        }

        private static string Format(float[] values) => string.Join(',', values.Select(v => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));

        private sealed class Session(RecordingEngine engine, int? echoLength) : IAthenaSession
        {
            public void Learn(float[] year) => engine.Calls.Add("learn:" + Format(year));

            public AthenaAnswer Test(float[] prompt)
            {
                engine.Calls.Add("test:" + Format(prompt));
                var echo = echoLength is { } length ? new double[length] : prompt.Select(v => (double)v).ToArray();
                return new AthenaAnswer(echo, 0.42);
            }
        }
    }
}
