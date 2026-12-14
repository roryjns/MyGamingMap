using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services;

/// <summary>
/// Calculates player-wide Hall of Fame sections from the full PSN history.
/// No era boundaries or map segmentation are used here.
/// </summary>
public static class HallOfFameService
{
    private const double HundredHourThreshold = 100;
    private const double TwoHundredHourThreshold = 200;
    private const double ThreeHundredHourThreshold = 300;
    private const int MinimumGamesForHigherHourClub = 5;
    private const int MaximumGamesForHundredHourClub = 30;

    // Keep each ranking compact while returning separate top tens for both
    // frontend metrics so toggling cannot hide a differently ranked entity.
    private const int InitialRankedEntities = 5;
    private const int ExpandedRankedEntities = 10;
    private const int MinimumEntitiesForExpandedRanking = 30;

    public static HallOfFame CalculateHallOfFame(
        IReadOnlyCollection<EnrichedPlayerGame> enrichedGames,
        IReadOnlyCollection<EnrichedPlayerGame> distinctGames)
    {
        // Use the complete player history as the denominator, including games
        // that could not be matched to IGDB and therefore do not appear in the
        // developer/publisher/franchise rankings.
        var totalPlaytimeHours = enrichedGames.Sum(
            game => Math.Max(0, game.PlayerGame.PlayHours.GetValueOrDefault()));

        var combinedHourClubs = CalculateHourClubs(
            distinctGames,
            combinePlatforms: true,
            totalPlaytimeHours: totalPlaytimeHours);
        var separateHourClubs = CalculateHourClubs(
            enrichedGames,
            combinePlatforms: false,
            totalPlaytimeHours: totalPlaytimeHours);
        var igdbGames = AggregateIGDBGames(distinctGames, totalPlaytimeHours);

        return new HallOfFame
        {
            HundredHourClub = new HourClub
            {
                CombinedPlatforms = combinedHourClubs.Hundred,
                SeparatePlatforms = separateHourClubs.Hundred
            },
            TwoHundredHourClub = CreateOptionalHourClub(
                combinedHourClubs.TwoHundred,
                separateHourClubs.TwoHundred),
            ThreeHundredHourClub = CreateOptionalHourClub(
                combinedHourClubs.ThreeHundred,
                separateHourClubs.ThreeHundred),
            TopDevelopers = CalculateEntityRankings(igdbGames, game => game.Developers),
            TopPublishers = CalculateEntityRankings(igdbGames, game => game.Publishers),
            TopFranchises = CalculateEntityRankings(igdbGames, game => game.Franchises),
            MostPlayedPerReleaseYear = CalculateMostPlayedPerReleaseYear(igdbGames)
        };
    }

    private static HourClub? CreateOptionalHourClub(
        List<HallOfFameGameEntry>? combinedPlatforms,
        List<HallOfFameGameEntry>? separatePlatforms)
    {
        // Platform modes can have different qualifying game counts. Keep a
        // club if either mode qualifies, and return an empty list for the other
        // mode so the frontend can hide that club when the user switches views.
        if (combinedPlatforms is null && separatePlatforms is null)
            return null;

        return new HourClub
        {
            CombinedPlatforms = combinedPlatforms ?? [],
            SeparatePlatforms = separatePlatforms ?? []
        };
    }

