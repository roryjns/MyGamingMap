namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class AbandonedGamesRule : IEraComponentRule
{
    public string DataSource => "abandoned-games";

    private const int CalloutMax = 5;
    private const int MinQuizDistractors = 2;

    // Near-miss bands for the quiz: games that are abandoned-shaped on time
    // but slightly too engaged on hours or progress to count as abandoned.
    private const int QuizNearMissHoursMargin = 5;     // 15–20 hours
    private const int QuizNearMissProgressMargin = 20; // 20–40% progress

    private const string Title = "The Games You Left Behind";
    private const string Description = "You gave these games a shot, but they never quite stuck.";

    public double Strength(EraAnalytics era)
    {
        var abandoned = era.AbandonedGames;
        if (abandoned.Count == 0) return 0;

        if (abandoned.Count == 1)
        {
            var nearMissCount = QuizNearMisses(era, abandoned[0].Game).Count();
            if (nearMissCount >= MinQuizDistractors)
                return 0.35 + 0.4 * Math.Min(nearMissCount / 7.0, 1.0);

            return 0.2;
        }

        var quantity = Math.Min(abandoned.Count / 20.0, 1.0);
        var depth = abandoned.Average(AbandonDepth);
        return 0.4 * quantity + 0.6 * depth;
    }

    public bool IsEligible(EraAnalytics era)
    {
        var count = era.AbandonedGames.Count;
        if (count >= 2) return true;

        // A single abandoned game is only worth a component if it can be a quiz.
        if (count == 1)
            return QuizNearMisses(era, era.AbandonedGames[0].Game).Count() >= MinQuizDistractors;

        return false;
    }
    public EraComponent Build(EraAnalytics era)
    {
        var abandoned = era.AbandonedGames
            .OrderByDescending(a => a.DaysSinceLastPlayed)
            .ToList();

        // One abandoned game: ask the user to spot it among near-misses,
        // provided there are enough near-misses for a 3-option quiz.
        if (abandoned.Count == 1)
        {
            var distractors = QuizNearMisses(era, abandoned[0].Game).ToList();
            if (distractors.Count >= MinQuizDistractors)
                return BuildQuiz(era, abandoned[0].Game, distractors);
        }

        // A handful: a shuffled callout (no implied ranking).
        if (abandoned.Count <= CalloutMax)
            return BuildCallout(era, abandoned);

        // Many: a grid of all of them (no implied ranking, and the two-axis
        // notion of "abandoned" doesn't produce a clean single-axis order).
        return BuildGrid(abandoned);
    }

    private static double AbandonDepth(AbandonedGame a)
    {
        var timeScore = Math.Clamp(
            (a.DaysSinceLastPlayed - MapPlayerAnalyticsService.MinimumDaysSincePlayedForAbandoned)
                / (730.0 - MapPlayerAnalyticsService.MinimumDaysSincePlayedForAbandoned),
            0, 1);

        var progressScore = Math.Clamp(
            1 - a.TrophyProgress / MapPlayerAnalyticsService.MaximumTrophyProgressForAbandoned,
            0, 1);

        var hours = a.Game.PlayerGame.PlayHours ?? 0;
        var hoursScore = Math.Clamp(
    (hours - MapPlayerAnalyticsService.MinimumHoursPlayedForAbandoned)
        / (MapPlayerAnalyticsService.MaximumHoursPlayedForAbandoned - MapPlayerAnalyticsService.MinimumHoursPlayedForAbandoned),
    0, 1);

        return (timeScore + progressScore + hoursScore) / 3;
    }

    // ── Quiz ────────────────────────────────────────────────────────────────

    private static QuizComponent BuildQuiz(
        EraAnalytics era,
        EnrichedPlayerGame correct,
        IReadOnlyList<EnrichedPlayerGame> distractors)
    {
        // Deterministic per era: the distractor set and option order are
        // stable across refreshes.
        var rng = new Random(HashCode.Combine("abandoned-games", era.Start));

        var ordered = distractors
            .OrderByDescending(g => QuizProximity(g))
            .Take(Quiz.OptionCount - 1)
            .ToList();

        return Quiz.Build(
            "Which game did you abandon?",
            correct,
            $"You stopped short at {Math.Floor((decimal)correct.PlayerGame.PlayHours!)} hours played and {correct.PlayerGame.TrophyData[0].Progress}% trophy completion.",
            ordered,
            seed: HashCode.Combine("abandoned-games", era.Start));
    }

    private static IEnumerable<EnrichedPlayerGame> QuizNearMisses(
    EraAnalytics era,
    EnrichedPlayerGame accepted)
    {
        var acceptedName = accepted.PlayerGame.Name;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var g in era.MergedGamesStarted)
        {
            var name = g.PlayerGame.Name;

            // Exclude the correct answer, and skip any game we've already yielded
            // (the same title can appear on multiple platforms / as multiple rows).
            if (string.Equals(name, acceptedName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!seen.Add(name))
                continue;

            if (!g.PlayerGame.LastPlayed.HasValue) continue;
            if (g.PlayerGame.TrophyData is not { Count: > 0 }) continue;

            var daysSince = (DateTime.UtcNow - g.PlayerGame.LastPlayed.Value).Days;
            if (daysSince < MapPlayerAnalyticsService.MinimumDaysSincePlayedForAbandoned) continue;

            var hours = g.PlayerGame.PlayHours ?? 0;
            var progress = MaxTrophyProgress(g);
            if (progress <= 0) continue;

            var tooPlayed =
                hours > MapPlayerAnalyticsService.MaximumHoursPlayedForAbandoned
                && hours <= MapPlayerAnalyticsService.MaximumHoursPlayedForAbandoned + QuizNearMissHoursMargin;

            var tooComplete =
                progress > MapPlayerAnalyticsService.MaximumTrophyProgressForAbandoned
                && progress <= MapPlayerAnalyticsService.MaximumTrophyProgressForAbandoned + QuizNearMissProgressMargin;

            if (tooPlayed || tooComplete)
                yield return g;
        }
    }

    private static double QuizProximity(EnrichedPlayerGame g)
    {
        var hours = g.PlayerGame.PlayHours ?? 0;
        var progress = MaxTrophyProgress(g);

        var hoursOver = Math.Max(0, hours - MapPlayerAnalyticsService.MinimumHoursPlayedForAbandoned);
        var progressOver = Math.Max(0, progress - MapPlayerAnalyticsService.MaximumTrophyProgressForAbandoned);

        var hoursDev = Math.Min(hoursOver / 20.0, 1);
        var progressDev = Math.Min(progressOver / 30.0, 1);

        // The closest engagement axis dominates: a game barely over on one
        // axis is confusable even if it's far over on the other.
        return 1 - Math.Min(hoursDev, progressDev);
    }

    // ── Callout ─────────────────────────────────────────────────────────────

    private static CalloutComponent BuildCallout(EraAnalytics era, IReadOnlyList<AbandonedGame> all)
    {
        var rng = new Random(HashCode.Combine("abandoned-games", era.Start));

        var entries = all
            .OrderBy(_ => rng.Next())
            .Select(a => new CalloutEntry
            {
                Label = a.Game.PlayerGame.Name,
                ImageUrl = a.Game.IGDBGame?.CoverId,
                Stats = [
                    new Stat
                    {
                        Value = Math.Round(a.Game.PlayerGame.PlayHours ?? 0),
                        Unit = (a.Game.PlayerGame.PlayHours ?? 0) == 1 ? "hour" : "hours",
                    },
                    new Stat
                    {
                        Value = Math.Round(a.TrophyProgress),
                        Unit = "% complete",
                    },
                ],
                Platforms = Platforms(a),
            })
            .ToList();

        return new CalloutComponent
        {
            Title = Title,
            Description = Description,
            Entries = entries,
        };
    }

    // ── Grid ────────────────────────────────────────────────────────────────

    private static GridComponent BuildGrid(IReadOnlyList<AbandonedGame> all)
    {
        return new GridComponent
        {
            Title = Title,
            Description = Description,
            Entries = [.. all.Select(a => new GridEntry
            {
                Label = a.Game.PlayerGame.Name,
                ImageUrl = a.Game.PlayerGame.GameHubCoverUrl,
                Platform = a.Game.PlayerGame.Platform,
                Stat = new Stat
                {
                    Value = a.TrophyProgress,
                    Unit = "% trophy completion",
                },
                // Abandoned games are incomplete by definition.
                PlatinumEarned = false,
                HundredPercentEarned = false,
            })],
        };
    }

    private static List<string> Platforms(AbandonedGame a) =>
        [.. a.Game.PlayerGame.Platform
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Distinct()];

    private void Log(EraAnalytics era, int count, string decision) =>
        Console.WriteLine(
            $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: " +
            $"count={count} -> {decision}");

    private static double MaxTrophyProgress(EnrichedPlayerGame g) =>
        g.PlayerGame.TrophyData
            .Where(t => t.Progress > 0)
            .Select(t => t.Progress)
            .DefaultIfEmpty(0)
            .Max();
}