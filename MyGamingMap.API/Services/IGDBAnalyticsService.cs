using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services;

public static class IGDBAnalyticsService
{
    public static IGDBAnalytics CalculateIGDBAnalytics(IEnumerable<EnrichedPlayerGame> enrichedGames)
    {
        var games = WithIGDB(enrichedGames);

        /*
        foreach (var game in games)
        {
            game.IGDBGame!.ReviewRating = NormaliseReviewRating(game.IGDBGame.ReviewRating, game.IGDBGame.ReviewCount);
        }
        */

        var distinctGames = EnrichedGameHelper.MergeByConceptId(games);

        var franchiseCount = distinctGames
                    .SelectMany(g => g.IGDBGame!.Franchises)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

        var gameEngineCount = distinctGames
                    .SelectMany(g => g.IGDBGame!.GameEngines)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

        var genreCount = distinctGames
                    .SelectMany(g => g.IGDBGame!.Genres)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

        var themeCount = distinctGames
                    .SelectMany(g => g.IGDBGame!.Themes)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

        var developerCount = distinctGames
                    .SelectMany(g => g.IGDBGame!.Developers)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

        var publisherCount = distinctGames
                    .SelectMany(g => g.IGDBGame!.Publishers)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();

        var analytics = new IGDBAnalytics
        {
            Summary = new Summary
            {
                FranchiseCount = franchiseCount,
                GameEngineCount = gameEngineCount,
                GenreCount = genreCount,
                ThemeCount = themeCount,
                DeveloperCount = developerCount,
                PublisherCount = publisherCount
            },

            FranchiseAnalytics = CalculateFranchiseAnalytics(games, franchiseCount), // Preserves platform specific completion data
            GameEngineAnalytics = CalculateGameEngineAnalytics(games, gameEngineCount),
            GameModeAnalytics = CalculateGameModeAnalytics(games),
            GenreAnalytics = CalculateGenreAnalytics(games),
            ThemeAnalytics = CalculateThemeAnalytics(games),
            DeveloperAnalytics = CalculateDeveloperAnalytics(games, developerCount),
            PublisherAnalytics = CalculatePublisherAnalytics(games, publisherCount),
            AgeRatingAnalytics = CalculateAgeRatingAnalytics(games),
            ReleaseDateAnalytics = CalculateReleaseDateAnalytics(games), // Preserves platform specific release dates
            ReviewRatingAnalytics = CalculateReviewRatingAnalytics(games)
        };

        //analytics.UnexploredGenres = await databaseService.GetUnexploredGenres(distinctGames);
        //analytics.UnexploredThemes = await databaseService.GetUnexploredThemes(distinctGames);

        return analytics;
    }

    private static List<EnrichedPlayerGame> WithIGDB(IEnumerable<EnrichedPlayerGame> games)
        => [.. games.Where(g => g.IGDBGame is not null)];

    public static List<FranchiseAnalytic> CalculateFranchiseAnalytics(IEnumerable<EnrichedPlayerGame> games, int franchiseCount)
    {
        games = WithIGDB(games);

        var gameList = games.ToList();

        // Get the unique set of games associated with each franchise
        var franchiseGameSets = gameList
            .SelectMany(game => game.IGDBGame!.Franchises
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Select(franchise => new
                {
                    Franchise = franchise,
                    Game = game
                }))
            .GroupBy(x => x.Franchise, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                group.First().Franchise,
                Games = group
                    .Select(x => x.Game)
                    .DistinctBy(GetConceptGroupKey)
                    .ToList()
            })
            .ToList();

        // Find franchises which contain exactly the same games
        var franchiseGroups = franchiseGameSets
            .GroupBy(x =>
                string.Join(
                    "|",
                    x.Games
                        .Select(GetConceptGroupKey)
                        .OrderBy(id => id)))
            .ToList();

