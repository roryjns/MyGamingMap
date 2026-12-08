using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyGamingMap.API.Services.PSN;

namespace MyGamingMap.Tests.TestDoubles;

internal sealed class PsnTestFixture : IDisposable
{
    public PsnTestFixture(
        Func<HttpRequestSnapshot, CancellationToken, Task<HttpResponseMessage>> responder,
        string baseAddress = "https://m.np.playstation.com/api/")
    {
        HttpClientFactory = new StubHttpClientFactory(responder, baseAddress);
        TokenStore = new InMemoryPsnTokenStore(new PsnAuthTokens(
            AccessToken: "test-access-token",
            RefreshToken: "test-refresh-token",
            AccessTokenExpiresAtUtc: DateTimeOffset.UtcNow.AddHours(2),
            RefreshTokenExpiresAtUtc: DateTimeOffset.UtcNow.AddDays(2)));

        AuthenticationService = new PsnAuthenticationService(
            HttpClientFactory,
            TokenStore,
            Options.Create(new PsnOptions()),
            NullLogger<PsnAuthenticationService>.Instance);

        ApiClient = new PsnApiClient(
            HttpClientFactory,
            AuthenticationService,
            NullLogger<PsnApiClient>.Instance);

        PlayerDataService = new PsnPlayerDataService(
            ApiClient,
            NullLogger<PsnPlayerDataService>.Instance);
    }

    public StubHttpClientFactory HttpClientFactory { get; }
    public InMemoryPsnTokenStore TokenStore { get; }
    public PsnAuthenticationService AuthenticationService { get; }
    public PsnApiClient ApiClient { get; }
    public PsnPlayerDataService PlayerDataService { get; }

    public void Dispose()
    {
        AuthenticationService.Dispose();
        HttpClientFactory.Dispose();
    }

    public static HttpResponseMessage JsonResponse(
        string json,
        System.Net.HttpStatusCode statusCode = System.Net.HttpStatusCode.OK) => new(statusCode)
    {
        Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
    };
}
