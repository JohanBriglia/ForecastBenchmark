using System.Diagnostics;
using System.Globalization;
using ForecastBench.Application.Experiment;

namespace ForecastBench.Infrastructure.Reporting;

/// <summary>
/// Barre de progression pour le terminal, à brancher sur la sortie d'erreur (le rapport reste seul sur la sortie standard).
/// En mode interactif, la ligne est redessinée sur place et rafraîchie chaque seconde, même pendant un long calcul
/// (temps écoulé, temps restant estimé, calcul en cours). Sinon (sortie redirigée vers un fichier ou un journal),
/// une ligne est écrite tous les 10 %.
/// </summary>
public sealed class ConsoleProgressBar : IProgress<ExperimentProgress>, IDisposable
{
    private const int BarWidth = 24;
    private static readonly TimeSpan MinimumRedrawInterval = TimeSpan.FromMilliseconds(100);
    private const string SpinnerFrames = "⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏";

    private readonly TextWriter _output;
    private readonly bool _interactive;
    private readonly Func<int> _terminalWidth;
    private readonly object _gate = new();
    private readonly Stopwatch _totalClock = Stopwatch.StartNew();
    private readonly Stopwatch _phaseClock = new();
    private readonly Stopwatch _sinceLastRedraw = Stopwatch.StartNew();
    private readonly Timer? _refreshTimer;

    private ExperimentProgress? _current;
    private bool _lineOpen;
    private bool _phaseJustStarted;
    private int _lastLoggedDecile = -1;
    private int _spinnerFrame;

    public ConsoleProgressBar(TextWriter output, bool interactive, Func<int>? terminalWidth = null)
    {
        _output = output;
        _interactive = interactive;
        _terminalWidth = terminalWidth ?? DetectTerminalWidth;
        if (interactive)
        {
            _refreshTimer = new Timer(_ => Refresh(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        }
    }

    public void Report(ExperimentProgress value)
    {
        lock (_gate)
        {
            if (_current?.Phase != value.Phase)
            {
                StartPhase(value);
            }

            _current = value;
            var finished = value.Completed >= value.Total;
            if (value.IsMeasurable && (finished || _phaseJustStarted || !_interactive || _sinceLastRedraw.Elapsed >= MinimumRedrawInterval))
            {
                Render();
            }
        }
    }

    public void Dispose()
    {
        _refreshTimer?.Dispose();
        lock (_gate)
        {
            CloseLine();
        }
    }

    private void StartPhase(ExperimentProgress value)
    {
        CloseLine();
        _phaseClock.Restart();
        _lastLoggedDecile = -1;
        _phaseJustStarted = true;

        if (value.Phase == ExperimentPhases.Done)
        {
            _output.WriteLine($"✔ {value.Phase} en {Duration(_totalClock.Elapsed)}");
        }
        else if (!value.IsMeasurable)
        {
            _output.WriteLine($"▸ {value.Phase}…");
        }
    }

    private void Refresh()
    {
        lock (_gate)
        {
            if (_current is { IsMeasurable: true } && _current.Completed < _current.Total)
            {
                Render();
            }
        }
    }

    private void Render()
    {
        var progress = _current!;
        var ratio = Math.Clamp((double)progress.Completed / progress.Total, 0, 1);

        if (!_interactive)
        {
            LogDecile(progress, ratio);
            return;
        }

        var finished = progress.Completed >= progress.Total;
        var symbol = finished ? '✔' : SpinnerFrames[_spinnerFrame++ % SpinnerFrames.Length];
        var line = $"{symbol} {progress.Phase,-27} {Bar(ratio)} {Percent(ratio),4}  {progress.Completed}/{progress.Total}" +
                   $"  {Duration(_phaseClock.Elapsed)}{Remaining(progress)}" +
                   (finished || progress.Detail is null ? string.Empty : $"  {progress.Detail}");

        var width = Math.Max(40, _terminalWidth() - 1);
        if (line.Length > width)
        {
            line = line[..(width - 1)] + "…";
        }

        _output.Write("\r" + line.PadRight(width));
        _output.Flush();
        _lineOpen = true;
        _phaseJustStarted = false;
        _sinceLastRedraw.Restart();
    }

    private void LogDecile(ExperimentProgress progress, double ratio)
    {
        var decile = (int)Math.Floor(ratio * 10);
        if (decile <= _lastLoggedDecile)
        {
            return;
        }

        _lastLoggedDecile = decile;
        _output.WriteLine($"  {progress.Phase} : {Percent(ratio)} ({progress.Completed}/{progress.Total}, {Duration(_phaseClock.Elapsed)}){Remaining(progress)}");
    }

    private string Remaining(ExperimentProgress progress)
    {
        if (progress.Completed == 0 || progress.Completed >= progress.Total)
        {
            return string.Empty;
        }

        var perItem = _phaseClock.Elapsed.Ticks / (double)progress.Completed;
        return $"  reste ~{Duration(TimeSpan.FromTicks((long)(perItem * (progress.Total - progress.Completed))))}";
    }

    private void CloseLine()
    {
        if (_lineOpen)
        {
            _output.WriteLine();
            _lineOpen = false;
        }
    }

    private static string Bar(double ratio)
    {
        var filled = (int)Math.Round(ratio * BarWidth);
        return "[" + new string('█', filled) + new string('░', BarWidth - filled) + "]";
    }

    private static string Percent(double ratio) => (ratio * 100).ToString("0", CultureInfo.InvariantCulture) + "%";

    private static string Duration(TimeSpan duration) =>
        duration.TotalHours >= 1 ? $"{(int)duration.TotalHours}h{duration.Minutes:00}m{duration.Seconds:00}s" : $"{duration.Minutes:00}:{duration.Seconds:00}";

    private static int DetectTerminalWidth()
    {
        try
        {
            return Console.WindowWidth > 0 ? Console.WindowWidth : 120;
        }
        catch (IOException)
        {
            return 120;
        }
    }
}
