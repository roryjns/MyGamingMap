namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class LongTailEndsRule : IEraComponentRule
{
    public string DataSource => "long-tail-ends";

    private const int MaxEntries = 4;

    public double Strength(EraAnalytics era) =>
        IEraComponentRule.CountStrength(era.LongTailEnds.Count, MaxEntries);

    public bool IsEligible(EraAnalytics era)
    {
        var count = era.LongTailEnds.Count;

        if (count == 0)
        {
            Console.WriteLine(
                $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: " +
                $"count=0 -> ineligible (no long-tail ends)");
            return false;
        }

        Console.WriteLine(
            $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: " +
            $"count={count} -> callout");

        return true;
    }

    public EraComponent Build(EraAnalytics era)
    {
        var shuffled = era.LongTailEnds
            .OrderBy(_ => Random.Shared.Next())
            .ToList();

        var entries = shuffled
            .Take(MaxEntries)
            .Select(g =>
            {
                var firstPlayed = g.PlayerGame.FirstPlayed?.ToString("dd/MM/yy") ?? "??/??/??";
                var lastPlayed = g.PlayerGame.LastPlayed?.ToString("dd/MM/yy") ?? "??/??/??";

                return new CalloutEntry
                {
                    Label = g.PlayerGame.Name,
                    ImageUrl = g.IGDBGame?.CoverId,
                    Stats =
                [
                    new() {
                        Value = g.PlayerGame.LastPlayed?.Year ?? 0,
                        Unit = "last played",
                        Label = $"{firstPlayed} - {lastPlayed}"
                    },
                    new() {
                        Value = Math.Floor(IEraComponentRule.SpanDays(g)),
                        Unit = "day run"
                    }
                ],
                    Platforms = [.. g.PlayerGame.Platform
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(p => p.Trim())
                        .Distinct()]
                };
            })
            .ToList();

        return new CalloutComponent
        {
            Title = "All good things...",
            Description = "These games stuck with you for a long time, but now you've moved on.",
            Entries = entries,
        };
    }
}