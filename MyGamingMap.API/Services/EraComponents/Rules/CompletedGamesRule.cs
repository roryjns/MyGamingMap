namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class CompletedGamesRule : IEraComponentRule
{
    public string DataSource => "completed-games";

    private const int CalloutMax = 4;
    private const int GridMax = 48;
    private const int GridStrengthMax = 30;
    private const int MinQuizDistractors = 2;
    private const double NearMissMinProgress = 70;

    private const string Title = "Your Trophy Completions";
    private const string Description = "The games you completed this era.";

    public bool IsEligible(EraAnalytics era) => era.CompletedGames.Count > 0;

    public double Strength(EraAnalytics era) =>
        IEraComponentRule.CountStrength(era.CompletedGames.Count, GridStrengthMax);

    public EraComponent Build(EraAnalytics era)
    {
        var all = era.CompletedGames.ToList();

        // One completed game: ask the user to spot it among near-misses,
        // provided there are enough near-misses for a 3-option quiz.
        if (all.Count == 1)
        {
            var distractors = QuizNearMisses(era, all[0]).ToList();
            if (distractors.Count >= MinQuizDistractors)
                return BuildQuiz(era, all[0], distractors);
        }

        return all.Count <= CalloutMax
            ? BuildCallout(all)
            : BuildGrid(all);
    }

    // ── Callout / grid ──────────────────────────────────────────────────────

    private static CalloutComponent BuildCallout(IReadOnlyList<EnrichedPlayerGame> all)
    {
        var entries = all
            .Select(g => new CalloutEntry
            {
                Label = g.PlayerGame.Name,
                ImageUrl = g.IGDBGame?.CoverId,
                Stats = CalloutStats(g),
            })
            .ToList();

        return new CalloutComponent
        {
            Title = Title,
            Description = all.Count == 1
                ? "You saw this one through to completion. Nice work!"
                : Description,
            Entries = entries,
        };
    }

    private static GridComponent BuildGrid(IReadOnlyList<EnrichedPlayerGame> all)
    {
        return new GridComponent
        {
            Title = Title,
            Description = Description,
            Entries = [.. all.Select(ToGridEntry)],
        };
    }

    private static List<Stat> CalloutStats(EnrichedPlayerGame g)
    {
        var trophies = g.PlayerGame.TrophyData;
        var platinum = trophies.Sum(t => t.EarnedTrophies.Platinum);

        if (platinum > 0)
            return [new Stat { Value = platinum, Unit = "platinum" }];

        var progress = trophies.Max(t => t.Progress);
        return [new Stat { Value = progress, Unit = "% complete" }];
    }

    private static GridEntry ToGridEntry(EnrichedPlayerGame g)
    {
        return new GridEntry
        {
            Label = g.PlayerGame.Name,
            ImageUrl = !string.IsNullOrWhiteSpace(g.PlayerGame.GameHubCoverUrl)
                ? g.PlayerGame.GameHubCoverUrl
                : g.PlayerGame.ImageUrl,
            Platform = g.PlayerGame.Platform,
            PlatinumEarned = g.PlayerGame.TrophyData.Sum(t => t.EarnedTrophies.Platinum) > 0,
            HundredPercentEarned = g.PlayerGame.TrophyData.Any(t => t.Progress >= 100),
        };
    }

    // ── Quiz ────────────────────────────────────────────────────────────────

    private static QuizComponent BuildQuiz(
        EraAnalytics era,
        EnrichedPlayerGame correct,
        IReadOnlyList<EnrichedPlayerGame> distractors)
    {
        var ordered = distractors
            .OrderByDescending(QuizProximity)
            .Take(Quiz.OptionCount - 1)
            .ToList();

        var completedSet = correct.PlayerGame.TrophyData
        .Where(t => t.Progress >= 100)
        .OrderByDescending(t => t.LastTrophyEarned)
        .FirstOrDefault();

        // Distinguish platinum from 100% without a platinum: a platinum-earning
        // completion has at least one platinum in EarnedTrophies.
        var gotPlatinum = completedSet!.EarnedTrophies.Platinum > 0;
        var achievement = gotPlatinum ? "the platinum trophy" : "100% completion";
        var when = completedSet.LastTrophyEarned is { } date ? $" on {date:d MMM yyyy}" : "";

        var explanation = $"You earned {achievement} on {when}.";

        return Quiz.Build(
            "Which game did you complete this era?",
            correct,
            explanation,
            ordered,
            seed: HashCode.Combine("completed-games", era.Start));
    }

    private static IEnumerable<EnrichedPlayerGame> QuizNearMisses(
        EraAnalytics era,
        EnrichedPlayerGame accepted)
    {
        var acceptedName = accepted.PlayerGame.Name;

        foreach (var g in era.MergedGamesStarted)
        {
            if (string.Equals(g.PlayerGame.Name, acceptedName, StringComparison.OrdinalIgnoreCase))
                continue;

            var trophies = g.PlayerGame.TrophyData;
            if (trophies is not { Count: > 0 }) continue;

            // Near-miss: high progress (>= 70%) and the last trophy was
            // earned during the era. This mirrors the original predicate.
            var isNearMiss = trophies.Any(t =>
                t.Progress >= NearMissMinProgress &&
                t.LastTrophyEarned.HasValue &&
                t.LastTrophyEarned.Value >= era.Start &&
                t.LastTrophyEarned.Value < era.End);

            if (isNearMiss)
                yield return g;
        }
    }

    private static double QuizProximity(EnrichedPlayerGame g)
    {
        // Higher progress = closer to completion = more confusable.
        return g.PlayerGame.TrophyData
            .Select(t => t.Progress)
            .DefaultIfEmpty(0)
            .Max();
    }
}