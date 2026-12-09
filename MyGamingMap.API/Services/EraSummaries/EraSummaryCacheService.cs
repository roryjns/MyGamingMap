using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyGamingMap.API.Data;
using MyGamingMap.API.Models.DTOs;
using MyGamingMap.API.Models.Entities;

namespace MyGamingMap.API.Services.EraSummaries;

public sealed record EraSummaryCacheLookup(
    IReadOnlyList<EraSummaryUpdate>? CachedResults = null,
    Guid? JobId = null,
    bool ShouldEnqueue = false);

/// <summary>
/// Persists generated era text and coordinates generation claims across API
/// instances. The unique map hash ensures only one worker owns a given map
/// configuration at a time.
/// </summary>
public sealed class EraSummaryCacheService(
    MyGamingMapContext db,
    ILogger<EraSummaryCacheService> logger)
{
    private static readonly TimeSpan StaleJobTimeout = TimeSpan.FromMinutes(20);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private readonly MyGamingMapContext _db = db;
    private readonly ILogger<EraSummaryCacheService> _logger = logger;

    public async Task<EraSummaryCacheLookup> GetOrStartAsync(
        string mapHash,
        IReadOnlyList<DateTime> eraStarts,
        bool allowGeneration,
        CancellationToken ct = default)
    {
        var staleBefore = DateTimeOffset.UtcNow - StaleJobTimeout;

        // The loop handles races where another request inserts or reclaims the
        // unique map-hash row between our read and conditional write.
        for (var attempt = 0; attempt < 8; attempt++)
        {
            ct.ThrowIfCancellationRequested();

            var entry = await _db.EraSummaryCacheEntries
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.MapHash == mapHash, ct);

            if (entry is null)
            {
                if (!allowGeneration)
                    return new EraSummaryCacheLookup();

                var jobId = Guid.NewGuid();
                var now = DateTimeOffset.UtcNow;
                var inserted = await _db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO era_summary_cache
                        (map_hash, job_id, status, results_json, created_at, updated_at)
                    VALUES
                        ({mapHash}, {jobId}, {"pending"}, NULL, {now}, {now})
                    ON CONFLICT (map_hash) DO NOTHING
                    """,
                    ct);

                if (inserted == 1)
                    return new EraSummaryCacheLookup(JobId: jobId, ShouldEnqueue: true);

                continue;
            }

            if (string.Equals(entry.Status, "completed", StringComparison.Ordinal))
            {
                var cached = TryDeserialize(entry.ResultsJson);
                if (cached is not null && MatchesEras(cached, eraStarts))
                    return new EraSummaryCacheLookup(CachedResults: cached);

                _logger.LogWarning(
                    "Cached era summaries for map {MapHash} were missing or incomplete; invalidating the entry",
                    mapHash);

                if (!allowGeneration)
                    return new EraSummaryCacheLookup();

                await _db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE era_summary_cache
                    SET status = {"failed"}, results_json = NULL, updated_at = {DateTimeOffset.UtcNow}
                    WHERE map_hash = {mapHash} AND job_id = {entry.JobId} AND status = {"completed"}
                    """,
                    ct);
                continue;
            }

            if ((entry.Status is "pending" or "processing") && entry.UpdatedAt >= staleBefore)
                return new EraSummaryCacheLookup(JobId: entry.JobId);

            if (!allowGeneration)
                return new EraSummaryCacheLookup();

            // Failed jobs and stale jobs can be reclaimed. The conditional
            // update is atomic, so only one concurrent request gets to enqueue.
            var replacementJobId = Guid.NewGuid();
            var claimedAt = DateTimeOffset.UtcNow;
            var claimed = await _db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE era_summary_cache
                SET job_id = {replacementJobId},
                    status = {"pending"},
                    results_json = NULL,
                    created_at = {claimedAt},
                    updated_at = {claimedAt}
                WHERE map_hash = {mapHash}
                  AND job_id = {entry.JobId}
                  AND (
                      status = {"failed"}
                      OR (status IN ({"pending"}, {"processing"}) AND updated_at < {staleBefore})
                  )
                """,
                ct);

            if (claimed == 1)
                return new EraSummaryCacheLookup(JobId: replacementJobId, ShouldEnqueue: true);
        }

        throw new InvalidOperationException(
            $"Could not obtain an era-summary cache entry for map {mapHash} after repeated concurrent updates.");
    }

    public async Task<bool> TryMarkProcessingAsync(
        string mapHash,
        Guid jobId,
        CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var updated = await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE era_summary_cache
            SET status = {"processing"}, updated_at = {now}
            WHERE map_hash = {mapHash} AND job_id = {jobId} AND status = {"pending"}
            """,
            ct);

        return updated == 1;
    }

    public async Task<bool> MarkCompletedAsync(
        string mapHash,
        Guid jobId,
        IReadOnlyList<EraSummaryUpdate> results,
        CancellationToken ct = default)
    {
        var json = JsonSerializer.Serialize(results, JsonOptions);
        var now = DateTimeOffset.UtcNow;
        var updated = await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE era_summary_cache
            SET status = {"completed"},
                results_json = CAST({json} AS jsonb),
                updated_at = {now}
            WHERE map_hash = {mapHash} AND job_id = {jobId} AND status = {"processing"}
            """,
            ct);

        return updated == 1;
    }

    public async Task MarkFailedAsync(
        string mapHash,
        Guid jobId,
        CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE era_summary_cache
            SET status = {"failed"}, results_json = NULL, updated_at = {now}
            WHERE map_hash = {mapHash} AND job_id = {jobId} AND status <> {"completed"}
            """,
            ct);
    }

    public async Task<EraSummaryJobResponse?> GetJobAsync(
        Guid jobId,
        CancellationToken ct = default)
    {
        var entry = await _db.EraSummaryCacheEntries
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.JobId == jobId, ct);

        if (entry is null)
            return null;

        if ((entry.Status is "pending" or "processing") &&
            entry.UpdatedAt < DateTimeOffset.UtcNow - StaleJobTimeout)
        {
            await MarkFailedAsync(entry.MapHash, entry.JobId, ct);
            return new EraSummaryJobResponse { Status = "failed" };
        }

        IReadOnlyList<EraSummaryUpdate>? results = null;
        if (entry.Status == "completed")
        {
            results = TryDeserialize(entry.ResultsJson);
            if (results is null)
                return new EraSummaryJobResponse { Status = "failed" };
        }

        return new EraSummaryJobResponse
        {
            Status = entry.Status,
            Results = results,
        };
    }

    private static List<EraSummaryUpdate>? TryDeserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<List<EraSummaryUpdate>>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool MatchesEras(
        IReadOnlyList<EraSummaryUpdate> results,
        IReadOnlyList<DateTime> eraStarts)
    {
        if (results.Count != eraStarts.Count)
            return false;

        var expected = eraStarts
            .Select(start => (start.Year, start.Month))
            .ToHashSet();
        var actual = results
            .Select(result => (result.Start.Year, result.Start.Month))
            .ToHashSet();

        return expected.Count == eraStarts.Count &&
               actual.Count == results.Count &&
               expected.SetEquals(actual);
    }
}
