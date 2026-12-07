using System.Text.Json.Serialization;

namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// One page returned by Sony's user trophy-title endpoint.
/// </summary>
public sealed class PsnTrophyTitlesPage
{
    [JsonPropertyName("trophyTitles")]
    public List<PsnTrophyTitle> TrophyTitles { get; set; } = [];

    [JsonPropertyName("totalItemCount")]
    public int? TotalItemCount { get; init; }

    [JsonPropertyName("nextOffset")]
    public int? NextOffset { get; init; }

    [JsonPropertyName("previousOffset")]
    public int? PreviousOffset { get; init; }
}
