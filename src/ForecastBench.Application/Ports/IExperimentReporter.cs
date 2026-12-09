using ForecastBench.Application.Reporting;

namespace ForecastBench.Application.Ports;

/// <summary>Port de sortie des résultats (console, CSV, Markdown, JSON…).</summary>
public interface IExperimentReporter
{
    void Publish(ExperimentReport report);
}
