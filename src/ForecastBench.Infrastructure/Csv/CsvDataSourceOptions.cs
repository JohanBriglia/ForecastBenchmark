namespace ForecastBench.Infrastructure.Csv;

/// <summary>
/// Format attendu : un fichier CSV par année fiscale dans un même dossier, triés par nom
/// (nommez-les pour que l'ordre alphabétique soit l'ordre chronologique : FY2019.csv, FY2020.csv…).
/// Une ligne par compte (même compte à la même ligne dans tous les fichiers), une colonne par mois fiscal.
/// </summary>
public sealed record CsvDataSourceOptions
{
    public required string Directory { get; init; }

    public string FilePattern { get; init; } = "*.csv";

    public char Separator { get; init; } = ';';

    /// <summary>Culture des nombres : « fr-FR » pour 1 234,56 ; « invariant » pour 1234.56.</summary>
    public string Culture { get; init; } = "fr-FR";

    public bool HasHeader { get; init; }

    /// <summary>Colonnes à ignorer en début de ligne (ex. un identifiant anonyme de compte).</summary>
    public int IgnoredLeadingColumns { get; init; }

    /// <summary>Une cellule vide vaut 0 (sinon erreur).</summary>
    public bool EmptyCellIsZero { get; init; } = true;
}
