namespace ForecastBench.Infrastructure.Reporting;

/// <summary>Tableau neutre (titre, en-têtes, lignes de texte) rendu ensuite en console ou en Markdown.</summary>
public sealed record Table(
    string Title,
    string? Note,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    int LeftAlignedColumns = 1,
    bool LastColumnLeftAligned = false);
