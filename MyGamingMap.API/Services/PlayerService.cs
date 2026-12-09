using MyGamingMap.API.Models.DTOs;
using System.Diagnostics;
using System.Text.Json;
using MyGamingMap.API.Exceptions;

namespace MyGamingMap.API.Services;

public class PlayerService(PSNService psnService, IGDBService igdbService, MapService mapService)
{
    private readonly PSNService psnService = psnService;
    private readonly IGDBService igdbService = igdbService;
    private readonly MapService mapService = mapService;

    public async Task<Analytics?> GetAnalytics(string username, CancellationToken ct = default)
    {
        var totalStopwatch = Stopwatch.StartNew();
        var playerData = await PreparePlayerDataAsync(username, ct);

        // Tier-list and Hall of Fame calculations are independent of map
        // construction, so calculate them alongside it.
        var tierListTask = Task.Run(
            () => TierListService.CalculateTierList(
                playerData.EnrichedGames,
                playerData.DistinctGames),
            ct);

        var hallOfFameTask = Task.Run(
            () => HallOfFameService.CalculateHallOfFame(
                playerData.EnrichedGames,
                playerData.DistinctGames),
            ct);

        var stopwatch = Stopwatch.StartNew();
        var map = await mapService.BuildMapAsync(
            playerData.EnrichedGames,
            playerData.DistinctGames,
            ct);
        stopwatch.Stop();
        Console.WriteLine($"MapService.BuildMap: {stopwatch.ElapsedMilliseconds} ms");

        stopwatch.Restart();
        var tierList = await tierListTask;
        stopwatch.Stop();
        Console.WriteLine($"TierList wait: {stopwatch.ElapsedMilliseconds} ms");

        stopwatch.Restart();
        var hallOfFame = await hallOfFameTask;
        stopwatch.Stop();
        Console.WriteLine($"HallOfFame calculation: {stopwatch.ElapsedMilliseconds} ms");

        var analytics = new Analytics
        {
            Username = playerData.Username,
            Map = map,
            HallOfFame = hallOfFame,
            TierList = tierList,
        };

        totalStopwatch.Stop();
        Console.WriteLine($"Total GetAnalytics execution: {totalStopwatch.ElapsedMilliseconds} ms");
        return analytics;
    }

    public async Task<Map> GetMapAsync(string username, CancellationToken ct = default)
    {
        var playerData = await PreparePlayerDataAsync(username, ct);

        var stopwatch = Stopwatch.StartNew();
        var map = await mapService.BuildMapAsync(
            playerData.EnrichedGames,
            playerData.DistinctGames,
            ct);
        stopwatch.Stop();
        Console.WriteLine($"Total GetMap execution: {stopwatch.ElapsedMilliseconds} ms");

        return map;
    }

    /// <summary>
    /// Retrieves the player's PSN games, enriches them with IGDB data, and
    /// creates the concept-level collection shared by the analytics features.
    /// Keep this pipeline in one place so /analytics and /map apply identical
    /// validation and enrichment rules.
    /// </summary>
    private async Task<PreparedPlayerData> PreparePlayerDataAsync(string username, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var stopwatch = Stopwatch.StartNew();
        var playerResult = await psnService.GetPlayerGames(username, cancellationToken: ct);
        stopwatch.Stop();
        Console.WriteLine($"PSNService.GetPlayerGames: {stopwatch.ElapsedMilliseconds} ms");

        // Do not continue into enrichment after the PSN subprocess has been
        // stopped or the request has been cancelled.
        ct.ThrowIfCancellationRequested();
        ThrowIfPSNFailed(playerResult);

        if (playerResult.Games.Count == 0)
            throw new NoGamesFoundException();

        stopwatch.Restart();
        var enrichedGames = await igdbService.GetEnrichedGames(playerResult.Games, ct);
        stopwatch.Stop();
        Console.WriteLine($"IGDBService.GetEnrichedGames: {stopwatch.ElapsedMilliseconds} ms");

        // The IGDB SDK cannot abort an already-started query, but queued
        // requests, retry waits and all following database work observe ct.
        ct.ThrowIfCancellationRequested();

        stopwatch.Restart();
        var distinctGames = EnrichedGameHelper.MergeByConceptId(enrichedGames);
        stopwatch.Stop();
        Console.WriteLine($"EnrichedGameHelper.MergeByConceptId: {stopwatch.ElapsedMilliseconds} ms");

        return new PreparedPlayerData(
            playerResult.Username,
            enrichedGames,
            distinctGames);
    }

    private sealed record PreparedPlayerData(
        string? Username,
        List<EnrichedPlayerGame> EnrichedGames,
        List<EnrichedPlayerGame> DistinctGames);

    public async Task BenchmarkTest(CancellationToken ct = default)
    {
        var json = await File.ReadAllTextAsync("psn_top_10000.json", ct);
        List<string> usernames = JsonSerializer.Deserialize<List<string>>(json) ?? [];
        const string resultsFile = "benchmark_results.jsonl";
        const string progressFile = "benchmark_progress.txt";

        int startIndex = 0;

        if (File.Exists(progressFile))
        {
            startIndex = int.Parse(await File.ReadAllTextAsync(progressFile, ct));
            Console.WriteLine($"Resuming from user {startIndex}");
        }
        else
        {
            await File.WriteAllTextAsync(resultsFile, string.Empty, ct);
            Console.WriteLine("Starting new benchmark — previous results cleared.");
        }

        int successfulProfiles = 0;

        for (int i = startIndex; successfulProfiles < 5000; i++)
        {
            ct.ThrowIfCancellationRequested();
            var user = usernames[i];
            var playerResult = await psnService.GetPlayerGames(user, cancellationToken: ct);

            ThrowIfPSNFailed(playerResult);

            if (playerResult.Games.Count == 0) continue;

            var result = await igdbService.GetIGDBGamesBenchmark(playerResult.Games, ct);

            if (result.ProfileGames > 0)
            {
                // Write one JSON object per profile.
                await File.AppendAllTextAsync(
                    resultsFile,
                    JsonSerializer.Serialize(new
                    {
                        Username = user,
                        Timestamp = DateTime.UtcNow,
                        Result = result
                    }) + Environment.NewLine,
                    ct);

                successfulProfiles++;
            }

            // Only advance after successful processing.
            await File.WriteAllTextAsync(progressFile, (i + 1).ToString(), ct);
        }

        ct.ThrowIfCancellationRequested();
        File.Delete(progressFile);
        Console.WriteLine("Benchmark test complete");
    }

    public async Task UpdateNPSSO(string npsso, CancellationToken ct = default)
    {
        await psnService.UpdateNPSSO(npsso, ct);
    }

    private static void ThrowIfPSNFailed(PlayerGamesResult playerResult)
    {
        if (playerResult.Found) return;

        if (playerResult.Auth == false)
            throw new PSNAuthenticationFailed();

        throw new PlayerNotFoundException();
    }
}
