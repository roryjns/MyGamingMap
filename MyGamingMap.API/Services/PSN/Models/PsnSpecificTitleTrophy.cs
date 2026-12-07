namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// A trophy-title summary returned for a specific played-game title ID.
/// SourceTitleId is the outer response's npTitleId; it is intentionally kept
/// separate from the trophy title's npCommunicationId.
/// </summary>
public sealed record PsnSpecificTitleTrophy(
    string SourceTitleId,
    PsnTrophyTitle TrophyTitle);
