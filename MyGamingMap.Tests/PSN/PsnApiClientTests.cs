using System.Net;
using System.Net.Http.Headers;
using MyGamingMap.API.Services.PSN;
using MyGamingMap.Tests.TestDoubles;
using Xunit;

namespace MyGamingMap.Tests.PSN;

public sealed class PsnApiClientTests
{
  [Fact]
  public async Task SearchPlayerAsync_ReturnsExactCaseInsensitiveMatchRatherThanFirstSuggestion()
  {
    const string responseJson = """
        {
          "domainResponses": [
            {
              "domain": "SocialAllAccounts",
              "results": [
                {
                  "socialMetadata": {
                    "accountId": "partial-account",
                    "onlineId": "dogmangoat123",
                    "avatarUrl": "https://example.test/partial.png"
                  }
                },
                {
                  "socialMetadata": {
                    "accountId": "exact-account",
                    "onlineId": "DogMangoat",
                    "avatarUrl": "https://example.test/exact.png"
                  }
                }
              ]
            }
          ]
        }
        """;

    using var fixture = new PsnTestFixture((_, _) => Task.FromResult(
        PsnTestFixture.JsonResponse(responseJson)));

    var profile = await fixture.ApiClient.SearchPlayerAsync(
        "dogmangoat",
        TestContext.Current.CancellationToken);

    Assert.NotNull(profile);
    Assert.Equal("exact-account", profile.AccountId);
    Assert.Equal("DogMangoat", profile.OnlineId);
    Assert.Equal("https://example.test/exact.png", profile.AvatarUrl);

    var request = Assert.Single(fixture.HttpClientFactory.Requests);
    Assert.Equal(HttpMethod.Post, request.Method);
    Assert.Equal("PsnApi", Assert.Single(fixture.HttpClientFactory.ClientNames));
    Assert.Equal("Bearer", request.AuthorizationScheme);
    Assert.Equal("test-access-token", request.AuthorizationParameter);
    Assert.Contains("universalSearch", request.RequestUri.AbsolutePath);
    Assert.Contains("\"searchTerm\":\"dogmangoat\"", request.Content);
    Assert.Contains("SocialAllAccounts", request.Content);
  }

  [Fact]
  public async Task SearchPlayerAsync_ReturnsNullWhenOnlyPartialMatchesExist()
  {
    const string responseJson = """
        {
          "domainResponses": [
            {
              "domain": "SocialAllAccounts",
              "results": [
                {
                  "socialMetadata": {
                    "accountId": "partial-account",
                    "onlineId": "dogmangoat123"
                  }
                }
              ]
            }
          ]
        }
        """;

    using var fixture = new PsnTestFixture((_, _) => Task.FromResult(
        PsnTestFixture.JsonResponse(responseJson)));

    var profile = await fixture.ApiClient.SearchPlayerAsync(
        "dogmangoat",
        TestContext.Current.CancellationToken);

    Assert.Null(profile);
    Assert.Single(fixture.HttpClientFactory.Requests);
  }

  [Fact]
  public async Task SearchPlayerAsync_MeReturnsAuthenticatedAccountWithoutHttpRequest()
  {
    using var fixture = new PsnTestFixture((_, _) => throw new InvalidOperationException(
        "The authenticated-account shortcut should not make an HTTP request."));

    var profile = await fixture.ApiClient.SearchPlayerAsync(
        "me",
        TestContext.Current.CancellationToken);

    Assert.NotNull(profile);
    Assert.Equal("me", profile.AccountId);
    Assert.Equal("me", profile.OnlineId);
    Assert.Empty(fixture.HttpClientFactory.Requests);
    Assert.Empty(fixture.HttpClientFactory.ClientNames);
  }

  [Fact]
  public async Task GetPlayedGamesPageAsync_ThrowsTypedExceptionForRateLimitResponse()
  {
    using var fixture = new PsnTestFixture((_, _) =>
    {
      var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
      response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(8));
      return Task.FromResult(response);
    });

    var exception = await Assert.ThrowsAsync<PsnApiException>(() =>
      fixture.ApiClient.GetPlayedGamesPageAsync(
          "account-123",
          cancellationToken: TestContext.Current.CancellationToken));

    Assert.Equal<HttpStatusCode?>(HttpStatusCode.TooManyRequests, exception.StatusCode);
    Assert.Equal<TimeSpan?>(TimeSpan.FromSeconds(8), exception.RetryAfter);
  }

  [Fact]
  public async Task GetPlayedGamesPageAsync_RejectsPageSizeAboveSonyLimit()
  {
    using var fixture = new PsnTestFixture((_, _) => throw new InvalidOperationException(
        "Validation should fail before an HTTP request is made."));

    await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
    fixture.ApiClient.GetPlayedGamesPageAsync(
        "account-123",
        limit: 201,
        cancellationToken: TestContext.Current.CancellationToken));

    Assert.Empty(fixture.HttpClientFactory.Requests);
  }
}
