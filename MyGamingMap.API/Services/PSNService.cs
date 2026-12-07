using System.Diagnostics;
using System.Net;
using MyGamingMap.API.Exceptions;
using MyGamingMap.API.Models.DTOs;
using MyGamingMap.API.Services.PSN;
using MyGamingMap.API.Services.PSN.Models;
using Microsoft.Extensions.Options;

namespace MyGamingMap.API.Services;

/// <summary>
/// Preserves the result contract consumed by PlayerService while the PSN
/// implementation now runs entirely in-process through the C# PSN services.
/// </summary>
public class PlayerGamesResult
{
    public bool? Auth { get; set; }
    public bool Found { get; set; }
    public string? Username { get; set; }
    public List<PlayerGame> Games { get; set; } = [];
}

// Retained for compatibility with any callers that used the former CLI result.
public class RefreshNpssoResult
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
}

/// <summary>
/// Application-facing PSN facade. It coordinates player discovery, raw data
/// retrieval and game processing, returning the same DTO contract used by the
/// existing IGDB and analytics pipeline.
/// </summary>
public sealed class PSNService
{
    private readonly PsnApiClient _apiClient;
    private readonly PsnPlayerDataService _playerDataService;
    private readonly PsnGameProcessor _gameProcessor;
    private readonly PsnAuthenticationService _authenticationService;
    private readonly PsnOptions _options;
    private readonly ILogger<PSNService> _logger;

