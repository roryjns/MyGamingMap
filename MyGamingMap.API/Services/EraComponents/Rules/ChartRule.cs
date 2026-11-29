namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public abstract class ChartRule : IEraComponentRule
{
    protected abstract string EntityKey { get; }
    protected abstract IReadOnlyList<(string Label, int Value)> Slices(EraAnalytics era);
    protected abstract string Title { get; }
    protected abstract string DescriptionFor(IReadOnlyList<(string Label, int Value)> slices);
    protected abstract string Unit { get; }

    private const int MinGamesForChart = 5;
    private const int MinEntries = 2;
    private const int DonutMaxSlices = 5;

    public string DataSource => $"chart:{EntityKey}";

    public double Strength(EraAnalytics era) =>
        IEraComponentRule.MergedChartStrength(Slices(era), s => s);

    public bool IsEligible(EraAnalytics era)
    {
        var slices = ChartMerge.Merge(Slices(era));

        if (slices.Count < MinEntries)
        {
            Log(era, slices.Count, $"ineligible (< {MinEntries})");
            return false;
        }

        // A chart where every slice is 1-2 games is a list of ties, not a story.
        // Require at least one slice to have a meaningful number of games.
        var maxSlice = slices.Max(s => s.Value);
        if (maxSlice < MinGamesForChart)
        {
            Log(era, slices.Count,
                $"ineligible (max slice {maxSlice} < {MinGamesForChart})");
            return false;
        }

        Log(era, slices.Count, slices.Count <= DonutMaxSlices ? "donut" : "bar");
        return true;
    }

    public EraComponent Build(EraAnalytics era)
    {
        var slices = ChartMerge.Merge(Slices(era));

        // Map the tuple to the unified ChartEntry DTO
        var entries = slices.Select(s => new ChartEntry
        {
            Label = s.Label,
            Value = s.Value,
            Unit = s.Value == 1 && string.Equals(Unit, "games", StringComparison.OrdinalIgnoreCase) ? "game" : Unit,
        }).ToList();

        // Return the specific component type based on the number of slices
        return slices.Count <= DonutMaxSlices
            ? new DonutChartComponent
            {
                Title = Title,
                Description = DescriptionFor(slices),
                Entries = entries,
            }
            : new BarChartComponent
            {
                Title = Title,
                Description = DescriptionFor(slices),
                Entries = entries,
            };
    }

    private void Log(EraAnalytics era, int count, string decision) =>
        Console.WriteLine(
            $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: " +
            $"count={count} -> {decision}");
}

internal static class ChartMerge
{
    public static IReadOnlyList<(string Label, int Value)> Merge(
        IReadOnlyList<(string Label, int Value)> entries,
        double otherThreshold = 0.03, // Values that make up <= 3% of total get merged
        int maxNamed = 10)
    {
        var total = entries.Sum(e => e.Value);
        if (total <= 0) return entries;

        var ordered = entries.OrderByDescending(e => e.Value).ToList();

        var kept = new List<(string Label, int Value)>();
        var otherTotal = 0;
        var otherCount = 0;

        foreach (var e in ordered)
        {
            if (kept.Count < maxNamed && e.Value / (double)total >= otherThreshold)
                kept.Add(e);
            else
            {
                otherTotal += e.Value;
                otherCount++;
            }
        }

        if (otherCount > 0)
            kept.Add(("Other", otherTotal));

        return kept;
    }
}