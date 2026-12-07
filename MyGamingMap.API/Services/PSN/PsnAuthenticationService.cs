using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace MyGamingMap.API.Services.PSN;

/// <summary>
/// Obtains and refreshes the OAuth credentials used by the PSN API client.
/// This uses the same unofficial Sony mobile-app OAuth flow used by the
/// existing psn-api integration. Sony can change or revoke this flow.
/// </summary>
public sealed class PsnAuthenticationService : IDisposable
{
    private const string AuthorizePath = "api/authz/v3/oauth/authorize";
    private const string TokenPath = "api/authz/v3/oauth/token";

    private const string ClientId = "09515159-7237-4370-9b40-3806e67c0891";
    private const string RedirectUri = "com.scee.psxandroid.scecompcall://redirect";
    private const string Scope = "psn:mobile.v2.core psn:clientapp";

    private const string ClientAuthorization =
        "MDk1MTUxNTktNzIzNy00MzcwLTliNDAtMzgwNmU2N2MwODkxOnVjUGprYTV0bnRCMktxc1A=";

    // NPSSO values are generally valid for around 60 days. Re-authenticate
    // five days early, matching the previous Node implementation's policy.
    private static readonly TimeSpan NpssoLifetime = TimeSpan.FromDays(60);
    private static readonly TimeSpan NpssoRenewalBuffer = TimeSpan.FromDays(5);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IPsnTokenStore _tokenStore;
    private readonly PsnOptions _options;
    private readonly ILogger<PsnAuthenticationService> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public PsnAuthenticationService(
        IHttpClientFactory httpClientFactory,
        IPsnTokenStore tokenStore,
        IOptions<PsnOptions> options,
        ILogger<PsnAuthenticationService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _tokenStore = tokenStore;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Returns a valid bearer access token. Concurrent callers share the same
    /// refresh/authentication operation rather than refreshing in parallel.
    /// </summary>
    public async Task<string> GetAccessTokenAsync(
        CancellationToken cancellationToken = default)
    {
        await _refreshLock.WaitAsync(cancellationToken);

        try
        {
            var now = DateTimeOffset.UtcNow;
            var tokens = await _tokenStore.LoadAsync(cancellationToken);
            var refreshBuffer = TimeSpan.FromSeconds(
                Math.Max(0, _options.AccessTokenRefreshBufferSeconds));

            var npssoNeedsRenewal = tokens?.NpssoIssuedAtUtc is DateTimeOffset issuedAt &&
                                    now >= issuedAt + NpssoLifetime - NpssoRenewalBuffer;

            if (!npssoNeedsRenewal &&
                tokens is not null &&
                tokens.AccessTokenExpiresAtUtc > now.Add(refreshBuffer))
            {
                return tokens.AccessToken;
            }

            if (!npssoNeedsRenewal &&
                tokens is not null &&
                !string.IsNullOrWhiteSpace(tokens.RefreshToken) &&
                (tokens.RefreshTokenExpiresAtUtc is null ||
                 tokens.RefreshTokenExpiresAtUtc > now))
            {
                try
                {
                    _logger.LogInformation("Refreshing the PSN access token.");
                    var refreshedTokens = await RefreshAccessTokenAsync(
                        tokens.RefreshToken,
                        tokens,
                        cancellationToken);

                    await _tokenStore.SaveAsync(refreshedTokens, cancellationToken);
                    _logger.LogInformation("PSN access token refreshed successfully.");
                    return refreshedTokens.AccessToken;
                }
                catch (PsnRefreshTokenRejectedException)
                {
                    _logger.LogWarning(
                        "The stored PSN refresh token was rejected. Falling back to NPSSO authentication.");
                }
            }

            var npsso = tokens?.Npsso ?? _options.Npsso?.Trim();
            if (string.IsNullOrWhiteSpace(npsso))
            {
                throw new PsnAuthenticationException(
                    "PSN authentication is not configured. Set Psn:Npsso using user-secrets or a production secret store.");
            }

            if (npsso.Length != 64)
            {
                throw new PsnAuthenticationException(
                    "The configured PSN NPSSO value does not have the expected length. Retrieve a new NPSSO value from PlayStation.");
            }

            if (npssoNeedsRenewal)
            {
                _logger.LogInformation(
                    "The stored PSN NPSSO is approaching its renewal window. Re-authenticating with NPSSO.");
            }
            else
            {
                _logger.LogInformation("Authenticating with the configured PSN NPSSO value.");
            }

            var newTokens = await AuthenticateWithNpssoCoreAsync(npsso, cancellationToken);
            await _tokenStore.SaveAsync(newTokens, cancellationToken);
            _logger.LogInformation("PSN authentication completed successfully.");

            return newTokens.AccessToken;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>
    /// Exchanges a candidate NPSSO for OAuth tokens without persisting it.
    /// The caller must validate the authenticated profile before calling
    /// PersistCredentialsAsync. This allows an invalid/wrong-account token to
    /// leave the currently working credentials untouched.
    /// </summary>
    public async Task<PsnAuthTokens> AuthenticateWithNpssoAsync(
        string npsso,
        CancellationToken cancellationToken = default)
    {
        var value = npsso?.Trim();
        if (string.IsNullOrWhiteSpace(value) || value.Length != 64)
        {
            throw new PsnAuthenticationException(
                "The NPSSO value must contain exactly 64 characters.");
        }

        return await AuthenticateWithNpssoCoreAsync(value, cancellationToken);
    }

    /// <summary>
    /// Persists a previously authenticated and identity-checked credential set.
    /// The token cache is encrypted by the configured IPsnTokenStore.
    /// </summary>
    public async Task PersistCredentialsAsync(
        PsnAuthTokens tokens,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        if (string.IsNullOrWhiteSpace(tokens.Npsso) ||
            string.IsNullOrWhiteSpace(tokens.AccessToken) ||
            string.IsNullOrWhiteSpace(tokens.RefreshToken))
        {
            throw new ArgumentException(
                "The validated PSN credential set is incomplete.",
                nameof(tokens));
        }

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            await _tokenStore.SaveAsync(tokens, cancellationToken);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private async Task<PsnAuthTokens> AuthenticateWithNpssoCoreAsync(
        string npsso,
        CancellationToken cancellationToken)
    {
        var accessCode = await ExchangeNpssoForAccessCodeAsync(npsso, cancellationToken);
        var tokens = await ExchangeAccessCodeForTokensAsync(accessCode, cancellationToken);

        return tokens with
        {
            Npsso = npsso,
            NpssoIssuedAtUtc = DateTimeOffset.UtcNow
        };
    }

    private async Task<string> ExchangeNpssoForAccessCodeAsync(
        string npsso,
        CancellationToken cancellationToken)
    {
        using var queryContent = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["access_type"] = "offline",
            ["client_id"] = ClientId,
            ["response_type"] = "code",
            ["scope"] = Scope,
            ["redirect_uri"] = RedirectUri
        });

        var query = await queryContent.ReadAsStringAsync(cancellationToken);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{AuthorizePath}?{query}");

        request.Headers.TryAddWithoutValidation("Cookie", $"npsso={npsso}");

        var client = _httpClientFactory.CreateClient(PsnHttpClientNames.Authentication);
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (response.StatusCode is not (HttpStatusCode.Found or HttpStatusCode.SeeOther) ||
            response.Headers.Location is null)
        {
            throw new PsnAuthenticationException(
                "Sony did not return an authorization code. The NPSSO value may be invalid or expired.");
        }

        var code = GetQueryParameter(response.Headers.Location.OriginalString, "code");
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new PsnAuthenticationException(
                "Sony returned an authorization redirect without an access code.");
        }

        return code;
    }

    private async Task<PsnAuthTokens> ExchangeAccessCodeForTokensAsync(
        string accessCode,
        CancellationToken cancellationToken)
    {
        var response = await RequestTokensAsync(
            new Dictionary<string, string>
            {
                ["code"] = accessCode,
                ["redirect_uri"] = RedirectUri,
                ["grant_type"] = "authorization_code",
                ["token_format"] = "jwt"
            },
            isRefreshRequest: false,
            cancellationToken);

        return CreateTokenSet(response, previousTokens: null);
    }

    private async Task<PsnAuthTokens> RefreshAccessTokenAsync(
        string refreshToken,
        PsnAuthTokens previousTokens,
        CancellationToken cancellationToken)
    {
        var response = await RequestTokensAsync(
            new Dictionary<string, string>
            {
                ["refresh_token"] = refreshToken,
                ["grant_type"] = "refresh_token",
                ["token_format"] = "jwt",
                ["scope"] = Scope
            },
            isRefreshRequest: true,
            cancellationToken);

        return CreateTokenSet(response, previousTokens);
    }

    private async Task<PsnTokenResponse> RequestTokensAsync(
        Dictionary<string, string> formValues,
        bool isRefreshRequest,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenPath)
        {
            Content = new FormUrlEncodedContent(formValues)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            ClientAuthorization);

        var client = _httpClientFactory.CreateClient(PsnHttpClientNames.Authentication);
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var oauthError = TryReadOAuthError(body);

            if (isRefreshRequest &&
                (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized) &&
                string.Equals(oauthError, "invalid_grant", StringComparison.OrdinalIgnoreCase))
            {
                throw new PsnRefreshTokenRejectedException();
            }

            _logger.LogWarning(
                "Sony rejected a PSN token request with HTTP status {StatusCode} and OAuth error {OAuthError}.",
                (int)response.StatusCode,
                oauthError ?? "unknown");

            throw new PsnAuthenticationException(
                $"Sony rejected the PSN token request (HTTP {(int)response.StatusCode}).");
        }

