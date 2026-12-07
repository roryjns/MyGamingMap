namespace MyGamingMap.API.Models.DTOs;

/// <summary>
/// Associates a game with one of its PSN trophy sets while calculating
/// trophy-based feature statistics.
/// </summary>
public sealed class TrophyGame
{
    public required EnrichedPlayerGame Game { get; init; }
    public required TrophyData Trophy { get; init; }
}

/// <summary>
/// Shared trophy calculations used by the tier list and map analytics.
/// </summary>
public static class TrophyAnalyticsHelper
{
    public static double CalculateTotalCompletion(IEnumerable<TrophyData> trophies)
    {
        var totalDefined = 0;
        var totalEarned = 0;

        foreach (var trophy in trophies)
        {
            totalDefined += trophy.DefinedTrophies.Bronze
                + trophy.DefinedTrophies.Silver
                + trophy.DefinedTrophies.Gold;

            totalEarned += trophy.EarnedTrophies.Bronze
                + trophy.EarnedTrophies.Silver
                + trophy.EarnedTrophies.Gold;
        }

        return totalDefined > 0
            ? (double)totalEarned / totalDefined * 100
            : 0;
    }

    public static string GetGameKey(TrophyGame trophyGame)
    {
        var game = trophyGame.Game;

        return game.PlayerGame.ConceptId?.ToString()
            ?? game.PlayerGame.TitleId
            ?? game.PlayerGame.Name;
    }
}
