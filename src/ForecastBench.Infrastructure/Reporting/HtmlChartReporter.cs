using System.Reflection;
using System.Text.Json;
using ForecastBench.Application.Ports;
using ForecastBench.Application.Reporting;

namespace ForecastBench.Infrastructure.Reporting;

/// <summary>
/// Rapport HTML autonome (aucune dépendance en ligne) avec graphiques interactifs :
/// précision selon les années vues, selon l'amorce, carte du skill (années × amorce) et diagnostics internes.
/// Le gabarit est Reporting/Html/report-template.html (ressource incorporée) ; seules les données sont injectées ici.
/// </summary>
public sealed class HtmlChartReporter(string outputPath) : IExperimentReporter
{
    private const string TemplateResource = "ForecastBench.Reporting.ReportTemplate.html";
    private const string DataPlaceholder = "/*__REPORT_DATA__*/null";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public void Publish(ExperimentReport report)
    {
        var json = JsonSerializer.Serialize(HtmlReportPayload.From(report), JsonOptions);
        var html = LoadTemplate().Replace(DataPlaceholder, json, StringComparison.Ordinal);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        File.WriteAllText(outputPath, html);
    }

    private static string LoadTemplate()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(TemplateResource)
                           ?? throw new InvalidOperationException($"Ressource {TemplateResource} introuvable.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

/// <summary>Données injectées dans le gabarit HTML (NaN/infini → null pour rester du JSON valide).</summary>
internal sealed record HtmlReportPayload(
    string Generated,
    string Dataset,
    string Protocol,
    string Baseline,
    double Alpha,
    IReadOnlyList<string> Forecasters,
    IReadOnlyList<int> TrainingYears,
    IReadOnlyList<int> Prompts,
    IReadOnlyDictionary<string, string> TargetByTrainingYears,
    IReadOnlyList<string> Metrics,
    IReadOnlyList<HtmlReportPayload.Point> Points,
    IReadOnlyList<HtmlReportPayload.Trend> Trends,
    IReadOnlyList<HtmlReportPayload.Calibration> Calibrations)
{
    public sealed record Point(
        string F, int K, int M, double? Loss, IReadOnlyDictionary<string, double?> Metrics,
        double? Skill, double? Lo, double? Hi, string? Verdict, IReadOnlyDictionary<string, double?> Diagnostics);

    public sealed record Trend(string F, string Score, string Axis, int Fixed, double? Slope, string Verdict);

    public sealed record Calibration(string F, string Diagnostic, double? Rho, double? P, IReadOnlyList<CalibrationPoint> Points);

    public sealed record CalibrationPoint(int K, int M, string Target, double X, double Y);

    public static HtmlReportPayload From(ExperimentReport report)
    {
        var comparisons = report.BaselineComparisons.ToDictionary(c => (c.ForecasterName, c.TrainingYearCount, c.PromptPeriodCount));

        var points = report.Steps.SelectMany(step => step.Forecasters.Select(result =>
        {
            comparisons.TryGetValue((result.ForecasterName, step.TrainingYearCount, step.PromptPeriodCount), out var comparison);
            return new Point(
                result.ForecasterName,
                step.TrainingYearCount,
                step.PromptPeriodCount,
                N(ReportInterpretation.MeanFiniteLoss(result)),
                result.Metrics.ToDictionary(m => m.Name, m => N(m.Value)),
                comparison is null ? null : N(comparison.SkillScore),
                comparison is null ? null : N(comparison.SkillScoreInterval.Lower),
                comparison is null ? null : N(comparison.SkillScoreInterval.Upper),
                comparison is null ? null : ReportInterpretation.Of(comparison).ToString(),
                result.Diagnostics.ToDictionary(d => d.Key, d => N(d.Value)));
        })).ToArray();

        return new HtmlReportPayload(
            DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            ReportTables.DatasetLine(report),
            ReportTables.ProtocolLine(report),
            report.Protocol.BaselineName,
            report.Protocol.Alpha,
            report.ForecasterNames,
            report.TrainingYearCounts,
            report.Protocol.PromptPeriodCounts,
            report.Steps.GroupBy(s => s.TrainingYearCount).ToDictionary(g => g.Key.ToString(), g => g.First().TargetYearLabel),
            report.Steps[0].Forecasters[0].Metrics.Select(m => m.Name).ToArray(),
            points,
            report.LearningCurves.Select(c => new Trend(
                c.ForecasterName,
                c.ScoreName,
                c.Axis == ProgressionAxis.TrainingYears ? "years" : "prompt",
                c.FixedValue,
                N(c.Trend.MeanSlope),
                ReportInterpretation.Of(c.Trend).ToString())).ToArray(),
            report.DiagnosticCalibrations.Select(c => new Calibration(
                c.ForecasterName,
                c.DiagnosticName,
                N(c.SpearmanRho),
                N(c.PValue),
                c.Points.Select(p => new CalibrationPoint(p.TrainingYearCount, p.PromptPeriodCount, p.TargetYearLabel, p.DiagnosticValue, p.MeanLoss)).ToArray()))
                .ToArray());
    }

    private static double? N(double value) => double.IsFinite(value) ? value : null;
}