        // Map every original franchise name to its merged name
        var franchiseNameMap = franchiseGroups
            .SelectMany(group =>
            {
                var mergedName = string.Join(
                    " / ",
                    group
                        .Select(x => x.Franchise)
                        .OrderBy(x => x));

                return group.Select(x => new
                {
                    OriginalName = x.Franchise,
                    MergedName = mergedName
                });
            })
            .ToDictionary(
                x => x.OriginalName,
                x => x.MergedName,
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
            gameList,
            game => game.IGDBGame!.Franchises
                .Where(f => franchiseNameMap.ContainsKey(f))
                .Select(f => franchiseNameMap[f])
                .Distinct(),
            (name, categoryGames) => new FranchiseAnalytic
            {
                Name = name,

                MostPlayedGames = CalculateMostPlayedGames(EnrichedGameHelper.MergeByConceptId(categoryGames)),

                FirstPlayedYear = categoryGames
                    .Where(g => g.PlayerGame.FirstPlayed.HasValue)
                    .Min(g => (int?)g.PlayerGame.FirstPlayed!.Value.Year),

                LastPlayedYear = categoryGames
                    .Where(g => g.PlayerGame.LastPlayed.HasValue)
                    .Max(g => (int?)g.PlayerGame.LastPlayed!.Value.Year)
            })
            .OrderByDescending(x => x.CategoryRelevance)
            .Take(topFranchisesCount)];
    }

    private static List<GameEngineAnalytic> CalculateGameEngineAnalytics(IEnumerable<EnrichedPlayerGame> games, int gameEngineCount)
    {
        games = WithIGDB(games);

        var topGameEnginesCount = gameEngineCount switch
        {
            < 15 => 1,
            < 25 => 3,
            < 50 => 5,
            _ => 10
        };

        return [.. CalculateCategoryAnalytics(
            games,
            game => game.IGDBGame!.GameEngines,
            (name, categoryGames) => new GameEngineAnalytic
            {
                Name = name,
            }
        )
        .OrderByDescending(x => x.CategoryRelevance)
        .Take(topGameEnginesCount)];
    }

    public static List<GameModeAnalytic> CalculateGameModeAnalytics(IEnumerable<EnrichedPlayerGame> games)
    {
        games = WithIGDB(games);

        return [.. CalculateCategoryAnalytics(
            games,
            game =>
            {
                var modes = game.IGDBGame!.GameModes.ToList();

                var hasSinglePlayer = modes.Contains(
                    "Single player",
                    StringComparer.OrdinalIgnoreCase);

                if (hasSinglePlayer && modes.Count == 1)
                {
                    return ["Single player only"];
                }

                if (!hasSinglePlayer)
                {
                    return ["Multiplayer only"];
                }

                if (hasSinglePlayer && modes.Count > 1)
                {
                    return ["Single player + Multiplayer"];
                }

                return modes;
            },
            (name, categoryGames) => new GameModeAnalytic
            {
                Name = name,
                GamesStartedPerYear = CalculateGamesStartedPerYear(categoryGames),
            }
        )
        .OrderByDescending(x => x.CategoryRelevance)];
    }

    public static List<GenreAnalytic> CalculateGenreAnalytics(IEnumerable<EnrichedPlayerGame> games)
    {
        games = WithIGDB(games);

        return [.. CalculateCategoryAnalytics(
            games,
            game => game.IGDBGame!.Genres,
            (name, categoryGames) => new GenreAnalytic
            {
                Name = name,
                //GamesStartedPerYear = CalculateGamesStartedPerYear(categoryGames),
                MostPlayedGames = CalculateMostPlayedGames(categoryGames),
            }
        )
        .OrderByDescending(x => x.CategoryRelevance)];
    }

    public static List<ThemeAnalytic> CalculateThemeAnalytics(IEnumerable<EnrichedPlayerGame> games)
    {
        games = WithIGDB(games);

        return [.. CalculateCategoryAnalytics(
            games,
            game => game.IGDBGame!.Themes,
            (name, categoryGames) => new ThemeAnalytic
            {
                Name = name,
                //GamesStartedPerYear = CalculateGamesStartedPerYear(categoryGames),
                MostPlayedGames = CalculateMostPlayedGames(categoryGames),
            }
        )
        .OrderByDescending(x => x.CategoryRelevance)];
    }

    public static List<CompanyAnalytic> CalculateDeveloperAnalytics(IEnumerable<EnrichedPlayerGame> games, int developerCount)
    {
        games = WithIGDB(games);
        var gameList = games.ToList();

        var topDevelopersCount = developerCount switch
        {
            < 5 => 1,
            < 10 => 2,
            < 15 => 3,
            < 25 => 4,
            < 50 => 5,
            _ => 10
        };

        var nameMap = BuildNameMap(gameList, g => g.IGDBGame!.Developers);

        return [.. CalculateCategoryAnalytics(
            gameList,
            game => game.IGDBGame!.Developers
            .Where(d => nameMap.ContainsKey(d))
            .Select(d => nameMap[d])
            .Distinct(),
            (name, categoryGames) => new CompanyAnalytic
            {
                Name = name,

                FirstPlayedYear = categoryGames
                .Where(g => g.PlayerGame.FirstPlayed.HasValue)
                .Min(g => (int?)g.PlayerGame.FirstPlayed!.Value.Year),

                LastPlayedYear = categoryGames
                    .Where(g => g.PlayerGame.LastPlayed.HasValue)
                    .Max(g => (int?)g.PlayerGame.LastPlayed!.Value.Year)
            }
        )
        .OrderByDescending(x => x.CategoryRelevance)
        .Take(topDevelopersCount)];
    }

    public static List<CompanyAnalytic> CalculatePublisherAnalytics(IEnumerable<EnrichedPlayerGame> games, int publisherCount)
    {
        games = WithIGDB(games);
        var gameList = games.ToList();

        var topPublishersCount = publisherCount switch
        {
            < 5 => 1,
            < 10 => 2,
            < 15 => 3,
            < 25 => 4,
            < 50 => 5,
            _ => 10
        };

        var nameMap = BuildNameMap(gameList, g => g.IGDBGame!.Publishers);

        return [.. CalculateCategoryAnalytics(
        gameList,
        game => game.IGDBGame!.Publishers
            .Where(p => nameMap.ContainsKey(p))
            .Select(p => nameMap[p])
            .Distinct(),
        (name, categoryGames) => new CompanyAnalytic { Name = name })
        .OrderByDescending(x => x.CategoryRelevance)
        .Take(topPublishersCount)];
    }

    public static AgeRatingAnalytics CalculateAgeRatingAnalytics(IEnumerable<EnrichedPlayerGame> games)
    {
        var gameList = WithIGDB(games);

        var pegiRatings = gameList
            .Where(g =>
                g.IGDBGame?.PEGI_Rating.HasValue == true &&
                g.IGDBGame.PEGI_Rating.Value > 0)
            .Select(g => (double)g.IGDBGame!.PEGI_Rating!.Value)
            .ToList();

        var gamesWithWeightedPEGI = gameList
            .Where(g =>
                g.IGDBGame?.PEGI_Rating.HasValue == true &&
                g.IGDBGame.PEGI_Rating.Value > 0 &&
                g.PlayerGame.PlayHours.HasValue &&
                g.PlayerGame.PlayHours.Value > 0)
            .ToList();

        var totalPlaytime = gamesWithWeightedPEGI.Sum(g => g.PlayerGame.PlayHours!.Value);

        return new AgeRatingAnalytics
        {
            ESRBRatingAnalytics = [.. CalculateCategoryAnalytics(
                gameList,
                game => string.IsNullOrWhiteSpace(game.IGDBGame!.ESRB_Rating)
                    ? []
                    : [game.IGDBGame.ESRB_Rating],
                (name, categoryGames) => new AgeRatingAnalytic
                {
                    Name = name,
                    //GamesStartedPerYear = CalculateGamesStartedPerYear(categoryGames),
                }
            )
            .OrderByDescending(x => x.CategoryRelevance)],

            PEGIRatingAnalytics = [.. CalculateCategoryAnalytics(
                gameList,
                game => game.IGDBGame!.PEGI_Rating.HasValue &&
                        game.IGDBGame.PEGI_Rating.Value > 0
                    ? [game.IGDBGame.PEGI_Rating.Value.ToString()!]
                    : [],
                (name, categoryGames) => new AgeRatingAnalytic
                {
                    Name = name,
                    //GamesStartedPerYear = CalculateGamesStartedPerYear(categoryGames),
                }
            )
            .OrderByDescending(x => x.CategoryRelevance)],

            AveragePEGIRating = CalculateAverage(pegiRatings),

            PlaytimeWeightedAgeRating = totalPlaytime > 0
                ? gamesWithWeightedPEGI.Sum(g =>
                    g.IGDBGame!.PEGI_Rating!.Value *
                    g.PlayerGame.PlayHours!.Value
                ) / totalPlaytime
                : 0
        };
    }

    public static ReleaseDateAnalytics CalculateReleaseDateAnalytics(IEnumerable<EnrichedPlayerGame> games, IEnumerable<EnrichedPlayerGame>? gamesStarted = null)
    {
        games = WithIGDB(games);
        var gameList = games.ToList();

        var releaseDates = gameList.ToDictionary(game => game, GameMetadataService.GetReleaseDate);

        var gamesWithReleaseDates = gameList
            .Where(g => releaseDates[g].HasValue)
            .ToList();

        var gaps = games
            .Where(g =>
                releaseDates[g].HasValue &&
                g.PlayerGame.FirstPlayed.HasValue)
            .Select(g => new
            {
                Game = g,
                GapDays = (
                    g.PlayerGame.FirstPlayed!.Value.Date -
                    releaseDates[g]!.Value.ToDateTime(TimeOnly.MinValue)
                ).TotalDays
            })
            .Where(x => x.GapDays >= 0)
            .ToList();

        return new ReleaseDateAnalytics
        {
            GamingAge = CalculateGamingAge(games, releaseDates),

            ReleaseYearAnalytics = [..CalculateCategoryAnalytics(
                gamesWithReleaseDates,
                game => [releaseDates[game]!.Value.Year.ToString()],
                (name, categoryGames) => new ReleaseYearAnalytic
                {
                    Name = name,
                    GamesStartedPerYear = CalculateGamesStartedPerYear(categoryGames),
                }
            )
            .OrderBy(x => int.Parse(x.Name))],

            AverageReleaseDate = CalculateAverageReleaseDate(
                gamesWithReleaseDates.Select(g => releaseDates[g]!.Value)),

            PlaytimeWeightedAverageReleaseDate = CalculatePlaytimeWeightedAverageReleaseDate(gamesWithReleaseDates, releaseDates),

            AverageReleaseToFirstPlayedTimeDays = gaps.Count > 0
                ? gaps.Average(x => x.GapDays)
                : 0,

            PlayedSoonAfterRelease = [..gaps
            .OrderBy(x => x.GapDays)
            .Where (x => x.GapDays <= 21) // Only include games started within first 3 weeks
            .Select(x => new ReleaseGapGame
             {
                 Game = x.Game,
                 ReleaseDate = releaseDates[x.Game]!.Value,
                 DaysAfterRelease = x.GapDays
             })],

            PlayedLongAfterRelease = [..gaps
            .OrderByDescending(x => x.GapDays)
            .Where(x => x.GapDays >= 1825) // Only include games started at least 5 years after release
            .Select(x => new ReleaseGapGame
             {
                 Game = x.Game,
                 ReleaseDate = releaseDates[x.Game]!.Value,
                 DaysAfterRelease = x.GapDays
             })]
        };
    }

    public static ReviewRatingAnalytics CalculateReviewRatingAnalytics(IEnumerable<EnrichedPlayerGame> games, int? maxGamesPerTier = null)
    {
        var gamesWithRatings = games
            .Where(g => g.IGDBGame?.ReviewRating.HasValue == true)
            .ToList();

        var distinctGamesWithRatings = EnrichedGameHelper.MergeByConceptId(games) // distinct games
            .Where(g => g.IGDBGame?.ReviewRating.HasValue == true)
            .ToList();

        var distinctIGDBGamesWithRatings = gamesWithRatings
            .GroupBy(g => g.IGDBGame!.IGDB_Id)
            .Select(group => group
                .OrderByDescending(g => g.PlayerGame.PlayHours.GetValueOrDefault())
                .First())
            .ToList();

        if (gamesWithRatings.Count == 0) return new ReviewRatingAnalytics();

        var tiers = new[]
        {
            new { Name = "S", Min = 90.0, Max = double.MaxValue },
            new { Name = "A", Min = 82.0, Max = 90.0 },
            new { Name = "B", Min = 75.0, Max = 82.0 },
            new { Name = "C", Min = 69.0, Max = 75.0 },
            new { Name = "D", Min = 64.0, Max = 69.0 },
            new { Name = "E", Min = 60.0, Max = 64.0 },
            new { Name = "F", Min = double.MinValue, Max = 60.0 }
        };

        var ratingTiers = tiers
        .SelectMany(tier =>
        {
            // Games in this rating band, projected to the slim entry.
            // Sort by review count first (popularity) before taking, then by rating for display order.
            const int MaxGamesPerTier = 105; // 5 rows of 21 at 1080p, no zoom

            var tierGames = distinctIGDBGamesWithRatings
                .Where(g =>
                    g.IGDBGame!.ReviewRating!.Value >= tier.Min &&
                    g.IGDBGame.ReviewRating.Value < tier.Max)
                .OrderByDescending(g => g.IGDBGame!.ReviewCount.GetValueOrDefault())
                .Take(maxGamesPerTier ?? MaxGamesPerTier)
                .OrderByDescending(g => g.IGDBGame!.ReviewRating!.Value)
                .Select(g => new TierListEntry
                {
                    Label = g.IGDBGame!.Name,
                    CoverId = g.IGDBGame.CoverId,
                    ReviewRating = g.IGDBGame.ReviewRating!.Value,
                })
                .ToList();

            var analytics = CalculateCategoryAnalytics(
                distinctGamesWithRatings,
                game =>
                {
                    var rating = game.IGDBGame!.ReviewRating!.Value;
                    return rating >= tier.Min && rating < tier.Max
                        ? [tier.Name]
                        : [];
                },
                (name, categoryGames) => new ReviewRatingTier { Name = name }
            ).ToList();

            // Attach the slim list to each analytics entry for this tier.
            // There's exactly one analytics entry per tier (the category predicate returns
            // [tier.Name] or []), so this is effectively a single assignment.
            foreach (var tierAnalytics in analytics)
            {
                tierAnalytics.Games = tierGames;
            }

            return analytics;
        })
    .ToList();

        var gamesWithPlaytime = gamesWithRatings
            .Where(g => g.PlayerGame.PlayHours.HasValue)
            .ToList();

        var ratings = distinctIGDBGamesWithRatings
            .Select(g => g.IGDBGame!.ReviewRating!.Value)
            .OrderBy(x => x)
            .ToList();

        var averageReviewRating = ratings.Average();

        var averageReviewTier = tiers
            .First(tier =>
                averageReviewRating >= tier.Min &&
                averageReviewRating < tier.Max)
            .Name;

        if (averageReviewTier != "S")
        {
            var tier = tiers.First(t => averageReviewRating >= t.Min && averageReviewRating < t.Max);
            var range = tier.Max - tier.Min;
            var third = range / 3.0;

            if (averageReviewRating >= tier.Max - third) averageReviewTier += "+";
            else if (averageReviewRating < tier.Min + third) averageReviewTier += "-";
        }

        var playtimes = gamesWithPlaytime
            .Select(g => g.PlayerGame.PlayHours!.Value)
            .OrderBy(x => x)
            .ToList();

        const double HighPercentile = 0.75;
        const double LowPercentile = 0.25;

        var highRatingThreshold = CalculatePercentile(ratings, HighPercentile);
        var lowRatingThreshold = 70; // D tier and below

        var highPlaytimeThreshold = CalculatePercentile(playtimes, HighPercentile);
        var lowPlaytimeThreshold = CalculatePercentile(playtimes, LowPercentile);

        const int ReviewGamesCount = 10;

        return new ReviewRatingAnalytics
        {
            TierList = new TierList
            {
                AverageReviewRating = averageReviewRating,
                AverageReviewTier = averageReviewTier,
                RatingTiers = [.. ratingTiers],
            },

            HighestRatedGames = [..distinctGamesWithRatings
            .OrderByDescending(g => g.IGDBGame!.ReviewRating!.Value)
            .Take(ReviewGamesCount)],

            LowestRatedGames = [..distinctGamesWithRatings
            .OrderBy(g => g.IGDBGame!.ReviewRating!.Value)
            .Take(ReviewGamesCount)],

            // Don't include games with less than 18 minutes play time (accidental launches, testing, etc.)
            // Don't include games played in last 2 weeks, as they may still be in progress
            HighRatingLowPlaytime = [..gamesWithPlaytime
            .Where(g =>
                g.IGDBGame!.ReviewRating!.Value >= highRatingThreshold &&
                g.PlayerGame.PlayHours!.Value <= lowPlaytimeThreshold &&
                g.PlayerGame.PlayHours!.Value >= 0.3 &&
                g.PlayerGame.LastPlayed <= DateTime.UtcNow.AddDays(-14))
            .OrderByDescending(g => g.IGDBGame!.ReviewRating!.Value)
            .ThenBy(g => g.PlayerGame.PlayHours!.Value)
            .Take(ReviewGamesCount)],

            LowRatingHighPlaytime = [..gamesWithPlaytime
            .Where(g =>
                g.IGDBGame!.ReviewRating!.Value <= lowRatingThreshold &&
                g.PlayerGame.PlayHours!.Value >= highPlaytimeThreshold)
            .OrderBy(g => g.PlayerGame.PlayHours!.Value)
            .ThenBy(g => g.IGDBGame!.ReviewRating!.Value)
            .Take(ReviewGamesCount)],
        };
    }

    private static List<TAnalytic> CalculateCategoryAnalytics<TAnalytic>(
        IEnumerable<EnrichedPlayerGame> games,
        Func<EnrichedPlayerGame, IEnumerable<string>> categorySelector,
        Func<string, List<EnrichedPlayerGame>, TAnalytic> analyticFactory)
        where TAnalytic : CategoryAnalytic
    {
        var gameList = games.ToList();

        var totalGames = gameList.Count;

        var totalHours = gameList
                .Where(g => g.PlayerGame.PlayHours.HasValue)
                .Sum(g => g.PlayerGame.PlayHours!.Value);

        var groups = games
            .SelectMany(game =>
            {
                var categories = categorySelector(game);

                if (categories == null)
                    return [];

                return categories
                    .Where(category => !string.IsNullOrWhiteSpace(category))
                    .Select(category => new
                    {
                        Category = category,
                        Game = game
                    });
            })
            .GroupBy(
                x => x.Category,
                StringComparer.OrdinalIgnoreCase)
            .ToList();

        var results = groups
            .Select(group =>
            {
                var categoryGames = group
                    .Select(x => x.Game)
                    .ToList();

                var gamesWithPlaytime = categoryGames
                    .Where(g => g.PlayerGame.PlayHours.HasValue)
                    .ToList();

                var gamesWithSessions = categoryGames
                    .Where(g => g.PlayerGame.PlayCount.HasValue)
                    .ToList();

                var analytic = analyticFactory(group.First().Category, categoryGames);

                analytic.GamesPlayed = categoryGames.Count;
                analytic.HoursPlayed = gamesWithPlaytime.Sum(g => g.PlayerGame.PlayHours!.Value);
                analytic.SessionsPlayed = gamesWithSessions.Sum(g => g.PlayerGame.PlayCount!.Value);

                analytic.AverageHoursPerGame = CalculateAverage(
                    gamesWithPlaytime.Select(
                        g => g.PlayerGame.PlayHours!.Value));

                analytic.MedianHoursPerGame = CalculateMedian(
                    gamesWithPlaytime.Select(
                        g => g.PlayerGame.PlayHours!.Value));

                analytic.AverageSessionsPerGame = CalculateAverage(
                    gamesWithSessions.Select(
                        g => (double)g.PlayerGame.PlayCount!.Value));

                analytic.MedianSessionsPerGame = CalculateMedian(
                    gamesWithSessions.Select(
                        g => (double)g.PlayerGame.PlayCount!.Value));

                analytic.AverageSessionLength = CalculateAverageSessionLength(categoryGames);

                var trophyGames = categoryGames
                    .SelectMany(g => g.PlayerGame.TrophyData.Select(t => new TrophyGame
                    {
                        Game = g,
                        Trophy = t
                    }))
                    .Where(x => x.Trophy.Progress > 0)
                    .ToList();

                analytic.TotalCompletion = TrophyAnalyticsHelper.CalculateTotalCompletion(trophyGames.Select(x => x.Trophy));

                var progress = trophyGames
                    .Select(x => (double)x.Trophy.Progress)
                    .ToList();

                analytic.AverageCompletion = CalculateAverage(progress);

                analytic.GamesCompleted =
                    trophyGames
                        .Where(x => x.Trophy.Progress >= 100)
                        .Select(TrophyAnalyticsHelper.GetGameKey)
                        .Count();

                analytic.PlatinumsEarned =
                    trophyGames.Count(x =>
                        x.Trophy.EarnedTrophies.Platinum >= 1);

                analytic.PlatinumsAvailable =
                    trophyGames.Count(x =>
                        x.Trophy.DefinedTrophies.Platinum > 0);

                analytic.PlatinumRate =
                    analytic.PlatinumsAvailable > 0
                        ? (double)analytic.PlatinumsEarned /
                          analytic.PlatinumsAvailable * 100
                        : 0;

                analytic.PlatinumRate = analytic.PlatinumsAvailable > 0
                    ? (double)analytic.PlatinumsEarned / analytic.PlatinumsAvailable * 100
                    : 0;

                analytic.Breadth = totalGames > 0 ?
                    (double)analytic.GamesPlayed / totalGames * 100
                    : 0;

                analytic.Investment = totalHours > 0
                    ? analytic.HoursPlayed / totalHours * 100
                    : 0;

                analytic.CategoryRelevance = (analytic.Breadth * 0.5) + (analytic.Investment * 0.5);

                return analytic;
            });

        return [.. results];
    }

    private static List<MostPlayedGame> CalculateMostPlayedGames(IEnumerable<EnrichedPlayerGame> games)
    {
        games = games.Where(g => g.PlayerGame.PlayHours.HasValue);

        var mostPlayedGamesCount = games.Count() switch
        {
            < 15 => 1,
            < 25 => 3,
            < 50 => 5,
            _ => 10
        };

        var totalHoursPlayed = games.Sum(g => g.PlayerGame.PlayHours!.Value);

        return [.. games
            .Where(g => g.PlayerGame.PlayHours.HasValue)
            .Select(g => new MostPlayedGame
            {
                Game = g,
                PercentageOfTotalPlaytime = totalHoursPlayed > 0
                    ? g.PlayerGame.PlayHours!.Value / totalHoursPlayed * 100
                    : 0
            })
            .OrderByDescending(g => g.Game.PlayerGame.PlayHours)
            .Take(mostPlayedGamesCount)
        ];
    }

    private static List<GamesStartedByYear> CalculateGamesStartedPerYear(IEnumerable<EnrichedPlayerGame> games)
    {
        return [.. games
            .Where(g => g.PlayerGame.FirstPlayed.HasValue)
            .GroupBy(g => g.PlayerGame.FirstPlayed!.Value.Year)
            .OrderBy(g => g.Key)
            .Select(g => new GamesStartedByYear
            {
                Year = g.Key,
                GamesStarted = g.Count()
            })];
    }

    private static double CalculateAverageSessionLength(IEnumerable<EnrichedPlayerGame> games)
    {
        var totalHours = games.Sum(g => g.PlayerGame.PlayHours ?? 0);
        var totalSessions = games.Sum(g => g.PlayerGame.PlayCount ?? 0);

        return totalSessions > 0
            ? totalHours / totalSessions
            : 0;
    }

    private static long GetConceptGroupKey(EnrichedPlayerGame game)
    {
        return game.PlayerGame.ConceptId
            ?? game.IGDBGame?.IGDB_Id
            ?? 0;   // last-resort fallback for a game with neither ID
    }

    private static double CalculateAverage(IEnumerable<double> values)
    {
        var list = values.ToList();

        return list.Count > 0 ? list.Average() : 0;
    }

    private static double CalculateMedian(IEnumerable<double> values)
    {
        var ordered = values.OrderBy(x => x).ToList();

        if (ordered.Count == 0) return 0;

        int middle = ordered.Count / 2;

        return ordered.Count % 2 == 0
            ? (ordered[middle - 1] + ordered[middle]) / 2
            : ordered[middle];
    }

    private static DateOnly CalculateAverageReleaseDate(IEnumerable<DateOnly> releaseDates)
    {
        var dates = releaseDates.ToList();

        if (dates.Count == 0) return default;

        var averageDayNumber = (int)Math.Round(dates.Average(d => d.DayNumber));

        return DateOnly.FromDayNumber(averageDayNumber);
    }

    private static double CalculatePercentile(IEnumerable<double> values, double percentile)
    {
        var ordered = values
            .OrderBy(x => x)
            .ToList();

        if (ordered.Count == 0) return 0;

        if (ordered.Count == 1) return ordered[0];

        var position = (ordered.Count - 1) * percentile;
        var lower = (int)Math.Floor(position);
        var upper = (int)Math.Ceiling(position);

        if (lower == upper) return ordered[lower];

        var fraction = position - lower;

        return ordered[lower] + (ordered[upper] - ordered[lower]) * fraction;
    }

    private static double CalculateGamingAge(IEnumerable<EnrichedPlayerGame> games, Dictionary<EnrichedPlayerGame, DateOnly?> releaseDates)
    {
        var gameList = games
            .Where(g =>
                releaseDates.TryGetValue(g, out var releaseDate) &&
                releaseDate.HasValue)
            .ToList();

        if (gameList.Count == 0) return 0;

        // Use log-scaled playtime where available.
        // Games without playtime data, such as PS3/Vita games, still contribute to the player's gaming era.
        static double GetWeight(EnrichedPlayerGame game)
        {
            var playHours = game.PlayerGame.PlayHours.GetValueOrDefault();
            return playHours > 0 ? Math.Pow(playHours, 0.6) : 1.0;
        }

        // Calculate the total weight for each release year.
        var yearlyWeight = gameList
            .GroupBy(g => releaseDates[g]!.Value.Year)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(GetWeight));

        var minYear = yearlyWeight.Keys.Min();
        var maxYear = yearlyWeight.Keys.Max();

        const int windowSize = 5;

        // Find the consecutive x-year window with the greatest weight.
        var bestStartYear = minYear;
        var bestWindowWeight = 0.0;

        for (var startYear = minYear; startYear <= maxYear - windowSize + 1; startYear++)
        {
            var windowWeight = Enumerable
                .Range(startYear, windowSize)
                .Sum(year => yearlyWeight.GetValueOrDefault(year));

            if (windowWeight > bestWindowWeight)
            {
                bestWindowWeight = windowWeight;
                bestStartYear = startYear;
            }
        }

        var bestEndYear = Math.Min(bestStartYear + windowSize - 1, maxYear);

        // Get all games released within the player's strongest era.
        var peakEraGames = gameList
            .Where(g =>
            {
                var year = releaseDates[g]!.Value.Year;

                return year >= bestStartYear &&
                       year <= bestEndYear;
            })
            .ToList();

        var peakEraWeight = peakEraGames.Sum(GetWeight);

        if (peakEraWeight == 0) return 0;

        // Find where within the era the player's gaming is concentrated.
        // This allows the result to lean towards the earlier or later
        // end of the window rather than always using the midpoint.
        var weightedReleaseYear = peakEraGames
            .Sum(g =>
                releaseDates[g]!.Value.Year * GetWeight(g))
            / peakEraWeight;

        var windowLength = bestEndYear - bestStartYear;

        // Position within the window:
        // 0 = earliest year, 1 = latest year.
        var yearPosition = windowLength > 0
            ? (weightedReleaseYear - bestStartYear) / windowLength
            : 0.5;

        const double assumedStartAge = 13;
        const double assumedEndAge = 18;

        // Assume the player was aged 13-18 during this era.
        var estimatedAgeDuringEra = assumedStartAge + yearPosition * (assumedEndAge - assumedStartAge);

        var estimatedBirthYear = weightedReleaseYear - estimatedAgeDuringEra;

        return DateTime.UtcNow.Year - estimatedBirthYear;
    }

    private static DateOnly CalculatePlaytimeWeightedAverageReleaseDate(IEnumerable<EnrichedPlayerGame> games, Dictionary<EnrichedPlayerGame, DateOnly?> releaseDates)
    {
        var gamesWithPlaytime = games
            .Where(g =>
                releaseDates.TryGetValue(g, out var releaseDate) &&
                releaseDate.HasValue &&
                g.PlayerGame.PlayHours.HasValue &&
                g.PlayerGame.PlayHours.Value > 0)
            .ToList();

        var totalPlaytime = gamesWithPlaytime.Sum(g =>
            g.PlayerGame.PlayHours!.Value);

        if (totalPlaytime <= 0)
            return default;

        var weightedDayNumber = gamesWithPlaytime.Sum(g =>
            releaseDates[g]!.Value.DayNumber *
            g.PlayerGame.PlayHours!.Value);

        return DateOnly.FromDayNumber(
            (int)Math.Round(weightedDayNumber / totalPlaytime));
    }

    /// Groups entities by the set of games they're associated with, merges the names
    /// of entities that share the same game set, and returns a map from original
    /// name → merged name. Entities with a unique game set map to themselves.
    private static Dictionary<string, string> BuildNameMap(
        IEnumerable<EnrichedPlayerGame> games,
        Func<EnrichedPlayerGame, IEnumerable<string>> entitySelector)
    {
        var gameList = games.ToList();

        var entityGameSets = gameList
            .SelectMany(game => entitySelector(game)
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(entity => new { Entity = entity, Game = game }))
            .GroupBy(x => x.Entity, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Name = group.First().Entity,
                Games = group
                    .Select(x => x.Game)
                    .DistinctBy(GetConceptGroupKey)
                    .ToList()
            })
            .ToList();

        // Entities with the same game set are merged.
        var entityGroups = entityGameSets
            .GroupBy(x => string.Join("|", x.Games.Select(GetConceptGroupKey).OrderBy(id => id)))
            .ToList();

        return entityGroups
            .SelectMany(group =>
            {
                var mergedName = string.Join(
                    " / ",
                    group.Select(x => x.Name).OrderBy(x => x));
                return group.Select(x => new { OriginalName = x.Name, MergedName = mergedName });
            })
            .ToDictionary(
                x => x.OriginalName,
                x => x.MergedName,
                StringComparer.OrdinalIgnoreCase);
    }

    private static double? NormaliseReviewRating(double? rating, int? reviewCount)
    {
        if (!rating.HasValue || !reviewCount.HasValue) return null;

        const double priorRating = 72.0;
        const double priorWeight = 500.0;

        var v = reviewCount.Value;
        var R = rating.Value;

        return (v / (v + priorWeight) * R)
             + (priorWeight / (v + priorWeight) * priorRating);
    }
}