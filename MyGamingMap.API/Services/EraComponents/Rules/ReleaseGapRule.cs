namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public abstract class ReleaseGapRule : IEraComponentRule
{
    protected abstract string EntityKey { get; }
    protected abstract IReadOnlyList<ReleaseGapGame> Entities(EraAnalytics era);

    /// True if larger DaysAfterRelease ranks higher (long-after), false for soon-after.
    protected abstract bool LargerIsBetter { get; }

    protected abstract string Title { get; }
    protected abstract string Description { get; }

    private const int CalloutMax = 4;
    private const int CountdownMax = 10;

    protected abstract bool NearMiss(EraAnalytics era, EnrichedPlayerGame g);
    protected abstract double Proximity(EnrichedPlayerGame g);
    protected abstract double MaxProximity { get; }

    public string DataSource => $"countdown:{EntityKey}";

    public double Strength(EraAnalytics era)
    {
        var all = Entities(era);
        if (all.Count == 0) return 0;

        // Quiz case: one accepted game with enough near-misses is the most
        // engaging shape. Score it on near-miss count, not accepted count
        // (which is 1 and would score 0.1 under the callout/countdown formula).
        if (all.Count == 1)
        {
            var correctName = all[0].Game.PlayerGame.Name;
            var nearMissCount = era.MergedGamesStarted
                .Where(g => !string.Equals(g.PlayerGame.Name, correctName, StringComparison.OrdinalIgnoreCase))
                .Count(g => NearMiss(era, g));

            if (nearMissCount >= Quiz.OptionCount - 1)
                return 0.6 + 0.2 * Math.Min((nearMissCount - 2) / 4.0, 1.0);

            return 0.2;
        }

        return IEraComponentRule.CountStrength(all.Count, CountdownMax);
    }

    public bool IsEligible(EraAnalytics era)
    {
        var all = Entities(era);

        if (all.Count == 0)
        {
            Log(era, all.Count, "ineligible (no entries)");
            return false;
        }

        if (all.Count == 1)
        {
            var correctName = all[0].Game.PlayerGame.Name;
            var nearMissCount = era.MergedGamesStarted
                .Where(g => !string.Equals(g.PlayerGame.Name, correctName, StringComparison.OrdinalIgnoreCase))
                .Count(g => NearMiss(era, g));

            if (nearMissCount < Quiz.OptionCount - 1)
            {
                Log(era, all.Count, $"ineligible (1 entry, only {nearMissCount} near-misses)");
                return false;
            }

            Log(era, all.Count, "quiz (spot the one)");
            return true;
        }

        Log(era, all.Count, all.Count <= CalloutMax ? "callout" : "countdown");
        return true;
    }

    public EraComponent Build(EraAnalytics era)
    {
        var all = Entities(era);

        if (all.Count == 1)
            return BuildQuiz(era, all[0]);

        if (all.Count <= CalloutMax)
            return BuildCallout(era, all);

        if (ShouldUseGrid(era, all))    // ← pass era
            return BuildGrid(era, all);

        return BuildCountdown(era, all);
    }

    private QuizComponent BuildQuiz(EraAnalytics era, ReleaseGapGame only)
    {
        var correct = only.Game;
        var correctName = correct.PlayerGame.Name;

        // Distractors: games in the near-miss band, closest to the boundary
        // first. This is what makes the quiz hard — "any other game" would be
        // trivially easy to rule out.
        var distractors = era.MergedGamesStarted
            .Where(g => !string.Equals(g.PlayerGame.Name, correctName, StringComparison.OrdinalIgnoreCase))
            .Where(g => NearMiss(era, g))
            .OrderByDescending(Proximity)
            .Take(Quiz.OptionCount - 1)
            .ToList();

        var question = LargerIsBetter
            ? "Which game did you play long after release?"
            : "Which game did you play right as it released?";

        var releaseGap = FormatReleaseGap((int)only.DaysAfterRelease);

        var explanation = LargerIsBetter
            ? $"You started playing {only.Game.PlayerGame.Name} a whole {releaseGap} after release."
            : $"You started playing {only.Game.PlayerGame.Name} only {releaseGap} after release.";

        return Quiz.Build(
            question,
            correct,
            explanation,
            distractors,
            seed: HashCode.Combine(EntityKey, era.Start));
    }

    private string FormatDaysAfterRelease(double days)
    {
        if (LargerIsBetter)
        {
            int years = (int)days / 365;
            int months = (int)days % 365 / 30;

            return $"{years} {(years == 1 ? "yr" : "yrs")}" +
                   (months > 0 ? $" {months} mo." : "");
        }

        return $"{Math.Floor(days):N0}";
    }

    private static string FormatReleaseGap(int days)
    {
        if (days >= 365)
        {
            int years = days / 365;
            int months = days % 365 / 30;

            return $"{years} {(years == 1 ? "year" : "years")}" +
                   (months > 0 ? $" {months} {(months == 1 ? "month" : "months")}" : "");
        }

        if (days >= 30)
        {
            int months = days / 30;
            int remainingDays = days % 30;

            return $"{months} {(months == 1 ? "month" : "months")}" +
                   (remainingDays > 0 ? $" {remainingDays} {(remainingDays == 1 ? "day" : "days")}" : "");
        }

        int remainingMinutes = days * 24 * 60;

        return $"{days} {(days == 1 ? "day" : "days")}" +
               (remainingMinutes > 0 ? $" {remainingMinutes:N0} minutes" : "");
    }

    private bool ShouldUseGrid(EraAnalytics era, IReadOnlyList<ReleaseGapGame> all)
    {
        var ordered = Ordered(all, shuffle: false, era: era).ToList();

        // Condition 1: split tie at the countdown boundary.
        if (ordered.Count > CountdownMax)
        {
            var tenth = ordered[CountdownMax - 1].DaysAfterRelease;
            var eleventh = ordered[CountdownMax].DaysAfterRelease;
            if (tenth == eleventh) return true;
        }

        // Condition 2: any value appearing 4+ times in the top CountdownMax.
        var top = ordered.Take(CountdownMax);
        var cluster = top
            .GroupBy(g => g.DaysAfterRelease)
            .Any(group => group.Count() >= 4);
        if (cluster) return true;

        return false;
    }

    private CalloutComponent BuildCallout(EraAnalytics era, IReadOnlyList<ReleaseGapGame> all)
    {
        var shuffled = Ordered(all, shuffle: true, era: era).ToList();

        var entries = shuffled
            .Select(g => new CalloutEntry
            {
                Label = g.Game.PlayerGame.Name,
                ImageUrl = g.Game.IGDBGame?.CoverId,
                Stats = CreateStats(g.DaysAfterRelease),
                Platforms = Platforms(g.Game.PlayerGame.Platform),
            })
            .ToList();

        return new CalloutComponent
        {
            Title = Title,
            Description = Description,
            Entries = entries,
        };
    }

    private CountdownComponent BuildCountdown(EraAnalytics era, IReadOnlyList<ReleaseGapGame> all)
    {
        var ordered = Ordered(all, shuffle: false, era: era).Take(CountdownMax).ToList();

        var entries = new List<CountdownEntry>(ordered.Count);
        double? prevValue = null;
        int prevRank = 0;

        for (int i = 0; i < ordered.Count; i++)
        {
            var e = ordered[i];
            var value = e.DaysAfterRelease;

            int rank = (prevValue is not null && value == prevValue) ? prevRank : i + 1;

            prevValue = value;
            prevRank = rank;

            entries.Add(new CountdownEntry
            {
                Rank = rank,
                Label = e.Game.PlayerGame.Name,
                ImageUrl = e.Game?.IGDBGame?.CoverId,
                Stats = CreateStats(value),
                Share = null,
            });
        }

        entries.Reverse();

        return new CountdownComponent
        {
            Title = Title,
            Description = Description,
            Entries = entries,
        };
    }

    private GridComponent BuildGrid(EraAnalytics era, IReadOnlyList<ReleaseGapGame> all)
    {
        var ordered = Ordered(all, shuffle: false, era: era).ToList();

        return new GridComponent
        {
            Title = Title,
            Description = Description,
            Entries = [.. ordered.Select(g => new GridEntry
            {
                Label = g.Game.PlayerGame.Name,
                ImageUrl = !string.IsNullOrWhiteSpace(g.Game.PlayerGame.GameHubCoverUrl)
                    ? g.Game.PlayerGame.GameHubCoverUrl
                    : g.Game.IGDBGame?.CoverId,
                Platform = g.Game.PlayerGame.Platform,
                Stat = new Stat
                {
                    Value = Math.Floor(g.DaysAfterRelease),
    Unit = FormatDaysAfterRelease(g.DaysAfterRelease),
                },
            })],
        };
    }

    private IEnumerable<ReleaseGapGame> Ordered(
        IReadOnlyList<ReleaseGapGame> all,
        bool shuffle,
        EraAnalytics era)
    {
        var ordered = LargerIsBetter
            ? all.OrderByDescending(g => g.DaysAfterRelease)
            : all.OrderBy(g => g.DaysAfterRelease);

        if (!shuffle) return ordered;

        // Deterministic per era, so the callout doesn't reshuffle on refresh.
        var rng = new Random(HashCode.Combine(EntityKey, era.Start, "callout"));
        return ordered.OrderBy(_ => rng.Next());
    }

    private List<Stat> CreateStats(double days) =>
        [
            new Stat
            {
                Value = Math.Floor(days),
                Unit = DaysAfterReleaseUnit(days),
                Label = LargerIsBetter ? $"{FormatDaysAfterRelease(days)} after release" : null,
            }
        ];

    private static List<string> Platforms(string platform) =>
        [.. platform
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Distinct()];

    private void Log(EraAnalytics era, int count, string decision) =>
        Console.WriteLine(
            $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: " +
            $"count={count} -> {decision}");

    private static string DaysAfterReleaseUnit(double days) =>
        Math.Floor(days) == 1 ? "day after release" : "days after release";
}

