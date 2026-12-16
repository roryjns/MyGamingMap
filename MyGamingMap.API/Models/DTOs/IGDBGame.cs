namespace MyGamingMap.API.Models.DTOs;

/// <summary>
/// IGDB metadata consumed by the map and tier-list features.
/// The full IGDB record and persisted metadata remain in the database layer.
/// </summary>
public class IGDBGame
{
    public long IGDBId { get; set; }

    public string Name { get; set; } = "";

    public string? CoverId { get; set; }

    public List<string> Franchises { get; set; } = [];

    public List<string> GameModes { get; set; } = [];

    public List<string> Genres { get; set; } = [];

    public List<string> Themes { get; set; } = [];

    public List<string> Developers { get; set; } = [];

    public List<string> Publishers { get; set; } = [];

    public List<ReleaseDate> ReleaseDates { get; set; } = [];

    public string? ESRB_Rating { get; set; }

    public int? PEGI_Rating { get; set; }

    /// <summary>
    /// Normalised review rating used by analytics. The raw IGDB value remains
    /// stored in the database and is normalised after enrichment.
    /// </summary>
    public double? ReviewRating { get; set; }

    public int? ReviewCount { get; set; }
}

public class ReleaseDate
{
    public string? Platform { get; set; }

    public DateOnly? Date { get; set; }

    public string? Region { get; set; }
}
