using System.Collections.Concurrent;

namespace MyGamingMap.API.Services;

public sealed class RateLimiter : IDisposable
{
    private readonly ConcurrentDictionary<string, RequestHistory> _clientRequests = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, UsernameLockEntry> _usernameLocks = new(StringComparer.Ordinal);

    private readonly TimeSpan _window = TimeSpan.FromMinutes(1);
    private readonly Timer _cleanupTimer;
    private readonly Lock _cleanupGate = new();
    private const int ClientLimit = 5;

    public RateLimiter()
    {
        // Expire idle client histories even when the API receives no further
        // traffic. Each client key retains its own lock, so cleanup does not
        // serialize ordinary requests from unrelated clients.
        _cleanupTimer = new Timer(
            static state => ((RateLimiter)state!).CleanupExpiredRequestHistories(),
            this,
            _window,
            _window);
    }

    public bool TryAcquireClient(string clientKey)
    {
#if DEBUG
        // Keep local debugging and repeated manual testing unrestricted.
        // Release builds retain the per-client request limit.
        return true;
#else
        return TryAcquire(_clientRequests, clientKey, ClientLimit);
#endif
    }

    private bool TryAcquire(
        ConcurrentDictionary<string, RequestHistory> histories,
        string key,
        int limit)
    {
        var now = DateTime.UtcNow;

        while (true)
        {
            var history = histories.GetOrAdd(key, static _ => new RequestHistory());

            lock (history.Gate)
            {
                // A cleanup pass may have retired this entry after this caller
                // fetched it. Retry against the current dictionary entry.
                if (history.IsRetired)
                    continue;

                RemoveExpiredRequests(history.Requests, now);

                if (history.Requests.Count >= limit)
                    return false;

                history.Requests.Enqueue(now);
                return true;
            }
        }
    }

    /// <summary>
    /// Prevents two expensive generations for the same username from running
    /// simultaneously. This is an in-flight concurrency guard, not a rate limit.
    /// The method is synchronous because the semaphore is only polled with Wait(0).
    /// Idle entries are removed and their semaphores disposed immediately.
    /// </summary>
    public bool TryAcquireUsernameLock(string username)
    {
        while (true)
        {
            var entry = _usernameLocks.GetOrAdd(username, static _ => new UsernameLockEntry());

            lock (entry.Gate)
            {
                if (entry.IsRetired)
                    continue;

                entry.ReferenceCount++;

                if (entry.Semaphore.Wait(0))
                    return true;

                // The active holder retains the remaining reference. Failed
                // attempts never leave an idle entry behind.
                entry.ReferenceCount--;
                return false;
            }
        }
    }

    public void ReleaseUsernameLock(string username)
    {
        if (!_usernameLocks.TryGetValue(username, out var entry))
            return;

        lock (entry.Gate)
        {
            // Ignore a stale lookup or duplicate release after this entry was
            // retired and removed from the dictionary.
            if (entry.IsRetired)
                return;

            entry.Semaphore.Release();
            entry.ReferenceCount--;

            if (entry.ReferenceCount != 0)
                return;

            entry.IsRetired = true;
            RemoveExact(_usernameLocks, username, entry);
            entry.Semaphore.Dispose();
        }
    }

    private void CleanupExpiredRequestHistories()
    {
        // Timer callbacks can overlap when a sweep takes longer than the
        // interval. Serialize sweeps, but not normal per-key acquisitions.
        lock (_cleanupGate)
        {
            var now = DateTime.UtcNow;
            CleanupHistories(_clientRequests, now);
        }
    }

    private void CleanupHistories(
        ConcurrentDictionary<string, RequestHistory> histories,
        DateTime now)
    {
        foreach (var pair in histories)
        {
            var history = pair.Value;

            lock (history.Gate)
            {
                if (history.IsRetired)
                {
                    RemoveExact(histories, pair.Key, history);
                    continue;
                }

                RemoveExpiredRequests(history.Requests, now);

                if (history.Requests.Count != 0)
                    continue;

                history.IsRetired = true;
                RemoveExact(histories, pair.Key, history);
            }
        }
    }

    private void RemoveExpiredRequests(Queue<DateTime> queue, DateTime now)
    {
        while (queue.Count > 0 && now - queue.Peek() >= _window)
            queue.Dequeue();
    }

    private static void RemoveExact<TValue>(
        ConcurrentDictionary<string, TValue> dictionary,
        string key,
        TValue value)
        where TValue : class =>
        ((ICollection<KeyValuePair<string, TValue>>)dictionary)
            .Remove(new KeyValuePair<string, TValue>(key, value));

    public void Dispose()
    {
        _cleanupTimer.Dispose();
        GC.SuppressFinalize(this);
    }

    private sealed class RequestHistory
    {
        public object Gate { get; } = new();
        public Queue<DateTime> Requests { get; } = new();
        public bool IsRetired { get; set; }
    }

    private sealed class UsernameLockEntry
    {
        public object Gate { get; } = new();
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int ReferenceCount { get; set; }
        public bool IsRetired { get; set; }
    }
}
