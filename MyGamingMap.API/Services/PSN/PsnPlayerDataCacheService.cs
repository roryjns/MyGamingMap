using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using MyGamingMap.API.Data;
using MyGamingMap.API.Models.DTOs;
using MyGamingMap.API.Models.Entities;
using MyGamingMap.API.Services.PSN.Models;

namespace MyGamingMap.API.Services.PSN;

/// <summary>
/// Retrieves the two raw PSN history datasets and persists only datasets that
/// exceed their endpoint page size. Cached datasets are refreshed from the
/// newest page until the first record that is structurally identical after
/// serialising the complete typed PSN response model.
/// </summary>
public sealed class PsnPlayerDataCacheService
{
    private const int PlayedGamesPageSize = 200;
    private const int TrophyTitlesInitialPageSize = 800;
    private const int TrophyTitlesIncrementalPageSize = 200;
    private const int TrophyTitlesCacheThreshold = 800;
    private const int ProcessedGamesCacheVersion = 1;

    private static readonly JsonSerializerOptions s_jsonOptions =
        new(JsonSerializerDefaults.Web);

    // This is a per-account synchronisation lock, not a request limit. It
    // prevents concurrent analytics requests from overwriting each other's
    // cache updates while allowing different accounts to sync concurrently.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> s_accountLocks =
        new(StringComparer.Ordinal);

    private readonly MyGamingMapContext _db;
    private readonly PsnPlayerDataService _playerDataService;
    private readonly ILogger<PsnPlayerDataCacheService> _logger;

    public PsnPlayerDataCacheService(
        MyGamingMapContext db,
        PsnPlayerDataService playerDataService,
        ILogger<PsnPlayerDataCacheService> logger)
    {
        _db = db;
        _playerDataService = playerDataService;
        _logger = logger;
    }

