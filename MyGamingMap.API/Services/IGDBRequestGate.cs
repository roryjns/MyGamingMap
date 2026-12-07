using Polly.RateLimit;

namespace MyGamingMap.API.Services;

/// <summary>
/// Coordinates IGDB requests across all scoped IGDBService instances in this
/// application process. IGDB's minimum request spacing must not be enforced
/// independently for each incoming player request.
/// </summary>
public sealed class IGDBRequestGate
{
    private static readonly TimeSpan MinimumRequestInterval = TimeSpan.FromMilliseconds(250);

    private readonly SemaphoreSlim semaphore = new(1, 1);
    private DateTime lastRequestUtc = DateTime.MinValue;

    /// <summary>
    /// Runs one IGDB request at a time and spaces request starts across the
    /// application. Cancellation is honoured while waiting for the gate and
    /// during delays. The IGDB SDK call itself does not accept a cancellation
    /// token, so an already-started request is allowed to finish before the
    /// gate is released.
    /// </summary>
    public async Task<T> ExecuteAsync<T>(
        Func<Task<T>> request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        await semaphore.WaitAsync(cancellationToken);

        try
        {
            await WaitForRequestSlotAsync(cancellationToken);

            try
            {
                var result = await request();
                cancellationToken.ThrowIfCancellationRequested();
                return result;
            }
            catch (RateLimitRejectedException exception)
            {
                if (exception.RetryAfter > TimeSpan.Zero)
                    await Task.Delay(exception.RetryAfter, cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                // The retry is another request start and becomes the new
                // reference point for the application's spacing interval.
                lastRequestUtc = DateTime.UtcNow;
                var retryResult = await request();
                cancellationToken.ThrowIfCancellationRequested();
                return retryResult;
            }
        }
        finally
        {
            semaphore.Release();
        }
    }

    private async Task WaitForRequestSlotAsync(CancellationToken cancellationToken)
    {
        var elapsed = DateTime.UtcNow - lastRequestUtc;
        var remaining = MinimumRequestInterval - elapsed;

        if (remaining > TimeSpan.Zero)
            await Task.Delay(remaining, cancellationToken);

        lastRequestUtc = DateTime.UtcNow;
    }
}
