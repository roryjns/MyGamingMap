using MyGamingMap.API.Models.DTOs;
using MyGamingMap.API.Services.PSN;
using MyGamingMap.API.Services.PSN.Models;
using Xunit;

namespace MyGamingMap.Tests.PSN;

public sealed class PsnGameProcessorTests
{
    private readonly PsnGameProcessor _processor = new();

    [Fact]
    public void Prepare_MapsPlayedGameAndMatchesTrophyByNameAndPlatform()
    {
        var firstPlayed = new DateTimeOffset(2024, 1, 2, 10, 0, 0, TimeSpan.Zero);
        var lastPlayed = new DateTimeOffset(2024, 2, 3, 11, 30, 0, TimeSpan.Zero);
        var trophyUpdated = new DateTimeOffset(2024, 2, 3, 12, 0, 0, TimeSpan.Zero);

        var playedGame = new PsnPlayedGame
        {
            TitleId = "CUSA00001_00",
            Name = "Fallback Name",
            ImageUrl = "https://example.test/icon.png",
            PlayCount = 12,
            PlayDuration = "PT2H30M",
            FirstPlayedDateTime = firstPlayed,
            LastPlayedDateTime = lastPlayed,
            Concept = new PsnGameConcept
            {
                Id = 12345,
                Name = "A Game™",
                Media = new PsnGameConceptMedia
                {
                    Images =
                    [
                        new PsnGameImage
                        {
                            Type = "GAMEHUB_COVER_ART",
                            Url = "https://example.test/cover.jpg"
                        }
                    ]
                }
            }
        };

        var trophyTitle = Trophy(
            "A Game Trophies",
            "NPWR00001_00",
            "PS4",
            progress: 87,
            lastUpdated: trophyUpdated);

        var context = _processor.Prepare([playedGame], [trophyTitle]);
        var games = _processor.Complete(context, []);

        var game = Assert.Single(games);
        Assert.Equal(1, context.FirstPassMatchedGameCount);
        Assert.Empty(context.TitleIdsToLookup);
        Assert.Equal("A Game", game.Name);
        Assert.Equal("PS4", game.Platform);
        Assert.Equal("CUSA00001_00", game.TitleId);
        Assert.Equal<int?>(12345, game.ConceptId);
        Assert.Equal("https://example.test/cover.jpg", game.GameHubCoverUrl);
        Assert.Equal("https://example.test/icon.png", game.ImageUrl);
        Assert.Equal(2.5, game.PlayHours.GetValueOrDefault());
        Assert.Equal<int?>(12, game.PlayCount);
        Assert.Equal<DateTime?>(firstPlayed.UtcDateTime, game.FirstPlayed);
        Assert.Equal<DateTime?>(lastPlayed.UtcDateTime, game.LastPlayed);

        var mappedTrophy = Assert.Single(game.TrophyData);
        Assert.Equal("NPWR00001", mappedTrophy.NpCommunicationId);
        Assert.Equal(87, mappedTrophy.Progress);
        Assert.Equal(trophyUpdated.UtcDateTime, mappedTrophy.LastTrophyEarned);
    }

    [Fact]
    public void Prepare_ExcludesExactMediaTitlesButDoesNotExcludePartialNameMatches()
    {
        var playedGames = new[]
        {
            Played("YouTube", "PPSA00001_00", "PT20H"),
            Played("YouTube Premium: The Game", "PPSA00002_00", "PT2H")
        };

        var context = _processor.Prepare(playedGames, []);

        Assert.Equal(2, context.RawPlayedGameCount);
        Assert.Equal(1, context.ExcludedMediaGameCount);
        Assert.Equal(1, context.EligiblePlayedGameCount);
        Assert.Equal("YouTube Premium: The Game", Assert.Single(
            _processor.Complete(context, [])).Name);
    }

    [Fact]
    public void Prepare_ReturnsDistinctTitleIdsForUnmatchedPlayedGames()
    {
        var playedGames = new[]
        {
            Played("First Unmatched", "CUSA00001_00", "PT2H"),
            Played("Second Unmatched", "cusa00001_00", "PT3H"),
            Played("Third Unmatched", "PPSA00002_00", "PT4H"),
            Played("No Title ID", null, "PT5H")
        };

        var context = _processor.Prepare(playedGames, []);

        Assert.Equal(4, context.UnmatchedPlayedGameCount);
        Assert.Equal(2, context.TitleIdsToLookup.Count);
        Assert.Contains("CUSA00001_00", context.TitleIdsToLookup);
        Assert.Contains("PPSA00002_00", context.TitleIdsToLookup);
    }

