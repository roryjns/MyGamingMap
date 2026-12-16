using Microsoft.EntityFrameworkCore;
using MyGamingMap.API.Data;
using MyGamingMap.API.Models.DTOs;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using Polly.RateLimit;
using MyGamingMap.API.Exceptions;

namespace MyGamingMap.API.Services;

public class PlayerService(PSNService psnService, IGDBService igdbService, MapService mapService, MyGamingMapContext dbContext)
{
    private const int RescrapeTargetSuccessfulProfiles = 5000;
    private const int MaxRescrapeInputUsernames = 6000;
    private const int MaxTransientAttempts = 3;
    private const int RescrapeSchemaVersion = 2;
    private const string RescrapeInputFileName = "psn_top_6000.json";
    private const string RescrapeResultsFileName = "psn_rescrape_results.jsonl";

    private static readonly JsonSerializerOptions RescrapeJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly PSNService psnService = psnService;
    private readonly IGDBService igdbService = igdbService;
    private readonly MapService mapService = mapService;

    public async Task<Analytics?> GetAnalytics(string username, CancellationToken ct = default)
    {
        var totalStopwatch = Stopwatch.StartNew();
        var playerData = await PreparePlayerDataAsync(username, ct);

        // Tier-list and Hall of Fame calculations are independent of map
        // construction, so calculate them alongside it.
        var tierListTask = Task.Run(
            () => TierListService.CalculateTierList(
                playerData.EnrichedGames,
                playerData.DistinctGames),
            ct);

        var hallOfFameTask = Task.Run(
            () => HallOfFameService.CalculateHallOfFame(
                playerData.EnrichedGames,
                playerData.DistinctGames),
            ct);

        var stopwatch = Stopwatch.StartNew();
        var map = await mapService.BuildMapAsync(
            playerData.EnrichedGames,
            playerData.DistinctGames,
            ct);
        stopwatch.Stop();
        Console.WriteLine($"MapService.BuildMap: {stopwatch.ElapsedMilliseconds} ms");

        stopwatch.Restart();
        var tierList = await tierListTask;
        stopwatch.Stop();
        Console.WriteLine($"TierList wait: {stopwatch.ElapsedMilliseconds} ms");

        stopwatch.Restart();
        var hallOfFame = await hallOfFameTask;
        stopwatch.Stop();
        Console.WriteLine($"HallOfFame calculation: {stopwatch.ElapsedMilliseconds} ms");

        var analytics = new Analytics
        {
            Username = playerData.Username,
            Map = map,
            HallOfFame = hallOfFame,
            TierList = tierList,
        };

        totalStopwatch.Stop();
        Console.WriteLine($"Total GetAnalytics execution: {totalStopwatch.ElapsedMilliseconds} ms");
        return analytics;
    }

    public async Task<Map> GetMapAsync(string username, CancellationToken ct = default)
    {
        var playerData = await PreparePlayerDataAsync(username, ct);

        var stopwatch = Stopwatch.StartNew();
        var map = await mapService.BuildMapAsync(
            playerData.EnrichedGames,
            playerData.DistinctGames,
            ct);
        stopwatch.Stop();
        Console.WriteLine($"Total GetMap execution: {stopwatch.ElapsedMilliseconds} ms");

        return map;
    }

    /// <summary>
    /// Retrieves the player's PSN games, enriches them with IGDB data, and
    /// creates the concept-level collection shared by the analytics features.
    /// Keep this pipeline in one place so /analytics and /map apply identical
    /// validation and enrichment rules.
    /// </summary>
    private async Task<PreparedPlayerData> PreparePlayerDataAsync(string username, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var stopwatch = Stopwatch.StartNew();
        var playerResult = await psnService.GetPlayerGames(username, cancellationToken: ct);
        stopwatch.Stop();
        Console.WriteLine($"PSNService.GetPlayerGames: {stopwatch.ElapsedMilliseconds} ms");

        // Do not continue into enrichment after the PSN subprocess has been
        // stopped or the request has been cancelled.
        ct.ThrowIfCancellationRequested();
        ThrowIfPSNFailed(playerResult);

        if (playerResult.Games.Count == 0)
            throw new NoGamesFoundException();

        stopwatch.Restart();
        var enrichedGames = await igdbService.GetEnrichedGames(playerResult.Games, ct);
        stopwatch.Stop();
        Console.WriteLine($"IGDBService.GetEnrichedGames: {stopwatch.ElapsedMilliseconds} ms");

        // The IGDB SDK cannot abort an already-started query, but queued
        // requests, retry waits and all following database work observe ct.
        ct.ThrowIfCancellationRequested();

        stopwatch.Restart();
        var distinctGames = EnrichedGameHelper.MergeByConceptId(enrichedGames);
        stopwatch.Stop();
        Console.WriteLine($"EnrichedGameHelper.MergeByConceptId: {stopwatch.ElapsedMilliseconds} ms");

        return new PreparedPlayerData(
            playerResult.Username,
            enrichedGames,
            distinctGames);
    }

