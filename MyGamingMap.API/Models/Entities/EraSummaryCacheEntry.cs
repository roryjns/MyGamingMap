namespace MyGamingMap.API.Models.Entities;

/// <summary>
/// Stores the generated text for a summary-relevant map configuration.
/// The map itself and any player-identifying information are not persisted.
/// A row also acts as a database-backed claim for an in-progress generation.
/// </summary>
public sealed class EraSummaryCacheEntry
{
    public required string MapHash { get; set; }
    public required Guid JobId { get; set; }
    public required string Status { get; set; }
    public string? ResultsJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