    [Fact]
    public void Complete_RemovesPlayOnlyGamesAtOrBelowOneHour()
    {
        var playedGames = new[]
        {
            Played("Exactly One Hour", "CUSA00001_00", "PT1H"),
            Played("Over One Hour", "CUSA00002_00", "PT1H5M")
        };

        var context = _processor.Prepare(playedGames, []);
        var games = _processor.Complete(context, []);

        var game = Assert.Single(games);
        Assert.Equal("Over One Hour", game.Name);
        Assert.Equal(1.08, game.PlayHours.GetValueOrDefault());
        Assert.Empty(game.TrophyData);
    }

    [Fact]
    public void Complete_KeepsShortPlayedGameWhenSpecificTitleLookupFindsTrophies()
    {
        var playedGame = Played("Mystery Game", "CUSA12345_00", "PT30M");
        var context = _processor.Prepare([playedGame], []);
        var specificTrophy = new PsnSpecificTitleTrophy(
            "CUSA12345_00",
            Trophy("Mystery Game", "NPWR12345_00", platform: null, progress: 100));

        var games = _processor.Complete(context, [specificTrophy]);

        var game = Assert.Single(games);
        Assert.Equal("Mystery Game", game.Name);
        Assert.Equal("PS4", game.Platform);
        Assert.Equal(0.5, game.PlayHours.GetValueOrDefault());
        Assert.Equal("NPWR12345", Assert.Single(game.TrophyData).NpCommunicationId);
    }

    [Fact]
    public void Complete_AddsTrophyOnlyGamesAboveFivePercentAndUsesLastUpdateAsLastActivity()
    {
        var lastUpdated = new DateTimeOffset(2023, 5, 6, 7, 8, 9, TimeSpan.Zero);
        var trophies = new[]
        {
            Trophy("Ignored Low Progress Set", "NPWR00001_00", "PS4", progress: 5),
            Trophy("Retained Unplayed Title", "NPWR00002_00", "PS4", progress: 6, lastUpdated: lastUpdated)
        };

        var context = _processor.Prepare([], trophies);
        var games = _processor.Complete(context, []);

        var game = Assert.Single(games);
        Assert.Null(game.TitleId);
        Assert.Equal("Retained Unplayed Title", game.Name);
        Assert.Equal("PS4", game.Platform);
        Assert.Null(game.PlayHours);
        Assert.Null(game.PlayCount);
        Assert.Null(game.FirstPlayed);
        Assert.Equal<DateTime?>(lastUpdated.UtcDateTime, game.LastPlayed);
        Assert.Equal("NPWR00002", Assert.Single(game.TrophyData).NpCommunicationId);
    }

    [Fact]
    public void Prepare_PreservesMultipleTrophySetsForOnePlayedGame()
    {
        var playedGame = Played("Minecraft", "CUSA00265_00", "PT10H");
        var trophies = new[]
        {
            Trophy("Minecraft: PlayStation 4 Edition Set 2", "NPWR20567_00", "PS4", 93),
            Trophy("Minecraft: PlayStation 4 Edition", "NPWR05706_00", "PS4", 100)
        };

        var context = _processor.Prepare([playedGame], trophies);
        var game = Assert.Single(_processor.Complete(context, []));

        Assert.Equal("Minecraft", game.Name);
        Assert.Equal(2, game.TrophyData.Count);
        Assert.Contains(game.TrophyData, trophy => trophy.NpCommunicationId == "NPWR20567");
        Assert.Contains(game.TrophyData, trophy => trophy.NpCommunicationId == "NPWR05706");
    }

