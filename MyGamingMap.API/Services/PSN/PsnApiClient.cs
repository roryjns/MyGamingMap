using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyGamingMap.API.Services.PSN.Models;

namespace MyGamingMap.API.Services.PSN;

/// <summary>
/// Low-level HTTP client for PlayStation Network endpoints.
/// Each request obtains a current access token from PsnAuthenticationService.
/// Keep PSN-specific response models inside this integration rather than
/// allowing them to leak into the rest of the application.
/// </summary>
public sealed class PsnApiClient
{
    private const string UniversalSearchPath = "search/v1/universalSearch";
    private const string SocialAccountsDomain = "SocialAllAccounts";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly PsnAuthenticationService _authenticationService;
    private readonly ILogger<PsnApiClient> _logger;

    public PsnApiClient(
        IHttpClientFactory httpClientFactory,
        PsnAuthenticationService authenticationService,
        ILogger<PsnApiClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _authenticationService = authenticationService;
        _logger = logger;
    }

    /// <summary>
    /// Searches PSN for an Online ID and returns only an exact match.
    /// PSN search results can contain suggestions and partial matches, so
    /// consumers must not treat the first result as the requested account.
    ///
    /// The special value "me" resolves to the authenticated account and does
    /// not require a search request.
    /// </summary>
    /// <returns>The matching profile, or null when no exact Online ID is found.</returns>
    public async Task<PsnPlayerProfile?> SearchPlayerAsync(
        string onlineId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(onlineId))
        {
            throw new ArgumentException(
                "A PSN Online ID must be provided.",
                nameof(onlineId));
        }

        var searchTerm = onlineId.Trim();

        if (string.Equals(searchTerm, "me", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogDebug("Using the authenticated PSN account.");
            return new PsnPlayerProfile("me", "me", null);
        }

        var accessToken = await _authenticationService.GetAccessTokenAsync(cancellationToken);
        var client = _httpClientFactory.CreateClient(PsnHttpClientNames.Api);

        using var request = new HttpRequestMessage(HttpMethod.Post, UniversalSearchPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = JsonContent.Create(
            new UniversalSearchRequest(
                searchTerm,
                [new UniversalSearchDomainRequest(SocialAccountsDomain)]),
            options: JsonOptions);

        _logger.LogDebug("Searching PSN for an exact Online ID match.");

        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var retryAfter = GetRetryAfter(response);
            _logger.LogWarning(
                "PSN player search failed with HTTP status {StatusCode}.",
                (int)response.StatusCode);

            throw new PsnApiException(response.StatusCode, retryAfter);
        }

        UniversalSearchResponse? searchResponse;
        try
        {
            await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            searchResponse = await JsonSerializer.DeserializeAsync<UniversalSearchResponse>(
                responseStream,
                JsonOptions,
                cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "The PSN player-search response could not be deserialised.",
                exception);
        }

        if (searchResponse is null)
        {
            throw new InvalidDataException("The PSN player-search response was empty.");
        }

        var socialAccounts = searchResponse.DomainResponses?
            .FirstOrDefault(domain => string.Equals(
                domain.Domain,
                SocialAccountsDomain,
                StringComparison.OrdinalIgnoreCase))?
            .Results;

        var exactMatch = socialAccounts?
            .Select(result => result.SocialMetadata)
            .FirstOrDefault(metadata =>
                metadata is not null &&
                string.Equals(
                    metadata.OnlineId,
                    searchTerm,
                    StringComparison.OrdinalIgnoreCase));

        if (exactMatch is null || string.IsNullOrWhiteSpace(exactMatch.AccountId))
        {
            _logger.LogInformation("No exact PSN Online ID match was found.");
            return null;
        }

        _logger.LogInformation("Resolved an exact PSN Online ID match.");

        return new PsnPlayerProfile(
            exactMatch.AccountId,
            exactMatch.OnlineId!,
            exactMatch.AvatarUrl);
    }

    /// <summary>
    /// Retrieves one page of a player's PS4/PS5 play history. The endpoint is
    /// paginated; callers should follow NextOffset until it is null.
    /// </summary>
    public async Task<PsnPlayedGamesPage> GetPlayedGamesPageAsync(
        string accountId,
        int limit = 200,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            throw new ArgumentException(
                "A PSN account ID must be provided.",
                nameof(accountId));
        }

