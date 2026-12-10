using ForecastBench.Application.Reporting;

namespace ForecastBench.Infrastructure.Reporting;

/// <summary>
/// Construit, une seule fois pour tous les formats lisibles, les tableaux du rapport.
/// Les résultats ont deux dimensions (années vues × mois révélés) : on les présente en tableaux croisés.
/// Le détail (transitions, IC, statistiques de test) est dans les CSV.
/// </summary>
internal static class ReportTables
{
    public const string MarkerLegend = "▲ / ▼ : significativement mieux / moins bien (tous les tests, après correction, dans le même sens) ; " +
                                       "◇ : mitigé, les tests sont significatifs mais en sens opposés (ex. mieux en moyenne, moins bien sur le compte typique) ; " +
                                       "sans symbole : non significatif.";

    public static string DatasetLine(ExperimentReport report)
    {
        var dataset = report.Dataset;
        return $"{dataset.YearLabels.Count} années ({dataset.YearLabels[0]} → {dataset.YearLabels[^1]}), " +
               $"{dataset.AccountCount} comptes × {dataset.PeriodCount} périodes, " +
               $"{dataset.ExcludedAccountCount} compte(s) exclu(s) des tests (montants tous nuls).";
    }

    public static string ProtocolLine(ExperimentReport report)
    {
        var p = report.Protocol;
        return $"référence = {p.BaselineName} ; amorces = {string.Join(", ", p.PromptPeriodCounts.Select(ReportFormat.Months))} ; " +
               $"perte par compte = {p.AccountLossName} (échelle {p.AccountScaleName}) ; " +
               $"tests = {string.Join(", ", p.TestNames)} ; correction = {p.CorrectionName} ; " +
               $"α = {p.Alpha:0.###} ; IC {ReportFormat.Percent(p.ConfidenceLevel)}";
    }

    public static IEnumerable<Table> All(ExperimentReport report)
    {
        yield return LossMatrix(report);
        yield return SkillMatrix(report);

        foreach (var axis in Enum.GetValues<ProgressionAxis>())
        {
            if (TrendMatrix(report, axis) is { } table)
            {
                yield return table;
            }
        }

        if (Calibration(report) is { } calibration)
        {
            yield return calibration;
        }
    }

    private static Table LossMatrix(ExperimentReport report)
    {
        var prompts = report.Protocol.PromptPeriodCounts;
        var rows = report.ForecasterNames.SelectMany(forecaster => report.TrainingYearCounts.Select(years =>
        {
            var steps = prompts.Select(m => report.Steps.Single(s => s.TrainingYearCount == years && s.PromptPeriodCount == m)).ToArray();
            return (IReadOnlyList<string>)new[] { forecaster, YearsSeen(steps[0]), steps[0].TargetYearLabel }
                .Concat(steps.Select(step => ReportFormat.Number(ReportInterpretation.MeanFiniteLoss(step.For(forecaster)))))
                .ToArray();
        })).ToArray();

        return new Table(
            "1. Perte moyenne par compte sur les mois à prévoir",
            "Plus bas = mieux. Colonnes : taille de l'amorce (premiers mois de l'année cible révélés). " +
            "Seuls les mois non révélés sont évalués. Métriques MAE, RMSE, WAPE, sMAPE : step_metrics.csv.",
            new[] { "Prévisionniste", "Années vues", "Année prévue" }.Concat(prompts.Select(ReportFormat.Months)).ToArray(),
            rows,
            3);
    }

    private static Table SkillMatrix(ExperimentReport report)
    {
        var prompts = report.Protocol.PromptPeriodCounts;
        var rows = report.BaselineComparisons
            .GroupBy(c => (c.ForecasterName, c.TrainingYearCount))
            .Select(group =>
            {
                var byPrompt = group.ToDictionary(c => c.PromptPeriodCount);
                var first = group.First();
                return (IReadOnlyList<string>)new[] { first.ForecasterName, first.TrainingYearCount.ToString(), first.TargetYearLabel }
                    .Concat(prompts.Select(m => ReportFormat.Signed(byPrompt[m].SkillScore) + ReportFormat.Marker(ReportInterpretation.Of(byPrompt[m]))))
                    .ToArray();
            })
            .ToArray();

        return new Table(
            $"2. Indice de compétence (skill) par rapport à « {report.Protocol.BaselineName} »",
            "Skill = 1 − Σ perte(modèle) / Σ perte(référence) : +0.20 = 20 % d'erreur en moins que la référence. " +
            MarkerLegend + " IC et p-values : baseline_comparisons.csv.",
            new[] { "Prévisionniste", "Années vues", "Année prévue" }.Concat(prompts.Select(ReportFormat.Months)).ToArray(),
            rows,
            3);
    }

