using System.Security.Cryptography;
using System.Text.Json;

namespace MyGamingMap.API.Services.EraSummaries;

/// <summary>
/// Creates a stable SHA-256 key from the facts used to generate the era text.
/// It intentionally excludes map components, player identity and other data
/// that does not influence the labels or summaries.
/// </summary>
public static class EraSummaryMapHasher
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    public static string Compute(
        IReadOnlyList<EraFacts> eras,
        int cacheVersion)
    {
        var payload = new
        {
            CacheVersion = cacheVersion,
            Eras = eras.OrderBy(era => era.Start)
                .ThenBy(era => era.End)
                .ToArray()
        };

        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

}
