namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// The minimum PSN account information needed to retrieve a player's data.
/// This is an internal PSN model, not an API response DTO for the frontend.
/// </summary>
public sealed record PsnPlayerProfile(
    string AccountId,
    string OnlineId,
    string? AvatarUrl);
