using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services;

/// <summary>
/// Calculates only the IGDB-derived statistics consumed by map-era
/// component rules and era summaries.
/// </summary>
public static class MapIGDBAnalyticsService
{
    private static List<EnrichedPlayerGame> WithIGDB(IEnumerable<EnrichedPlayerGame> games)
        => [.. games.Where(game => game.IGDBGame is not null)];

    public static MapIGDBAnalytics CalculateEraAnalytics(
        IEnumerable<EnrichedPlayerGame> games,
        int franchiseCount,
        int developerCount,
        int publisherCount)
    {
        // Filter unmapped games once. All era calculations below share this list.
        var gameList = WithIGDB(games);

        return new MapIGDBAnalytics
        {
            FranchiseAnalytics = CalculateFranchiseAnalytics(gameList, franchiseCount),
            GameModeAnalytics = CalculateGameModeAnalytics(gameList),
            GenreAnalytics = CalculateGenreAnalytics(gameList),
            ThemeAnalytics = CalculateThemeAnalytics(gameList),
            DeveloperAnalytics = CalculateDeveloperAnalytics(gameList, developerCount),
            PublisherAnalytics = CalculatePublisherAnalytics(gameList, publisherCount),
            AgeRatingAnalytics = CalculateAgeRatingAnalytics(gameList),
            ReleaseDateAnalytics = CalculateReleaseDateAnalytics(gameList)
        };
    }

    private static List<FranchiseAnalytic> CalculateFranchiseAnalytics(
        List<EnrichedPlayerGame> games,
        int franchiseCount)
    {
        // Get the unique set of games associated with each franchise.
        var franchiseGameSets = games
            .SelectMany(game => game.IGDBGame!.Franchises
                .Where(franchise => !string.IsNullOrWhiteSpace(franchise))
                .Select(franchise => new
                {
                    Franchise = franchise,
                    Game = game
                }))
            .GroupBy(item => item.Franchise, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Franchise = group.First().Franchise,
                Games = group
                    .Select(item => item.Game)
                    .DistinctBy(GetConceptGroupKey)
                    .ToList()
            })
            .ToList();

        // Merge franchise names that are associated with exactly the same games.
        var franchiseGroups = franchiseGameSets
            .GroupBy(item => string.Join(
                "|",
                item.Games
                    .Select(GetConceptGroupKey)
                    .OrderBy(id => id)))
            .ToList();

        var franchiseNameMap = franchiseGroups
            .SelectMany(group =>
            {
                var mergedName = string.Join(
                    " / ",
                    group.Select(item => item.Franchise).OrderBy(name => name));

                return group.Select(item => new
                {
                    OriginalName = item.Franchise,
                    MergedName = mergedName
                });
            })
            .ToDictionary(
                item => item.OriginalName,
                item => item.MergedName,
                StringComparer.OrdinalIgnoreCase);

        var topFranchisesCount = franchiseCount switch
        {
            < 5 => 1,
            < 10 => 2,
            < 15 => 3,
            < 25 => 4,
            < 30 => 5,
            _ => 10
        };

