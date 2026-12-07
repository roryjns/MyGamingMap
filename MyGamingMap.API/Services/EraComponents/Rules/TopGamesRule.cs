namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class TopGamesRule : IEraComponentRule
{
    public string DataSource => "top-games";

    private const int CalloutMax = 4;
    private const int CountdownMax = 10;

    // A clear winner leads by at least this ratio on hours.
    private const double ClearFirstRatio = 1.5;
    // A near-miss is a game with at least this fraction of the winner's hours.
    private const double NearMissHoursFraction = 0.5;

    public bool IsEligible(EraAnalytics era)
    {
        var games = era.MostPlayedGames;
        if (games.Count == 0) return false;

        // Quiz case: a clear winner with enough near-misses for a quiz.
        if (TryGetQuizContext(era, out _))
            return true;

        return true;
    }

    public EraComponent Build(EraAnalytics era)
    {
        var games = era.MostPlayedGames;

        if (TryGetQuizContext(era, out var quiz) && quiz is { } quizContext)
        {
            var component = TryBuildQuiz(era, quizContext.Winner, quizContext.NearMisses);
            if (component is not null) return component;
        }

        return games.Count <= CalloutMax
            ? BuildCallout(games)
            : BuildCountdown(games);
    }

    public double Strength(EraAnalytics era)
    {
        var games = era.MostPlayedGames;
        if (games.Count < 2) return 0;

        // Quiz case: score on near-miss availability, not the winner's hours.
        if (TryGetQuizContext(era, out var quiz))
            return 0.6 + 0.2 * Math.Min((quiz.GetValueOrDefault().NearMisses.Count - 2) / 4.0, 1.0);

        var baseScore = IEraComponentRule.ScoreMetric(games, g => g.Game.PlayerGame.PlayHours ?? 0);
        return Math.Min(baseScore + 0.2, 1.0);
    }

    // ── Quiz context ────────────────────────────────────────────────────────

    private static bool TryGetQuizContext(
        EraAnalytics era,
        out (MostPlayedGame Winner, IReadOnlyList<MostPlayedGame> NearMisses)? context)
    {
        context = null;

        var games = era.MostPlayedGames
            .OrderByDescending(g => g.Game.PlayerGame.PlayHours ?? 0)
            .ToList();

        if (games.Count < 2) return false;

        var winnerHours = games[0].Game.PlayerGame.PlayHours ?? 0;
        var runnerUpHours = games[1].Game.PlayerGame.PlayHours ?? 0;

        if (winnerHours < ClearFirstRatio * runnerUpHours) return false;

        var nearMisses = games
            .Skip(1)
            .Where(g => (g.Game.PlayerGame.PlayHours ?? 0) >= winnerHours * NearMissHoursFraction)
            .ToList();

        if (nearMisses.Count < Quiz.OptionCount - 1) return false;

        context = (games[0], nearMisses);
        return true;
    }

    private static QuizComponent? TryBuildQuiz(
        EraAnalytics era,
        MostPlayedGame winner,
        IReadOnlyList<MostPlayedGame> nearMisses)
    {
        var correct = winner.Game;
        var distractors = nearMisses
            .OrderByDescending(g => g.Game.PlayerGame.PlayHours ?? 0)
            .Take(Quiz.OptionCount - 1)
            .Select(g => g.Game)
            .ToList();

        if (distractors.Count < Quiz.OptionCount - 1) return null;

        return Quiz.Build(
            "Which game did you play the most this era?",
            correct,
            $"You played it for {Math.Floor((decimal)winner.Game.PlayerGame.PlayHours!)} hours.",
            distractors,
            seed: HashCode.Combine("top-games", era.Start));
    }

    private static CalloutComponent BuildCallout(
        IReadOnlyList<MostPlayedGame> games)
    {
        var shuffled = games
            .OrderBy(_ => Random.Shared.Next())
            .ToList();

        var entries = shuffled
            .Select(mpg =>
            {
                var hours = mpg.Game.PlayerGame.PlayHours ?? 0;
                return new CalloutEntry
                {
                    Label = mpg.Game.PlayerGame.Name,
                    ImageUrl = mpg.Game.IGDBGame?.CoverId, // Added ImageUrl
                    Stats =
                    [
                        new Stat { Value = Math.Round(hours), Unit = hours > 1 ? "hours" : "hour" },
                        new Stat { Value = mpg.Game.PlayerGame.PlayCount ?? 0, Unit = (mpg.Game.PlayerGame.PlayCount ?? 0) > 1 ? "sessions" : "session" }
                    ],
                    Platforms = [.. mpg.Game.PlayerGame.Platform
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(p => p.Trim())
                        .Distinct()]
                };
            })
            .ToList();

        return new CalloutComponent
        {
            Title = "The games that defined this era.",
            Description = "Your most played games.",
            Entries = entries,
        };
    }

    private static CountdownComponent BuildCountdown(
        IReadOnlyList<MostPlayedGame> games)
    {
        var total = games.Sum(m => m.Game.PlayerGame.PlayHours ?? 0);

        var entries = games
            .Take(CountdownMax)
            .Select((mpg, idx) =>
            {
                var hours = mpg.Game.PlayerGame.PlayHours ?? 0;
                var sessions = mpg.Game.PlayerGame.PlayCount ?? 0;
                return new CountdownEntry
                {
                    Rank = idx + 1,
                    Label = mpg.Game.PlayerGame.Name,
                    ImageUrl = mpg.Game.IGDBGame?.CoverId,
                    Stats =
                    [
                        new Stat { Value = Math.Floor(hours), Unit = hours > 1 ? "hours" : "hour" },
                        new Stat { Value = sessions, Unit = sessions > 1 ? "sessions" : "session" }
                    ],
                    Share = total > 0 ? hours / total : null,
                    Platforms = [.. mpg.Game.PlayerGame.Platform
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(p => p.Trim())
                        .Distinct()]
                };
            })
            .ToList();

        entries.Reverse();

        return new CountdownComponent
        {
            Title = "The games that defined this era.",
            Description = "Your most played games, ranked by hours played.",
            Entries = entries,
        };
    }
}