    private sealed record PreparedPlayerData(
        string? Username,
        List<EnrichedPlayerGame> EnrichedGames,
        List<EnrichedPlayerGame> DistinctGames);

    /// <summary>
    /// Populates IGDB using the 6,000 usernames collected from PSNProfiles.
    /// The run ends after 5,000 profiles have been fetched and processed
    /// successfully, leaving room for up to 1,000 unavailable/failed accounts.
    /// The JSONL file is the source of truth for resumability: every terminal
    /// result is written before moving on to the next input index.
    /// </summary>
    public async Task BenchmarkTest(CancellationToken ct = default)
    {
        var inputFile = ResolveRescrapeInputFile();
        var usernamesJson = await File.ReadAllTextAsync(inputFile, ct);
        var usernames = JsonSerializer.Deserialize<List<string>>(usernamesJson)
            ?? throw new InvalidDataException($"Could not deserialize usernames from '{inputFile}'.");

        if (usernames.Count == 0)
            throw new InvalidDataException($"The rescrape input '{inputFile}' contains no usernames.");

        if (usernames.Count > MaxRescrapeInputUsernames)
            throw new InvalidDataException(
                $"The rescrape input contains {usernames.Count:N0} usernames; expected no more than " +
                $"{MaxRescrapeInputUsernames:N0}. Use the 6,000-user PSNProfiles list.");

        var resultsFile = Path.Combine(
            Path.GetDirectoryName(inputFile)!,
            RescrapeResultsFileName);

        var existingResults = await LoadExistingRescrapeResultsAsync(resultsFile, usernames, ct);
        var completedIndexes = existingResults
            .Where(pair => IsTerminalResult(pair.Value.Status))
            .Select(pair => pair.Key)
            .ToHashSet();
        var successfulProfiles = existingResults.Values.Count(result => result.Status == "success");

        Console.WriteLine($"Rescrape input: {inputFile}");
        Console.WriteLine($"Results: {resultsFile}");
        Console.WriteLine(
            $"Loaded {completedIndexes.Count} completed usernames and {successfulProfiles}/{RescrapeTargetSuccessfulProfiles} successful profiles.");

        if (successfulProfiles >= RescrapeTargetSuccessfulProfiles)
        {
            Console.WriteLine("The 5,000-profile target has already been reached; no additional users were processed.");
            return;
        }

        for (var inputIndex = 0;
             inputIndex < usernames.Count && successfulProfiles < RescrapeTargetSuccessfulProfiles;
             inputIndex++)
        {
            ct.ThrowIfCancellationRequested();

            if (completedIndexes.Contains(inputIndex))
                continue;

            var username = usernames[inputIndex]?.Trim();
            if (string.IsNullOrWhiteSpace(username))
            {
                var invalidRecord = CreateResult(
                    inputIndex,
                    string.Empty,
                    null,
                    "invalid_username",
                    new PsnRescrapeMetrics(0, 0, 0, "invalid_username"),
                    null,
                    0,
                    "invalid_username",
                    null);
                await AppendRescrapeResultAsync(resultsFile, invalidRecord, ct);
                completedIndexes.Add(inputIndex);
                continue;
            }

            Console.WriteLine(
                $"[{inputIndex + 1}/{usernames.Count}] Fetching {username} " +
                $"({successfulProfiles}/{RescrapeTargetSuccessfulProfiles} successful profiles)...");

            var totalStopwatch = Stopwatch.StartNew();
            var (playerResult, psnError, psnAttempts, psnElapsedMs) =
                await FetchPlayerGamesWithRetriesAsync(username, ct);

            if (psnError is not null)
            {
                var isTransient = IsTransient(psnError);
                var failureRecord = CreateResult(
                    inputIndex,
                    username,
                    null,
                    isTransient ? "psn_transient_error" : "psn_error",
                    new PsnRescrapeMetrics(psnAttempts, psnElapsedMs, 0, isTransient ? "transient_error" : "request_error"),
                    null,
                    totalStopwatch.Elapsed.TotalMilliseconds,
                    isTransient ? "transient_error" : "request_error",
                    psnError);

                await AppendRescrapeResultAsync(resultsFile, failureRecord, ct);
                completedIndexes.Add(inputIndex);
                Console.WriteLine($"  PSN fetch failed after {psnAttempts} attempt(s): {psnError.GetType().Name}");
                continue;
            }

            var player = playerResult
                ?? throw new InvalidOperationException("PSN returned neither a player result nor an exception.");

            // Authentication failure is global to the configured PSN credentials,
            // not a property of this username. Record it for diagnostics but do not
            // mark the input index complete or spend one of the 1,000 failure slots.
            if (player.Auth == false)
            {
                var authRecord = CreateResult(
                    inputIndex,
                    username,
                    player.Username,
                    "authentication_error",
                    new PsnRescrapeMetrics(psnAttempts, psnElapsedMs, 0, "authentication_failed"),
                    null,
                    totalStopwatch.Elapsed.TotalMilliseconds,
                    "authentication_failed",
                    null);
                await AppendRescrapeResultAsync(resultsFile, authRecord, ct);

                throw new PSNAuthenticationFailed();
            }

            if (!player.Found)
            {
                var reason = player.FailureReason ?? "not_found";
                var notFoundRecord = CreateResult(
                    inputIndex,
                    username,
                    player.Username,
                    "not_found",
                    new PsnRescrapeMetrics(psnAttempts, psnElapsedMs, 0, reason),
                    null,
                    totalStopwatch.Elapsed.TotalMilliseconds,
                    reason,
                    null);
                await AppendRescrapeResultAsync(resultsFile, notFoundRecord, ct);
                completedIndexes.Add(inputIndex);
                Console.WriteLine("  Profile not found; moving to the next username.");
                continue;
            }

            if (player.Games.Count == 0)
            {
                var reason = player.FailureReason ?? "no_usable_games";
                var status = reason == "private_or_restricted"
                    ? "private_or_restricted"
                    : "no_usable_games";
                var noGamesRecord = CreateResult(
                    inputIndex,
                    username,
                    player.Username,
                    status,
                    new PsnRescrapeMetrics(psnAttempts, psnElapsedMs, 0, reason),
                    null,
                    totalStopwatch.Elapsed.TotalMilliseconds,
                    reason,
                    null);
                await AppendRescrapeResultAsync(resultsFile, noGamesRecord, ct);
                completedIndexes.Add(inputIndex);
                Console.WriteLine($"  No retrievable games ({reason}); moving to the next username.");
                continue;
            }

            var (igdbResult, igdbError, igdbAttempts, igdbElapsedMs) =
                await GetIGDBBenchmarkWithRetriesAsync(player.Games, ct);

            if (igdbError is not null)
            {
                var isTransient = IsTransient(igdbError);
                var igdbErrorRecord = CreateResult(
                    inputIndex,
                    username,
                    player.Username,
                    isTransient ? "igdb_transient_error" : "igdb_error",
                    new PsnRescrapeMetrics(psnAttempts, psnElapsedMs, player.Games.Count, null),
                    new IGDBRescrapeMetrics(igdbAttempts, igdbElapsedMs, null, null, null, null, null, null),
                    totalStopwatch.Elapsed.TotalMilliseconds,
                    isTransient ? "transient_error" : "igdb_processing_error",
                    igdbError);
                await AppendRescrapeResultAsync(resultsFile, igdbErrorRecord, ct);
                completedIndexes.Add(inputIndex);
                Console.WriteLine($"  IGDB processing failed after {igdbAttempts} attempt(s): {igdbError.GetType().Name}");
                continue;
            }

            var benchmarkResult = igdbResult
                ?? throw new InvalidOperationException("IGDB returned neither a benchmark result nor an exception.");

            if (benchmarkResult.ProfileGames <= 0)
            {
                var emptyIgdbRecord = CreateResult(
                    inputIndex,
                    username,
                    player.Username,
                    "igdb_empty_result",
                    new PsnRescrapeMetrics(psnAttempts, psnElapsedMs, player.Games.Count, null),
                    ToIGDBMetrics(benchmarkResult, igdbAttempts, igdbElapsedMs),
                    totalStopwatch.Elapsed.TotalMilliseconds,
                    "igdb_returned_zero_profile_games",
                    null);
                await AppendRescrapeResultAsync(resultsFile, emptyIgdbRecord, ct);
                completedIndexes.Add(inputIndex);
                Console.WriteLine("  IGDB returned zero profile games; not counted toward the success target.");
                continue;
            }

            // A profile is successful when its PSN games were retrieved and the
            // IGDB benchmark completed. Individual unmatched games remain in the
            // result and do not invalidate the profile.
            var successRecord = CreateResult(
                inputIndex,
                username,
                player.Username,
                "success",
                new PsnRescrapeMetrics(psnAttempts, psnElapsedMs, player.Games.Count, null),
                ToIGDBMetrics(benchmarkResult, igdbAttempts, igdbElapsedMs),
                totalStopwatch.Elapsed.TotalMilliseconds,
                null,
                null);
            await AppendRescrapeResultAsync(resultsFile, successRecord, ct);
            completedIndexes.Add(inputIndex);
            successfulProfiles++;

            Console.WriteLine(
                $"  Success: {benchmarkResult.ProfileGames:N0} PSN games, " +
                $"{benchmarkResult.UnmatchedGames:N0} unmatched in IGDB " +
                $"({successfulProfiles}/{RescrapeTargetSuccessfulProfiles}).");
        }

        ct.ThrowIfCancellationRequested();

        if (successfulProfiles >= RescrapeTargetSuccessfulProfiles)
        {
            Console.WriteLine($"Rescrape complete: {successfulProfiles} successful profiles.");
        }
        else
        {
            Console.WriteLine(
                $"Rescrape input exhausted: {successfulProfiles}/{RescrapeTargetSuccessfulProfiles} successful profiles " +
                $"from {usernames.Count} usernames. See {resultsFile} for per-account outcomes.");
        }
    }

