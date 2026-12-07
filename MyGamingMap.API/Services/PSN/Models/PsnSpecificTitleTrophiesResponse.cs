using System.Text.Json.Serialization;

namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// Response returned when querying trophy summaries for specific played-game
/// title IDs. Sony permits at most five npTitleIds in one request.
/// </summary>
public sealed class PsnSpecificTitleTrophiesResponse
{
    [JsonPropertyName("titles")]
    public List<PsnSpecificTitleTrophyTitle> Titles { get; set; } = [];
}

/// <summary>
/// Trophy-title data associated with one PS4/PS5 npTitleId.
/// </summary>
public sealed class PsnSpecificTitleTrophyTitle
{
    [JsonPropertyName("npTitleId")]
    public string? NpTitleId { get; init; }

    [JsonPropertyName("trophyTitles")]
    public List<PsnTrophyTitle> TrophyTitles { get; set; } = [];
}
