namespace MyGamingMap.API.Models.DTOs;

/// <summary>
/// Combined response returned by GET /api/{username}/analytics.
/// Each feature owns its own response model and calculation service.
/// </summary>
public class Analytics
{
    public string? Username { get; set; }
    public Map? Map { get; set; }
    public HallOfFame? HallOfFame { get; set; }
    public TierList? TierList { get; set; }
}
