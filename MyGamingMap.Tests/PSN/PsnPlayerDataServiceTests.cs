using MyGamingMap.API.Services.PSN;
using MyGamingMap.Tests.TestDoubles;
using Xunit;

namespace MyGamingMap.Tests.PSN;

public sealed class PsnPlayerDataServiceTests
{
    [Fact]
    public async Task GetAllPlayedGamesAsync_FollowsNextOffsetUntilLastPage()
    {
        using var fixture = new PsnTestFixture((request, _) =>
        {
            var query = Uri.UnescapeDataString(request.RequestUri.Query);
            var json = query.Contains("offset=0", StringComparison.Ordinal)
                ? """
                  {
                    "titles": [
                      { "titleId": "CUSA00001_00", "name": "First Game", "playCount": 3, "playDuration": "PT2H" }
                    ],
                    "totalItemCount": 2,
                    "nextOffset": 1
                  }
                  """
                : """
                  {
                    "titles": [
                      { "titleId": "PPSA00002_00", "name": "Second Game", "playCount": 5, "playDuration": "PT4H30M" }
                    ],
                    "totalItemCount": 2,
                    "nextOffset": null
                  }
                  """;

            return Task.FromResult(PsnTestFixture.JsonResponse(json));
        });

        var games = await fixture.PlayerDataService.GetAllPlayedGamesAsync(
          "account-123",
          pageSize: 1,
          cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, games.Count);
        Assert.Equal("First Game", games[0].Name);
        Assert.Equal("Second Game", games[1].Name);
        Assert.Equal(2, fixture.HttpClientFactory.Requests.Count);
        Assert.Contains("offset=0", Uri.UnescapeDataString(fixture.HttpClientFactory.Requests[0].RequestUri.Query));
        Assert.Contains("offset=1", Uri.UnescapeDataString(fixture.HttpClientFactory.Requests[1].RequestUri.Query));
        Assert.All(fixture.HttpClientFactory.Requests, request =>
        {
            Assert.Equal("Bearer", request.AuthorizationScheme);
            Assert.Equal("test-access-token", request.AuthorizationParameter);
        });
    }


    [Fact]
    public async Task GetAllTrophyTitlesAsync_FollowsNextOffsetAndDeserialisesTrophyFields()
    {
        using var fixture = new PsnTestFixture((request, _) =>
        {
            var query = Uri.UnescapeDataString(request.RequestUri.Query);
            var json = query.Contains("offset=0", StringComparison.Ordinal)
                ? """
                  {
                    "trophyTitles": [
                      {
                        "npCommunicationId": "NPWR00001_00",
                        "trophyTitleName": "First Trophy Set",
                        "trophyTitlePlatform": "PS4",
                        "progress": 45,
                        "earnedTrophies": { "bronze": 10, "silver": 2, "gold": 1, "platinum": 0 },
                        "definedTrophies": { "bronze": 20, "silver": 5, "gold": 2, "platinum": 1 }
                      }
                    ],
                    "totalItemCount": 2,
                    "nextOffset": 1
                  }
                  """
                : """
                  {
                    "trophyTitles": [
                      {
                        "npCommunicationId": "NPWR00002_00",
                        "trophyTitleName": "Second Trophy Set",
                        "trophyTitlePlatform": "PS5",
                        "progress": 100
                      }
                    ],
                    "totalItemCount": 2,
                    "nextOffset": null
                  }
                  """;

            return Task.FromResult(PsnTestFixture.JsonResponse(json));
        });

        var trophies = await fixture.PlayerDataService.GetAllTrophyTitlesAsync(
          "account-123",
          pageSize: 1,
          cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, trophies.Count);
        Assert.Equal("NPWR00001_00", trophies[0].NpCommunicationId);
        Assert.Equal("First Trophy Set", trophies[0].TrophyTitleName);
        Assert.Equal(45d, trophies[0].Progress.GetValueOrDefault());
        Assert.Equal<int?>(10, trophies[0].EarnedTrophies?.Bronze);
        Assert.Equal("PS5", trophies[1].TrophyTitlePlatform);
        Assert.Equal(2, fixture.HttpClientFactory.Requests.Count);
    }

