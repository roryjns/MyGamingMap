using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// Raw trophy-title summary returned by Sony. Values are intentionally not
/// normalised here; conversion into MyGamingMap's TrophyData DTO happens later.
/// </summary>
public sealed class PsnTrophyTitle
{
    [JsonPropertyName("npServiceName")]
    public string? NpServiceName { get; init; }

    [JsonPropertyName("npCommunicationId")]
    public string? NpCommunicationId { get; init; }

    [JsonPropertyName("trophySetVersion")]
    public string? TrophySetVersion { get; init; }

    [JsonPropertyName("trophyTitleName")]
    public string? TrophyTitleName { get; init; }

    [JsonPropertyName("trophyTitleDetail")]
    public string? TrophyTitleDetail { get; init; }

    [JsonPropertyName("trophyTitleIconUrl")]
    public string? TrophyTitleIconUrl { get; init; }

    /// <summary>
    /// PSN may return more than one comma-separated platform for shared trophy sets.
    /// Preserve the source value rather than guessing a single platform.
    /// </summary>
    [JsonPropertyName("trophyTitlePlatform")]
    public string? TrophyTitlePlatform { get; init; }

    [JsonPropertyName("hasTrophyGroups")]
    public bool? HasTrophyGroups { get; init; }

    [JsonPropertyName("definedTrophies")]
    public PsnTrophyCounts? DefinedTrophies { get; init; }

    [JsonPropertyName("progress")]
    public double? Progress { get; init; }

    [JsonPropertyName("earnedTrophies")]
    public PsnTrophyCounts? EarnedTrophies { get; init; }

    [JsonPropertyName("hiddenFlag")]
    public bool? HiddenFlag { get; init; }

    [JsonPropertyName("lastUpdatedDateTime")]
    public DateTimeOffset? LastUpdatedDateTime { get; init; }

    // Preserve any fields Sony adds so cache comparisons cover the complete response.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}
