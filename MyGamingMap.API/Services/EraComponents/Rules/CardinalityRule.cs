namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public abstract class CardinalityRule<T> : IEraComponentRule
    where T : MapCategoryAnalytic
{
    protected abstract string EntityKey { get; }

    protected abstract IReadOnlyList<T> Entities(EraAnalytics era);
    protected abstract EnrichedPlayerGame? RepresentativeGame(EraAnalytics era, T entity);
    protected abstract string Title { get; }
    protected abstract string DescriptionFor(RankingMetric metric);

    // Changed from a single string to a list of Stats, allowing for multiple stats per card
    protected abstract List<Stat> BuildStats(EraAnalytics era, T entity, RankingMetric metric);

    private const int CalloutMax = 4;
    private const int CountdownMax = 10;
    private const double MinScore = 0.15;

    public string DataSource => $"cardinality:{EntityKey}";

    public bool IsEligible(EraAnalytics era)
    {
        var all = Entities(era);

        if (all.Count == 0)
        {
            Log(era, 0, "ineligible (no entries)");
            return false;
        }

        if (all.Count <= CalloutMax)
        {
            Log(era, all.Count, "callout, unit=hours");
            return true;
        }

        var (hours, games) = Scores(all);
        var metric = hours >= games ? RankingMetric.Hours : RankingMetric.GamesPlayed;
        var unit = metric == RankingMetric.Hours ? "hours" : "games played";
        var best = Math.Max(hours, games);

        if (best < MinScore)
        {
            Log(era, all.Count, $"ineligible (best {best:F3} < {MinScore:F3})");
            return false;
        }

        Log(era, all.Count, $"countdown, unit={unit}");
        return true;
    }

    public EraComponent Build(EraAnalytics era)
    {
        var all = Entities(era);

        return all.Count <= CalloutMax
            ? BuildCallout(era, all)
            : BuildCountdown(era, all);
    }

    private CalloutComponent BuildCallout(EraAnalytics era, IReadOnlyList<T> all)
    {
        var shuffled = all
            .OrderBy(_ => Random.Shared.Next())
            .ToList();

        var entries = shuffled
            .Select(e =>
            {
                var repGame = RepresentativeGame(era, e);
                return new CalloutEntry
                {
                    Label = e.Name,
                    ImageUrl = repGame?.IGDBGame?.CoverId, // Pull game cover for the representative image
                    Stats = BuildStats(era, e, RankingMetric.Hours),
                };
            })
            .ToList();

        return new CalloutComponent
        {
            Title = Title,
            Description = DescriptionFor(RankingMetric.Hours),
            Entries = entries,
        };
    }

    private CountdownComponent BuildCountdown(EraAnalytics era, IReadOnlyList<T> all)
    {
        var (hours, games) = Scores(all);
        var metric = hours >= games ? RankingMetric.Hours : RankingMetric.GamesPlayed;

        Func<T, double> key = metric == RankingMetric.Hours
            ? e => e.HoursPlayed
            : e => e.GamesPlayed;

        var total = all.Sum(key);

        var ordered = all.OrderByDescending(key).Take(CountdownMax).ToList();

        var entries = new List<CountdownEntry>(ordered.Count);
        double? prevValue = null;
        int prevRank = 0;

        for (int i = 0; i < ordered.Count; i++)
        {
            var e = ordered[i];
            var value = key(e);

            // Competition ranking: ties share the best rank, next rank skips.
            int rank = (prevValue is not null && value == prevValue) ? prevRank : i + 1;

            prevValue = value;
            prevRank = rank;

            var repGame = RepresentativeGame(era, e);

            entries.Add(new CountdownEntry
            {
                Rank = rank,
                Label = e.Name,
                ImageUrl = repGame?.IGDBGame?.CoverId,
                Stats = BuildStats(era, e, metric),
                Share = total > 0 ? value / total : null,
            });
        }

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

    private void Log(EraAnalytics era, int count, string decision)
    {
        Console.WriteLine(
            $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: " +
            $"count={count} -> {decision}");
    }

    public double Strength(EraAnalytics era)
    {
        var all = Entities(era);
        if (all.Count < 2) return 0;

        var (hours, games) = Scores(all);
        return Math.Max(hours, games);
    }
}