    public async Task UpdateNPSSO(string npsso, CancellationToken ct = default)
    {
        await psnService.UpdateNPSSO(npsso, ct);
    }

    private async Task<(PlayerGamesResult? Player, Exception? Error, int Attempts, double ElapsedMs)>
        FetchPlayerGamesWithRetriesAsync(string username, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        for (var attempt = 1; attempt <= MaxTransientAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var result = await psnService.GetPlayerGames(username, cancellationToken: ct);
                return (result, null, attempt, stopwatch.Elapsed.TotalMilliseconds);
            }
            catch (Exception exception) when (IsTransient(exception) && !ct.IsCancellationRequested)
            {
                ClearTrackedChangesAfterFailure("PSN retrieval", exception);

                if (attempt == MaxTransientAttempts)
                    return (null, exception, attempt, stopwatch.Elapsed.TotalMilliseconds);

                var delay = GetRetryDelay(exception, attempt);
                Console.WriteLine(
                    $"  Transient PSN error ({exception.GetType().Name}); retrying in {delay.TotalSeconds:0.#}s " +
                    $"(attempt {attempt + 1}/{MaxTransientAttempts}).");
                await Task.Delay(delay, ct);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                ClearTrackedChangesAfterFailure("PSN retrieval", exception);
                return (null, exception, attempt, stopwatch.Elapsed.TotalMilliseconds);
            }
        }