    private static Table? TrendMatrix(ExperimentReport report, ProgressionAxis axis)
    {
        var curves = report.LearningCurves.Where(c => c.Axis == axis).ToArray();
        if (curves.Length == 0)
        {
            return null;
        }

        var fixedValues = curves.Select(c => c.FixedValue).Distinct().Order().ToArray();
        var rows = curves
            .GroupBy(c => (c.ForecasterName, c.ScoreName))
            .Select(group =>
            {
                var byFixed = group.ToDictionary(c => c.FixedValue);
                return (IReadOnlyList<string>)new[] { group.Key.ForecasterName, group.Key.ScoreName }
                    .Concat(fixedValues.Select(v => byFixed.TryGetValue(v, out var curve)
                        ? ReportFormat.Signed(curve.Trend.MeanSlope, "0.0000") + ReportFormat.Marker(ReportInterpretation.Of(curve.Trend))
                        : "—"))
                    .ToArray();
            })
            .ToArray();

        var (title, unit, columns) = axis == ProgressionAxis.TrainingYears
            ? ("3. Effet d'une année vue de plus (pente moyenne par compte, amorce fixée)", "par année vue supplémentaire",
               fixedValues.Select(ReportFormat.Months))
            : ("4. Effet d'un mois révélé de plus (pente moyenne par compte, années vues fixées)", "par mois révélé supplémentaire",
               fixedValues.Select(v => $"{v} an(s) vu(s)"));

        return new Table(
            title,
            $"Variation du score {unit} ; négatif = la prévision s'améliore. ▲ / ▼ : s'améliore / se dégrade significativement ; ◇ : mitigé. " +
            "loss = perte brute ; excess-loss = perte − perte de la référence (neutralise la difficulté propre à chaque année ou mois). " +
            "Détail étape par étape : learning_curves.csv.",
            new[] { "Prévisionniste", "Score" }.Concat(columns).ToArray(),
            rows,
            2);
    }

    private static Table? Calibration(ExperimentReport report)
    {
        if (report.DiagnosticCalibrations.Count == 0)
        {
            return null;
        }

        var alpha = report.Protocol.Alpha;
        var rows = report.DiagnosticCalibrations
            .Select(c => (IReadOnlyList<string>)new[]
            {
                c.ForecasterName,
                c.DiagnosticName,
                c.Points.Count.ToString(),
                ReportFormat.Signed(c.SpearmanRho),
                ReportFormat.PValue(c.PValue),
                Reading(c, alpha),
            })
            .ToArray();

        return new Table(
            "5. Diagnostics internes face à l'erreur réelle",
            "Corrélation de rangs (Spearman) entre le diagnostic renvoyé par l'outil et la perte moyenne mesurée, " +
            "un point par (années vues × amorce). Un bon indicateur de confiance est significativement corrélé à l'erreur.",
            ["Prévisionniste", "Diagnostic", "Points", "ρ", "p", "Lecture"],
            rows,
            2,
            LastColumnLeftAligned: true);
    }

    private static string Reading(DiagnosticCalibration calibration, double alpha) =>
        !(calibration.PValue < alpha) ? "pas de lien significatif avec l'erreur"
        : calibration.SpearmanRho < 0 ? $"quand {calibration.DiagnosticName} monte, l'erreur baisse"
        : $"quand {calibration.DiagnosticName} monte, l'erreur monte";

    private static string YearsSeen(StepResult step) =>
        $"{step.TrainingYearCount} ({step.FirstTrainingYearLabel}→{step.LastTrainingYearLabel})";
}
