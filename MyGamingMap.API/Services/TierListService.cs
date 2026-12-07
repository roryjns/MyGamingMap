using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services;

/// <summary>
/// Builds the player's review-rating tier list.
/// Map-era analytics deliberately do not use this service; they do not need
/// review-rating breakdowns for every era.
/// </summary>
public static class TierListService
{
    private const int MaxGamesPerTier = 105;

    private static readonly (string Name, double Min, double Max)[] Tiers =
    [
        ("S", 90.0, double.MaxValue),
        ("A", 82.0, 90.0),
        ("B", 75.0, 82.0),
        ("C", 69.0, 75.0),
        ("D", 64.0, 69.0),
        ("E", 60.0, 64.0),
        ("F", double.MinValue, 60.0)
    ];

    public static TierList? CalculateTierList(
        IReadOnlyCollection<EnrichedPlayerGame> enrichedGames,
        IReadOnlyCollection<EnrichedPlayerGame> distinctGames)
    {
        var gamesWithRatings = enrichedGames
            .Where(game => game.IGDBGame?.ReviewRating.HasValue == true)
            .ToList();

        if (gamesWithRatings.Count == 0)
            return null;

        // Category statistics are based on concept-level games, while the game
        // cards are deduplicated by IGDB ID to avoid listing the same IGDB game
        // more than once when PSN has separate platform entries.
        var distinctGamesWithRatings = distinctGames
            .Where(game => game.IGDBGame?.ReviewRating.HasValue == true)
            .ToList();

        var distinctIGDBGamesWithRatings = gamesWithRatings
            .GroupBy(game => game.IGDBGame!.IGDBId)
            .Select(group => group
                .OrderByDescending(game => game.PlayerGame.PlayHours.GetValueOrDefault())
                .First())
            .ToList();

        var totalRatedHours = distinctGamesWithRatings
            .Sum(game => game.PlayerGame.PlayHours ?? 0);

        var ratingTiers = Tiers
            .Select(tier => new
            {
                Tier = tier,
                Games = distinctGamesWithRatings
                    .Where(game => IsInTier(game, tier.Min, tier.Max))
                    .ToList()
            })
            .Where(item => item.Games.Count > 0)
            .Select(item => CalculateRatingTier(
                item.Tier.Name,
                item.Tier.Min,
                item.Tier.Max,
                item.Games,
                distinctGamesWithRatings.Count,
                totalRatedHours,
                distinctIGDBGamesWithRatings))
            .ToList();

        var averageReviewRating = distinctIGDBGamesWithRatings
            .Average(game => game.IGDBGame!.ReviewRating!.Value);
        var averageReviewTier = GetAverageReviewTier(averageReviewRating);

        return new TierList
        {
            AverageReviewRating = averageReviewRating,
            AverageReviewTier = averageReviewTier,
            RatingTiers = ratingTiers
        };
    }

