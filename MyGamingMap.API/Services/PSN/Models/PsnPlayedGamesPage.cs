using System.Text.Json.Serialization;

namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// One page returned by Sony's user play-history endpoint.
/// </summary>
public sealed class PsnPlayedGamesPage
{
    [JsonPropertyName("titles")]
    public List<PsnPlayedGame> Titles { get; set; } = [];

    [JsonPropertyName("totalItemCount")]
    public int? TotalItemCount { get; init; }

    [JsonPropertyName("nextOffset")]
    public int? NextOffset { get; init; }

    [JsonPropertyName("previousOffset")]
    public int? PreviousOffset { get; init; }
}
