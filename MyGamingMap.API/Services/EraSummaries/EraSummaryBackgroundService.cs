using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services.EraSummaries;

/// <summary>
/// Generates era labels and summaries after the map response has been sent.
/// The request cancellation token is deliberately not carried into this work.
/// </summary>
public sealed class EraSummaryBackgroundService(
    EraSummaryWorkQueue workQueue,
    IServiceScopeFactory scopeFactory,
    ILogger<EraSummaryBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var workItem in workQueue.ReadAllAsync(stoppingToken))
        {
            using var scope = scopeFactory.CreateScope();
            var summaryCache = scope.ServiceProvider
                .GetRequiredService<EraSummaryCacheService>();

            try
            {
                // Only the process that owns the persisted job ID may run it.
                // This also makes duplicate queue deliveries harmless.
                var claimed = await summaryCache.TryMarkProcessingAsync(
                    workItem.MapHash,
                    workItem.JobId,
                    stoppingToken);

                if (!claimed)
                {
                    logger.LogInformation(
                        "Skipping era-summary job {JobId} for map {MapHash}; its claim is no longer active",
                        workItem.JobId,
                        workItem.MapHash);
                    continue;
                }

                // Resolve the OpenAI-backed service only when there is actual
                // work, so Development can run with generation disabled.
                var summaryService = scope.ServiceProvider
                    .GetRequiredService<IEraSummaryService>();

                var summaries = await summaryService.SummariseAllAsync(
                    workItem.Facts,
                    stoppingToken);

                var updates = new List<EraSummaryUpdate>(workItem.Facts.Count);
                var resultCount = Math.Min(workItem.Facts.Count, summaries.Count);

                for (var i = 0; i < resultCount; i++)
                {
                    if (summaries[i] is not { } summary)
                        continue;

                    updates.Add(new EraSummaryUpdate(
                        workItem.Facts[i].Start,
                        summary.Label,
                        summary.Summary));
                }

                if (summaries.Count != workItem.Facts.Count || updates.Count != workItem.Facts.Count)
                {
                    logger.LogWarning(
                        "Summary job {JobId} returned {ResultCount} valid results for {EraCount} eras",
                        workItem.JobId,
                        updates.Count,
                        workItem.Facts.Count);
                }

                var stored = await summaryCache.MarkCompletedAsync(
                    workItem.MapHash,
                    workItem.JobId,
                    updates,
                    stoppingToken);

                if (!stored)
                {
                    logger.LogWarning(
                        "Era-summary job {JobId} finished after its map claim had been replaced; results were not cached",
                        workItem.JobId);
                    continue;
                }

                logger.LogInformation(
                    "Completed era-summary job {JobId} for map {MapHash}: generated text for {ResultCount}/{EraCount} eras",
                    workItem.JobId,
                    workItem.MapHash,
                    updates.Count,
                    workItem.Facts.Count);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // A pending/processing claim is recoverable after its lease
                // expires if the API is stopped during generation.
                throw;
            }
            catch (Exception ex)
            {
                try
                {
                    await summaryCache.MarkFailedAsync(
                        workItem.MapHash,
                        workItem.JobId,
                        CancellationToken.None);
                }
                catch (Exception updateException)
                {
                    logger.LogError(updateException,
                        "Could not mark failed era-summary job {JobId} as failed",
                        workItem.JobId);
                }

                logger.LogError(ex,
                    "Era-summary job {JobId} for map {MapHash} failed",
                    workItem.JobId,
                    workItem.MapHash);
            }
        }
    }
}