public sealed class PlayedSoonAfterReleaseRule : ReleaseGapRule
{
    private const int SoonCutoffDays = 30;
    private const int NearMissMaxDays = 60;

    protected override string EntityKey => "played soon after release";

    protected override IReadOnlyList<ReleaseGapGame> Entities(EraAnalytics era) =>
        era.IGDBAnalytics.ReleaseDateAnalytics.PlayedSoonAfterRelease;

    protected override bool LargerIsBetter => false;

    protected override string Title => "Early adopter";
    protected override string Description =>
        "You jumped into these games right as they released. Were they worth the hype?";

    protected override bool NearMiss(EraAnalytics era, EnrichedPlayerGame g)
    {
        var days = DaysAfterRelease(g);
        return days is >= SoonCutoffDays and <= NearMissMaxDays;
    }

    protected override double Proximity(EnrichedPlayerGame g) =>
        NearMissMaxDays - (DaysAfterRelease(g) ?? NearMissMaxDays);

    protected override double MaxProximity => NearMissMaxDays - SoonCutoffDays;

    private static double? DaysAfterRelease(EnrichedPlayerGame g)
    {
        if (g.PlayerGame.FirstPlayed is null) return null;
        var release = GameMetadataService.GetReleaseDate(g);
        if (release is null) return null;

        return (g.PlayerGame.FirstPlayed.Value.Date
            - release.Value.ToDateTime(TimeOnly.MinValue)).TotalDays;
    }
}

