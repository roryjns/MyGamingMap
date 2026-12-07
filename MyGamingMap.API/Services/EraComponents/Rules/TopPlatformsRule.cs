namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class TopPlatformsRule : IEraComponentRule
{
    private const double MinScore = 0.15;

    public string DataSource => "donut:platform-share";

    public double Strength(EraAnalytics era) =>
        IEraComponentRule.ScoreMetric(Shares(era), s => s.Value);

    public bool IsEligible(EraAnalytics era)
    {
        var shares = Shares(era);

        if (shares.Count == 0)
        {
            Log(era, "ineligible (no console games)");
            return false;
        }

        var score = IEraComponentRule.ScoreMetric(shares, s => s.Value);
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
        var shares = Shares(era);

        return new DonutChartComponent
        {
            Title = "The Platform Split",
            Description = Describe(shares),
            Entries = [.. shares
                .Select(s => new ChartEntry
                {
                    Label = s.Label,
                    Value = s.Value,
                    Unit = s.Value != 1 ? "games": "game",
                })],
        };
    }

    private static List<(string Label, int Value)> Shares(EraAnalytics era)
    {
        var list = new List<(string, int)>(2);

        if (era.PS3GamesPlayed > 0)
            list.Add(("PS3", era.PS3GamesPlayed));

        if (era.PSVitaGamesPlayed > 0)
            list.Add(("PS Vita", era.PSVitaGamesPlayed));

        if (era.PS4GamesPlayed > 0)
            list.Add(("PS4", era.PS4GamesPlayed));

        if (era.PS5GamesPlayed > 0)
            list.Add(("PS5", era.PS5GamesPlayed));

        return list;
    }

    private static string Describe(List<(string Label, int Value)> shares)
    {
        var total = shares.Sum(s => s.Value);
        var peak = shares.Max(s => s.Value);
        var topPlatforms = shares
            .Where(s => s.Value == peak)
            .Select(s => s.Label)
            .ToList();

        var percentage = peak / (double)total;

        if (topPlatforms.Count == 1)
            return $"{topPlatforms[0]} was your go-to platform, accounting for {percentage:P0} of the games you played.";

        return $"You split your gaming equally between {string.Join(" and ", topPlatforms)}.";
    }

    private void Log(EraAnalytics era, string decision) =>
        Console.WriteLine(
            $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: {decision}");
}