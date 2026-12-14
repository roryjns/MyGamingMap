using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// Raw PSN play-history title. This deliberately mirrors Sony's response;
/// conversion into MyGamingMap's PlayerGame DTO happens in a later layer.
/// </summary>
public sealed class PsnPlayedGame
{
    [JsonPropertyName("titleId")]
    public string? TitleId { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("localizedName")]
    public string? LocalizedName { get; init; }

    [JsonPropertyName("imageUrl")]
    public string? ImageUrl { get; init; }

    [JsonPropertyName("localizedImageUrl")]
    public string? LocalizedImageUrl { get; init; }

    [JsonPropertyName("category")]
    public string? Category { get; init; }

    [JsonPropertyName("service")]
    public string? Service { get; init; }

    [JsonPropertyName("playCount")]
    public int? PlayCount { get; init; }

    [JsonPropertyName("concept")]
    public PsnGameConcept? Concept { get; init; }

    [JsonPropertyName("media")]
    public PsnPlayedGameMedia? Media { get; init; }

    [JsonPropertyName("firstPlayedDateTime")]
    public DateTimeOffset? FirstPlayedDateTime { get; init; }

    [JsonPropertyName("lastPlayedDateTime")]
    public DateTimeOffset? LastPlayedDateTime { get; init; }

    /// <summary>
    /// ISO-8601 duration, for example PT228H56M33S. Keep the raw value here;
    /// duration conversion belongs in the processing/mapping layer.
    /// </summary>
    [JsonPropertyName("playDuration")]
    public string? PlayDuration { get; init; }

    // Preserve any fields Sony adds so cache comparisons cover the complete response.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}

public sealed class PsnGameConcept
{
    [JsonPropertyName("id")]
    public long? Id { get; init; }

    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("titleIds")]
    public List<string>? TitleIds { get; init; }

    [JsonPropertyName("media")]
    public PsnGameConceptMedia? Media { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}

public sealed class PsnGameConceptMedia
{
    [JsonPropertyName("images")]
    public List<PsnGameImage>? Images { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}

public sealed class PsnGameImage
{
    [JsonPropertyName("url")]
    public string? Url { get; init; }

    [JsonPropertyName("format")]
    public string? Format { get; init; }

    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}

public sealed class PsnPlayedGameMedia
{
    [JsonPropertyName("screenshotUrl")]
    public string? ScreenshotUrl { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; init; }
}