        return [.. CalculateCategoryAnalytics(
                games,
                game => game.IGDBGame!.Franchises
                    .Where(franchise => franchiseNameMap.ContainsKey(franchise))
                    .Select(franchise => franchiseNameMap[franchise])
                    .Distinct(),
                name => new FranchiseAnalytic { Name = name })
            .OrderByDescending(analytic => analytic.CategoryRelevance)
            .Take(topFranchisesCount)];
    }

    private static List<GameModeAnalytic> CalculateGameModeAnalytics(List<EnrichedPlayerGame> games)
    {
        return [.. CalculateCategoryAnalytics(
                games,
                game =>
                {
                    var modes = game.IGDBGame!.GameModes.ToList();
                    var hasSinglePlayer = modes.Contains(
                        "Single player",
                        StringComparer.OrdinalIgnoreCase);

                    if (hasSinglePlayer && modes.Count == 1)
                        return ["Single player only"];

                    if (!hasSinglePlayer)
                        return ["Multiplayer only"];

                    if (modes.Count > 1)
                        return ["Single player + Multiplayer"];

                    return modes;
                },
                name => new GameModeAnalytic { Name = name })
            .OrderByDescending(analytic => analytic.CategoryRelevance)];
    }

    private static List<GenreAnalytic> CalculateGenreAnalytics(List<EnrichedPlayerGame> games)
    {
        return [.. CalculateCategoryAnalytics(
                games,
                game => game.IGDBGame!.Genres,
                name => new GenreAnalytic { Name = name })
            .OrderByDescending(analytic => analytic.CategoryRelevance)];
    }

    private static List<ThemeAnalytic> CalculateThemeAnalytics(List<EnrichedPlayerGame> games)
    {
        return [.. CalculateCategoryAnalytics(
                games,
                game => game.IGDBGame!.Themes,
                name => new ThemeAnalytic { Name = name })
            .OrderByDescending(analytic => analytic.CategoryRelevance)];
    }

    private static List<CompanyAnalytic> CalculateDeveloperAnalytics(
        List<EnrichedPlayerGame> games,
        int developerCount)
    {
        var topDevelopersCount = developerCount switch
        {
            < 5 => 1,
            < 10 => 2,
            < 15 => 3,
            < 25 => 4,
            < 50 => 5,
            _ => 10
        };

        var nameMap = BuildNameMap(games, game => game.IGDBGame!.Developers);

        return [.. CalculateCategoryAnalytics(
                games,
                game => game.IGDBGame!.Developers
                    .Where(developer => nameMap.ContainsKey(developer))
                    .Select(developer => nameMap[developer])
                    .Distinct(),
                name => new CompanyAnalytic { Name = name })
            .OrderByDescending(analytic => analytic.CategoryRelevance)
            .Take(topDevelopersCount)];
    }

    private static List<CompanyAnalytic> CalculatePublisherAnalytics(
        List<EnrichedPlayerGame> games,
        int publisherCount)
    {
        var topPublishersCount = publisherCount switch
        {
            < 5 => 1,
            < 10 => 2,
            < 15 => 3,
            < 25 => 4,
            < 50 => 5,
            _ => 10
        };

        var nameMap = BuildNameMap(games, game => game.IGDBGame!.Publishers);

        return [.. CalculateCategoryAnalytics(
                games,
                game => game.IGDBGame!.Publishers
                    .Where(publisher => nameMap.ContainsKey(publisher))
                    .Select(publisher => nameMap[publisher])
                    .Distinct(),
                name => new CompanyAnalytic { Name = name })
            .OrderByDescending(analytic => analytic.CategoryRelevance)
            .Take(topPublishersCount)];
    }

    private static AgeRatingAnalytics CalculateAgeRatingAnalytics(List<EnrichedPlayerGame> games)
    {
        return new AgeRatingAnalytics
        {
            ESRBRatingAnalytics = [.. CalculateCategoryAnalytics(
                    games,
                    game => string.IsNullOrWhiteSpace(game.IGDBGame!.ESRB_Rating)
                        ? []
                        : [game.IGDBGame.ESRB_Rating],
                    name => new AgeRatingAnalytic { Name = name })
                .OrderByDescending(analytic => analytic.CategoryRelevance)],

            PEGIRatingAnalytics = [.. CalculateCategoryAnalytics(
                    games,
                    game => game.IGDBGame!.PEGI_Rating.HasValue &&
                            game.IGDBGame.PEGI_Rating.Value > 0
                        ? [game.IGDBGame.PEGI_Rating.Value.ToString()]
                        : [],
                    name => new AgeRatingAnalytic { Name = name })
                .OrderByDescending(analytic => analytic.CategoryRelevance)]
        };
    }

    private static ReleaseDateAnalytics CalculateReleaseDateAnalytics(List<EnrichedPlayerGame> games)
    {
        var releaseDates = games.ToDictionary(
            game => game,
            GameMetadataService.GetReleaseDate);

        var gamesWithReleaseDates = games
            .Where(game => releaseDates[game].HasValue)
            .ToList();

        var releaseGaps = games
            .Where(game =>
                releaseDates[game].HasValue &&
                game.PlayerGame.FirstPlayed.HasValue)
            .Select(game => new
            {
                Game = game,
                GapDays = (
                    game.PlayerGame.FirstPlayed!.Value.Date -
                    releaseDates[game]!.Value.ToDateTime(TimeOnly.MinValue)
                ).TotalDays
            })
            .Where(item => item.GapDays >= 0)
            .ToList();

        return new ReleaseDateAnalytics
        {
            ReleaseYearAnalytics = [.. CalculateCategoryAnalytics(
                    gamesWithReleaseDates,
                    game => [releaseDates[game]!.Value.Year.ToString()],
                    name => new ReleaseYearAnalytic { Name = name })
                .OrderBy(analytic => int.Parse(analytic.Name))],

            PlayedSoonAfterRelease = [.. releaseGaps
                .Where(item => item.GapDays <= 21)
                .OrderBy(item => item.GapDays)
                .Select(item => new ReleaseGapGame
                {
                    Game = item.Game,
                    ReleaseDate = releaseDates[item.Game]!.Value,
                    DaysAfterRelease = item.GapDays
                })],

            PlayedLongAfterRelease = [.. releaseGaps
                .Where(item => item.GapDays >= 1825)
                .OrderByDescending(item => item.GapDays)
                .Select(item => new ReleaseGapGame
                {
                    Game = item.Game,
                    ReleaseDate = releaseDates[item.Game]!.Value,
                    DaysAfterRelease = item.GapDays
                })]
        };
    }

    private static List<TAnalytic> CalculateCategoryAnalytics<TAnalytic>(
        List<EnrichedPlayerGame> games,
        Func<EnrichedPlayerGame, IEnumerable<string>> categorySelector,
        Func<string, TAnalytic> analyticFactory)
        where TAnalytic : MapCategoryAnalytic
    {
        var totalGames = games.Count;
        var totalHours = games.Sum(game => game.PlayerGame.PlayHours ?? 0);

        var categoryGroups = games
            .SelectMany(game => categorySelector(game)
                .Where(category => !string.IsNullOrWhiteSpace(category))
                .Select(category => new
                {
                    Category = category,
                    Game = game
                }))
            .GroupBy(item => item.Category, StringComparer.OrdinalIgnoreCase);

        var results = new List<TAnalytic>();

        foreach (var group in categoryGroups)
        {
            var gamesPlayed = group.Count();
            var hoursPlayed = group.Sum(item => item.Game.PlayerGame.PlayHours ?? 0);

            var breadth = totalGames > 0
                ? (double)gamesPlayed / totalGames * 100
                : 0;

            var investment = totalHours > 0
                ? hoursPlayed / totalHours * 100
                : 0;

            var analytic = analyticFactory(group.First().Category);
            analytic.GamesPlayed = gamesPlayed;
            analytic.HoursPlayed = hoursPlayed;
            analytic.CategoryRelevance = (breadth * 0.5) + (investment * 0.5);

            results.Add(analytic);
        }

        return results;
    }

    private static long GetConceptGroupKey(EnrichedPlayerGame game)
    {
        return game.PlayerGame.ConceptId
            ?? game.IGDBGame?.IGDBId
            ?? 0;
    }

    /// <summary>
    /// Merges entity names that are associated with exactly the same set of games.
    /// </summary>
    private static Dictionary<string, string> BuildNameMap(
        List<EnrichedPlayerGame> games,
        Func<EnrichedPlayerGame, IEnumerable<string>> entitySelector)
    {
        var entityGameSets = games
            .SelectMany(game => entitySelector(game)
                .Where(entity => !string.IsNullOrWhiteSpace(entity))
                .Select(entity => new { Entity = entity, Game = game }))
            .GroupBy(item => item.Entity, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Name = group.First().Entity,
                Games = group
                    .Select(item => item.Game)
                    .DistinctBy(GetConceptGroupKey)
                    .ToList()
            })
            .ToList();

        var entityGroups = entityGameSets
            .GroupBy(item => string.Join(
                "|",
                item.Games
                    .Select(GetConceptGroupKey)
                    .OrderBy(id => id)))
            .ToList();

        return entityGroups
            .SelectMany(group =>
            {
                var mergedName = string.Join(
                    " / ",
                    group.Select(item => item.Name).OrderBy(name => name));

                return group.Select(item => new
                {
                    OriginalName = item.Name,
                    MergedName = mergedName
                });
            })
            .ToDictionary(
                item => item.OriginalName,
                item => item.MergedName,
                StringComparer.OrdinalIgnoreCase);
    }
}
