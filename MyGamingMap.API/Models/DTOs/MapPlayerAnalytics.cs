namespace MyGamingMap.API.Models.DTOs;

public class Drought
{
    public int DurationDays { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public EnrichedPlayerGame? LastGameBefore { get; set; }
    public EnrichedPlayerGame? FirstGameAfter { get; set; }
}

public class AbandonedGame
{
    public EnrichedPlayerGame Game { get; set; } = null!;
    public int DaysSinceLastPlayed { get; set; }
    public double TrophyProgress { get; set; }
}

public class MostPlayedGame
{
    public required EnrichedPlayerGame Game { get; set; }
    public double PercentageOfTotalPlaytime { get; set; }
}
