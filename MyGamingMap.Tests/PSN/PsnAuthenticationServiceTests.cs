using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyGamingMap.API.Services.PSN;
using MyGamingMap.Tests.TestDoubles;
using Xunit;

namespace MyGamingMap.Tests.PSN;

public sealed class PsnAuthenticationServiceTests
{
    [Fact]
    public async Task GetAccessTokenAsync_ReturnsUnexpiredCachedTokenWithoutHttpRequest()
    {
        var cachedTokens = new PsnAuthTokens(
            AccessToken: "cached-access-token",
            RefreshToken: "cached-refresh-token",
            AccessTokenExpiresAtUtc: DateTimeOffset.UtcNow.AddHours(1),
            RefreshTokenExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(5));
        var tokenStore = new InMemoryPsnTokenStore(cachedTokens);

        using var httpClientFactory = new StubHttpClientFactory((_, _) =>
            throw new InvalidOperationException("A valid cached access token should not require HTTP."));
        using var authenticationService = new PsnAuthenticationService(
            httpClientFactory,
            tokenStore,
            Options.Create(new PsnOptions()),
            NullLogger<PsnAuthenticationService>.Instance);

        var accessToken = await authenticationService.GetAccessTokenAsync(
            TestContext.Current.CancellationToken);

        Assert.Equal("cached-access-token", accessToken);
        Assert.Empty(httpClientFactory.ClientNames);
        Assert.Empty(httpClientFactory.Requests);
    }

    [Fact]
    public async Task PersistCredentialsAsync_ReplacesStoredCredentialSet()
    {
        var tokenStore = new InMemoryPsnTokenStore(new PsnAuthTokens(
            "old-access-token",
            "old-refresh-token",
            DateTimeOffset.UtcNow.AddHours(1),
            DateTimeOffset.UtcNow.AddDays(1)));

        using var httpClientFactory = new StubHttpClientFactory((_, _) =>
            throw new InvalidOperationException("Persistence should not make an HTTP request."));
        using var authenticationService = new PsnAuthenticationService(
            httpClientFactory,
            tokenStore,
            Options.Create(new PsnOptions()),
            NullLogger<PsnAuthenticationService>.Instance);

        var replacement = new PsnAuthTokens(
            "new-access-token",
            "new-refresh-token",
            DateTimeOffset.UtcNow.AddHours(2),
            DateTimeOffset.UtcNow.AddDays(2))
        {
            Npsso = new string('n', 64),
            NpssoIssuedAtUtc = DateTimeOffset.UtcNow
        };

        await authenticationService.PersistCredentialsAsync(
            replacement,
            TestContext.Current.CancellationToken);

        Assert.Equal(replacement, tokenStore.Tokens);
        Assert.Equal(
            "new-access-token",
            await authenticationService.GetAccessTokenAsync(TestContext.Current.CancellationToken));
        Assert.Empty(httpClientFactory.Requests);
    }

    [Fact]
    public async Task GetAccessTokenAsync_RefreshesExpiringTokenAndPersistsRotatedRefreshToken()
    {
        var now = DateTimeOffset.UtcNow;
        var oldNpsso = new string('o', 64);
        var oldTokens = new PsnAuthTokens(
            "expiring-access-token",
            "old-refresh-token",
            now.AddMinutes(2),
            now.AddDays(5))
        {
            Npsso = oldNpsso,
            NpssoIssuedAtUtc = now
        };
        var tokenStore = new InMemoryPsnTokenStore(oldTokens);

        using var httpClientFactory = new StubHttpClientFactory((request, _) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Contains("oauth/token", request.RequestUri.AbsolutePath);
            Assert.Contains("grant_type=refresh_token", request.Content);
            Assert.Contains("refresh_token=old-refresh-token", request.Content);

            return Task.FromResult(PsnTestFixture.JsonResponse("""
                {
                  "access_token": "rotated-access-token",
                  "expires_in": 3600,
                  "refresh_token": "rotated-refresh-token",
                  "refresh_token_expires_in": 86400
                }
                """));
        });

        using var authenticationService = new PsnAuthenticationService(
            httpClientFactory,
            tokenStore,
            Options.Create(new PsnOptions()),
            NullLogger<PsnAuthenticationService>.Instance);

        var accessToken = await authenticationService.GetAccessTokenAsync(
            TestContext.Current.CancellationToken);

