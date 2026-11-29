namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public abstract class GameListRule : IEraComponentRule
{
    protected abstract string EntityKey { get; }
    protected abstract IReadOnlyList<EnrichedPlayerGame> Games(EraAnalytics era);

    protected abstract string Title { get; }
    protected abstract string Description { get; }

    // Updated to return a list of stats instead of a single tuple
    protected abstract List<Stat> CalloutStats(EnrichedPlayerGame g);

    protected abstract GridEntry ToGridEntry(EnrichedPlayerGame g);

    private const int CalloutMax = 4;
    private const int GridMax = 48;
    protected virtual int GridStrengthMax => GridMax;
    protected virtual IEnumerable<EnrichedPlayerGame> Ordered(IReadOnlyList<EnrichedPlayerGame> all) => all;

    public string DataSource => $"gamelist:{EntityKey}";

    public double Strength(EraAnalytics era) =>
        IEraComponentRule.CountStrength(Games(era).Count, GridStrengthMax);

    public bool IsEligible(EraAnalytics era)
    {
        var all = Games(era);

        if (all.Count == 0)
        {
            Log(era, 0, "ineligible (no games)");
            return false;
        }

        Log(era, all.Count, all.Count <= CalloutMax ? "callout" : "grid");
        return true;
    }

    public EraComponent Build(EraAnalytics era)
    {
        var all = Games(era);
        return all.Count <= CalloutMax
            ? BuildCallout(all)
            : BuildGrid(all);
    }

    private CalloutComponent BuildCallout(IReadOnlyList<EnrichedPlayerGame> all) =>
        new()
        {
            Title = Title,
            Description = Description,
            Entries = [.. all
                .Select(g => new CalloutEntry
                {
                    Label = g.PlayerGame.Name,
                    ImageUrl = g.IGDBGame?.CoverId, // Populate the image
                    Stats = CalloutStats(g),        // Call the new list-returning method
                })
            ]
        };

    private GridComponent BuildGrid(IReadOnlyList<EnrichedPlayerGame> all)
    {
        return new()
        {
            Title = Title,
            Description = Description,
            Entries = [.. Ordered(all).Select(ToGridEntry)],
        };
    }

    private void Log(EraAnalytics era, int count, string decision) =>
        Console.WriteLine(
            $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: " +
            $"count={count} -> {decision}");
}