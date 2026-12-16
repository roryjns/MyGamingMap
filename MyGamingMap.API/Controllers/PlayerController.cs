using Microsoft.AspNetCore.Mvc;
using MyGamingMap.API.Services;
using MyGamingMap.API.Exceptions;
using MyGamingMap.API.Models.Requests;
using MyGamingMap.API.Services.EraSummaries;

namespace MyGamingMap.API.Controllers;

[ApiController]
[Route("api")]
public class PlayerController(
    PlayerService playerService,
    RateLimiter rateLimiter,
    EraSummaryCacheService summaryCache,
    IHostApplicationLifetime applicationLifetime) : ControllerBase
{
    private readonly PlayerService playerService = playerService;
    private readonly RateLimiter rateLimiter = rateLimiter;
    private readonly EraSummaryCacheService summaryCache = summaryCache;

    [HttpGet("{username}/analytics")]
    public async Task<IActionResult> GetAnalytics(string username)
    {
        username = username.Trim().ToLowerInvariant();

        var clientKey =
            HttpContext.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";

        if (!rateLimiter.TryAcquireUsernameLock(username))
        {
            return Conflict(new
            {
                message = "Analytics are currently already being generated for this user."
            });
        }

        try
        {
            if (!rateLimiter.TryAcquireClient(clientKey))
            {
                return StatusCode(StatusCodes.Status429TooManyRequests, new
                {
                    message = "Too many requests sent recently. Please try again later."
                });
            }

            return await Execute(() => playerService.GetAnalytics(username, HttpContext.RequestAborted));
        }
        finally
        {
            rateLimiter.ReleaseUsernameLock(username);
        }
    }

    [HttpGet("{username}/map")]
    public async Task<IActionResult> GetMapAsync(string username)
    {
        username = username.Trim().ToLowerInvariant();

        var clientKey =
            HttpContext.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";

        if (!rateLimiter.TryAcquireUsernameLock(username))
        {
            return Conflict(new
            {
                message = "A map is currently already being generated for this user."
            });
        }

        try
        {
            if (!rateLimiter.TryAcquireClient(clientKey))
            {
                return StatusCode(StatusCodes.Status429TooManyRequests, new
                {
                    message = "Too many requests sent recently. Please try again later."
                });
            }

            return await Execute(() => playerService.GetMapAsync(username, HttpContext.RequestAborted));
        }
        finally
        {
            rateLimiter.ReleaseUsernameLock(username);
        }
    }

    [HttpGet("summary-jobs/{jobId:guid}")]
    public async Task<IActionResult> GetSummaryJob(Guid jobId)
    {
        var job = await summaryCache.GetJobAsync(jobId, HttpContext.RequestAborted);
        if (job is null)
            return NotFound(new { message = "Summary-generation job was not found." });

        return Ok(job);
    }

    [HttpGet("benchmark-test")]
    public async Task<IActionResult> BenchmarkTest()
    {
        if (!HttpContext.RequestServices
            .GetRequiredService<IWebHostEnvironment>()
            .IsDevelopment())
        {
            return NotFound();
        }

        await playerService.BenchmarkTest(applicationLifetime.ApplicationStopping);
        return Ok();
    }

    [HttpPost("update-npsso")]
    public async Task<IActionResult> RefreshNPSSO([FromBody] UpdateNpssoRequest request)
    {
        var clientKey =
            HttpContext.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";

        // NPSSO replacement performs external authentication requests and
        // changes the application's shared PSN credentials. Apply the same
        // per-client request limit as the other expensive API operations.
        if (!rateLimiter.TryAcquireClient(clientKey))
        {
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                message = "Too many requests sent recently. Please try again later."
            });
        }

        try
        {
            await playerService.UpdateNPSSO(
                request.Npsso,
                HttpContext.RequestAborted);
            return Ok();
        }
        catch (InvalidNpssoException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (RateLimitExceededException ex)
        {
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { message = ex.Message });
        }
    }

    /// Wraps a service call and translates known exceptions into
    /// consistent HTTP responses. Any other exception is rethrown
    /// so the framework surfaces it as a 500.
    private async Task<IActionResult> Execute<T>(Func<Task<T>> action)
    {
        try
        {
            var result = await action();
            return Ok(result);
        }
        catch (PlayerNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (NoGamesFoundException ex)
        {
            return UnprocessableEntity(new { message = ex.Message });
        }
        catch (PSNAuthenticationFailed ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = ex.Message });
        }
        catch (RateLimitExceededException ex)
        {
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { message = ex.Message });
        }
    }
}