    public async Task<PsnPlayerDataCacheResult> GetPlayerDataAsync(
        string accountId,
        string onlineId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId))
            throw new ArgumentException("A PSN account ID must be provided.", nameof(accountId));

        if (string.IsNullOrWhiteSpace(onlineId))
            throw new ArgumentException("A PSN Online ID must be provided.", nameof(onlineId));

        var totalStopwatch = Stopwatch.StartNew();
        var lockStopwatch = Stopwatch.StartNew();
        var accountLock = s_accountLocks.GetOrAdd(accountId, static _ => new SemaphoreSlim(1, 1));
        await accountLock.WaitAsync(cancellationToken);
        lockStopwatch.Stop();

        try
        {
            // Fetch only the small cache metadata here. Selecting the entity itself
            // would also transfer both large raw JSONB columns, even on a processed
            // cache hit where neither dataset needs to be loaded.
            var cacheReadStopwatch = Stopwatch.StartNew();
            var cacheMetadataTask = MeasureAsync(
                _db.PsnPlayerDataCacheEntries
                    .AsNoTracking()
                    .Where(entry => entry.AccountId == accountId)
                    .Select(entry => new CacheMetadata
                    {
                        OnlineId = entry.OnlineId,
                        HasProcessedGames = entry.ProcessedGamesJson != null &&
                            entry.ProcessedGamesVersion == ProcessedGamesCacheVersion,
                        HasCachedTrophyTitles = entry.TrophyTitlesJson != null,
                        PlayedGamesHeadJson = entry.PlayedGamesHeadJson,
                        TrophyTitlesHeadJson = entry.TrophyTitlesHeadJson,
                        PlayedGamesTotalCount = entry.PlayedGamesTotalCount,
                        TrophyTitlesTotalCount = entry.TrophyTitlesTotalCount,
                        DataRevision = entry.DataRevision
                    })
                    .SingleOrDefaultAsync(cancellationToken),
                cacheReadStopwatch);

            // Keep the endpoint calls concurrent and measure their latency separately.
            var firstPageStopwatch = Stopwatch.StartNew();
            var playedFirstPageStopwatch = Stopwatch.StartNew();
            var trophyFirstPageStopwatch = Stopwatch.StartNew();

            var playedPageTask = MeasureAsync(
                _playerDataService.GetPlayedGamesPageAsync(
                    accountId,
                    pageSize: PlayedGamesPageSize,
                    offset: 0,
                    cancellationToken: cancellationToken),
                playedFirstPageStopwatch);

            // The trophy first-page size depends on whether we already have a
            // cached trophy dataset. Read only the lightweight metadata while
            // the play-history request is in flight, then start the trophy call.
            // Existing caches use 200; profiles without a trophy cache retain
            // the 800-record initial page.
            CacheMetadata? cacheMetadata;
            try
            {
                cacheMetadata = await cacheMetadataTask;
            }
            catch
            {
                // Observe the concurrently running play-history task before
                // propagating a metadata-read failure.
                try { await playedPageTask; }
                catch { /* Preserve the original metadata exception. */ }
                throw;
            }

            var trophyFirstPageSize = cacheMetadata?.HasCachedTrophyTitles == true
                ? TrophyTitlesIncrementalPageSize
                : TrophyTitlesInitialPageSize;

            var trophyPageTask = MeasureAsync(
                _playerDataService.GetTrophyTitlesPageAsync(
                    accountId,
                    pageSize: trophyFirstPageSize,
                    offset: 0,
                    cancellationToken: cancellationToken),
                trophyFirstPageStopwatch);

            var firstPagesTask = MeasureAsync(
                Task.WhenAll(playedPageTask, trophyPageTask),
                firstPageStopwatch);

            await firstPagesTask;

            var playedPage = await playedPageTask;
            var trophyPage = await trophyPageTask;

            _logger.LogInformation(
                "PSN trophy-title first-page request for {OnlineId}: limit {PageLimit} ({FetchMode}).",
                onlineId,
                trophyFirstPageSize,
                cacheMetadata?.HasCachedTrophyTitles == true ? "incremental cache check" : "initial/full retrieval");

            var playedHeadJson = SerializeHead(playedPage.Titles);
            var trophyHeadJson = SerializeHead(trophyPage.TrophyTitles);

            // Compare the complete newest record, including nested fields and
            // extension data. A change in TotalItemCount alone must not force a
            // full-history download: incremental synchronisation is deliberately
            // bounded by the first completely unchanged entry.
            var playedHeadMatches = cacheMetadata is not null && HeadRecordMatches(
                cacheMetadata.PlayedGamesHeadJson,
                playedHeadJson);
            var trophyHeadMatches = cacheMetadata is not null && HeadRecordMatches(
                cacheMetadata.TrophyTitlesHeadJson,
                trophyHeadJson);
            var playedCountMatches = cacheMetadata is not null &&
                cacheMetadata.PlayedGamesTotalCount == playedPage.TotalItemCount;
            var trophyCountMatches = cacheMetadata is not null &&
                cacheMetadata.TrophyTitlesTotalCount == trophyPage.TotalItemCount;
            var playedSnapshotMatches = cacheMetadata is not null && playedHeadMatches;
            var trophySnapshotMatches = cacheMetadata is not null && trophyHeadMatches;
            var snapshotsMatch = playedSnapshotMatches && trophySnapshotMatches;

            if (cacheMetadata is not null && !playedCountMatches && playedHeadMatches)
            {
                _logger.LogInformation(
                    "PSN play-history total count changed from {PreviousCount} to {CurrentCount}, but the newest record is unchanged; continuing with the incremental cache strategy.",
                    cacheMetadata.PlayedGamesTotalCount,
                    playedPage.TotalItemCount);
            }

            if (cacheMetadata is not null && !trophyCountMatches && trophyHeadMatches)
            {
                _logger.LogInformation(
                    "PSN trophy-title total count changed from {PreviousCount} to {CurrentCount}, but the newest record is unchanged; continuing with the incremental cache strategy.",
                    cacheMetadata.TrophyTitlesTotalCount,
                    trophyPage.TotalItemCount);
            }

            Stopwatch? processedCacheReadStopwatch = null;
            if (cacheMetadata?.HasProcessedGames == true && snapshotsMatch)
            {
                processedCacheReadStopwatch = Stopwatch.StartNew();
                try
                {
                    // Fetch the processed JSON only after the small snapshots match.
                    // The raw play/trophy JSONB columns are never read on this path.
                    var processedGamesJson = await _db.PsnPlayerDataCacheEntries
                        .AsNoTracking()
                        .Where(entry => entry.AccountId == accountId &&
                                        entry.DataRevision == cacheMetadata.DataRevision &&
                                        entry.ProcessedGamesVersion == ProcessedGamesCacheVersion)
                        .Select(entry => entry.ProcessedGamesJson)
                        .SingleOrDefaultAsync(cancellationToken);

                    var processedGames = processedGamesJson is null
                        ? null
                        : JsonSerializer.Deserialize<List<PlayerGame>>(processedGamesJson, s_jsonOptions);

                    if (processedGames is not null &&
                        (!playedCountMatches || !trophyCountMatches ||
                         !string.Equals(cacheMetadata.OnlineId, onlineId, StringComparison.Ordinal)))
                    {
                        // Count changes are informational, not a reason to discard
                        // the processed cache. Refresh the lightweight metadata only,
                        // without changing DataRevision or invalidating processed games.
                        try
                        {
                            var metadataUpdatedRows = await _db.PsnPlayerDataCacheEntries
                                .Where(entry => entry.AccountId == accountId &&
                                                entry.DataRevision == cacheMetadata.DataRevision)
                                .ExecuteUpdateAsync(setters => setters
                                    .SetProperty(entry => entry.OnlineId, onlineId)
                                    .SetProperty(entry => entry.PlayedGamesTotalCount, playedPage.TotalItemCount)
                                    .SetProperty(entry => entry.TrophyTitlesTotalCount, trophyPage.TotalItemCount)
                                    .SetProperty(entry => entry.UpdatedAt, DateTimeOffset.UtcNow),
                                    cancellationToken);

                            if (metadataUpdatedRows == 0)
                            {
                                _logger.LogWarning(
                                    "PSN cache metadata for {OnlineId} changed concurrently; skipping the processed-cache hit and rebuilding against the latest revision.",
                                    onlineId);
                                processedGames = null;
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            throw;
                        }
                        catch (Exception exception)
                        {
                            // Updating the observed count is optional. The snapshot
                            // and processed data are still valid for this request.
                            _logger.LogWarning(
                                exception,
                                "Could not refresh PSN cache count metadata for {OnlineId}; retaining the processed-cache result.",
                                onlineId);
                        }
                    }

                    processedCacheReadStopwatch.Stop();
                    if (processedGames is not null)
                    {
                        totalStopwatch.Stop();
                        _logger.LogInformation(
                            "PSN processed-game cache hit for {OnlineId}: {GameCount} games; skipped raw history loading, " +
                            "specific-title trophy requests and game processing.",
                            onlineId,
                            processedGames.Count);

                        LogCacheTimings(
                            onlineId,
                            lockStopwatch,
                            cacheReadStopwatch,
                            firstPageStopwatch,
                            playedFirstPageStopwatch,
                            trophyFirstPageStopwatch,
                            processedCacheReadStopwatch,
                            dataSyncStopwatch: null,
                            rawCacheReadStopwatch: null,
                            databaseWriteStopwatch: null,
                            totalStopwatch: totalStopwatch);

                        return new PsnPlayerDataCacheResult(
                            PlayedGames: [],
                            TrophyTitles: [],
                            CachedProcessedGames: processedGames,
                            DataRevision: cacheMetadata.DataRevision,
                            CanCacheProcessedGames: true);
                    }
                }
                catch (JsonException exception)
                {
                    processedCacheReadStopwatch.Stop();
                    _logger.LogWarning(
                        exception,
                        "Cached processed PSN games for account {AccountId} could not be read; rebuilding them from raw PSN data.",
                        accountId);
                }
                catch
                {
                    processedCacheReadStopwatch.Stop();
                    throw;
                }
            }

            // Only fetch the raw JSONB columns after the processed-cache check
            // fails. The projection excludes ProcessedGamesJson to avoid moving
            // both large cache representations when rebuilding is necessary.
            var rawCacheReadStopwatch = Stopwatch.StartNew();
            var rawCache = cacheMetadata is null
                ? null
                : await _db.PsnPlayerDataCacheEntries
                    .AsNoTracking()
                    .Where(entry => entry.AccountId == accountId &&
                                    entry.DataRevision == cacheMetadata!.DataRevision)
                    .Select(entry => new RawCacheData
                    {
                        PlayedGamesJson = entry.PlayedGamesJson,
                        TrophyTitlesJson = entry.TrophyTitlesJson
                    })
                    .SingleOrDefaultAsync(cancellationToken);
            rawCacheReadStopwatch.Stop();

            // Start timing before invoking these methods: their async bodies perform
            // deserialisation and incremental comparison synchronously until their
            // first incomplete await (and often complete synchronously on a cache hit).
            var dataSyncStopwatch = Stopwatch.StartNew();
            var playedGamesTask = GetPlayedGamesAsync(
                accountId,
                rawCache?.PlayedGamesJson,
                playedPage,
                cancellationToken);

            var trophyTitlesTask = GetTrophyTitlesAsync(
                accountId,
                rawCache?.TrophyTitlesJson,
                trophyPage,
                trophyFirstPageSize,
                cancellationToken);

            await Task.WhenAll(playedGamesTask, trophyTitlesTask);
            dataSyncStopwatch.Stop();

            var playedGames = await playedGamesTask;
            var trophyTitles = await trophyTitlesTask;

            var sourceChanged = cacheMetadata is not null &&
                (!snapshotsMatch || playedGames.ShouldUpdateCache || trophyTitles.ShouldUpdateCache);
            var rawCacheChanged = playedGames.ShouldUpdateCache || trophyTitles.ShouldUpdateCache;
            var cacheExists = cacheMetadata is not null;
            var dataRevision = cacheMetadata?.DataRevision ?? 0;
            var databaseWriteStopwatch = Stopwatch.StartNew();

            if (cacheMetadata is null)
            {
                // Preserve the existing thresholds: create a raw cache row only
                // when at least one endpoint dataset is large enough to cache.
                if (rawCacheChanged)
                {
                    var now = DateTimeOffset.UtcNow;
                    var newEntry = new PsnPlayerDataCacheEntry
                    {
                        AccountId = accountId,
                        OnlineId = onlineId,
                        PlayedGamesJson = playedGames.CacheJson,
                        TrophyTitlesJson = trophyTitles.CacheJson,
                        PlayedGamesHeadJson = playedHeadJson,
                        TrophyTitlesHeadJson = trophyHeadJson,
                        PlayedGamesTotalCount = playedPage.TotalItemCount,
                        TrophyTitlesTotalCount = trophyPage.TotalItemCount,
                        DataRevision = 1,
                        CreatedAt = now,
                        UpdatedAt = now
                    };

                    _db.PsnPlayerDataCacheEntries.Add(newEntry);
                    await _db.SaveChangesAsync(cancellationToken);
                    cacheExists = true;
                    dataRevision = 1;
                }
            }
            else
            {
                var onlineIdChanged = !string.Equals(
                    cacheMetadata.OnlineId,
                    onlineId,
                    StringComparison.Ordinal);
                var metadataChanged = sourceChanged || rawCacheChanged || onlineIdChanged ||
                    !playedSnapshotMatches || !trophySnapshotMatches ||
                    !playedCountMatches || !trophyCountMatches;

                if (metadataChanged)
                {
                    var now = DateTimeOffset.UtcNow;
                    var expectedRevision = cacheMetadata.DataRevision;

                    var updatedRows = await _db.PsnPlayerDataCacheEntries
                        .Where(entry => entry.AccountId == accountId && entry.DataRevision == expectedRevision)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(entry => entry.OnlineId, onlineId)
                            .SetProperty(entry => entry.PlayedGamesHeadJson, playedHeadJson)
                            .SetProperty(entry => entry.TrophyTitlesHeadJson, trophyHeadJson)
                            .SetProperty(entry => entry.PlayedGamesTotalCount, playedPage.TotalItemCount)
                            .SetProperty(entry => entry.TrophyTitlesTotalCount, trophyPage.TotalItemCount)
                            .SetProperty(
                                entry => entry.PlayedGamesJson,
                                entry => playedGames.ShouldUpdateCache ? playedGames.CacheJson : entry.PlayedGamesJson)
                            .SetProperty(
                                entry => entry.TrophyTitlesJson,
                                entry => trophyTitles.ShouldUpdateCache ? trophyTitles.CacheJson : entry.TrophyTitlesJson)
                            .SetProperty(
                                entry => entry.ProcessedGamesJson,
                                entry => sourceChanged ? (string?)null : entry.ProcessedGamesJson)
                            .SetProperty(
                                entry => entry.ProcessedGamesVersion,
                                entry => sourceChanged ? 0 : entry.ProcessedGamesVersion)
                            .SetProperty(
                                entry => entry.DataRevision,
                                entry => sourceChanged ? entry.DataRevision + 1 : entry.DataRevision)
                            .SetProperty(entry => entry.UpdatedAt, now),
                            cancellationToken);

                    if (updatedRows == 0)
                    {
                        _logger.LogWarning(
                            "PSN raw cache for {OnlineId} changed concurrently; this request will not overwrite the newer cache revision.",
                            onlineId);
                    }
                    else if (sourceChanged)
                    {
                        dataRevision++;
                    }
                }
            }

            databaseWriteStopwatch.Stop();
            totalStopwatch.Stop();

            LogCacheTimings(
                onlineId,
                lockStopwatch,
                cacheReadStopwatch,
                firstPageStopwatch,
                playedFirstPageStopwatch,
                trophyFirstPageStopwatch,
                processedCacheReadStopwatch,
                dataSyncStopwatch,
                rawCacheReadStopwatch,
                databaseWriteStopwatch,
                totalStopwatch);

            _logger.LogInformation(
                "PSN data cache for {OnlineId}: play history {PlayedCacheState} ({PlayedCount} records); " +
                "trophy titles {TrophyCacheState} ({TrophyCount} records).",
                onlineId,
                playedGames.CacheJson is not null || rawCache?.PlayedGamesJson is not null ? "cached" : "not cached",
                playedGames.Items.Count,
                trophyTitles.CacheJson is not null || rawCache?.TrophyTitlesJson is not null ? "cached" : "not cached",
                trophyTitles.Items.Count);

            return new PsnPlayerDataCacheResult(
                PlayedGames: playedGames.Items,
                TrophyTitles: trophyTitles.Items,
                CachedProcessedGames: null,
                DataRevision: dataRevision,
                CanCacheProcessedGames: cacheExists);
        }
        finally
        {
            accountLock.Release();
        }
    }

    /// <summary>
    /// Stores merged games only if the source-cache revision still matches the
    /// revision used to build them. This prevents a slower request from saving
    /// stale processed data after another request has synchronised newer PSN data.
    /// </summary>
    public async Task SaveProcessedGamesAsync(
        string accountId,
        long dataRevision,
        bool canCacheProcessedGames,
        IReadOnlyList<PlayerGame> games,
        CancellationToken cancellationToken = default)
    {
        if (!canCacheProcessedGames)
            return;

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var processedGamesJson = JsonSerializer.Serialize(games, s_jsonOptions);
            var now = DateTimeOffset.UtcNow;

            var updatedRows = await _db.PsnPlayerDataCacheEntries
                .Where(entry => entry.AccountId == accountId && entry.DataRevision == dataRevision)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(entry => entry.ProcessedGamesJson, processedGamesJson)
                    .SetProperty(entry => entry.ProcessedGamesVersion, ProcessedGamesCacheVersion)
                    .SetProperty(entry => entry.UpdatedAt, now),
                    cancellationToken);

            stopwatch.Stop();
            if (updatedRows == 0)
            {
                _logger.LogDebug(
                    "Skipped saving processed PSN games for account {AccountId}: the raw cache revision changed during processing ({ElapsedMs} ms).",
                    accountId,
                    stopwatch.ElapsedMilliseconds);
                return;
            }

            _logger.LogInformation(
                "Saved processed PSN games for account {AccountId}: {GameCount} games at cache revision {DataRevision} ({ElapsedMs} ms).",
                accountId,
                games.Count,
                dataRevision,
                stopwatch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            // A processed-cache write is an optimisation. If it fails, preserve
            // the successfully built result and rebuild the cache next time.
            _logger.LogWarning(
                exception,
                "Could not save processed PSN games for account {AccountId} ({ElapsedMs} ms); the next request will rebuild them.",
                accountId,
                stopwatch.ElapsedMilliseconds);
        }
    }

    private async Task<DatasetResult<PsnPlayedGame>> GetPlayedGamesAsync(
        string accountId,
        string? cachedJson,
        PsnPlayedGamesPage firstPage,
        CancellationToken cancellationToken)
    {
        var cacheWasCorrupt = false;

        if (cachedJson is not null)
        {
            try
            {
                var cachedGames = JsonSerializer.Deserialize<List<PsnPlayedGame>>(
                    cachedJson,
                    s_jsonOptions) ?? [];

                var update = await UpdateIncrementallyAsync(
                    "play history",
                    cachedGames,
                    firstPage,
                    (offset, token) => _playerDataService.GetPlayedGamesPageAsync(
                        accountId, PlayedGamesPageSize, offset, token),
                    page => page.Titles,
                    page => page.NextOffset,
                    game => NormaliseKey(game.TitleId),
                    cancellationToken);

                return new DatasetResult<PsnPlayedGame>(
                    update.Items,
                    update.Changed ? SerializeItems(update.Items) : cachedJson,
                    update.Changed);
            }
            catch (JsonException exception)
            {
                cacheWasCorrupt = true;
                _logger.LogWarning(
                    exception,
                    "Cached PSN play history for account {AccountId} could not be read; rebuilding it from PSN.",
                    accountId);
            }
        }


        var allGames = await _playerDataService.GetAllPlayedGamesAsync(
            accountId,
            pageSize: PlayedGamesPageSize,
            cancellationToken: cancellationToken,
            firstPage: firstPage);

        var shouldCache = allGames.Count > PlayedGamesPageSize || cachedJson is not null;
        if (shouldCache)
        {
            _logger.LogInformation(
                "Caching PSN play history for account {AccountId}: {GameCount} records exceeds the {Threshold}-record threshold.",
                accountId,
                allGames.Count,
                PlayedGamesPageSize);
        }

        return new DatasetResult<PsnPlayedGame>(
            allGames,
            shouldCache ? SerializeItems(allGames) : null,
            shouldCache || cacheWasCorrupt);
    }

    private async Task<DatasetResult<PsnTrophyTitle>> GetTrophyTitlesAsync(
        string accountId,
        string? cachedJson,
        PsnTrophyTitlesPage firstPage,
        int firstPageSize,
        CancellationToken cancellationToken)
    {
        var cacheWasCorrupt = false;

        if (cachedJson is not null)
        {
            try
            {
                var cachedTitles = JsonSerializer.Deserialize<List<PsnTrophyTitle>>(
                    cachedJson,
                    s_jsonOptions) ?? [];

                var update = await UpdateIncrementallyAsync(
                    "trophy history",
                    cachedTitles,
                    firstPage,
                    (offset, token) => _playerDataService.GetTrophyTitlesPageAsync(
                        accountId, TrophyTitlesIncrementalPageSize, offset, token),
                    page => page.TrophyTitles,
                    page => page.NextOffset,
                    title => GetTrophyTitleKey(title),
                    cancellationToken);

                return new DatasetResult<PsnTrophyTitle>(
                    update.Items,
                    update.Changed ? SerializeItems(update.Items) : cachedJson,
                    update.Changed);
            }
            catch (JsonException exception)
            {
                cacheWasCorrupt = true;
                _logger.LogWarning(
                    exception,
                    "Cached PSN trophy history for account {AccountId} could not be read; rebuilding it from PSN.",
                    accountId);
            }
        }


        var allTitles = await _playerDataService.GetAllTrophyTitlesAsync(
            accountId,
            pageSize: cachedJson is not null
                ? TrophyTitlesIncrementalPageSize
                : firstPageSize,
            cancellationToken: cancellationToken,
            firstPage: firstPage);

        var shouldCache = allTitles.Count > TrophyTitlesCacheThreshold || cachedJson is not null;
        if (shouldCache)
        {
            _logger.LogInformation(
                "Caching PSN trophy history for account {AccountId}: {TitleCount} records exceeds the {Threshold}-record threshold.",
                accountId,
                allTitles.Count,
                TrophyTitlesCacheThreshold);
        }

        return new DatasetResult<PsnTrophyTitle>(
            allTitles,
            shouldCache ? SerializeItems(allTitles) : null,
            shouldCache || cacheWasCorrupt);
    }

    private async Task<IncrementalUpdate<T>> UpdateIncrementallyAsync<T, TPage>(
        string datasetName,
        IReadOnlyList<T> cachedItems,
        TPage firstPage,
        Func<int, CancellationToken, Task<TPage>> fetchPageAsync,
        Func<TPage, IReadOnlyList<T>> getItems,
        Func<TPage, int?> getNextOffset,
        Func<T, string?> getKey,
        CancellationToken cancellationToken)
    {
        // Keep the original typed records separate from updates collected in
        // this run. Indexing them by key is cheap; serialise only records that
        // actually need a full-field comparison. In particular, do not build
        // JSON nodes for every cached record when the first page often stops
        // at its first unchanged entry.
        var originalItemsByKey = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        var originalUnkeyedItems = new List<T>();

        foreach (var item in cachedItems)
        {
            var key = getKey(item);

            if (key is null)
                originalUnkeyedItems.Add(item);
            else
                originalItemsByKey.TryAdd(key, item);
        }

        var updatedItems = new List<T>();
        var updatedIndexes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var updatedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var requestedOffsets = new HashSet<int> { 0 };
        var currentOffset = 0;
        var pageNumber = 0;
        var newCount = 0;
        var updatedCount = 0;
        var stoppedAtUnchangedEntry = false;
        TPage page = firstPage;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pageNumber++;

            var pageItems = getItems(page);

            foreach (var item in pageItems)
            {
                var key = getKey(item);

                var isUnchanged = key is not null
                    ? !updatedKeys.Contains(key) &&
                      originalItemsByKey.TryGetValue(key, out var existingItem) &&
                      AreStructurallyEqual(existingItem, item)
                    : originalUnkeyedItems.Any(existingItem =>
                        AreStructurallyEqual(existingItem, item));

                if (isUnchanged)
                {
                    stoppedAtUnchangedEntry = true;
                    break;
                }

                if (key is null)
                {
                    // There is no stable PSN identifier with which to update this
                    // record. Preserve it, but warn because it cannot be deduplicated
                    // if Sony changes it on a later request.
                    _logger.LogWarning(
                        "PSN returned a {DatasetName} entry without a stable identifier; retaining it in the cached dataset.",
                        datasetName);
                    updatedItems.Add(item);
                    continue;
                }

                if (updatedIndexes.TryGetValue(key, out var existingIndex))
                {
                    updatedItems[existingIndex] = item;
                }
                else
                {
                    updatedIndexes.Add(key, updatedItems.Count);
                    updatedItems.Add(item);
                    updatedKeys.Add(key);

                    if (originalItemsByKey.ContainsKey(key))
                        updatedCount++;
                    else
                        newCount++;
                }
            }

            if (stoppedAtUnchangedEntry)
                break;

            var nextOffset = getNextOffset(page);
            if (nextOffset is not int offset)
                break;

            if (offset <= currentOffset || !requestedOffsets.Add(offset))
            {
                throw new InvalidDataException(
                    $"PSN returned an invalid {datasetName} nextOffset ({offset}) after offset {currentOffset}.");
            }

            if (pageItems.Count == 0)
            {
                throw new InvalidDataException(
                    $"PSN returned an empty {datasetName} page with another page advertised at offset {offset}.");
            }

            currentOffset = offset;
            page = await fetchPageAsync(offset, cancellationToken);
        }

        var mergedItems = new List<T>(updatedItems.Count + cachedItems.Count);
        mergedItems.AddRange(updatedItems);

        foreach (var cachedItem in cachedItems)
        {
            var key = getKey(cachedItem);
            if (key is null || !updatedKeys.Contains(key))
                mergedItems.Add(cachedItem);
        }

        _logger.LogInformation(
            "PSN incremental {DatasetName} sync: {PageCount} page(s), {NewCount} new, {UpdatedCount} updated; stopped at unchanged entry: {StoppedEarly}.",
            datasetName,
            pageNumber,
            newCount,
            updatedCount,
            stoppedAtUnchangedEntry);

        return new IncrementalUpdate<T>(
            mergedItems,
            Changed: updatedItems.Count > 0,
            NewCount: newCount,
            UpdatedCount: updatedCount,
            PagesFetched: pageNumber,
            StoppedAtUnchangedEntry: stoppedAtUnchangedEntry);
    }

    private static string SerializeHead<T>(IReadOnlyList<T> items) =>
        items.Count == 0 ? "null" : JsonSerializer.Serialize(items[0], s_jsonOptions);

    private static bool HeadRecordMatches(string? storedHeadJson, string currentHeadJson)
    {
        if (storedHeadJson is null)
            return false;

        try
        {
            return JsonNode.DeepEquals(
                JsonNode.Parse(storedHeadJson),
                JsonNode.Parse(currentHeadJson));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string? NormaliseKey(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    private static string? GetTrophyTitleKey(PsnTrophyTitle title) =>
        NormaliseKey(title.NpCommunicationId);

    private static bool AreStructurallyEqual<T>(T left, T right)
    {
        var leftNode = JsonSerializer.SerializeToNode(left, s_jsonOptions);
        var rightNode = JsonSerializer.SerializeToNode(right, s_jsonOptions);
        return JsonNode.DeepEquals(leftNode, rightNode);
    }

    private static async Task<T> MeasureAsync<T>(Task<T> task, Stopwatch stopwatch)
    {
        try
        {
            return await task;
        }
        finally
        {
            stopwatch.Stop();
        }
    }

    private static async Task MeasureAsync(Task task, Stopwatch stopwatch)
    {
        try
        {
            await task;
        }
        finally
        {
            stopwatch.Stop();
        }
    }

    private static string SerializeItems<T>(IReadOnlyList<T> values) =>
        JsonSerializer.Serialize(values, s_jsonOptions);

    private void LogCacheTimings(
        string onlineId,
        Stopwatch lockStopwatch,
        Stopwatch cacheReadStopwatch,
        Stopwatch firstPageStopwatch,
        Stopwatch playedFirstPageStopwatch,
        Stopwatch trophyFirstPageStopwatch,
        Stopwatch? processedCacheReadStopwatch,
        Stopwatch? dataSyncStopwatch,
        Stopwatch? rawCacheReadStopwatch,
        Stopwatch? databaseWriteStopwatch,
        Stopwatch totalStopwatch)
    {
        _logger.LogInformation(
            "PSN cache timings for {OnlineId}: account lock {LockWaitMs} ms; cache metadata read {CacheReadMs} ms; " +
            "first-page requests {FirstPageMs} ms (play history {PlayedFirstPageMs} ms; trophy titles {TrophyFirstPageMs} ms); " +
            "processed cache read/deserialisation {ProcessedCacheReadMs} ms; raw cache row read {RawCacheReadMs} ms; " +
            "cached data deserialisation/sync {DataSyncMs} ms; database write {DatabaseWriteMs} ms; total {TotalMs} ms.",
            onlineId,
            lockStopwatch.ElapsedMilliseconds,
            cacheReadStopwatch.ElapsedMilliseconds,
            firstPageStopwatch.ElapsedMilliseconds,
            playedFirstPageStopwatch.ElapsedMilliseconds,
            trophyFirstPageStopwatch.ElapsedMilliseconds,
            processedCacheReadStopwatch?.ElapsedMilliseconds ?? 0,
            rawCacheReadStopwatch?.ElapsedMilliseconds ?? 0,
            dataSyncStopwatch?.ElapsedMilliseconds ?? 0,
            databaseWriteStopwatch?.ElapsedMilliseconds ?? 0,
            totalStopwatch.ElapsedMilliseconds);
    }

    private sealed class CacheMetadata
    {
        public string OnlineId { get; init; } = string.Empty;
        public bool HasProcessedGames { get; init; }
        public bool HasCachedTrophyTitles { get; init; }
        public string? PlayedGamesHeadJson { get; init; }
        public string? TrophyTitlesHeadJson { get; init; }
        public int? PlayedGamesTotalCount { get; init; }
        public int? TrophyTitlesTotalCount { get; init; }
        public long DataRevision { get; init; }
    }

    private sealed class RawCacheData
    {
        public string? PlayedGamesJson { get; init; }
        public string? TrophyTitlesJson { get; init; }
    }

    private sealed record DatasetResult<T>(
        IReadOnlyList<T> Items,
        string? CacheJson,
        bool ShouldUpdateCache);

    private sealed record IncrementalUpdate<T>(
        IReadOnlyList<T> Items,
        bool Changed,
        int NewCount,
        int UpdatedCount,
        int PagesFetched,
        bool StoppedAtUnchangedEntry);
}
