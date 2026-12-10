using System.Text;
using ForecastBench.Application.Ports;
using ForecastBench.Application.Reporting;

namespace ForecastBench.Infrastructure.Reporting;

/// <summary>Rapport Markdown autoportant (à versionner ou partager).</summary>
public sealed class MarkdownReporter(string outputPath) : IExperimentReporter
{
    public void Publish(ExperimentReport report)
    {
        var markdown = new StringBuilder();
        markdown.AppendLine("# Rapport ForecastBench — validation walk-forward").AppendLine();
        markdown.AppendLine($"- **Généré le** : {DateTime.Now:yyyy-MM-dd HH:mm}");
        markdown.AppendLine($"- **Données** : {ReportTables.DatasetLine(report)}");
        markdown.AppendLine($"- **Protocole** : {ReportTables.ProtocolLine(report)}").AppendLine();

        foreach (var table in ReportTables.All(report))
        {
            Append(markdown, table);
        }

        markdown.AppendLine(ReadingGuide);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        File.WriteAllText(outputPath, markdown.ToString());
    }

    private static void Append(StringBuilder markdown, Table table)
    {
        markdown.AppendLine($"## {table.Title}").AppendLine();
        if (table.Note is not null)
        {
            markdown.AppendLine($"> {table.Note}").AppendLine();
        }

        markdown.AppendLine("| " + string.Join(" | ", table.Headers) + " |");
        markdown.AppendLine("|" + string.Join("|", table.Headers.Select((_, i) => i < table.LeftAlignedColumns || (table.LastColumnLeftAligned && i == table.Headers.Count - 1) ? ":---" : "---:")) + "|");
        foreach (var row in table.Rows)
        {
            markdown.AppendLine("| " + string.Join(" | ", row.Select(cell => cell.Replace("|", "\\|"))) + " |");
        }

        markdown.AppendLine();
    }

    private const string ReadingGuide = """
        ## Comment lire ce rapport

        - **Deux axes** : le nombre d'années fiscales vues (lignes) et la taille de l'amorce, c'est-à-dire le nombre de premiers
          mois de l'année cible révélés à l'outil (colonnes). Seuls les mois **non révélés** sont évalués.
        - **Unité statistique** : le compte. Pour chaque compte, la perte est l'erreur moyenne sur les mois évalués,
          divisée par l'échelle du compte (montant absolu moyen), pour que les gros comptes ne dominent pas.
        - **Skill** : indice de précision relatif à la référence. +0,25 = 25 % d'erreur en moins que la référence.
          Son intervalle de confiance (bootstrap sur les comptes) est dans baseline_comparisons.csv.
        - **Significativité** : tests appariés par compte (H0 = « pas de différence ») ; *permutation* teste la moyenne,
          *wilcoxon* la médiane. Les p-values sont corrigées pour les tests multiples ; ▲/▼ seulement si tous les tests concluent,
          dans le même sens. ◇ (mitigé) : les tests sont significatifs mais opposés, typiquement « mieux en moyenne grâce à
          quelques comptes, moins bien sur le compte typique ».
        - **Tendances** : pente moyenne, compte par compte, du score le long d'un axe. Le score *loss* mélange l'effet
          « j'en sais plus » et la difficulté propre à l'année ou aux mois évalués ; *excess-loss* (perte − perte de la référence)
          neutralise en grande partie cette difficulté : c'est le plus pertinent pour juger de l'apprentissage.
        - **Diagnostics** : un indicateur interne (ex. fluency) n'est utile comme mesure de confiance que s'il est
          significativement corrélé à l'erreur réelle.
        - Une p-value non significative ne prouve pas l'absence d'effet : avec peu de comptes ou d'années, la puissance est faible.
        - Graphiques interactifs : report.html.
        """;
}
