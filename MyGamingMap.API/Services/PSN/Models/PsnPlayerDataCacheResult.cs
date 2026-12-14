using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// Raw PSN datasets for a cache miss, or the already-processed game collection
/// for an unchanged profile. DataRevision protects processed-cache writes from
/// racing with a newer raw-data synchronisation.
/// </summary>
public sealed record PsnPlayerDataCacheResult(
    IReadOnlyList<PsnPlayedGame> PlayedGames,
    IReadOnlyList<PsnTrophyTitle> TrophyTitles,
    IReadOnlyList<PlayerGame>? CachedProcessedGames,
    long DataRevision,
    bool CanCacheProcessedGames)
{
    public bool IsProcessedCacheHit => CachedProcessedGames is not null;
}