public sealed class PlayedLongAfterReleaseRule : ReleaseGapRule
{
    private const int LongNearMissMinYears = 1;
    private const int LongNearMissMaxYears = 2;

    protected override string EntityKey => "played long after release";

    protected override IReadOnlyList<ReleaseGapGame> Entities(EraAnalytics era) =>
        era.IGDBAnalytics.ReleaseDateAnalytics.PlayedLongAfterRelease;

    protected override bool LargerIsBetter => true;

    protected override string Title => "Late to the party";
    protected override string Description =>
        "You got to these games long after they released. Were they worth the wait?";

    protected override bool NearMiss(EraAnalytics era, EnrichedPlayerGame g)
    {
        var days = DaysAfterRelease(g);
        if (days is null) return false;
        return days.Value >= LongNearMissMinYears * 365.0
            && days.Value <= LongNearMissMaxYears * 365.0;
    }

    protected override double Proximity(EnrichedPlayerGame g)
    {
        var days = DaysAfterRelease(g);
        return days is null ? 0 : days.Value - LongNearMissMinYears * 365.0;
    }

    protected override double MaxProximity =>
        (LongNearMissMaxYears - LongNearMissMinYears) * 365.0;

    private static double? DaysAfterRelease(EnrichedPlayerGame g)
    {
        if (g.PlayerGame.FirstPlayed is null) return null;
        var release = GameMetadataService.GetReleaseDate(g);
        if (release is null) return null;

        return (g.PlayerGame.FirstPlayed.Value.Date
            - release.Value.ToDateTime(TimeOnly.MinValue)).TotalDays;
    }
}