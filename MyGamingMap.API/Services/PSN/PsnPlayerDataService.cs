using MyGamingMap.API.Services.PSN.Models;
using System.Diagnostics;

namespace MyGamingMap.API.Services.PSN;

/// <summary>
/// Coordinates retrieval of a player's raw PSN data. This service follows
/// endpoint pagination but deliberately does not filter, normalise, merge,
/// or map records into MyGamingMap DTOs.
/// </summary>
public sealed class PsnPlayerDataService
{
    private readonly PsnApiClient _apiClient;
    private readonly ILogger<PsnPlayerDataService> _logger;

    public PsnPlayerDataService(
        PsnApiClient apiClient,
        ILogger<PsnPlayerDataService> logger)
    {
        _apiClient = apiClient;
        _logger = logger;
    }

    /// <summary>
    /// Retrieves trophy summaries for a collection of PSN played-game title IDs.
    /// Sony accepts at most five title IDs per request, so this method
    /// normalises the input, removes duplicates and sends sequential batches.
    /// The source title ID is retained because it is needed to associate each
    /// trophy summary with the corresponding played-game record.
    /// </summary>
    public async Task<IReadOnlyList<PsnSpecificTitleTrophy>> GetTrophiesForTitleIdsAsync(
    string accountId,
    IEnumerable<string> titleIds,
    CancellationToken cancellationToken = default)
{
    if (string.IsNullOrWhiteSpace(accountId))
    {
        throw new ArgumentException(
            "A PSN account ID must be provided.",
            nameof(accountId));
    }

    ArgumentNullException.ThrowIfNull(titleIds);

    const int batchSize = 5;
    const int maxConcurrentBatches = 400;

    var distinctTitleIds = titleIds
        .Where(titleId => !string.IsNullOrWhiteSpace(titleId))
        .Select(titleId => titleId.Trim())
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    if (distinctTitleIds.Length == 0)
    {
        _logger.LogDebug(
            "No PSN title IDs were supplied for specific-title trophy lookup.");

        return Array.Empty<PsnSpecificTitleTrophy>();
    }

    var batches = distinctTitleIds
        .Chunk(batchSize)
        .ToArray();

    // Each batch writes to its own result array, avoiding concurrent
    // modifications to a shared List.
    var batchResults = new PsnSpecificTitleTrophy[batches.Length][];

    var stopwatch = Stopwatch.StartNew();

    await Parallel.ForEachAsync(
        Enumerable.Range(0, batches.Length),
        new ParallelOptions
        {
            MaxDegreeOfParallelism = maxConcurrentBatches,
            CancellationToken = cancellationToken
        },
        async (batchIndex, token) =>
        {
            var batch = batches[batchIndex];
            var batchStopwatch = Stopwatch.StartNew();

            var response = await _apiClient.GetTrophiesForSpecificTitlesAsync(
                accountId,
                batch,
                includeNotEarnedTrophyIds: false,
                cancellationToken: token);

            var results = new List<PsnSpecificTitleTrophy>();

            foreach (var title in response.Titles)
            {
                if (string.IsNullOrWhiteSpace(title.NpTitleId))
                {
                    _logger.LogWarning(
                        "PSN returned a specific-title trophy result without an npTitleId; its trophy summaries cannot be associated with a played game.");

                    continue;
                }

                foreach (var trophyTitle in title.TrophyTitles)
                {
                    results.Add(new PsnSpecificTitleTrophy(
                        title.NpTitleId,
                        trophyTitle));
                }
            }

            batchStopwatch.Stop();

            // Preserve the original batch ordering in the final result.
            batchResults[batchIndex] = results.ToArray();

            _logger.LogDebug(
                "Completed PSN specific-title trophy batch {BatchNumber}/{BatchCount}: " +
                "{RequestedCount} title IDs, {ReturnedCount} trophy summaries ({ElapsedMilliseconds} ms).",
                batchIndex + 1,
                batches.Length,
                batch.Length,
                results.Count,
                batchStopwatch.ElapsedMilliseconds);
        });

    stopwatch.Stop();

    var finalResults = batchResults
        .SelectMany(batch => batch)
        .ToArray();

    _logger.LogInformation(
        "Completed PSN specific-title trophy retrieval: {TrophySummaryCount} summaries " +
        "for {RequestedTitleCount} distinct title IDs across {BatchCount} batches ({ElapsedMilliseconds} ms).",
        finalResults.Length,
        distinctTitleIds.Length,
        batches.Length,
        stopwatch.ElapsedMilliseconds);

    return finalResults;
}

    /// <summary>
    /// Retrieves every page of the player's trophy-title history by following
    /// the nextOffset supplied by Sony. These are raw PSN records: no platform
    /// or progress filtering is performed here.
    /// </summary>
    public async Task<IReadOnlyList<PsnTrophyTitle>> GetAllTrophyTitlesAsync(
        string accountId,
        int pageSize = 800,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            throw new ArgumentException(
                "A PSN account ID must be provided.",
                nameof(accountId));
        }

