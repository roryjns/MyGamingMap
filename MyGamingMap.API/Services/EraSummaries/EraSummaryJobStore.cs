using System.Collections.Concurrent;
using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services.EraSummaries;

/// <summary>
/// Tracks in-memory summary jobs long enough for the frontend to poll and
/// retrieve their results. Jobs expire one hour after they are created.
/// </summary>
public sealed class EraSummaryJobStore
{
    private static readonly TimeSpan JobLifetime = TimeSpan.FromHours(1);
    private readonly ConcurrentDictionary<Guid, JobEntry> _jobs = new();

    public Guid CreatePending()
    {
        RemoveExpiredJobs();

        var id = Guid.NewGuid();
        _jobs[id] = new JobEntry(DateTimeOffset.UtcNow, "pending");
        return id;
    }

    public void MarkProcessing(Guid id) =>
        Update(id, current => current with { Status = "processing" });

    public void MarkCompleted(Guid id, IReadOnlyList<EraSummaryUpdate> results) =>
        Update(id, current => current with
        {
            Status = "completed",
            Results = results,
        });

    public void MarkFailed(Guid id) =>
        Update(id, current => current with { Status = "failed" });

    public bool TryGet(Guid id, out EraSummaryJobResponse? response)
    {
        if (!_jobs.TryGetValue(id, out var entry))
        {
            response = null;
            return false;
        }

        if (DateTimeOffset.UtcNow - entry.CreatedAt > JobLifetime)
        {
            _jobs.TryRemove(id, out _);
            response = null;
            return false;
        }

        response = new EraSummaryJobResponse
        {
            Status = entry.Status,
            Results = entry.Results,
        };
        return true;
    }

    private void Update(Guid id, Func<JobEntry, JobEntry> update)
    {
        while (_jobs.TryGetValue(id, out var current))
        {
            var updated = update(current);
            if (_jobs.TryUpdate(id, updated, current))
                return;
        }
    }

    private void RemoveExpiredJobs()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var (id, entry) in _jobs)
        {
            if (now - entry.CreatedAt > JobLifetime)
                _jobs.TryRemove(id, out _);
        }
    }

    private sealed record JobEntry(
        DateTimeOffset CreatedAt,
        string Status,
        IReadOnlyList<EraSummaryUpdate>? Results = null);
}
