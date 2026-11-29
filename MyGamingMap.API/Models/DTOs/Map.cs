using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using MyGamingMap.API.Services.EraSummaries;

namespace MyGamingMap.API.Models.DTOs;

public class Map
{
    public List<Era> Eras { get; set; } = [];
    public Overview? Overview { get; set; }
}

public class Era
{
    public required DateTime Start { get; init; }
    public required DateTime End { get; init; }
    public int MonthCount { get; set; }  // Used to scale size of era node
    public string Label { get; set; } = "";
    public string Summary { get; set; } = "Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua. Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat. Duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat nulla pariatur.";
    [JsonIgnore] public EraFacts? Facts { get; set; }
    public List<EraComponent> Components { get; set; } = [];
}

public class SummaryComponent : EraComponent
{
    public required string Summary { get; set; }
}

public class Overview
{
    public PSNAnalytics? PSN { get; set; }
    public IGDBAnalytics? IGDB { get; set; }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(CountdownComponent), "countdown")]
[JsonDerivedType(typeof(CalloutComponent), "callout")]
[JsonDerivedType(typeof(GridComponent), "grid")]
[JsonDerivedType(typeof(DonutChartComponent), "donut")]
[JsonDerivedType(typeof(BarChartComponent), "bar")]
[JsonDerivedType(typeof(DroughtComponent), "drought")]
[JsonDerivedType(typeof(TimelineComponent), "timeline")]
[JsonDerivedType(typeof(QuizComponent), "quiz")]
[JsonDerivedType(typeof(SummaryComponent), "summary")]
public abstract class EraComponent
{
    public string? Title { get; init; }
    public string? Description { get; init; }
}

public sealed class Stat
{
    public required double Value { get; init; }
    public required string Unit { get; init; }
    public string? Label { get; init; }
}

public sealed class CountdownComponent : EraComponent
{
    public required List<CountdownEntry> Entries { get; init; }
}

public sealed class CountdownEntry
{
    public required int Rank { get; init; }
    public required string Label { get; init; }
    public string? ImageUrl { get; init; }
    public required List<Stat> Stats { get; init; }
    public double? Share { get; init; } // e.g. 25% of total hours played
    public List<string>? Platforms { get; init; }
}

public sealed class CalloutComponent : EraComponent
{
    public required List<CalloutEntry> Entries { get; init; }
}

public sealed class CalloutEntry
{
    public required string Label { get; init; }
    public string? ImageUrl { get; init; }
    public required List<Stat> Stats { get; init; }
    public List<string>? Platforms { get; init; }
}

public sealed class GridComponent : EraComponent
{
    public required List<GridEntry> Entries { get; init; }
}

public sealed class GridEntry
{
    public required string Label { get; init; }
    public string? ImageUrl { get; init; }
    public Stat? Stat { get; set;}
    public string Platform { get; init; } = "";
    public bool? PlatinumEarned { get; init; }
    public bool? HundredPercentEarned { get; init; }
}

public sealed class DonutChartComponent : EraComponent
{
    public required List<ChartEntry> Entries { get; init; }
}

public sealed class BarChartComponent : EraComponent
{
    public required List<ChartEntry> Entries { get; init; }
}

public sealed class ChartEntry
{
    public required string Label { get; init; }
    public int Value { get; init; }
    public string? Unit { get; init; }
}

public sealed class DroughtComponent : EraComponent
{
    public required string DurationLabel { get; init; }
    public required List<CalloutEntry> Entries { get; init; }
}

public sealed class TimelineComponent : EraComponent
{
    public required List<TimelineEntry> Entries { get; init; }
}

public sealed class TimelineEntry
{
    public required string Month { get; init; }
    public List<TimelineGame> GamesStarted { get; init; } = [];
}

public sealed class TimelineGame
{
    public required string Name { get; init; }
    public string? ImageUrl { get; init; }
}

public sealed class QuizComponent : EraComponent
{
    public required List<QuizOption> Options { get; init; }
    public required int CorrectIndex { get; init; }
    public string? Explanation { get; init; }
}

public sealed class QuizOption
{
    public required string Label { get; init; }
    public string? ImageUrl { get; init; }
}

public class EraAnalytics
{
    public DateTime Start { get; set; }
    public DateTime End { get; set; }

    public List<EnrichedPlayerGame> MergedGamesStarted { get; set; } = [];
    public int TotalGamesPlayed { get; set; }
    public int UniqueGamesPlayed { get; set; }
    public double TotalHoursPlayed { get; set; }
    public int TotalSessionsPlayed { get; set; }
    public double MedianHoursPerGame { get; set; }
    public double AverageSessionLength { get; set; }
    public double HoursPerMonth { get; set; }
    public int PS3GamesPlayed { get; set; }
    public int PSVitaGamesPlayed { get; set; }
    public int PS4GamesPlayed { get; set; }
    public int PS5GamesPlayed { get; set; }
    public List<MostPlayedGame> MostPlayedGames { get; set; } = [];
    public List<EnrichedPlayerGame> LongTailStarts { get; set; } = [];
    public List<EnrichedPlayerGame> LongTailEnds { get; set; } = [];
    public Drought NewGameDroughts { get; set; } = new();
    public List<EnrichedPlayerGame> CompletedGames { get; set; } = []; // Platinum earned or 100% earned
    public List<AbandonedGame> AbandonedGames { get; set; } = [];
    public List<EnrichedPlayerGame> SingleDayGames { get; set; } = [];
    public IGDBAnalytics IGDBAnalytics { get; set; } = new();
}