        if (pageSize is < 1 or > 800)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                "The trophy-title page size must be between 1 and 800.");
        }

        var trophyTitles = new List<PsnTrophyTitle>();
        var requestedOffsets = new HashSet<int>();
        var offset = 0;
        int? reportedTotal = null;
        var pageNumber = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!requestedOffsets.Add(offset))
            {
                throw new InvalidDataException(
                    $"PSN trophy-title pagination repeated offset {offset}.");
            }

            pageNumber++;
            var page = await _apiClient.GetTrophyTitlesPageAsync(
                accountId,
                limit: pageSize,
                offset: offset,
                cancellationToken: cancellationToken);

            trophyTitles.AddRange(page.TrophyTitles);
            reportedTotal ??= page.TotalItemCount;

            if (reportedTotal is int trophyTotal)
            {
                _logger.LogInformation(
                    "PSN trophy history page {PageNumber}: collected {PageCount} titles ({CollectedCount}/{TotalCount}).",
                    pageNumber,
                    page.TrophyTitles.Count,
                    trophyTitles.Count,
                    trophyTotal);
            }
            else
            {
                _logger.LogInformation(
                    "PSN trophy history page {PageNumber}: collected {PageCount} titles ({CollectedCount} total so far).",
                    pageNumber,
                    page.TrophyTitles.Count,
                    trophyTitles.Count);
            }

            if (page.NextOffset is not int nextOffset)
            {
                break;
            }

            if (nextOffset <= offset || requestedOffsets.Contains(nextOffset))
            {
                throw new InvalidDataException(
                    $"PSN returned an invalid trophy-title nextOffset ({nextOffset}) after offset {offset}.");
            }

            if (page.TrophyTitles.Count == 0)
            {
                throw new InvalidDataException(
                    $"PSN returned an empty trophy-title page with another page advertised at offset {nextOffset}.");
            }

            offset = nextOffset;
        }

        if (reportedTotal is int total && trophyTitles.Count != total)
        {
            _logger.LogWarning(
                "PSN trophy-title pagination completed with {CollectedCount} records, while the first page reported {ReportedTotal}. The list may have changed during retrieval.",
                trophyTitles.Count,
                total);
        }
        else
        {
            _logger.LogDebug(
                "Completed PSN trophy-title retrieval: {CollectedCount} records across {PageCount} pages.",
                trophyTitles.Count,
                pageNumber);
        }

        return trophyTitles;
    }

    /// <summary>
    /// Retrieves every page of a player's PS4/PS5 play history by following
    /// the nextOffset supplied by Sony. The returned records are raw PSN
    /// response models in the order received from the API.
    /// </summary>
    public async Task<IReadOnlyList<PsnPlayedGame>> GetAllPlayedGamesAsync(
        string accountId,
        int pageSize = 200,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            throw new ArgumentException(
                "A PSN account ID must be provided.",
                nameof(accountId));
        }

        if (pageSize is < 1 or > 200)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                "The play-history page size must be between 1 and 200.");
        }

        var games = new List<PsnPlayedGame>();
        var requestedOffsets = new HashSet<int>();
        var offset = 0;
        int? reportedTotal = null;
        var pageNumber = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!requestedOffsets.Add(offset))
            {
                throw new InvalidDataException(
                    $"PSN play-history pagination repeated offset {offset}.");
            }

            pageNumber++;
            var page = await _apiClient.GetPlayedGamesPageAsync(
                accountId,
                limit: pageSize,
                offset: offset,
                cancellationToken: cancellationToken);

            games.AddRange(page.Titles);
            reportedTotal ??= page.TotalItemCount;

            if (reportedTotal is int playedGameTotal)
            {
                _logger.LogInformation(
                    "PSN play history page {PageNumber}: collected {PageCount} games ({CollectedCount}/{TotalCount}).",
                    pageNumber,
                    page.Titles.Count,
                    games.Count,
                    playedGameTotal);
            }
            else
            {
                _logger.LogInformation(
                    "PSN play history page {PageNumber}: collected {PageCount} games ({CollectedCount} total so far).",
                    pageNumber,
                    page.Titles.Count,
                    games.Count);
            }

            if (page.NextOffset is not int nextOffset)
            {
                break;
            }

            if (nextOffset <= offset || requestedOffsets.Contains(nextOffset))
            {
                throw new InvalidDataException(
                    $"PSN returned an invalid nextOffset ({nextOffset}) after offset {offset}.");
            }

            if (page.Titles.Count == 0)
            {
                throw new InvalidDataException(
                    $"PSN returned an empty play-history page with another page advertised at offset {nextOffset}.");
            }

            offset = nextOffset;
        }

        if (reportedTotal is int total && games.Count != total)
        {
            _logger.LogWarning(
                "PSN play-history pagination completed with {CollectedCount} records, while the first page reported {ReportedTotal}. The library may have changed during retrieval.",
                games.Count,
                total);
        }
        else
        {
            _logger.LogDebug(
                "Completed PSN play-history retrieval: {CollectedCount} records across {PageCount} pages.",
                games.Count,
                pageNumber);
        }

        return games;
    }
}