    [Fact]
    public async Task GetAllPlayedGamesAsync_ThrowsWhenNextOffsetDoesNotAdvance()
    {
        using var fixture = new PsnTestFixture((_, _) => Task.FromResult(
            PsnTestFixture.JsonResponse("""
            {
              "titles": [ { "titleId": "CUSA00001_00", "name": "Game" } ],
              "totalItemCount": 2,
              "nextOffset": 0
            }
            """)));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
          fixture.PlayerDataService.GetAllPlayedGamesAsync(
              "account-123",
              pageSize: 1,
              cancellationToken: TestContext.Current.CancellationToken));

        Assert.Single(fixture.HttpClientFactory.Requests);
    }

    [Fact]
    public async Task GetTrophiesForTitleIdsAsync_SplitsDistinctIdsIntoBatchesOfFiveAndPreservesMultipleSets()
    {
        var requestNumber = 0;
        using var fixture = new PsnTestFixture((_, _) =>
        {
            requestNumber++;
            var json = requestNumber == 1
                ? """
                  {
                    "titles": [
                      {
                        "npTitleId": "CUSA00005_00",
                        "trophyTitles": [
                          { "trophyTitleName": "Game Set One", "npCommunicationId": "NPWR00005_00", "progress": 100 },
                          { "trophyTitleName": "Game Set Two", "npCommunicationId": "NPWR00006_00", "progress": 50 }
                        ]
                      }
                    ]
                  }
                  """
                : """
                  {
                    "titles": [
                      {
                        "npTitleId": "PPSA00006_00",
                        "trophyTitles": [
                          { "trophyTitleName": "Another Game", "npCommunicationId": "NPWR00007_00", "progress": 75 }
                        ]
                      }
                    ]
                  }
                  """;

            return Task.FromResult(PsnTestFixture.JsonResponse(json));
        });

        var titleIds = new[]
        {
            "CUSA00001_00",
            "CUSA00002_00",
            "CUSA00003_00",
            "CUSA00004_00",
            "CUSA00005_00",
            "PPSA00006_00",
            "cusa00001_00",
            " "
        };

        var trophies = await fixture.PlayerDataService.GetTrophiesForTitleIdsAsync(
          "account-123",
          titleIds,
          TestContext.Current.CancellationToken);

        Assert.Equal(3, trophies.Count);
        Assert.Equal(2, fixture.HttpClientFactory.Requests.Count);
        Assert.Equal(2, requestNumber);

        Assert.Equal("CUSA00005_00", trophies[0].SourceTitleId);
        Assert.Equal("CUSA00005_00", trophies[1].SourceTitleId);
        Assert.Equal("PPSA00006_00", trophies[2].SourceTitleId);
        Assert.Equal("NPWR00005_00", trophies[0].TrophyTitle.NpCommunicationId);
        Assert.Equal("NPWR00006_00", trophies[1].TrophyTitle.NpCommunicationId);

        var firstBatchQuery = Uri.UnescapeDataString(fixture.HttpClientFactory.Requests[0].RequestUri.Query);
        var secondBatchQuery = Uri.UnescapeDataString(fixture.HttpClientFactory.Requests[1].RequestUri.Query);
        Assert.Contains("CUSA00001_00,CUSA00002_00,CUSA00003_00,CUSA00004_00,CUSA00005_00", firstBatchQuery);
        Assert.Contains("PPSA00006_00", secondBatchQuery);
    }

    [Fact]
    public async Task GetTrophiesForTitleIdsAsync_ReturnsEmptyWithoutHttpRequestForEmptyInput()
    {
        using var fixture = new PsnTestFixture((_, _) => throw new InvalidOperationException(
            "No request should be made when no title IDs are supplied."));

        var trophies = await fixture.PlayerDataService.GetTrophiesForTitleIdsAsync(
          "account-123",
          ["", " ", null!],
          TestContext.Current.CancellationToken);

        Assert.Empty(trophies);
        Assert.Empty(fixture.HttpClientFactory.Requests);
    }
}
