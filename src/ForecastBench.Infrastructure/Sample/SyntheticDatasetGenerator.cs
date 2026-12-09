using System.Globalization;

namespace ForecastBench.Infrastructure.Sample;

/// <summary>
/// Génère un jeu de CSV fictif (un fichier par année) au même format que les données réelles,
/// pour tester la chaîne de bout en bout. Chaque compte a un niveau, un signe, une saisonnalité,
/// une croissance annuelle et du bruit ; une petite part de comptes est entièrement nulle.
/// </summary>
public sealed class SyntheticDatasetGenerator(int seed)
{
    public sealed record Settings(int Years = 6, int Accounts = 60, int Periods = 12, int FirstYear = 2019, double NoiseLevel = 0.12);

    public IReadOnlyList<string> Generate(string outputDirectory, Settings settings)
    {
        var random = new Random(seed);
        var accounts = Enumerable.Range(0, settings.Accounts).Select(_ => RandomAccount(random, settings.Periods)).ToArray();
        var culture = CultureInfo.GetCultureInfo("fr-FR");

        Directory.CreateDirectory(outputDirectory);
        var paths = new List<string>();
        for (var year = 0; year < settings.Years; year++)
        {
            var path = Path.Combine(outputDirectory, $"FY{settings.FirstYear + year}.csv");
            var lines = accounts.Select(account =>
                string.Join(';', Enumerable.Range(0, settings.Periods).Select(period =>
                    account.AmountAt(year, period, random, settings.NoiseLevel).ToString("0.00", culture))));
            File.WriteAllLines(path, lines);
            paths.Add(path);
        }

        return paths;
    }

    private static SyntheticAccount RandomAccount(Random random, int periods)
    {
        if (random.NextDouble() < 0.05)
        {
            return SyntheticAccount.Empty(periods);
        }

        var level = Math.Exp(6 + 4 * random.NextDouble()) * (random.NextDouble() < 0.3 ? -1 : 1);
        var growth = 0.03 + 0.06 * (random.NextDouble() - 0.5);
        var phase = random.NextDouble() * 2 * Math.PI;
        var amplitude = 0.4 * random.NextDouble();
        var seasonality = Enumerable.Range(0, periods)
            .Select(p => 1 + amplitude * Math.Sin(2 * Math.PI * p / periods + phase))
            .ToArray();
        return new SyntheticAccount(level, growth, seasonality);
    }

    private sealed record SyntheticAccount(double Level, double Growth, double[] Seasonality)
    {
        public static SyntheticAccount Empty(int periods) => new(0, 0, new double[periods]);

        public double AmountAt(int year, int period, Random random, double noiseLevel)
        {
            if (Level == 0)
            {
                return 0;
            }

            var noise = 1 + noiseLevel * Gaussian(random);
            return Level * Math.Pow(1 + Growth, year) * Seasonality[period] * noise;
        }

        private static double Gaussian(Random random) =>
            Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
    }
}
