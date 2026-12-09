namespace MyGamingMap.API.Services.EraSummaries;

/// <summary>
/// Compact, pattern-led facts used to name and narrate a map era.
/// This is an internal prompt model, not an API DTO.
/// </summary>
public sealed class EraFacts
{
    public required DateTime Start { get; init; }
    public required DateTime End { get; init; }
    public required int MonthCount { get; init; }

    public required int GameStartCount { get; init; }
    public required double GamesPerMonth { get; init; }
    public required double HoursPerMonth { get; init; }
    public required double MedianHoursPerGame { get; init; }

    public required int CompletedGameCount { get; init; }
    public required int HundredPercentCount { get; init; }
    public required int PlatinumCount { get; init; }

    public required int SingleDayGameCount { get; init; }
    public required double SingleDayShare { get; init; }

    public required int KnownReleaseDateGameCount { get; init; }
    public required int BackCatalogueGameCount { get; init; }
    public required int NearReleaseGameCount { get; init; }
    public double? BackCatalogueShare { get; init; }
    public string? BackCatalogueProfile { get; init; }

    // Title information is retained for genuine outlier eras and transitions,
    // not used as the default basis for every label.
    public List<GameFocusFact> TopGames { get; init; } = [];
    public List<string> Genres { get; init; } = [];
    public List<string> Franchises { get; init; } = [];
    public List<string> Platforms { get; init; } = [];

    public NewGameGapFact? NewGameGap { get; init; }
}

public sealed class GameFocusFact
{
    public required string Name { get; init; }
    public required string ShareBand { get; init; }
}

public sealed class NewGameGapFact
{
    public required string Length { get; init; }
    public string? PreviousGame { get; init; }
    public string? NextGame { get; init; }
}