    private static ReviewRatingTier CalculateRatingTier(
        string tierName,
        double minimumRating,
        double maximumRating,
        IReadOnlyCollection<EnrichedPlayerGame> categoryGames,
        int totalRatedGames,
        double totalRatedHours,
        IReadOnlyCollection<EnrichedPlayerGame> distinctIGDBGames)
    {
        var gamesWithPlaytime = categoryGames
            .Where(game => game.PlayerGame.PlayHours.HasValue)
            .ToList();

        var gamesWithSessions = categoryGames
            .Where(game => game.PlayerGame.PlayCount.HasValue)
            .ToList();

        var totalSessions = categoryGames.Sum(game => game.PlayerGame.PlayCount ?? 0);
        var hoursPlayed = gamesWithPlaytime.Sum(game => game.PlayerGame.PlayHours!.Value);

        var trophyGames = categoryGames
            .SelectMany(game => game.PlayerGame.TrophyData.Select(trophy => new TrophyGame
            {
                Game = game,
                Trophy = trophy
            }))
            .Where(item => item.Trophy.Progress > 0)
            .ToList();

        var totalCompletion = TrophyAnalyticsHelper.CalculateTotalCompletion(
            trophyGames.Select(item => item.Trophy));

        var progress = trophyGames
            .Select(item => (double)item.Trophy.Progress)
            .ToList();

        var platinumsEarned = trophyGames.Count(item => item.Trophy.EarnedTrophies.Platinum >= 1);
        var platinumsAvailable = trophyGames.Count(item => item.Trophy.DefinedTrophies.Platinum > 0);

        var tierGames = distinctIGDBGames
            .Where(game => IsInTier(game, minimumRating, maximumRating))
            .OrderByDescending(game => game.IGDBGame!.ReviewCount.GetValueOrDefault())
            .Take(MaxGamesPerTier)
            .OrderByDescending(game => game.IGDBGame!.ReviewRating!.Value)
            .Select(game => new TierListEntry
            {
                Label = game.IGDBGame!.Name,
                CoverId = game.IGDBGame.CoverId,
                ReviewRating = game.IGDBGame.ReviewRating!.Value
            })
            .ToList();

        var gamesPlayed = categoryGames.Count;
        var breadth = totalRatedGames > 0
            ? (double)gamesPlayed / totalRatedGames * 100
            : 0;
        var investment = totalRatedHours > 0
            ? hoursPlayed / totalRatedHours * 100
            : 0;

        return new ReviewRatingTier
        {
            Name = tierName,
            GamesPlayed = gamesPlayed,
            HoursPlayed = hoursPlayed,
            SessionsPlayed = totalSessions,
            AverageHoursPerGame = CalculateAverage(gamesWithPlaytime.Select(game => game.PlayerGame.PlayHours!.Value)),
            MedianHoursPerGame = CalculateMedian(gamesWithPlaytime.Select(game => game.PlayerGame.PlayHours!.Value)),
            AverageSessionsPerGame = CalculateAverage(gamesWithSessions.Select(game => (double)game.PlayerGame.PlayCount!.Value)),
            MedianSessionsPerGame = CalculateMedian(gamesWithSessions.Select(game => (double)game.PlayerGame.PlayCount!.Value)),
            AverageSessionLength = totalSessions > 0 ? hoursPlayed / totalSessions : 0,
            TotalCompletion = totalCompletion,
            AverageCompletion = CalculateAverage(progress),
            GamesCompleted = trophyGames
                .Where(item => item.Trophy.Progress >= 100)
                .Select(TrophyAnalyticsHelper.GetGameKey)
                .Count(),
            PlatinumsEarned = platinumsEarned,
            PlatinumsAvailable = platinumsAvailable,
            PlatinumRate = platinumsAvailable > 0
                ? (double)platinumsEarned / platinumsAvailable * 100
                : 0,
            Breadth = breadth,
            Investment = investment,
            CategoryRelevance = (breadth * 0.5) + (investment * 0.5),
            Games = tierGames
        };
    }

    private static bool IsInTier(EnrichedPlayerGame game, double minimumRating, double maximumRating)
    {
        var rating = game.IGDBGame!.ReviewRating!.Value;
        return rating >= minimumRating && rating < maximumRating;
    }

    private static string GetAverageReviewTier(double averageReviewRating)
    {
        var tier = Tiers.First(item =>
            averageReviewRating >= item.Min && averageReviewRating < item.Max);

        if (tier.Name == "S")
            return tier.Name;

        var range = tier.Max - tier.Min;
        var third = range / 3.0;

        if (averageReviewRating >= tier.Max - third)
            return tier.Name + "+";

        if (averageReviewRating < tier.Min + third)
            return tier.Name + "-";

        return tier.Name;
    }

    private static double CalculateAverage(IEnumerable<double> values)
    {
        var list = values.ToList();
        return list.Count > 0 ? list.Average() : 0;
    }

    private static double CalculateMedian(IEnumerable<double> values)
    {
        var ordered = values.OrderBy(value => value).ToList();

        if (ordered.Count == 0)
            return 0;

        var middle = ordered.Count / 2;
        return ordered.Count % 2 == 0
            ? (ordered[middle - 1] + ordered[middle]) / 2.0
            : ordered[middle];
    }
}