        throw new InvalidOperationException("PSN retry loop exited unexpectedly.");
    }

    private async Task<(IGDBBenchmarkResult? Result, Exception? Error, int Attempts, double ElapsedMs)>
        GetIGDBBenchmarkWithRetriesAsync(List<PlayerGame> games, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        for (var attempt = 1; attempt <= MaxTransientAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                var result = await igdbService.GetIGDBGamesBenchmark(games, ct);
                return (result, null, attempt, stopwatch.Elapsed.TotalMilliseconds);
            }
            catch (Exception exception) when (IsTransient(exception) && !ct.IsCancellationRequested)
            {
                ClearTrackedChangesAfterFailure("IGDB processing", exception);

                if (attempt == MaxTransientAttempts)
                    return (null, exception, attempt, stopwatch.Elapsed.TotalMilliseconds);

                var delay = GetRetryDelay(exception, attempt);
                Console.WriteLine(
                    $"  Transient IGDB error ({exception.GetType().Name}); retrying in {delay.TotalSeconds:0.#}s " +
                    $"(attempt {attempt + 1}/{MaxTransientAttempts}).");
                await Task.Delay(delay, ct);
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                ClearTrackedChangesAfterFailure("IGDB processing", exception);
                return (null, exception, attempt, stopwatch.Elapsed.TotalMilliseconds);
            }
        }

        throw new InvalidOperationException("IGDB retry loop exited unexpectedly.");
    }

    // BenchmarkTest processes thousands of accounts inside one HTTP request scope,
    // so the same DbContext is reused across profiles. A failed SaveChanges leaves
    // Added/Modified entries tracked; without clearing them, the next profile's
    // SaveChanges retries those stale writes and can fail repeatedly.
    private void ClearTrackedChangesAfterFailure(string stage, Exception exception)
    {
        var pendingCount = dbContext.ChangeTracker.Entries()
            .Count(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

        if (pendingCount > 0)
        {
            Console.WriteLine(
                $"Clearing {pendingCount} pending EF Core changes after {stage} failed " +
                $"({exception.GetType().Name}). Previously committed database writes are preserved.");
        }

        dbContext.ChangeTracker.Clear();
    }

    private static bool IsTransient(Exception exception) => exception is
        RateLimitExceededException or
        RateLimitRejectedException or
        HttpRequestException or
        TimeoutException or
        OperationCanceledException or
        IOException or
        InvalidDataException or
        JsonException;

    private static TimeSpan GetRetryDelay(Exception exception, int attempt)
    {
        if (exception is RateLimitExceededException { RetryAfter: { } retryAfter } && retryAfter > TimeSpan.Zero)
            return retryAfter;

        if (exception is RateLimitRejectedException igdbRateLimit && igdbRateLimit.RetryAfter > TimeSpan.Zero)
            return igdbRateLimit.RetryAfter;

        return TimeSpan.FromSeconds(5 * Math.Pow(2, attempt - 1));
    }

    private static RescrapeResultRecord CreateResult(
        int inputIndex,
        string inputUsername,
        string? canonicalUsername,
        string status,
        PsnRescrapeMetrics psn,
        IGDBRescrapeMetrics? igdb,
        double totalElapsedMs,
        string? failureReason,
        Exception? error)
    {
        return new RescrapeResultRecord(
            RescrapeSchemaVersion,
            inputIndex,
            inputUsername,
            canonicalUsername,
            DateTimeOffset.UtcNow,
            status,
            psn,
            igdb,
            totalElapsedMs,
            failureReason,
            error?.GetType().Name,
            error is null ? null : error.Message[..Math.Min(500, error.Message.Length)]);
    }

    private static IGDBRescrapeMetrics ToIGDBMetrics(
        IGDBBenchmarkResult result,
        int attempts,
        double elapsedMs)
    {
        return new IGDBRescrapeMetrics(
            attempts,
            elapsedMs,
            result.ProfileGames,
            result.DatabaseHits,
            result.NameLookups,
            result.ConceptIdLookups,
            result.UnmatchedGames,
            result.ProcessingTime.TotalMilliseconds);
    }

    private static async Task AppendRescrapeResultAsync(
        string path,
        RescrapeResultRecord result,
        CancellationToken ct)
    {
        var line = JsonSerializer.Serialize(result, RescrapeJsonOptions) + Environment.NewLine;
        await File.AppendAllTextAsync(path, line, ct);
    }

    private static async Task<Dictionary<int, (string InputUsername, string Status)>> LoadExistingRescrapeResultsAsync(
        string path,
        IReadOnlyList<string> usernames,
        CancellationToken ct)
    {
        var records = new Dictionary<int, (string InputUsername, string Status)>();
        if (!File.Exists(path))
            return records;

        var contents = await File.ReadAllTextAsync(path, ct);

        // Every line written by this runner ends in a newline. If the process was
        // interrupted during the final append, discard only that incomplete tail
        // before resuming so the next JSON object starts on a clean line.
        if (contents.Length > 0 && !contents.EndsWith('\n'))
        {
            var lastNewLine = contents.LastIndexOf('\n');
            contents = lastNewLine >= 0 ? contents[..(lastNewLine + 1)] : string.Empty;
            await File.WriteAllTextAsync(path, contents, ct);
            Console.WriteLine("Removed an incomplete final JSONL record before resuming.");
        }

        var lineNumber = 0;
        foreach (var line in contents.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            lineNumber++;

            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;

                if (!root.TryGetProperty("schemaVersion", out var schemaElement) ||
                    schemaElement.GetInt32() != RescrapeSchemaVersion ||
                    !root.TryGetProperty("inputIndex", out var indexElement) ||
                    !root.TryGetProperty("inputUsername", out var usernameElement) ||
                    !root.TryGetProperty("status", out var statusElement))
                {
                    Console.WriteLine($"Warning: ignoring unsupported rescrape result line {lineNumber}.");
                    continue;
                }

                var inputIndex = indexElement.GetInt32();
                var inputUsername = usernameElement.GetString() ?? string.Empty;
                var status = statusElement.GetString() ?? string.Empty;

                if (inputIndex < 0 || inputIndex >= usernames.Count)
                    throw new InvalidDataException(
                        $"Rescrape result line {lineNumber} refers to input index {inputIndex}, " +
                        $"but the current input contains {usernames.Count} usernames.");

                if (!string.Equals(
                        inputUsername,
                        usernames[inputIndex]?.Trim() ?? string.Empty,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        $"The username at input index {inputIndex} no longer matches the existing results file. " +
                        $"Delete or archive '{path}' before starting a different 6,000-user scrape.");
                }

                // The last record for an index wins. This is relevant only for a
                // fatal authentication record, which is deliberately non-terminal.
                records[inputIndex] = (inputUsername, status);
            }
            catch (JsonException)
            {
                Console.WriteLine($"Warning: ignoring malformed rescrape result line {lineNumber}.");
            }
            catch (InvalidOperationException)
            {
                Console.WriteLine($"Warning: ignoring malformed rescrape result line {lineNumber}.");
            }
            catch (FormatException)
            {
                Console.WriteLine($"Warning: ignoring malformed rescrape result line {lineNumber}.");
            }
        }

        return records;
    }

    private static bool IsTerminalResult(string status) => status is
        "success" or
        "not_found" or
        "private_or_restricted" or
        "no_usable_games" or
        "invalid_username";

    private static string ResolveRescrapeInputFile()
    {
        var searchRoots = new[]
        {
            Directory.GetCurrentDirectory(),
            AppContext.BaseDirectory
        };

        foreach (var root in searchRoots)
        {
            var current = new DirectoryInfo(root);
            while (current is not null)
            {
                var candidates = new[]
                {
                    Path.Combine(current.FullName, "Scraping", RescrapeInputFileName),
                    Path.Combine(current.FullName, "MyGamingMap.API", "Scraping", RescrapeInputFileName)
                };

                foreach (var candidate in candidates)
                {
                    if (File.Exists(candidate))
                        return candidate;
                }

                current = current.Parent;
            }
        }

        throw new FileNotFoundException(
            $"Could not find '{RescrapeInputFileName}'. Expected it under the API project's Scraping folder.");
    }

    private sealed record PsnRescrapeMetrics(
        int Attempts,
        double ElapsedMs,
        int GameCount,
        string? FailureReason);

    private sealed record IGDBRescrapeMetrics(
        int Attempts,
        double ElapsedMs,
        int? ProfileGames,
        int? DatabaseHits,
        int? NameLookups,
        int? ConceptIdLookups,
        int? UnmatchedGames,
        double? ProcessingMs);

    private sealed record RescrapeResultRecord(
        int SchemaVersion,
        int InputIndex,
        string InputUsername,
        string? CanonicalUsername,
        DateTimeOffset TimestampUtc,
        string Status,
        PsnRescrapeMetrics Psn,
        IGDBRescrapeMetrics? Igdb,
        double TotalElapsedMs,
        string? FailureReason,
        string? ErrorType,
        string? ErrorMessage);

    private static void ThrowIfPSNFailed(PlayerGamesResult playerResult)
    {
        if (playerResult.Found) return;

        if (playerResult.Auth == false)
            throw new PSNAuthenticationFailed();

        throw new PlayerNotFoundException();
    }
}
