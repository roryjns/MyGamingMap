namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public enum RankingMetric
{
    Hours,
    GamesPlayed,
}

public abstract class CountdownRule : IEraComponentRule
{
    protected abstract string EntityKey { get; }
    protected abstract string Title { get; } // Added Title

    public string DataSource => $"countdown:{EntityKey}";
    public abstract double Strength(EraAnalytics era);
    public abstract bool IsEligible(EraAnalytics era);
    public abstract EraComponent Build(EraAnalytics era);
}

public abstract class CountdownRule<T> : CountdownRule
    where T : MapCategoryAnalytic
{
    protected abstract IReadOnlyList<T> Entities(EraAnalytics era);
    protected abstract EnrichedPlayerGame? RepresentativeGame(EraAnalytics era, T entity);
    protected abstract string DescriptionFor(RankingMetric metric);

    private const int MinEntries = 5;
    private const int MaxEntries = 10;
    private const double MinScore = 0.15;

    private static int CountdownSize(int available) =>
        available >= MaxEntries ? MaxEntries : MinEntries;

    public sealed override bool IsEligible(EraAnalytics era)
    {
        var all = Entities(era);

        if (all.Count < MinEntries)
        {
            Log(era, null, null,
                $"ineligible (only {all.Count} {EntityKey}, need {MinEntries})");
            return false;
        }

        var (hours, games) = Scores(all);
        var metric = hours >= games
            ? RankingMetric.Hours
            : RankingMetric.GamesPlayed;
        var unit = metric == RankingMetric.Hours ? "hours" : "games played";
        var best = Math.Max(hours, games);

        if (best < MinScore)
        {
            Log(era, hours, games,
                $"ineligible (best {best:F3} < {MinScore:F3}, unit={unit})");
            return false;
        }

        Log(era, hours, games, $"countdown, unit={unit}");
        return true;
    }

    public sealed override EraComponent Build(EraAnalytics era)
    {
        var all = Entities(era);
        var (hours, games) = Scores(all);

        var metric = hours >= games ? RankingMetric.Hours : RankingMetric.GamesPlayed;
        var unit = metric == RankingMetric.Hours ? "hours" : "games played";

        var key = metric == RankingMetric.Hours
            ? (Func<T, double>)(e => e.HoursPlayed)
            : e => e.GamesPlayed;

        var total = all.Sum(key);
        var size = CountdownSize(all.Count);

        var sorted = all
        .OrderByDescending(key)
        .Take(size)
        .ToList();

            var entries = new List<CountdownEntry>(sorted.Count);

            for (int i = 0; i < sorted.Count; i++)
            {
                var e = sorted[i];
                var value = key(e);

                // Competition ranking: tied values share the best rank, next rank skips.
                // i == 0 → rank 1. Otherwise, if value equals the previous value, same rank;
                // else rank = i + 1 (the 1-based position, which already accounts for ties
                // because i counts tied siblings).
                int rank;
                if (i == 0)
                    rank = 1;
                else if (value == key(sorted[i - 1]))
                    rank = entries[i - 1].Rank;
                else
                    rank = i + 1;

                var repGame = RepresentativeGame(era, e);

                entries.Add(new CountdownEntry
                {
                    Rank = rank,
                    Label = e.Name,
                    ImageUrl = repGame?.IGDBGame?.CoverId,
                    Stats = [new Stat { Value = value, Unit = unit }],
                    Share = total > 0 ? value / total : null,
                });
            }

        // Reverse the list so the highest rank is first and Rank 1 is last
        entries.Reverse();

        return new CountdownComponent
        {
            Title = Title,
            Description = DescriptionFor(metric),
            Entries = entries,
        };
    }

    private static (double Hours, double Games) Scores(IReadOnlyList<T> all) =>
        (IEraComponentRule.ScoreMetric(all, e => e.HoursPlayed),
         IEraComponentRule.ScoreMetric(all, e => e.GamesPlayed));

    private void Log(EraAnalytics era, double? hours, double? games, string decision)
    {
        var h = hours is null ? "n/a" : hours.Value.ToString("F3");
        var g = games is null ? "n/a" : games.Value.ToString("F3");

        Console.WriteLine(
            $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: " +
            $"hours={h}, gamesPlayed={g} -> {decision}");
    }

    public override double Strength(EraAnalytics era)
    {
        var all = Entities(era);
        if (all.Count < 2) return 0;
        var (hours, games) = Scores(all);
        return Math.Max(hours, games);
    }
}