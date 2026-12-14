namespace MyGamingMap.API.Models.Entities;

/// <summary>
/// Stores raw PSN history for large profiles, plus a processed game collection
/// and small first-record snapshots used to validate that collection cheaply.
/// The raw datasets remain independently nullable according to their own
/// caching thresholds.
/// </summary>
public sealed class PsnPlayerDataCacheEntry
{
    public required string AccountId { get; set; }
    public required string OnlineId { get; set; }

    public string? PlayedGamesJson { get; set; }
    public string? TrophyTitlesJson { get; set; }

    public string? ProcessedGamesJson { get; set; }
    public string? PlayedGamesHeadJson { get; set; }
    public string? TrophyTitlesHeadJson { get; set; }
    public int ProcessedGamesVersion { get; set; }
    public int? PlayedGamesTotalCount { get; set; }
    public int? TrophyTitlesTotalCount { get; set; }

    /// <summary>
    /// Incremented whenever the source data snapshot changes. Processed-cache
    /// writes are conditional on the revision they were built from.
    /// </summary>
    public long DataRevision { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