        if (limit is < 1 or > 200)
        {
            throw new ArgumentOutOfRangeException(
                nameof(limit),
                "The play-history page size must be between 1 and 200.");
        }

        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(offset),
                "The play-history offset cannot be negative.");
        }

        var accessToken = await _authenticationService.GetAccessTokenAsync(cancellationToken);
        var client = _httpClientFactory.CreateClient(PsnHttpClientNames.Api);
        var escapedAccountId = Uri.EscapeDataString(accountId.Trim());
        var requestPath =
            $"gamelist/v2/users/{escapedAccountId}/titles?limit={limit}&offset={offset}";

        using var request = new HttpRequestMessage(HttpMethod.Get, requestPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        _logger.LogDebug(
            "Requesting PSN played-game page at offset {Offset} with limit {Limit}.",
            offset,
            limit);

        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var retryAfter = GetRetryAfter(response);
            _logger.LogWarning(
                "PSN played-game request failed with HTTP status {StatusCode}.",
                (int)response.StatusCode);

            throw new PsnApiException(response.StatusCode, retryAfter);
        }

        PsnPlayedGamesPage? page;
        try
        {
            await using var responseStream =
                await response.Content.ReadAsStreamAsync(cancellationToken);
            page = await JsonSerializer.DeserializeAsync<PsnPlayedGamesPage>(
                responseStream,
                JsonOptions,
                cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "The PSN played-game response could not be deserialised.",
                exception);
        }

        if (page is null)
        {
            throw new InvalidDataException("The PSN played-game response was empty.");
        }

        page.Titles ??= [];

        _logger.LogInformation(
            "Retrieved {ReturnedCount} played games from PSN (offset {Offset}, total {TotalCount}).",
            page.Titles.Count,
            offset,
            page.TotalItemCount);

        return page;
    }

    /// <summary>
    /// Retrieves one page of the authenticated user's trophy-title history.
    /// Follow NextOffset until it is null to retrieve the complete list.
    /// The maximum documented page size for this endpoint is 800.
    /// </summary>
    public async Task<PsnTrophyTitlesPage> GetTrophyTitlesPageAsync(
        string accountId,
        int limit = 800,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            throw new ArgumentException(
                "A PSN account ID must be provided.",
                nameof(accountId));
        }

        if (limit is < 1 or > 800)
        {
            throw new ArgumentOutOfRangeException(
                nameof(limit),
                "The trophy-title page size must be between 1 and 800.");
        }

        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(offset),
                "The trophy-title offset cannot be negative.");
        }

        var accessToken = await _authenticationService.GetAccessTokenAsync(cancellationToken);
        var client = _httpClientFactory.CreateClient(PsnHttpClientNames.Api);
        var escapedAccountId = Uri.EscapeDataString(accountId.Trim());
        var requestPath =
            $"trophy/v1/users/{escapedAccountId}/trophyTitles?limit={limit}&offset={offset}";

        using var request = new HttpRequestMessage(HttpMethod.Get, requestPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        _logger.LogDebug(
            "Requesting PSN trophy-title page at offset {Offset} with limit {Limit}.",
            offset,
            limit);

        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var retryAfter = GetRetryAfter(response);
            _logger.LogWarning(
                "PSN trophy-title request failed with HTTP status {StatusCode}.",
                (int)response.StatusCode);

            throw new PsnApiException(response.StatusCode, retryAfter);
        }

        PsnTrophyTitlesPage? page;
        try
        {
            await using var responseStream =
                await response.Content.ReadAsStreamAsync(cancellationToken);
            page = await JsonSerializer.DeserializeAsync<PsnTrophyTitlesPage>(
                responseStream,
                JsonOptions,
                cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "The PSN trophy-title response could not be deserialised.",
                exception);
        }

        if (page is null)
        {
            throw new InvalidDataException("The PSN trophy-title response was empty.");
        }

        page.TrophyTitles ??= [];

        _logger.LogInformation(
            "Retrieved {ReturnedCount} trophy titles from PSN (offset {Offset}, total {TotalCount}).",
            page.TrophyTitles.Count,
            offset,
            page.TotalItemCount);

        return page;
    }

    /// <summary>
    /// Retrieves trophy-summary data for between one and five PS4/PS5 title IDs.
    /// This endpoint links a played-game title ID (for example CUSA... or PPSA...)
    /// to the title's trophy communication ID and trophy summary.
    ///
    /// Sony limits each request to five title IDs. Callers with more IDs must
    /// split them into batches. This method performs exactly one HTTP request.
    /// </summary>
    public async Task<PsnSpecificTitleTrophiesResponse> GetTrophiesForSpecificTitlesAsync(
        string accountId,
        IEnumerable<string> npTitleIds,
        bool includeNotEarnedTrophyIds = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            throw new ArgumentException(
                "A PSN account ID must be provided.",
                nameof(accountId));
        }

        ArgumentNullException.ThrowIfNull(npTitleIds);

        var titleIds = npTitleIds
            .Select(titleId => titleId?.Trim())
            .Where(titleId => !string.IsNullOrWhiteSpace(titleId))
            .Select(titleId => titleId!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (titleIds.Length is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(
                nameof(npTitleIds),
                "Between one and five distinct PSN title IDs must be supplied per request.");
        }

        var accessToken = await _authenticationService.GetAccessTokenAsync(cancellationToken);
        var client = _httpClientFactory.CreateClient(PsnHttpClientNames.Api);
        var escapedAccountId = Uri.EscapeDataString(accountId.Trim());
        var escapedTitleIds = Uri.EscapeDataString(string.Join(",", titleIds));
        var includeNotEarned = includeNotEarnedTrophyIds ? "true" : "false";
        var requestPath =
            $"trophy/v1/users/{escapedAccountId}/titles/trophyTitles?npTitleIds={escapedTitleIds}&includeNotEarnedTrophyIds={includeNotEarned}";

        using var request = new HttpRequestMessage(HttpMethod.Get, requestPath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        _logger.LogDebug(
            "Requesting PSN trophy details for {TitleCount} title IDs.",
            titleIds.Length);

        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var retryAfter = GetRetryAfter(response);
            _logger.LogWarning(
                "PSN specific-title trophy request failed with HTTP status {StatusCode}.",
                (int)response.StatusCode);

            throw new PsnApiException(response.StatusCode, retryAfter);
        }

        PsnSpecificTitleTrophiesResponse? result;
        try
        {
            await using var responseStream =
                await response.Content.ReadAsStreamAsync(cancellationToken);
            result = await JsonSerializer.DeserializeAsync<PsnSpecificTitleTrophiesResponse>(
                responseStream,
                JsonOptions,
                cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "The PSN specific-title trophy response could not be deserialised.",
                exception);
        }

        if (result is null)
        {
            throw new InvalidDataException(
                "The PSN specific-title trophy response was empty.");
        }

        result.Titles ??= [];
        foreach (var title in result.Titles)
        {
            title.TrophyTitles ??= [];
        }

        _logger.LogInformation(
            "Retrieved trophy summaries for {ReturnedTitleCount} of {RequestedTitleCount} requested PSN titles.",
            result.Titles.Count,
            titleIds.Length);

        return result;
    }

    /// <summary>
    /// Retrieves the authenticated account's own profile using a supplied
    /// temporary access token. This is used when validating a replacement
    /// NPSSO before the new credentials are persisted.
    /// </summary>
    public async Task<PsnPlayerProfile> GetAuthenticatedProfileAsync(
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new ArgumentException("An access token must be provided.", nameof(accessToken));
        }

        var client = _httpClientFactory.CreateClient(PsnHttpClientNames.LegacyProfile);
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "me/profile2?fields=onlineId,accountId");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "PSN authenticated-profile validation failed with HTTP status {StatusCode}.",
                (int)response.StatusCode);
            throw new PsnApiException(response.StatusCode, GetRetryAfter(response));
        }

        LegacyProfileResponse? profileResponse;
        try
        {
            await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            profileResponse = await JsonSerializer.DeserializeAsync<LegacyProfileResponse>(
                responseStream,
                JsonOptions,
                cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                "The PSN authenticated-profile response could not be deserialised.",
                exception);
        }

        var profile = profileResponse?.Profile;
        if (profile is null || string.IsNullOrWhiteSpace(profile.OnlineId))
        {
            throw new InvalidDataException(
                "The PSN authenticated-profile response did not contain an Online ID.");
        }

        return new PsnPlayerProfile(
            profile.AccountId ?? "me",
            profile.OnlineId,
            null);
    }

    private static TimeSpan? GetRetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta)
        {
            return delta;
        }

        if (retryAfter?.Date is { } date)
        {
            var remaining = date - DateTimeOffset.UtcNow;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        return null;
    }

    private sealed record UniversalSearchRequest(
        [property: JsonPropertyName("searchTerm")] string SearchTerm,
        [property: JsonPropertyName("domainRequests")] IReadOnlyList<UniversalSearchDomainRequest> DomainRequests);

    private sealed record UniversalSearchDomainRequest(
        [property: JsonPropertyName("domain")] string Domain);

    private sealed class UniversalSearchResponse
    {
        [JsonPropertyName("domainResponses")]
        public List<UniversalSearchDomainResponse>? DomainResponses { get; init; }
    }

    private sealed class UniversalSearchDomainResponse
    {
        [JsonPropertyName("domain")]
        public string? Domain { get; init; }

        [JsonPropertyName("results")]
        public List<UniversalSearchResult>? Results { get; init; }
    }

    private sealed class UniversalSearchResult
    {
        [JsonPropertyName("socialMetadata")]
        public SocialMetadata? SocialMetadata { get; init; }
    }

    private sealed class SocialMetadata
    {
        [JsonPropertyName("accountId")]
        public string? AccountId { get; init; }

        [JsonPropertyName("onlineId")]
        public string? OnlineId { get; init; }

        [JsonPropertyName("avatarUrl")]
        public string? AvatarUrl { get; init; }
    }

    private sealed class LegacyProfileResponse
    {
        [JsonPropertyName("profile")]
        public LegacyProfile? Profile { get; init; }
    }

    private sealed class LegacyProfile
    {
        [JsonPropertyName("accountId")]
        public string? AccountId { get; init; }

        [JsonPropertyName("onlineId")]
        public string? OnlineId { get; init; }
    }
}
