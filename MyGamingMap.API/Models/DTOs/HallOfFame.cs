namespace MyGamingMap.API.Models.DTOs;

/// <summary>
/// Player-wide Hall of Fame data. The result is calculated from the player's
/// complete PSN history rather than the map's segmented eras.
/// </summary>
public sealed class HallOfFame
{
    public HourClub HundredHourClub { get; init; } = new();

    /// <summary>
    /// Present when at least one platform view has five or more games in the
    /// exclusive 200-to-under-300-hour range. An empty platform list means
    /// that view did not meet the minimum.
    /// </summary>
    public HourClub? TwoHundredHourClub { get; init; }

    /// <summary>
    /// Present when at least one platform view has five or more games with
    /// at least 300 hours played. An empty platform list means that view did
    /// not meet the minimum.
    /// </summary>
    public HourClub? ThreeHundredHourClub { get; init; }

    public HallOfFameEntityRankings TopDevelopers { get; init; } = new();

    public HallOfFameEntityRankings TopPublishers { get; init; } = new();

    public HallOfFameEntityRankings TopFranchises { get; init; } = new();

    public List<MostPlayedGamePerReleaseYear> MostPlayedPerReleaseYear { get; init; } = [];
}

/// <summary>
/// Combined-platform and platform-specific views of the same hour club.
/// Both are returned together so the frontend can switch without fetching
/// or rebuilding the player's analytics.
/// </summary>
public sealed class HourClub
{
    public List<HallOfFameGameEntry> CombinedPlatforms { get; init; } = [];

    public List<HallOfFameGameEntry> SeparatePlatforms { get; init; } = [];
}

public sealed class HallOfFameGameEntry
{
    public required string Name { get; init; }

    /// <summary>IGDB cover ID or a direct PSN image URL.</summary>
    public string? ImageUrl { get; init; }

    /// <summary>Whole hours, floored from the raw aggregated playtime.</summary>
    public required int HoursPlayed { get; init; }

    /// <summary>
    /// This game's percentage share of the player's total playtime across
    /// their entire PSN history, not just the games in this club.
    /// </summary>
    public required double PlaytimeSharePercentage { get; init; }

    public List<string> Platforms { get; init; } = [];
}

/// <summary>
/// The frontend can select either pre-ranked list. Returning both avoids
/// truncating an entity that ranks highly by games but not by hours (or vice versa).
/// </summary>
public sealed class HallOfFameEntityRankings
{
    public List<HallOfFameEntityEntry> ByHoursPlayed { get; init; } = [];

    public List<HallOfFameEntityEntry> ByGamesPlayed { get; init; } = [];
}

public sealed class HallOfFameEntityEntry
{
    public required int Rank { get; init; }

    public required string Name { get; init; }

    /// <summary>Whole hours, floored from the raw aggregated playtime.</summary>
    public required int HoursPlayed { get; init; }

    /// <summary>Number of distinct IGDB games associated with this entity.</summary>
    public required int GamesPlayed { get; init; }

    /// <summary>
    /// The entity's most-played associated game, used as its representative
    /// image. If that game has no image, the highest-playtime associated game
    /// with an available image is selected instead.
    /// </summary>
    public required string RepresentativeGameName { get; init; }

    /// <summary>IGDB cover ID or direct PSN image URL for the representative game.</summary>
    public string? ImageUrl { get; init; }
}

public sealed class MostPlayedGamePerReleaseYear
{
    public required int Year { get; init; }

    public required MostPlayedGameEntry Game { get; init; }
}

/// <summary>
/// Compact game details for release-year winners. This section does not show
/// a share of total playtime, unlike the hour-club entries.
/// </summary>
public sealed class MostPlayedGameEntry
{
    public required string Name { get; init; }

    /// <summary>IGDB cover ID or a direct PSN image URL.</summary>
    public string? ImageUrl { get; init; }

    /// <summary>Whole hours, floored from the raw aggregated playtime.</summary>
    public required int HoursPlayed { get; init; }

    public List<string> Platforms { get; init; } = [];
}