        try
        {
            var tokenResponse = JsonSerializer.Deserialize<PsnTokenResponse>(body, JsonOptions);
            if (tokenResponse is null ||
                string.IsNullOrWhiteSpace(tokenResponse.AccessToken) ||
                tokenResponse.ExpiresIn <= 0)
            {
                throw new PsnAuthenticationException(
                    "Sony returned an incomplete PSN token response.");
            }

            return tokenResponse;
        }
        catch (JsonException ex)
        {
            throw new PsnAuthenticationException(
                "Sony returned an unreadable PSN token response.", ex);
        }
    }

    private static PsnAuthTokens CreateTokenSet(
        PsnTokenResponse response,
        PsnAuthTokens? previousTokens)
    {
        var now = DateTimeOffset.UtcNow;
        var refreshToken = response.RefreshToken ?? previousTokens?.RefreshToken;

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new PsnAuthenticationException(
                "Sony did not return a refresh token. A fresh NPSSO exchange is required.");
        }

        var refreshTokenExpiresAt = response.RefreshTokenExpiresIn is > 0
            ? now.AddSeconds(response.RefreshTokenExpiresIn.Value)
            : previousTokens?.RefreshTokenExpiresAtUtc;

        return new PsnAuthTokens(
            response.AccessToken!,
            refreshToken,
            now.AddSeconds(response.ExpiresIn),
            refreshTokenExpiresAt)
        {
            Npsso = previousTokens?.Npsso,
            NpssoIssuedAtUtc = previousTokens?.NpssoIssuedAtUtc
        };
    }

    private static string? TryReadOAuthError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("error", out var error) &&
                   error.ValueKind == JsonValueKind.String
                ? error.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? GetQueryParameter(string location, string parameterName)
    {
        var queryStart = location.IndexOf('?');
        if (queryStart < 0 || queryStart == location.Length - 1)
            return null;

        var query = location[(queryStart + 1)..];
        var fragmentStart = query.IndexOf('#');
        if (fragmentStart >= 0)
            query = query[..fragmentStart];

        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            var key = separator >= 0 ? part[..separator] : part;
            var value = separator >= 0 ? part[(separator + 1)..] : string.Empty;

            key = Uri.UnescapeDataString(key.Replace('+', ' '));
            if (string.Equals(key, parameterName, StringComparison.Ordinal))
                return Uri.UnescapeDataString(value.Replace('+', ' '));
        }

        return null;
    }

    public void Dispose() => _refreshLock.Dispose();

    private sealed class PsnTokenResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; init; }

        [JsonPropertyName("expires_in")]
        public long ExpiresIn { get; init; }

        [JsonPropertyName("refresh_token")]
        public string? RefreshToken { get; init; }

        [JsonPropertyName("refresh_token_expires_in")]
        public long? RefreshTokenExpiresIn { get; init; }
    }
}
