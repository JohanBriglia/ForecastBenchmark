using System.Globalization;
using ForecastBench.Application.Reporting;

namespace ForecastBench.Infrastructure.Reporting;

/// <summary>Mise en forme lisible des nombres pour les rapports destinés à un humain.</summary>
internal static class ReportFormat
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static string Number(double value) => value switch
    {
        double.NaN => "—",
        double.PositiveInfinity => "+∞",
        double.NegativeInfinity => "−∞",
        _ when Math.Abs(value) >= 1000 => value.ToString("N0", Culture),
        _ when Math.Abs(value) >= 10 => value.ToString("N2", Culture),
        _ => value.ToString("0.0000", Culture),
    };

    /// <summary>Nombre signé court, ex. « +0.123 » / « −0.045 ».</summary>
    public static string Signed(double value, string format = "0.000") =>
        double.IsFinite(value)
            ? (value >= 0 ? "+" : "−") + Math.Abs(value).ToString(format, Culture)
            : "—";

    public static string PValue(double value) =>
        double.IsNaN(value) ? "—" : value < 0.0001 ? "<0.0001" : value.ToString("0.0000", Culture);

    public static string Percent(double level) => level.ToString("0.#%", Culture);

    /// <summary>▲ = significativement mieux, ▼ = moins bien, ◇ = tests significatifs mais en sens opposés, rien = non significatif.</summary>
    public static string Marker(Verdict verdict) => verdict switch
    {
        Verdict.Better => " ▲",
        Verdict.Worse => " ▼",
        Verdict.Mixed => " ◇",
        _ => "  ",
    };

    public static string Months(int count) => count == 0 ? "sans amorce" : $"{count} mois";
}
