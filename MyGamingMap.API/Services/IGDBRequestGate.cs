using System.Net.Sockets;
using Polly.RateLimit;

namespace MyGamingMap.API.Services;

/// <summary>
/// Coordinates IGDB requests across all scoped IGDBService instances in this
/// application process. Requests are serialized and spaced globally, with
/// transient transport failures retried individually rather than restarting
/// an entire player's enrichment pipeline.
/// </summary>
public sealed class IGDBRequestGate(ILogger<IGDBRequestGate> logger)
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan MinimumRequestInterval = TimeSpan.FromMilliseconds(250);

    private readonly SemaphoreSlim semaphore = new(1, 1);
    private DateTime lastRequestUtc = DateTime.MinValue;

    /// <summary>
    /// Runs one IGDB request at a time and spaces request starts across the
    /// application. Cancellation is honoured while waiting for the gate and
    /// during retry delays. The IGDB SDK call itself does not accept a
    /// cancellation token, so an already-started request is allowed to finish.
    /// A connection reset retries only this request, not the whole profile.
    /// </summary>
    public async Task<T> ExecuteAsync<T>(
        Func<Task<T>> request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        await semaphore.WaitAsync(cancellationToken);

        try
        {
            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                await WaitForRequestSlotAsync(cancellationToken);

                try
                {
                    var result = await request();
                    cancellationToken.ThrowIfCancellationRequested();
                    return result;
                }
                catch (RateLimitRejectedException exception) when (!cancellationToken.IsCancellationRequested)
                {
                    if (attempt == MaxAttempts)
                        throw;

                    var delay = exception.RetryAfter > TimeSpan.Zero
                        ? exception.RetryAfter
                        : GetBackoff(attempt);

                    logger.LogWarning(
                        exception,
                        "IGDB rate limit rejected request attempt {Attempt}/{MaxAttempts}; retrying in {DelaySeconds:0.##}s.",
                        attempt,
                        MaxAttempts,
                        delay.TotalSeconds);

                    await Task.Delay(delay, cancellationToken);
                }
                catch (Exception exception) when (
                    !cancellationToken.IsCancellationRequested && IsTransientTransportFailure(exception))
                {
                    if (attempt == MaxAttempts)
                    {
                        logger.LogError(
                            exception,
                            "IGDB request failed after {MaxAttempts} attempts due to a transient transport failure.",
                            MaxAttempts);
                        throw;
                    }

                    var delay = GetBackoff(attempt);
                    logger.LogWarning(
                        exception,
                        "Transient IGDB transport failure on request attempt {Attempt}/{MaxAttempts}; retrying in {DelaySeconds:0.##}s.",
                        attempt,
                        MaxAttempts,
                        delay.TotalSeconds);

                    await Task.Delay(delay, cancellationToken);
                }
            }

            throw new InvalidOperationException("IGDB request retry loop exited unexpectedly.");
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

    private static TimeSpan GetBackoff(int attempt) =>
        TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, attempt)));

    private static bool IsTransientTransportFailure(Exception exception)
    {
        // HttpRequestException commonly wraps SocketException (including
        // Windows WSAECONNRESET / 10054). Check the full exception chain so
        // wrapped transport failures are still recognised.
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is HttpRequestException or IOException or SocketException or TimeoutException)
                return true;

            if (current is TaskCanceledException)
                return true;
        }

        return false;
    }
}
