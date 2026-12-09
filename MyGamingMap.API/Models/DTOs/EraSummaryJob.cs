namespace MyGamingMap.API.Models.DTOs;

/// <summary>
/// Status returned by GET /api/summary-jobs/{jobId}.
/// Results are populated only after the background generation finishes.
/// </summary>
public sealed class EraSummaryJobResponse
{
    public required string Status { get; init; }
    public IReadOnlyList<EraSummaryUpdate>? Results { get; init; }
}

/// <summary>
/// Generated text for one era. Start identifies the era to update in the map.
/// </summary>
public sealed record EraSummaryUpdate(DateTime Start, string Label, string Summary);
