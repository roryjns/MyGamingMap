using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyGamingMap.API.Exceptions;
using MyGamingMap.API.Services;
using MyGamingMap.API.Services.PSN;
using MyGamingMap.Tests.TestDoubles;
using Xunit;

namespace MyGamingMap.Tests.PSN;

public sealed class PSNServiceTests
{
    private const string ExpectedOnlineId = "Eternitype_";
    private const string CandidateNpsso = "nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn";

    [Fact]
    public async Task UpdateNPSSO_RejectsMalformedValueWithoutHttpRequestOrReplacingCredentials()
    {
        using var fixture = CreateFixture(profileOnlineId: ExpectedOnlineId);
        var existingTokens = fixture.TokenStore.Tokens;
        var service = CreateService(fixture);

        await Assert.ThrowsAsync<InvalidNpssoException>(() =>
            service.UpdateNPSSO(
                "not-a-valid-npsso",
                TestContext.Current.CancellationToken));

        Assert.Same(existingTokens, fixture.TokenStore.Tokens);
        Assert.Empty(fixture.HttpClientFactory.Requests);
    }

    [Fact]
    public async Task UpdateNPSSO_RejectsDifferentPsnAccountAndPreservesExistingCredentials()
    {
        using var fixture = CreateFixture(profileOnlineId: "AnotherAccount");
        var existingTokens = fixture.TokenStore.Tokens;
        var service = CreateService(fixture);

        await Assert.ThrowsAsync<InvalidNpssoException>(() =>
            service.UpdateNPSSO(
                CandidateNpsso,
                TestContext.Current.CancellationToken));

        Assert.Same(existingTokens, fixture.TokenStore.Tokens);
        Assert.Equal("test-access-token", fixture.TokenStore.Tokens?.AccessToken);
        Assert.Equal(3, fixture.HttpClientFactory.Requests.Count);

        var profileRequest = fixture.HttpClientFactory.Requests[^1];
        Assert.EndsWith("/me/profile2?fields=onlineId,accountId", profileRequest.RequestUri.PathAndQuery);
        Assert.Equal("Bearer", profileRequest.AuthorizationScheme);
        Assert.Equal("candidate-access-token", profileRequest.AuthorizationParameter);
    }

    [Fact]
    public async Task UpdateNPSSO_AcceptsExpectedAccountAndPersistsValidatedCredentials()
    {
        // Account comparison is intentionally case-insensitive.
        using var fixture = CreateFixture(profileOnlineId: "eternitype_");
        var service = CreateService(fixture);

        await service.UpdateNPSSO(
            CandidateNpsso,
            TestContext.Current.CancellationToken);

        var savedTokens = fixture.TokenStore.Tokens;
        Assert.NotNull(savedTokens);
        Assert.Equal(CandidateNpsso, savedTokens.Npsso);
        Assert.Equal("candidate-access-token", savedTokens.AccessToken);
        Assert.Equal("candidate-refresh-token", savedTokens.RefreshToken);
        Assert.NotNull(savedTokens.NpssoIssuedAtUtc);
        Assert.Equal(3, fixture.HttpClientFactory.Requests.Count);
    }

    [Fact]
    public async Task UpdateNPSSO_RejectsNpssoWhenSonyDoesNotReturnAuthorizationRedirect()
    {
        using var fixture = new PsnTestFixture((request, _) =>
        {
            if (request.RequestUri.AbsolutePath.Contains("oauth/authorize", StringComparison.Ordinal))
            {
                return Task.FromResult(PsnTestFixture.JsonResponse("{}"));
            }

            throw new InvalidOperationException("No further request should be made after an invalid authorization response.");
        });

        var existingTokens = fixture.TokenStore.Tokens;
        var service = CreateService(fixture);

        await Assert.ThrowsAsync<InvalidNpssoException>(() =>
            service.UpdateNPSSO(
                CandidateNpsso,
                TestContext.Current.CancellationToken));

        Assert.Same(existingTokens, fixture.TokenStore.Tokens);
        Assert.Single(fixture.HttpClientFactory.Requests);
    }

    private static PSNService CreateService(PsnTestFixture fixture) => new(
        fixture.ApiClient,
        fixture.PlayerDataService,
        new PsnGameProcessor(),
        fixture.AuthenticationService,
        Options.Create(new PsnOptions
        {
            ExpectedOnlineId = ExpectedOnlineId
        }),
        NullLogger<PSNService>.Instance);

    private static PsnTestFixture CreateFixture(string profileOnlineId)
    {
        return new PsnTestFixture((request, _) =>
        {
            var path = request.RequestUri.AbsolutePath;

            if (request.Method == HttpMethod.Get &&
                path.Contains("oauth/authorize", StringComparison.Ordinal))
            {
                var redirect = new HttpResponseMessage(System.Net.HttpStatusCode.Found)
                {
                    Headers =
                    {
                        Location = new Uri(
                            "com.scee.psxandroid.scecompcall://redirect?code=test-authorization-code")
                    }
                };
                return Task.FromResult(redirect);
            }

            if (request.Method == HttpMethod.Post &&
                request.Content?.Contains("grant_type=authorization_code", StringComparison.Ordinal) == true)
            {
                return Task.FromResult(PsnTestFixture.JsonResponse("""
                    {
                      "access_token": "candidate-access-token",
                      "expires_in": 3600,
                      "refresh_token": "candidate-refresh-token",
                      "refresh_token_expires_in": 86400
                    }
                    """));
            }

            if (request.Method == HttpMethod.Get &&
                path.EndsWith("/me/profile2", StringComparison.Ordinal))
            {
                var escapedOnlineId = System.Text.Json.JsonSerializer.Serialize(profileOnlineId);
                var responseJson = $"{{\"profile\":{{\"accountId\":\"candidate-account\",\"onlineId\":{escapedOnlineId}}}}}";
                return Task.FromResult(PsnTestFixture.JsonResponse(responseJson));
            }

            throw new InvalidOperationException(
                $"Unexpected PSN update request: {request.Method} {request.RequestUri}");
        });
    }
}
