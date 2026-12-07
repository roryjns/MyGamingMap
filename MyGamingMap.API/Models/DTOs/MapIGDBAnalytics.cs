namespace MyGamingMap.API.Models.DTOs;

/// <summary>
/// IGDB-derived statistics calculated for a single map era.
/// This is an internal working model; the API exposes the resulting
/// era components rather than this intermediate object.
/// </summary>
public class MapIGDBAnalytics
{
    public List<FranchiseAnalytic> FranchiseAnalytics { get; set; } = [];
    public List<GameModeAnalytic> GameModeAnalytics { get; set; } = [];
    public List<GenreAnalytic> GenreAnalytics { get; set; } = [];
    public List<ThemeAnalytic> ThemeAnalytics { get; set; } = [];
    public List<CompanyAnalytic> DeveloperAnalytics { get; set; } = [];
    public List<CompanyAnalytic> PublisherAnalytics { get; set; } = [];
    public AgeRatingAnalytics AgeRatingAnalytics { get; set; } = new();
    public ReleaseDateAnalytics ReleaseDateAnalytics { get; set; } = new();
}

/// <summary>
/// The only category values currently consumed by map component rules
/// and era-summary generation.
/// </summary>
public class MapCategoryAnalytic
{
    public required string Name { get; set; }
    public int GamesPlayed { get; set; }
    public double HoursPlayed { get; set; }
    public double CategoryRelevance { get; set; }
}

public sealed class FranchiseAnalytic : MapCategoryAnalytic { }
public sealed class GameModeAnalytic : MapCategoryAnalytic { }
public sealed class GenreAnalytic : MapCategoryAnalytic { }
public sealed class ThemeAnalytic : MapCategoryAnalytic { }
public sealed class CompanyAnalytic : MapCategoryAnalytic { }
public sealed class AgeRatingAnalytic : MapCategoryAnalytic { }
public sealed class ReleaseYearAnalytic : MapCategoryAnalytic { }

public class AgeRatingAnalytics
{
    public List<AgeRatingAnalytic> ESRBRatingAnalytics { get; set; } = [];
    public List<AgeRatingAnalytic> PEGIRatingAnalytics { get; set; } = [];
}

public class ReleaseDateAnalytics
{
    public List<ReleaseYearAnalytic> ReleaseYearAnalytics { get; set; } = [];
    public List<ReleaseGapGame> PlayedSoonAfterRelease { get; set; } = [];
    public List<ReleaseGapGame> PlayedLongAfterRelease { get; set; } = [];
}

public class ReleaseGapGame
{
    public required EnrichedPlayerGame Game { get; set; }
    public DateOnly ReleaseDate { get; set; }
    public double DaysAfterRelease { get; set; }
}
