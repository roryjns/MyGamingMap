namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class SingleDayGamesRule : IEraComponentRule
{
    public string DataSource => "single-day-games";

    private const int CalloutMax = 4;
    private const int GridStrengthMax = 10;
    private const int GridMax = 48;
    private const int MinQuizDistractors = 2;

    private const int NearMissMaxSpanDays = 5;

    private const string Title = "One and Done";
    private const string Description = "You knocked these games out in a single day.";

    public bool IsEligible(EraAnalytics era) => era.SingleDayGames.Count > 0;

    public double Strength(EraAnalytics era)
    {
        var all = era.SingleDayGames;
        if (all.Count == 0) return 0;

        // Quiz case: one single-day game with enough near-misses is the most
        // engaging shape, because "which one did you beat in a day?" has exactly
        // one answer. Score it on the near-miss count, not the single-day count
        // (which is 1 and would score 0.1 under the grid formula).
        if (all.Count == 1)
        {
            var nearMissCount = QuizNearMisses(era, all[0]).Count();
            if (nearMissCount >= MinQuizDistractors)
            {
                // 2 near-misses (the minimum) → 0.5, 6+ → 1.0. Same shape as
                // QuizRule's quantity term.
                return 0.5 + 0.5 * Math.Min(nearMissCount / 6.0, 1.0);
            }
            // No quiz possible (too few near-misses), so it'll be a 1-card
            // callout — a weak component. Score it low.
            return 0.3;
        }

        // Callout / grid: more single-day games = a richer grid. Saturate at
        // GridStrengthMax (10), same as the old GameListRule.
        return IEraComponentRule.CountStrength(all.Count, GridStrengthMax);
    }

    public EraComponent Build(EraAnalytics era)
    {
        var all = era.SingleDayGames.ToList();

        // One single-day game: ask the user to spot it among near-misses,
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
                ? "You managed to finish this game in a single day. Not bad!"
                : Description,
            Entries = entries,
        };
    }

    private static GridComponent BuildGrid(IReadOnlyList<EnrichedPlayerGame> all)
    {
        var ordered = all
            .OrderBy(g => g.PlayerGame.PlayHours ?? double.MaxValue)
            .ToList();

        return new GridComponent
        {
            Title = Title,
            Description = Description,
            Entries = [.. ordered.Select(ToGridEntry)],
        };
    }

    private static List<Stat> CalloutStats(EnrichedPlayerGame g) =>
        [
            new Stat
            {
                Label = FormatPlayHours(g.PlayerGame.PlayHours),
                Value = Math.Floor(g.PlayerGame.PlayHours ?? 0),
                Unit = Math.Floor(g.PlayerGame.PlayHours ?? 0) > 1 ? "hours" : "hour",
            },
            new Stat
            {
                Label = FormatCalloutDate(g.PlayerGame.FirstPlayed!.Value),
                Value = 0,
                Unit = "day",
            }
        ];

    private static GridEntry ToGridEntry(EnrichedPlayerGame g)
    {
        var trophies = g.PlayerGame.TrophyData;
        return new GridEntry
        {
            Label = g.PlayerGame.Name,
            ImageUrl = !string.IsNullOrWhiteSpace(g.PlayerGame.GameHubCoverUrl)
                ? g.PlayerGame.GameHubCoverUrl
                : g.PlayerGame.ImageUrl,
            Platform = g.PlayerGame.Platform,
            Stat = new Stat
            {
                Label = FormatPlayHours(g.PlayerGame.PlayHours),
                Value = Math.Floor(g.PlayerGame.PlayHours ?? 0),
                Unit = g.PlayerGame.PlayHours > 1 ? "hours" : "hour",
            },
            PlatinumEarned = trophies.Sum(t => t.EarnedTrophies.Platinum) > 0,
            HundredPercentEarned = trophies.Any(t => t.Progress >= 100),
        };
    }

    private static string FormatPlayHours(double? playHours)
    {
        if (playHours is null) return "0 hours";

        var totalMinutes = (int)Math.Round(playHours.Value * 60);
        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;

        return (hours, minutes) switch
        {
            (0, 0) => "0 hours",
            (0, _) => $"{minutes} mins",
            (_, 0) => $"{hours} hours",
            _ => $"{hours} hours {minutes} mins",
        };
    }

    private static string FormatCalloutDate(DateTime date)
    {
        var suffix = date.Day switch
        {
            11 or 12 or 13 => "th",
            _ when date.Day % 10 == 1 => "st",
            _ when date.Day % 10 == 2 => "nd",
            _ when date.Day % 10 == 3 => "rd",
            _ => "th",
        };

        return $"{date.Day}{suffix} {date:MMM yyyy}";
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

        return Quiz.Build(
            "Which game did you beat in a single day?",
            correct,
            $"You beat {correct.PlayerGame.Name} in {FormatPlayHours(correct.PlayerGame.PlayHours)} on {FormatFirstPlayed(correct.PlayerGame.FirstPlayed!.Value)}.",
            ordered,
            seed: HashCode.Combine("single-day-games", era.Start));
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

            var pg = g.PlayerGame;
            if (pg.FirstPlayed is null || pg.LastPlayed is null) continue;

            var span = (pg.LastPlayed.Value - pg.FirstPlayed.Value).TotalDays;
            if (span <= 1) continue;                  // the accepted set already covers ≤ 1 day
            if (span > NearMissMaxSpanDays) continue; // too long to be "almost a single day"

            if (!pg.TrophyData.Any(t => t.Progress >= 100)) continue;

            yield return g;
        }
    }

    private static double QuizProximity(EnrichedPlayerGame g)
    {
        var span = (g.PlayerGame.LastPlayed!.Value - g.PlayerGame.FirstPlayed!.Value).TotalDays;
        return NearMissMaxSpanDays - span; // span 2 → 3, span 5 → 0
    }

    private static string FormatFirstPlayed(DateTime firstPlayed)
    {
        var day = firstPlayed.Day;
        var suffix = day switch
        {
            11 or 12 or 13 => "th",           // the teens are all "th"
            _ when day % 10 == 1 => "st",
            _ when day % 10 == 2 => "nd",
            _ when day % 10 == 3 => "rd",
            _ => "th",
        };

        return $"the {day}{suffix} of {firstPlayed:MMMM yyyy}";
    }
}