        Assert.Equal("rotated-access-token", accessToken);
        Assert.NotNull(tokenStore.Tokens);
        Assert.Equal("rotated-refresh-token", tokenStore.Tokens.RefreshToken);
        Assert.Equal("rotated-access-token", tokenStore.Tokens.AccessToken);
        Assert.Equal(oldNpsso, tokenStore.Tokens.Npsso);
        Assert.Equal(oldTokens.NpssoIssuedAtUtc, tokenStore.Tokens.NpssoIssuedAtUtc);
        Assert.NotNull(tokenStore.Tokens.RefreshTokenExpiresAtUtc);
        Assert.True(tokenStore.Tokens.RefreshTokenExpiresAtUtc.Value > DateTimeOffset.UtcNow);
        Assert.Single(httpClientFactory.Requests);
    }

    [Fact]
    public async Task GetAccessTokenAsync_FallsBackToNpssoWhenRefreshTokenIsRejected()
    {
        var now = DateTimeOffset.UtcNow;
        var npsso = new string('n', 64);
        var tokenStore = new InMemoryPsnTokenStore(new PsnAuthTokens(
            "expired-access-token",
            "rejected-refresh-token",
            now.AddMinutes(-1),
            now.AddDays(2))
        {
            Npsso = npsso,
            NpssoIssuedAtUtc = now
        });

        using var httpClientFactory = new StubHttpClientFactory((request, _) =>
        {
            var path = request.RequestUri.AbsolutePath;

            if (request.Method == HttpMethod.Post && request.Content?.Contains(
                    "grant_type=refresh_token",
                    StringComparison.Ordinal) == true)
            {
                return Task.FromResult(PsnTestFixture.JsonResponse(
                    "{\"error\":\"invalid_grant\"}",
                    HttpStatusCode.BadRequest));
            }

            if (request.Method == HttpMethod.Get && path.Contains(
                    "oauth/authorize",
                    StringComparison.Ordinal))
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found)
                {
                    Headers =
                    {
                        Location = new Uri(
                            "com.scee.psxandroid.scecompcall://redirect?code=test-authorization-code")
                    }
                };
                return Task.FromResult(redirect);
            }

            if (request.Method == HttpMethod.Post && request.Content?.Contains(
                    "grant_type=authorization_code",
                    StringComparison.Ordinal) == true)
            {
                return Task.FromResult(PsnTestFixture.JsonResponse("""
                    {
                      "access_token": "npsso-access-token",
                      "expires_in": 3600,
                      "refresh_token": "npsso-refresh-token",
                      "refresh_token_expires_in": 86400
                    }
                    """));
            }

            throw new InvalidOperationException(
                $"Unexpected PSN authentication request: {request.Method} {request.RequestUri}");
        });

        using var authenticationService = new PsnAuthenticationService(
            httpClientFactory,
            tokenStore,
            Options.Create(new PsnOptions()),
            NullLogger<PsnAuthenticationService>.Instance);

        var accessToken = await authenticationService.GetAccessTokenAsync(
            TestContext.Current.CancellationToken);

        Assert.Equal("npsso-access-token", accessToken);
        Assert.NotNull(tokenStore.Tokens);
        Assert.Equal("npsso-refresh-token", tokenStore.Tokens.RefreshToken);
        Assert.Equal(npsso, tokenStore.Tokens.Npsso);
        Assert.NotNull(tokenStore.Tokens.NpssoIssuedAtUtc);
        Assert.Equal(3, httpClientFactory.Requests.Count);
        Assert.All(httpClientFactory.ClientNames, name =>
            Assert.Equal(PsnHttpClientNames.Authentication, name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("too-short")]
    public async Task AuthenticateWithNpssoAsync_RejectsMalformedValuesWithoutHttpRequest(
        string? npsso)
    {
        var tokenStore = new InMemoryPsnTokenStore();
        using var httpClientFactory = new StubHttpClientFactory((_, _) =>
            throw new InvalidOperationException("Malformed NPSSO values must be rejected before HTTP."));
        using var authenticationService = new PsnAuthenticationService(
            httpClientFactory,
            tokenStore,
            Options.Create(new PsnOptions()),
            NullLogger<PsnAuthenticationService>.Instance);

        await Assert.ThrowsAsync<PsnAuthenticationException>(() =>
            authenticationService.AuthenticateWithNpssoAsync(
                npsso!,
                TestContext.Current.CancellationToken));

        Assert.Null(tokenStore.Tokens);
        Assert.Empty(httpClientFactory.Requests);
        Assert.Empty(httpClientFactory.ClientNames);
    }

    [Fact]
    public async Task GetAccessTokenAsync_ConcurrentCallersShareOneRefreshOperation()
    {
        var now = DateTimeOffset.UtcNow;
        var tokenStore = new InMemoryPsnTokenStore(new PsnAuthTokens(
            "expiring-access-token",
            "shared-refresh-token",
            now.AddMinutes(1),
            now.AddDays(2))
        {
            Npsso = new string('n', 64),
            NpssoIssuedAtUtc = now
        });

        var refreshRequestCount = 0;
        using var httpClientFactory = new StubHttpClientFactory(async (request, cancellationToken) =>
        {
            Interlocked.Increment(ref refreshRequestCount);
            await Task.Delay(TimeSpan.FromMilliseconds(40), cancellationToken);

            return PsnTestFixture.JsonResponse("""
                {
                  "access_token": "shared-refreshed-access-token",
                  "expires_in": 3600,
                  "refresh_token": "shared-rotated-refresh-token",
                  "refresh_token_expires_in": 86400
                }
                """);
        });

        using var authenticationService = new PsnAuthenticationService(
            httpClientFactory,
            tokenStore,
            Options.Create(new PsnOptions()),
            NullLogger<PsnAuthenticationService>.Instance);

        var cancellationToken = TestContext.Current.CancellationToken;
        var callers = Enumerable.Range(0, 8)
            .Select(_ => authenticationService.GetAccessTokenAsync(cancellationToken));

        var accessTokens = await Task.WhenAll(callers);

        Assert.All(accessTokens, token => Assert.Equal("shared-refreshed-access-token", token));
        Assert.Equal(1, refreshRequestCount);
        Assert.Single(httpClientFactory.Requests);
        Assert.Equal("shared-rotated-refresh-token", tokenStore.Tokens?.RefreshToken);
    }
}
