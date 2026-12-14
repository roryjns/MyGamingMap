using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// Trophy counts by grade, as returned in a PSN trophy-title summary.
/// </summary>
public sealed class PsnTrophyCounts
{
    [JsonPropertyName("bronze")]
    public int? Bronze { get; init; }

    [JsonPropertyName("silver")]
    public int? Silver { get; init; }

    [JsonPropertyName("gold")]
    public int? Gold { get; init; }

    [JsonPropertyName("platinum")]
    public int? Platinum { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}
