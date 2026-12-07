namespace MyGamingMap.API.Models.DTOs;

public class HallOfFame
{
    public List<CountdownEntry>? HundredHourClub { get; set; }
    public List<CountdownEntry>? LongestRunningGames { get; set; }
    public List<CountdownEntry>? TopDevelopers { get; set; }
    public List<CountdownEntry>? TopPublishers { get; set; }
    public List<CountdownEntry>? TopFranchises { get; set; }
    public List<CalloutEntry>? MostPlayedPerGenre { get; set;}
    public List<CalloutEntry>? MostPlayedPerReleaseYear { get; set;}
}