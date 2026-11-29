namespace MyGamingMap.API.Services.EraComponents;

using MyGamingMap.API.Models.DTOs;
using MyGamingMap.API.Services.EraComponents.Rules;

public interface IEraComponentRule
{
    string DataSource { get; }
    double Strength(EraAnalytics era);
    bool IsEligible(EraAnalytics era);
    EraComponent Build(EraAnalytics era);

    // ── Shared helpers ───────────────────────────────────────────────────

    internal static EnrichedPlayerGame? FindRepresentativeGame(
        EraAnalytics ea,
        string? developer = null,
        string? publisher = null,
        string? franchise = null)
    {
        // Category names can be merged ("DC Comics / Batman") when multiple
        // entities share the same game set. Match on any of the segments.
        static bool MatchesAny(IReadOnlyList<string> values, string name) =>
            name.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(segment => values.Contains(segment, StringComparer.OrdinalIgnoreCase));

        return ea.MergedGamesStarted
            .Where(g =>
            {
                var igdb = g.IGDBGame;
                if (igdb is null) return false;

                if (developer is not null && MatchesAny(igdb.Developers, developer))
                    return true;
                if (publisher is not null && MatchesAny(igdb.Publishers, publisher))
                    return true;
                if (franchise is not null && MatchesAny(igdb.Franchises, franchise))
                    return true;
                return false;
            })
            .OrderByDescending(g => OverlapWithEra(g, ea.Start, ea.End))
            .ThenByDescending(g => g.PlayerGame.PlayHours)
            .FirstOrDefault();
    }

    private static TimeSpan OverlapWithEra(
        EnrichedPlayerGame game, DateTime eraStart, DateTime eraEndExclusive)
    {
        var fp = game.PlayerGame.FirstPlayed;
        var lp = game.PlayerGame.LastPlayed;
        if (fp is null || lp is null) return TimeSpan.Zero;

        var overlapStart = fp.Value > eraStart ? fp.Value : eraStart;
        var overlapEnd = lp.Value < eraEndExclusive ? lp.Value : eraEndExclusive;
        return overlapEnd > overlapStart ? overlapEnd - overlapStart : TimeSpan.Zero;
    }

    internal static double ScoreMetric<T>(
        IEnumerable<T> entities, Func<T, double> valueSelector)
    {
        var values = entities
            .Select(valueSelector)
            .Where(v => v > 0)
            .OrderByDescending(v => v)
            .ToList();

        if (values.Count < 2) return 0;

        var total = values.Sum();
        if (total <= 0) return 0;

        var shares = values.Select(v => v / total).ToList();
        var hhi = shares.Sum(s => s * s);
        var n = shares.Count;
        var normalizedHhi = (hhi - 1.0 / n) / (1.0 - 1.0 / n);
        var gap = (values[0] - values[1]) / values[0];
        return 0.6 * normalizedHhi + 0.4 * gap;
    }

    public static double SpanDays(EnrichedPlayerGame g)
    {
        var fp = g.PlayerGame.FirstPlayed;
        var lp = g.PlayerGame.LastPlayed;
        if (!fp.HasValue || !lp.HasValue) return 0;
        return (lp.Value - fp.Value).TotalDays;
    }

    // ── Strength helpers ─────────────────────────────────────────────────

    /// Normalized count: 0 at 0 entries, 1 at `cap` entries.
    /// Use for rules whose only strength signal is "how many entries we have".
    internal static double CountStrength(int count, int cap)
    {
        if (cap <= 0 || count <= 0) return 0;
        return 1.0 - Math.Exp(-count / (double)cap);
    }

    /// Merge-then-score: shared by ChartRule, BarChartRule and the bespoke
    /// bar rules. Excludes the synthetic "Other" slice.
    internal static double MergedChartStrength<T>(
        IReadOnlyList<T> entries, Func<T, (string Label, int Value)> project)
    {
        var raw = entries.Select(project).ToList();
        var merged = ChartMerge.Merge(raw);
        var scored = merged.Where(m => m.Label != "Other").ToList();
        if (scored.Count < 2) return 0;
        return ScoreMetric(scored, m => m.Value);
    }
}