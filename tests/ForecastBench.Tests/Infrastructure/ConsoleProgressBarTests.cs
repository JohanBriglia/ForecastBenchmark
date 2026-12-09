using ForecastBench.Application.Experiment;
using ForecastBench.Infrastructure.Reporting;

namespace ForecastBench.Tests.Infrastructure;

public class ConsoleProgressBarTests
{
    [Fact]
    public void Redirected_output_logs_one_line_per_ten_percent_and_the_phases()
    {
        var output = new StringWriter();
        using (var bar = new ConsoleProgressBar(output, interactive: false))
        {
            bar.Report(new ExperimentProgress(ExperimentPhases.Loading, 0, 0));
            for (var i = 0; i <= 20; i++)
            {
                bar.Report(new ExperimentProgress(ExperimentPhases.Forecasting, i, 20, $"point {i}"));
            }

            bar.Report(new ExperimentProgress(ExperimentPhases.Done, 0, 0));
        }

        var lines = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("▸ Chargement des données…", lines[0]);
        Assert.Equal(11, lines.Count(l => l.Contains("Prévisions :")));   // 0 %, 10 %, …, 100 %
        Assert.Contains("100% (20/20", lines[^2]);
        Assert.StartsWith("✔ Terminé en", lines[^1]);
    }

    [Fact]
    public void Interactive_output_redraws_a_single_line_that_fits_the_terminal()
    {
        var output = new StringWriter();
        using (var bar = new ConsoleProgressBar(output, interactive: true, terminalWidth: () => 80))
        {
            bar.Report(new ExperimentProgress(ExperimentPhases.Forecasting, 1, 4, new string('x', 200)));
            bar.Report(new ExperimentProgress(ExperimentPhases.Forecasting, 4, 4));
        }

        var frames = output.ToString().TrimEnd().Split('\r', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, frames.Length);
        Assert.True(frames.All(frame => frame.TrimEnd('\n', '\r').Length <= 79));
        Assert.Contains("25%", frames[0]);
        Assert.Contains("████████████████████████", frames[1]);
    }
}
