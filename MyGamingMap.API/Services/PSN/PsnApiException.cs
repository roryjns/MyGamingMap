using System.Net;

namespace MyGamingMap.API.Services.PSN;

/// <summary>
/// Represents an unsuccessful HTTP response from a PlayStation Network API.
/// The response body is deliberately not included in the exception message,
/// because upstream error payloads should not be copied into application logs.
/// </summary>
public sealed class PsnApiException : HttpRequestException
{
    public TimeSpan? RetryAfter { get; }

    public PsnApiException(
        HttpStatusCode statusCode,
        TimeSpan? retryAfter = null)
        : base(
            $"The PSN API returned HTTP {(int)statusCode} ({statusCode}).",
            inner: null,
            statusCode)
    {
        RetryAfter = retryAfter;
    }
}