    private static HourClubBreakdown CalculateHourClubs(
        IEnumerable<EnrichedPlayerGame> games,
        bool combinePlatforms,
        double totalPlaytimeHours)
    {
        var eligibleGames = games
            .GroupBy(game => GetHundredHourGroupingKey(game, combinePlatforms), StringComparer.OrdinalIgnoreCase)
            .Select(group => CreateGameEntry(group, totalPlaytimeHours))
            // Apply thresholds after aggregation so (for example) 60 PS4
            // hours plus 40 PS5 hours qualifies in the combined-platform view.
            // Keep the raw total for thresholds and ordering; only the API value
            // is floored for display.
            .Where(game => game.RawHoursPlayed >= HundredHourThreshold)
            .OrderByDescending(game => game.RawHoursPlayed)
            .ThenBy(game => game.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Count each higher club using its exclusive tier, independently for
        // this platform view. A suppressed club must not cause its games to
        // disappear: those games fall back into the nearest lower club that is
        // displayed in this view.
        var twoHundredHourCandidates = eligibleGames
            .Where(game => game.RawHoursPlayed >= TwoHundredHourThreshold &&
                           game.RawHoursPlayed < ThreeHundredHourThreshold)
            .ToList();

        var threeHundredHourCandidates = eligibleGames
            .Where(game => game.RawHoursPlayed >= ThreeHundredHourThreshold)
            .ToList();

        var hasTwoHundredHourClub =
            twoHundredHourCandidates.Count >= MinimumGamesForHigherHourClub;
        var hasThreeHundredHourClub =
            threeHundredHourCandidates.Count >= MinimumGamesForHigherHourClub;

        // If the 200-hour club is suppressed, its 200-299 hour games fall back
        // to the 100-hour club. If the 300-hour club is also suppressed while
        // the 200-hour club is visible, 300+ games fall back into the 200-hour
        // club. If 200 is suppressed but 300 is visible, 100 absorbs through
        // 299 hours and 300+ remains in the 300-hour club.
        var hundredHourUpperBound = hasTwoHundredHourClub
            ? TwoHundredHourThreshold
            : hasThreeHundredHourClub
                ? ThreeHundredHourThreshold
                : double.PositiveInfinity;

        var hundredHourGames = eligibleGames
            .Where(game => game.RawHoursPlayed < hundredHourUpperBound)
            .Select(game => game.Entry)
            .ToList();

        // Keep the 100-hour club deliberately compact. Apply this limit after
        // higher-tier fallback assignment and independently for each platform
        // view, so toggling views cannot expose an oversized 100-hour list.
        if (hundredHourGames.Count > MaximumGamesForHundredHourClub)
            hundredHourGames = [];

        var twoHundredHourGames = hasTwoHundredHourClub
            ? eligibleGames
                .Where(game => game.RawHoursPlayed >= TwoHundredHourThreshold &&
                               (!hasThreeHundredHourClub ||
                                game.RawHoursPlayed < ThreeHundredHourThreshold))
                .Select(game => game.Entry)
                .ToList()
            : null;

        var threeHundredHourGames = hasThreeHundredHourClub
            ? threeHundredHourCandidates
                .Select(game => game.Entry)
                .ToList()
            : null;

        return new HourClubBreakdown(
            hundredHourGames,
            twoHundredHourGames,
            threeHundredHourGames);
    }

    private static string GetHundredHourGroupingKey(
        EnrichedPlayerGame game,
        bool combinePlatforms)
    {
        var playerGame = game.PlayerGame;

        if (combinePlatforms)
        {
            // The concept-level collection has already merged PSN platform
            // entries. Prefer IGDB identity as a second deduplication step so
            // separate PSN concepts mapped to the same IGDB title also combine.
            if (game.IGDBGame is not null)
                return $"igdb:{game.IGDBGame.IGDBId}";

            if (playerGame.ConceptId.HasValue)
                return $"concept:{playerGame.ConceptId.Value}";

            if (!string.IsNullOrWhiteSpace(playerGame.TitleId))
                return $"title:{playerGame.TitleId}";

            return $"name:{NormaliseKey(playerGame.Name)}";
        }

        // A title ID identifies a platform-specific PSN entry. Include the
        // platform as a safeguard for profiles with incomplete title IDs.
        if (!string.IsNullOrWhiteSpace(playerGame.TitleId))
            return $"title:{playerGame.TitleId}|platform:{NormaliseKey(playerGame.Platform)}";

        return $"name:{NormaliseKey(playerGame.Name)}|platform:{NormaliseKey(playerGame.Platform)}";
    }

    private static CalculatedGameEntry CreateGameEntry(
        IEnumerable<EnrichedPlayerGame> sourceGames,
        double totalPlaytimeHours)
    {
        var games = sourceGames.ToList();
        var representative = games
            .OrderByDescending(game => game.PlayerGame.PlayHours.GetValueOrDefault())
            .First();

        var igdbGame = games
            .Select(game => game.IGDBGame)
            .FirstOrDefault(game => game is not null);

        var name = !string.IsNullOrWhiteSpace(igdbGame?.Name)
            ? igdbGame.Name
            : representative.PlayerGame.Name;

        var imageUrl = games
            .OrderByDescending(game => game.PlayerGame.PlayHours.GetValueOrDefault())
            .Select(GetImageUrl)
            .FirstOrDefault(url => !string.IsNullOrWhiteSpace(url));
        var rawHoursPlayed = games.Sum(
            game => Math.Max(0, game.PlayerGame.PlayHours.GetValueOrDefault()));

        var entry = new HallOfFameGameEntry
        {
            Name = name,
            ImageUrl = imageUrl,
            HoursPlayed = FloorHours(rawHoursPlayed),
            // Calculate the percentage from the unrounded aggregate, not the
            // floored display value.
            PlaytimeSharePercentage = CalculatePlaytimeSharePercentage(
                rawHoursPlayed,
                totalPlaytimeHours),
            Platforms = GetPlatforms(games.Select(game => game.PlayerGame.Platform))
        };

        return new CalculatedGameEntry(entry, rawHoursPlayed);
    }

    private static HallOfFameEntityRankings CalculateEntityRankings(
        IReadOnlyCollection<AggregatedIGDBGame> games,
        Func<IGDBGame, IEnumerable<string>> getEntityNames)
    {
        var totals = new Dictionary<string, MutableEntityTotal>(StringComparer.OrdinalIgnoreCase);

        foreach (var playedGame in games)
        {
            // A game with multiple developers/publishers/franchises credits its
            // full playtime and one game to each associated entity.
            var entityNames = getEntityNames(playedGame.Metadata)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var entityName in entityNames)
            {
                if (!totals.TryGetValue(entityName, out var total))
                {
                    total = new MutableEntityTotal(entityName);
                    totals.Add(entityName, total);
                }

                total.AddGame(playedGame);
            }
        }

        // Entities credited with exactly the same games describe the same
        // player-history category. Fold their names together instead of
        // ranking duplicate cards, and keep the shared game totals only once.
        var entries = totals.Values
            .GroupBy(entry => entry.GameSetKey, StringComparer.Ordinal)
            .Select(group =>
            {
                var matchingEntities = group
                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var combined = matchingEntities[0];
                combined.Name = CombineEntityNames(matchingEntities.Select(entry => entry.Name));
                return combined;
            })
            .ToList();

        return new HallOfFameEntityRankings
        {
            ByHoursPlayed = RankEntities(
                entries
                    .OrderByDescending(entry => entry.HoursPlayed)
                    .ThenByDescending(entry => entry.GamesPlayed)
                    .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)),
            ByGamesPlayed = RankEntities(
                entries
                    .OrderByDescending(entry => entry.GamesPlayed)
                    .ThenByDescending(entry => entry.HoursPlayed)
                    .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase))
        };
    }

    private static string CombineEntityNames(IEnumerable<string> names)
    {
        var orderedNames = names
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return orderedNames.Count switch
        {
            0 => string.Empty,
            1 => orderedNames[0],
            2 => $"{orderedNames[0]} & {orderedNames[1]}",
            _ => $"{string.Join(", ", orderedNames[..^1])} & {orderedNames[^1]}"
        };
    }

    private static List<HallOfFameEntityEntry> RankEntities(
    IEnumerable<MutableEntityTotal> entries)
    {
        var rankedEntries = entries.ToList();

        var resultCount = rankedEntries.Count >= MinimumEntitiesForExpandedRanking
            ? ExpandedRankedEntities
            : InitialRankedEntities;

        return [.. rankedEntries
            .Take(resultCount)
            .Select((entry, index) => new HallOfFameEntityEntry
            {
                Rank = index + 1,
                Name = entry.Name,
                HoursPlayed = FloorHours(entry.HoursPlayed),
                GamesPlayed = entry.GamesPlayed,
                RepresentativeGameName = entry.RepresentativeGame!.Name,
                ImageUrl = entry.RepresentativeGame.Entry.ImageUrl
            })];
    }

    private static List<MostPlayedGamePerReleaseYear> CalculateMostPlayedPerReleaseYear(
        IReadOnlyCollection<AggregatedIGDBGame> games)
    {
        return [.. games
            // HoursPlayed is the unrounded aggregate across PSN platform entries.
            // A release year is omitted when every game from that year has under
            // one hour of playtime.
            .Where(game => game.HoursPlayed >= 1)
            // IGDB release dates are restricted to PlayStation platforms by the
            // enrichment layer. The earliest known PS release defines the year.
            .Select(game => new
            {
                Game = game,
                ReleaseYear = game.Metadata.ReleaseDates
                    .Where(releaseDate => releaseDate.Date.HasValue)
                    .Select(releaseDate => releaseDate.Date?.Year)
                    .Min()
            })
            .Where(item => item.ReleaseYear.HasValue)
            .GroupBy(item => item.ReleaseYear!.Value)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var mostPlayed = group
                    .OrderByDescending(item => item.Game.HoursPlayed)
                    .ThenByDescending(item => item.Game.PlayCount)
                    .ThenBy(item => item.Game.Name, StringComparer.OrdinalIgnoreCase)
                    .First()
                    .Game;

                return new MostPlayedGamePerReleaseYear
                {
                    Year = group.Key,
                    Game = new MostPlayedGameEntry
                    {
                        Name = mostPlayed.Name,
                        ImageUrl = mostPlayed.Entry.ImageUrl,
                        HoursPlayed = FloorHours(mostPlayed.HoursPlayed),
                        Platforms = mostPlayed.Entry.Platforms
                    }
                };
            })];
    }

    private static List<AggregatedIGDBGame> AggregateIGDBGames(
        IEnumerable<EnrichedPlayerGame> distinctGames,
        double totalPlaytimeHours)
    {
        return [.. distinctGames
            .Where(game => game.IGDBGame is not null)
            .GroupBy(game => game.IGDBGame!.IGDBId)
            .Select(group =>
            {
                var games = group.ToList();
                var representative = games
                    .OrderByDescending(game => game.PlayerGame.PlayHours.GetValueOrDefault())
                    .First();
                var metadata = representative.IGDBGame!;
                var hoursPlayed = games.Sum(game => Math.Max(0, game.PlayerGame.PlayHours.GetValueOrDefault()));
                var playCount = games.Sum(game => game.PlayerGame.PlayCount.GetValueOrDefault());
                var entry = CreateGameEntry(games, totalPlaytimeHours).Entry;

                return new AggregatedIGDBGame(
                    metadata,
                    entry,
                    hoursPlayed,
                    playCount);
            })];
    }

    private static int FloorHours(double hours) =>
        (int)Math.Floor(Math.Max(0, hours));

    private static double CalculatePlaytimeSharePercentage(
        double gameHours,
        double totalPlaytimeHours)
    {
        if (totalPlaytimeHours <= 0)
            return 0;

        return Math.Round(
            gameHours / totalPlaytimeHours * 100,
            2,
            MidpointRounding.AwayFromZero);
    }

    private static string? GetImageUrl(EnrichedPlayerGame game)
    {
        var coverId = game.IGDBGame?.CoverId;
        if (!string.IsNullOrWhiteSpace(coverId))
            return coverId;

        var playerImage = game.PlayerGame.ImageUrl;
        if (!string.IsNullOrWhiteSpace(playerImage))
            return playerImage;

        var gameHubCover = game.PlayerGame.GameHubCoverUrl;
        return string.IsNullOrWhiteSpace(gameHubCover) ? null : gameHubCover;
    }

    private static List<string> GetPlatforms(IEnumerable<string?> platforms)
    {
        return [.. platforms
            .Where(platform => !string.IsNullOrWhiteSpace(platform))
            .SelectMany(platform => platform!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(GetPlatformOrder)
            .ThenBy(platform => platform, StringComparer.OrdinalIgnoreCase)];
    }

    private static int GetPlatformOrder(string platform) => platform.ToUpperInvariant() switch
    {
        "PS3" => 0,
        "PSVITA" => 1,
        "PS4" => 2,
        "PS5" => 3,
        _ => 4
    };

    private static string NormaliseKey(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToUpperInvariant();

    private sealed record CalculatedGameEntry(
        HallOfFameGameEntry Entry,
        double RawHoursPlayed);

    private sealed record HourClubBreakdown(
        List<HallOfFameGameEntry> Hundred,
        List<HallOfFameGameEntry>? TwoHundred,
        List<HallOfFameGameEntry>? ThreeHundred);

    private sealed record AggregatedIGDBGame(
        IGDBGame Metadata,
        HallOfFameGameEntry Entry,
        double HoursPlayed,
        int PlayCount)
    {
        public string Name => Entry.Name;
    }

    private sealed class MutableEntityTotal(string name)
    {
        private readonly HashSet<long> _gameIds = [];

        public string Name { get; set; } = name;
        public double HoursPlayed { get; private set; }
        public int GamesPlayed { get; private set; }
        public AggregatedIGDBGame? RepresentativeGame { get; private set; }
        public string GameSetKey => string.Join(",", _gameIds.OrderBy(id => id));

        public void AddGame(AggregatedIGDBGame game)
        {
            // A game should contribute once per entity, even if its source
            // metadata contains a duplicate entity name.
            if (!_gameIds.Add(game.Metadata.IGDBId))
                return;

            HoursPlayed += game.HoursPlayed;
            GamesPlayed++;
            ConsiderRepresentativeGame(game);
        }

        public void ConsiderRepresentativeGame(AggregatedIGDBGame candidate)
        {
            if (RepresentativeGame is null)
            {
                RepresentativeGame = candidate;
                return;
            }

            var candidateHasImage = !string.IsNullOrWhiteSpace(candidate.Entry.ImageUrl);
            var currentHasImage = !string.IsNullOrWhiteSpace(RepresentativeGame.Entry.ImageUrl);

            // Prefer an image-bearing representative. Within the same image
            // availability group, prefer more hours, then a stable name order.
            if (candidateHasImage != currentHasImage)
            {
                if (candidateHasImage)
                    RepresentativeGame = candidate;

                return;
            }

            if (candidate.HoursPlayed > RepresentativeGame.HoursPlayed ||
                (candidate.HoursPlayed == RepresentativeGame.HoursPlayed &&
                 string.Compare(candidate.Name, RepresentativeGame.Name, StringComparison.OrdinalIgnoreCase) < 0))
            {
                RepresentativeGame = candidate;
            }
        }
    }
}
