using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services;

/// <summary>
/// Calculates PSN activity data consumed by the gaming map.
/// Feature-wide statistics belong in their respective analytics services.
/// </summary>
public static class MapPlayerAnalyticsService
{
    internal const int NewGameDroughtThresholdDays = 90;
    internal const int MinimumDaysSincePlayedForAbandoned = 60;
    internal const double MinimumHoursPlayedForAbandoned = 3;
    internal const double MaximumHoursPlayedForAbandoned = 15;
    internal const int MaximumTrophyProgressForAbandoned = 20;

    public static List<MostPlayedGame> CalculateMostPlayedGames(List<EnrichedPlayerGame> games)
    {
        var gamesWithPlaytime = games
            .Where(game => game.PlayerGame.PlayHours.HasValue && game.PlayerGame.PlayCount.HasValue)
            .ToList();

        var resultCount = gamesWithPlaytime.Count switch
        {
            < 5 => 1,
            < 10 => 2,
            < 15 => 3,
            < 20 => 4,
            < 25 => 5,
            _ => 10
        };

        var totalHoursPlayed = gamesWithPlaytime.Sum(game => game.PlayerGame.PlayHours!.Value);

        return [.. gamesWithPlaytime
            .Select(game => new MostPlayedGame
            {
                Game = game,
                PercentageOfTotalPlaytime = totalHoursPlayed > 0
                    ? game.PlayerGame.PlayHours!.Value / totalHoursPlayed * 100
                    : 0
            })
            .OrderByDescending(game => game.Game.PlayerGame.PlayHours)
            .Take(resultCount)];
    }

    public static List<Drought> CalculateNewGameDroughts(IEnumerable<EnrichedPlayerGame> games)
    {
        var orderedGames = games
            .Where(game =>
                game.PlayerGame.FirstPlayed.HasValue &&
                game.PlayerGame.LastPlayed.HasValue)
            .OrderBy(game => game.PlayerGame.FirstPlayed!.Value)
            .ToList();

        var droughts = new List<Drought>();

        for (var i = 1; i < orderedGames.Count; i++)
        {
            var previous = orderedGames[i - 1];
            var current = orderedGames[i];

            var gapDays = (
                current.PlayerGame.FirstPlayed!.Value -
                previous.PlayerGame.LastPlayed!.Value).Days - 1;

            if (gapDays < NewGameDroughtThresholdDays)
                continue;

            droughts.Add(new Drought
            {
                DurationDays = gapDays,
                LastGameBefore = previous,
                StartDate = previous.PlayerGame.LastPlayed!.Value.Date.AddDays(1),
                EndDate = current.PlayerGame.FirstPlayed!.Value.Date,
                FirstGameAfter = current
            });
        }

        return droughts;
    }

    public static List<AbandonedGame> CalculateAbandonedGames(List<EnrichedPlayerGame> games)
    {
        // Use one timestamp so every game's eligibility and age are evaluated consistently.
        var now = DateTime.UtcNow;
        var cutoffDate = now.AddDays(-MinimumDaysSincePlayedForAbandoned);

        var abandoned = games
            .Where(game =>
                game.PlayerGame.LastPlayed.HasValue &&
                game.PlayerGame.LastPlayed.Value < cutoffDate &&
                game.PlayerGame.PlayHours.HasValue &&
                game.PlayerGame.PlayHours.Value >= MinimumHoursPlayedForAbandoned &&
                game.PlayerGame.PlayHours.Value <= MaximumHoursPlayedForAbandoned &&
                game.PlayerGame.TrophyData is { Count: > 0 })
            .Select(game => new
            {
                Game = game,
                TrophyProgress = game.PlayerGame.TrophyData.Max(trophy => trophy.Progress)
            })
            .Where(game =>
                game.TrophyProgress > 0 &&
                game.TrophyProgress < MaximumTrophyProgressForAbandoned)
            .OrderByDescending(game => game.Game.PlayerGame.PlayHours)
            .Select(game => new AbandonedGame
            {
                Game = game.Game,
                DaysSinceLastPlayed = (now - game.Game.PlayerGame.LastPlayed!.Value).Days,
                TrophyProgress = game.TrophyProgress
            })
            .ToList();

        var resultCount = abandoned.Count switch
        {
            < 5 => abandoned.Count,
            < 10 => 5,
            _ => 10
        };

        return [.. abandoned.Take(resultCount)];
    }

    public static List<EnrichedPlayerGame> CalculateSingleDayGames(List<EnrichedPlayerGame> games)
    {
        return [.. games
            .Where(game =>
                game.PlayerGame.FirstPlayed.HasValue &&
                game.PlayerGame.LastPlayed.HasValue &&
                game.PlayerGame.LastPlayed.Value - game.PlayerGame.FirstPlayed.Value <= TimeSpan.FromHours(24) &&
                game.PlayerGame.PlayHours.HasValue &&
                (
                    game.PlayerGame.PlayHours.Value > MinimumHoursPlayedForAbandoned ||
                    (game.PlayerGame.PlayHours.Value >= 1.0 &&
                     game.PlayerGame.TrophyData.Any(trophy => trophy.Progress >= MaximumTrophyProgressForAbandoned))
                ))
            .OrderByDescending(game => game.PlayerGame.TrophyData.Count != 0
                ? game.PlayerGame.TrophyData.Max(trophy => trophy.Progress)
                : 0)
            .ThenByDescending(game => game.PlayerGame.PlayHours ?? 0)];
    }

    public static double CalculateMedian(IEnumerable<double> values)
    {
        var sortedValues = values.OrderBy(value => value).ToArray();
        if (sortedValues.Length == 0)
            return 0;

        var middle = sortedValues.Length / 2;
        return sortedValues.Length % 2 == 1
            ? sortedValues[middle]
            : (sortedValues[middle - 1] + sortedValues[middle]) / 2.0;
    }
}