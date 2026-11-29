namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class TopGameModesRule : IEraComponentRule
{
    private const double MinScore = 0.2;
    private const int MinGamesForChart = 5;

    public string DataSource => "donut:game-mode-share";

    public double Strength(EraAnalytics era) =>
        IEraComponentRule.ScoreMetric(Shares(era), s => s.Value);

    public bool IsEligible(EraAnalytics era)
    {
        var slices = Shares(era);

        if (slices.Count == 0)
        {
            Log(era, "ineligible (no game modes)");
            return false;
        }

        var maxSlice = slices.Max(s => s.Value);
        if (maxSlice < MinGamesForChart)
        {
            Log(era, $"ineligible (max slice {maxSlice} < {MinGamesForChart})");
            return false;
        }

        var score = IEraComponentRule.ScoreMetric(slices, s => s.Value);
        if (score < MinScore)
        {
            Log(era, $"ineligible (score {score:F3} < {MinScore:F3})");
            return false;
        }

        Log(era, $"donut, score={score:F3}");
        return true;
    }

    public EraComponent Build(EraAnalytics era)
    {
        var slices = Shares(era);

        return new DonutChartComponent
        {
            Title = "The Game Mode Split",
            Description = Describe(slices),
            Entries = [.. slices
                .Select(s => new ChartEntry
                {
                    Label = s.Label,
                    Value = s.Value,
                    Unit = s.Value > 1 ? "games": "game",
                })],
        };
    }

    private static List<(string Label, int Value)> Shares(EraAnalytics era) =>
        [.. era.IGDBAnalytics.GameModeAnalytics
            .Where(m => m.GamesPlayed > 0)
            .Select(m => (m.Name, m.GamesPlayed))];

    private static string Describe(List<(string Label, int Value)> slices)
    {
        var total = slices.Sum(s => s.Value);
        var (Label, Value) = slices.OrderByDescending(s => s.Value).First();
        var share = Value / (double)total;
        return $"{share:P0} of the games you played were {Label.ToLower()}.";
    }

    private void Log(EraAnalytics era, string decision) =>
        Console.WriteLine(
            $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: {decision}");
}