    [Fact]
    public void Complete_MergesGamesWithTheSameTrophyCommunicationIdSet()
    {
        var earlier = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var later = new DateTimeOffset(2022, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var playedGames = new[]
        {
            Played("Same Game", "CUSA00001_00", "PT2H", playCount: 3,
                firstPlayed: earlier, lastPlayed: earlier),
            Played("Same Game", "CUSA00002_00", "PT3H", playCount: 4,
                firstPlayed: later, lastPlayed: later)
        };
        var trophies = new[]
        {
            Trophy("Same Game", "NPWR54321_00", "PS4", progress: 50)
        };

        var context = _processor.Prepare(playedGames, trophies);
        var games = _processor.Complete(context, []);

        var game = Assert.Single(games);
        Assert.Equal(5d, game.PlayHours.GetValueOrDefault());
        Assert.Equal<int?>(7, game.PlayCount);
        Assert.Equal<DateTime?>(earlier.UtcDateTime, game.FirstPlayed);
        Assert.Equal<DateTime?>(later.UtcDateTime, game.LastPlayed);
        Assert.Single(game.TrophyData);
    }

    [Fact]
    public void Complete_DoesNotMergeSeparatePlayOnlyRecordsWithNoTrophies()
    {
        var playedGames = new[]
        {
            Played("Edition One", "CUSA00001_00", "PT2H"),
            Played("Edition Two", "CUSA00001_00", "PT3H")
        };

        var context = _processor.Prepare(playedGames, []);
        var games = _processor.Complete(context, []);

        Assert.Equal(2, games.Count);
        Assert.All(games, game => Assert.Empty(game.TrophyData));
    }

    [Fact]
    public void Prepare_ExcludesUnstartedPs3AndPsVitaTrophySets()
    {
        var trophies = new[]
        {
            Trophy("Unstarted PS3", "NPWR00001_00", "PS3", progress: 0),
            Trophy("Started PS3", "NPWR00002_00", "PS3", progress: 6),
            Trophy("Unstarted Vita", "NPWR00003_00", "PSVITA", progress: 0)
        };

        var context = _processor.Prepare([], trophies);
        var games = _processor.Complete(context, []);

        Assert.Equal(2, context.ExcludedUnstartedLegacyTrophyCount);
        Assert.Single(games);
        Assert.Equal("Started PS3", games[0].Name);
    }

    [Fact]
    public void CompleteWithStatistics_ReportsHowPlayedAndTrophyRecordsWereCombined()
    {
        var playedGames = new[]
        {
            Played("Matched Game", "CUSA00001_00", "PT2H"),
            Played("Matched Game", "CUSA00002_00", "PT3H"),
            Played("Specific Lookup Game", "CUSA00003_00", "PT30M"),
            Played("Unmatched Play Only", "CUSA00004_00", "PT2H"),
            Played("Low Playtime Play Only", "CUSA00005_00", "PT30M"),
            Played("YouTube", "PPSA00006_00", "PT10H")
        };

        var trophyTitles = new[]
        {
            Trophy("Matched Game Trophies", "NPWR00001_00", "PS4", progress: 100),
            Trophy("Low Progress Unplayed Set", "NPWR00002_00", "PS4", progress: 5),
            Trophy("Unplayed Trophy Game", "NPWR00003_00", "PS4", progress: 80)
        };

        var context = _processor.Prepare(playedGames, trophyTitles);
        var specificTrophies = new[]
        {
            new PsnSpecificTitleTrophy(
                "CUSA00003_00",
                Trophy("Specific Lookup Game", "NPWR00004_00", platform: null, progress: 90))
        };

        var result = _processor.CompleteWithStatistics(context, specificTrophies);

        Assert.Equal(6, result.RawPlayedGameCount);
        Assert.Equal(1, result.ExcludedMediaGameCount);
        Assert.Equal(5, result.EligiblePlayedGameCount);
        Assert.Equal(3, result.RawTrophyTitleCount);
        Assert.Equal(0, result.ExcludedUnstartedLegacyTrophyCount);
        Assert.Equal(3, result.EligibleTrophyTitleCount);
        Assert.Equal(2, result.FirstPassMatchedGameCount);
        Assert.Equal(2, result.FirstPassTrophySetCount);
        Assert.Equal(3, result.UnmatchedPlayedGameCount);
        Assert.Equal(3, result.DistinctTitleIdsRequested);
        Assert.Equal(1, result.SpecificTitleSummariesReceived);
        Assert.Equal(1, result.AdditionalTrophySetsAttached);
        Assert.Equal(1, result.UnmatchedPlayedGamesMatchedBySpecificLookup);
        Assert.Equal(1, result.UnmatchedPlayedGamesRetainedWithoutTrophies);
        Assert.Equal(1, result.LowPlaytimeUnmatchedGamesRemoved);
        Assert.Equal(1, result.LowProgressTrophyOnlySetsRemoved);
        Assert.Equal(1, result.DuplicatePlayedGameRecordsMerged);
        Assert.Equal(1, result.TrophyOnlyGamesAdded);
        Assert.Equal(3, result.PlayHistoryGamesAfterDuplicateMerge);
        Assert.Equal(4, result.FinalGameCount);
    }

    private static PsnPlayedGame Played(
        string name,
        string? titleId,
        string duration,
        int playCount = 5,
        DateTimeOffset? firstPlayed = null,
        DateTimeOffset? lastPlayed = null) => new()
    {
        TitleId = titleId,
        Name = name,
        PlayDuration = duration,
        PlayCount = playCount,
        FirstPlayedDateTime = firstPlayed,
        LastPlayedDateTime = lastPlayed
    };

    private static PsnTrophyTitle Trophy(
        string name,
        string communicationId,
        string? platform,
        double progress,
        DateTimeOffset? lastUpdated = null) => new()
    {
        TrophyTitleName = name,
        NpCommunicationId = communicationId,
        TrophyTitlePlatform = platform,
        TrophyTitleIconUrl = $"https://example.test/{communicationId}.png",
        Progress = progress,
        EarnedTrophies = new PsnTrophyCounts
        {
            Bronze = 10,
            Silver = 5,
            Gold = 2,
            Platinum = 1
        },
        DefinedTrophies = new PsnTrophyCounts
        {
            Bronze = 20,
            Silver = 10,
            Gold = 5,
            Platinum = 1
        },
        LastUpdatedDateTime = lastUpdated
    };
}