    public PSNService(
        PsnApiClient apiClient,
        PsnPlayerDataService playerDataService,
        PsnGameProcessor gameProcessor,
        PsnAuthenticationService authenticationService,
        IOptions<PsnOptions> options,
        ILogger<PSNService> logger)
    {
        _apiClient = apiClient;
        _playerDataService = playerDataService;
        _gameProcessor = gameProcessor;
        _authenticationService = authenticationService;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Retrieves and processes a player's PSN history. The signature is kept
    /// compatible with the previous service so PlayerService does not need to
    /// change as part of this migration.
    /// </summary>
    public async Task<PlayerGamesResult> GetPlayerGames(
        string username,
        bool useCache = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(username))
        {
            return new PlayerGamesResult
            {
                Found = false,
                Games = []
            };
        }

        if (useCache)
        {
            _logger.LogWarning(
                "The legacy Node debug cache is not used by the C# PSN service; retrieving live player data instead.");
        }

        PsnPlayerProfile? profile = null;
        try
        {
            var stopwatch = Stopwatch.StartNew();
            profile = await _apiClient.SearchPlayerAsync(username, cancellationToken);
            stopwatch.Stop();
            _logger.LogInformation(
                "PSN player lookup completed in {ElapsedMilliseconds} ms.",
                stopwatch.ElapsedMilliseconds);

            if (profile is null)
            {
                return new PlayerGamesResult
                {
                    Found = false,
                    Games = []
                };
            }

            stopwatch.Restart();
            var playedGames = await _playerDataService.GetAllPlayedGamesAsync(
                profile.AccountId,
                cancellationToken: cancellationToken);
            stopwatch.Stop();
            _logger.LogInformation(
                "PSN play-history retrieval completed in {ElapsedMilliseconds} ms.",
                stopwatch.ElapsedMilliseconds);

            stopwatch.Restart();
            var trophyTitles = await _playerDataService.GetAllTrophyTitlesAsync(
                profile.AccountId,
                cancellationToken: cancellationToken);
            stopwatch.Stop();
            _logger.LogInformation(
                "PSN trophy-title retrieval completed in {ElapsedMilliseconds} ms.",
                stopwatch.ElapsedMilliseconds);

            stopwatch.Restart();
            var processingContext = _gameProcessor.Prepare(playedGames, trophyTitles);
            _logger.LogInformation(
                "PSN first-pass processing: {RawPlayed} played records, {EligiblePlayed} eligible played games, " +
                "{RawTrophies} trophy titles, {EligibleTrophies} eligible trophy titles, " +
                "{Matched} first-pass matches, {Unmatched} unmatched played games, " +
                "{LookupIds} distinct title IDs requiring a trophy lookup.",
                processingContext.RawPlayedGameCount,
                processingContext.EligiblePlayedGameCount,
                processingContext.RawTrophyTitleCount,
                processingContext.EligibleTrophyTitleCount,
                processingContext.FirstPassMatchedGameCount,
                processingContext.UnmatchedPlayedGameCount,
                processingContext.TitleIdsToLookup.Count);

            var specificTitleTrophies = await _playerDataService.GetTrophiesForTitleIdsAsync(
                profile.AccountId,
                processingContext.TitleIdsToLookup,
                cancellationToken);

            var games = _gameProcessor.Complete(processingContext, specificTitleTrophies);
            stopwatch.Stop();
            _logger.LogInformation(
                "PSN game processing completed in {ElapsedMilliseconds} ms: {GameCount} final games, " +
                "{SpecificTrophyCount} additional trophy summaries.",
                stopwatch.ElapsedMilliseconds,
                games.Count,
                specificTitleTrophies.Count);

            return new PlayerGamesResult
            {
                // Auth remains nullable to preserve the prior success payload shape.
                Auth = null,
                Found = true,
                Username = profile.OnlineId,
                Games = games.ToList()
            };
        }
        catch (PsnAuthenticationException exception)
        {
            _logger.LogWarning(
                exception,
                "PSN authentication failed while retrieving player data.");

            return new PlayerGamesResult
            {
                Auth = false,
                Found = false,
                Games = []
            };
        }
        catch (PsnApiException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
        {
            _logger.LogWarning(
                exception,
                "PSN rejected the access token while retrieving player data.");

            return new PlayerGamesResult
            {
                Auth = false,
                Found = false,
                Games = []
            };
        }
        catch (PsnApiException exception) when (exception.StatusCode == HttpStatusCode.TooManyRequests)
        {
            _logger.LogWarning(
                "PSN rate-limited player data retrieval. Retry-After: {RetryAfter}.",
                exception.RetryAfter);
            throw new RateLimitExceededException();
        }
        catch (PsnApiException exception) when (exception.StatusCode == HttpStatusCode.Forbidden)
        {
            // The previous Node service treated a profile whose games were
            // hidden as a found profile with an empty game collection.
            _logger.LogInformation(
                "PSN did not permit access to the requested player's game history.");

            return new PlayerGamesResult
            {
                Found = true,
                Username = profile?.OnlineId ?? username,
                Games = []
            };
        }
    }

    /// <summary>
    /// Validates a replacement NPSSO against the configured application-owner
    /// account, then atomically replaces the encrypted OAuth/NPSSO cache.
    /// The currently working credentials remain untouched if validation fails.
    /// </summary>
    public async Task UpdateNPSSO(
        string npsso,
        CancellationToken cancellationToken = default)
    {
        var candidate = npsso?.Trim();
        if (string.IsNullOrWhiteSpace(candidate) || candidate.Length != 64)
        {
            throw new InvalidNpssoException();
        }

        if (string.IsNullOrWhiteSpace(_options.ExpectedOnlineId))
        {
            throw new InvalidOperationException(
                "Psn:ExpectedOnlineId must be configured before NPSSO updates are enabled.");
        }

        try
        {
            // Exchange the submitted value, but do not persist it yet.
            var candidateTokens = await _authenticationService.AuthenticateWithNpssoAsync(
                candidate,
                cancellationToken);

            // Verify the candidate token actually belongs to the expected account.
            var profile = await _apiClient.GetAuthenticatedProfileAsync(
                candidateTokens.AccessToken,
                cancellationToken);

            if (!string.Equals(
                    profile.OnlineId,
                    _options.ExpectedOnlineId.Trim(),
                    StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning(
                    "A submitted NPSSO authenticated as a different PSN account and was rejected.");
                throw new InvalidNpssoException();
            }

            // Only after successful identity validation do we replace the
            // encrypted cache, including both rotated OAuth tokens and NPSSO.
            await _authenticationService.PersistCredentialsAsync(
                candidateTokens,
                cancellationToken);

            _logger.LogInformation(
                "PSN NPSSO credentials were successfully updated for the configured account.");
        }
        catch (PsnAuthenticationException exception)
        {
            _logger.LogWarning(
                exception,
                "The submitted NPSSO could not be exchanged for valid PSN credentials.");
            throw new InvalidNpssoException();
        }
        catch (PsnApiException exception) when (exception.StatusCode == HttpStatusCode.TooManyRequests)
        {
            _logger.LogWarning(
                "PSN rate-limited NPSSO validation. Retry-After: {RetryAfter}.",
                exception.RetryAfter);
            throw new RateLimitExceededException();
        }
        catch (PsnApiException exception) when (
            exception.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _logger.LogWarning(
                exception,
                "The submitted NPSSO could not retrieve the authenticated PSN profile.");
            throw new InvalidNpssoException();
        }
    }
}
