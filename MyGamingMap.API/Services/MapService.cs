using System.Diagnostics;
using MyGamingMap.API.Models.DTOs;
using MyGamingMap.API.Services.EraComponents;
using MyGamingMap.API.Services.EraSummaries;

namespace MyGamingMap.API.Services;

public class MapService(
    EraSummaryCacheService summaryCache,
    EraSummaryWorkQueue summaryWorkQueue,
    IConfiguration configuration,
    ILogger<MapService> logger)
{
    private readonly EraSummaryCacheService _summaryCache = summaryCache;
    private readonly EraSummaryWorkQueue _summaryWorkQueue = summaryWorkQueue;
    private readonly ILogger<MapService> _logger = logger;
    private readonly bool _generateEraSummaries =
        configuration.GetValue<bool>("Map:GenerateEraSummaries");
    private readonly int _summaryCacheVersion =
        configuration.GetValue<int>("Map:SummaryCacheVersion", 1);

    public async Task<Map> BuildMapAsync(
        List<EnrichedPlayerGame> enrichedGames,
        List<EnrichedPlayerGame> distinctGames,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var totalTimer = Stopwatch.StartNew();

        var monthlyAnalytics = CalculateMonthlyAnalytics(enrichedGames);
        var monthlyAnalyticsMs = totalTimer.ElapsedMilliseconds;

        // Build, prune, smooth and normalise the monthly feature matrix.
        var stageTimer = Stopwatch.StartNew();
        var builder = new FeatureMatrixBuilder();
        var matrix = builder.Build(monthlyAnalytics);
        var matrixBuildMs = stageTimer.ElapsedMilliseconds;

        stageTimer.Restart();

        var pruner = new FeaturePruner(new FeaturePruningOptions
        {
            // Remove a feature if its variance is below this
            MinVariance = 0.05,

            // Remove a category feature if it makes up less than 1% of the category's total hours
            MinDimensionHourFraction = 0.01,

            // Only keep the top N category features by hours played
            DimensionCaps = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["Developer"] = 15,
                ["Publisher"] = 10,
                ["Franchise"] = 15,
            },

        });

        var pruned = pruner.Prune(matrix);
        var pruneMs = stageTimer.ElapsedMilliseconds;

        stageTimer.Restart();
        var smoother = new FeatureSmoother(new SmoothingOptions
        {
            WindowSize = 3,
            Centered = true
        });

        var smoothed = smoother.Smooth(pruned);
        var smoothMs = stageTimer.ElapsedMilliseconds;

        stageTimer.Restart();
        var normalizer = new FeatureNormalizer();
        var normalized = normalizer.ZScore(smoothed);
        var normalizeMs = stageTimer.ElapsedMilliseconds;

        // Segment the monthly feature matrix.
        var minEraMonths = 4;
        int nMonths = normalized.Months.Count;

        if (nMonths < 6)
        {
            var singleEra = new Map
            {
                Eras =
                [
                    new()
                    {
                        Start = normalized.Months[0],
                        End = normalized.Months[^1].AddMonths(1),
                        MonthCount = nMonths,
                    }
                ]
            };

            var singleEraAnalyticsTimer = Stopwatch.StartNew();
            var singleEraAnalytics = CalculateEraAnalytics(
                singleEra, enrichedGames, distinctGames);
            var singleEraAnalyticsMs = singleEraAnalyticsTimer.ElapsedMilliseconds;

            var populateTimer = Stopwatch.StartNew();
            var populatedSingleEraMap = await PopulateMapAsync(singleEra, singleEraAnalytics, ct);
            var populateMs = populateTimer.ElapsedMilliseconds;

            _logger.LogInformation(
                "Map build timings (single era): games {GameCount}; months {MonthCount}; features {FeatureCount}; " +
                "monthly analytics {MonthlyMs} ms; matrix build {MatrixBuildMs} ms; prune {PruneMs} ms; " +
                "smooth {SmoothMs} ms; normalize {NormalizeMs} ms; era analytics {EraAnalyticsMs} ms; " +
                "component/summary population {PopulateMs} ms; total {TotalMs} ms",
                enrichedGames.Count, nMonths, normalized.FeatureNames.Count,
                monthlyAnalyticsMs,
                matrixBuildMs, pruneMs, smoothMs, normalizeMs, singleEraAnalyticsMs, populateMs,
                totalTimer.ElapsedMilliseconds);

            return populatedSingleEraMap;
        }

        if (nMonths <= 12) minEraMonths = 3;

        stageTimer.Restart();
        double total = TotalSS(normalized);
        var totalSsMs = stageTimer.ElapsedMilliseconds;

        var curve = new List<(int K, double Within, double Between, double CH, IReadOnlyList<int> Segs)>();
        var segmentationTimer = Stopwatch.StartNew();

        int maxK = Math.Min(8, nMonths / minEraMonths);
        var segmentations = OptimalPartitioningSegmenter.SegmentRange(
            normalized,
            minK: 2,
            maxK: maxK,
            minEraMonths: minEraMonths);

        var segmentationMs = segmentationTimer.ElapsedMilliseconds;
        _logger.LogInformation(
            "Map segmentation shared DP completed in {ElapsedMs} ms (K={MinK}-{MaxK}; {MonthCount} months, {FeatureCount} features)",
            segmentationMs, 2, maxK, nMonths, normalized.FeatureNames.Count);

        for (int K = 2; K <= maxK; K++)
        {
            var (segs, within) = segmentations[K];
            double between = total - within;
            double ch = between / (within / (nMonths - K)) / (K - 1);
            curve.Add((K, within, between, ch, segs));
        }

        Console.WriteLine("K\tWithinSS\t\tBetweenSS\t\tCH");
        for (int i = 0; i < curve.Count; i++)
        {
            var (K, Within, Between, CH, Segs) = curve[i];
            Console.WriteLine($"{K}\t{Within:F4}\t\t{Between:F4}\t\t{CH:F4}\t\t");
        }

        var best = curve.OrderByDescending(c => c.CH).First();

        Console.WriteLine($"\nBest K by CH: {best.K} (CH={best.CH:F4})");

        // Analyze the base segmentation and get per-era shares.
        stageTimer.Restart();
        var baseShares = AnalyzeEras(normalized, best.Segs);
        var eraShareAnalysisMs = stageTimer.ElapsedMilliseconds;

        IReadOnlyList<int> finalSegs;

        // Split eras with a disproportionate share of CH into additional eras
        // Generally produces a better narrative at the cost of statistical optimality
        if (best.K >= 5)
        {
            finalSegs = best.Segs;
        }
        else
        {
            double threshold = 1.25 / best.K;
            int highShareCount = baseShares.Count(s => s > threshold);
            int kTarget = Math.Min(best.K + highShareCount, 9);

            Console.WriteLine(
                $"Base K = {best.K}, threshold = {threshold:P1}, " +
                $"high-share eras = {highShareCount}, K_target = {kTarget}");

            finalSegs = curve.First(c => c.K == kTarget).Segs;
        }

        // Build the list of era objects from the final segmentation.
        stageTimer.Restart();
        var map = BuildMap(normalized, finalSegs);
        var mapConstructionMs = stageTimer.ElapsedMilliseconds;

        // Calculate the analytics for each era based on the games that were played during that era.
        var eraAnalyticsTimer = Stopwatch.StartNew();
        var eraAnalytics = CalculateEraAnalytics(map, enrichedGames, distinctGames);

        var gameCounts = eraAnalytics
            .Select((a, i) => (Index: i, Count: a.MergedGamesStarted.Count))   // or whatever "games in this era" is called
            .ToList();

        var undersized = gameCounts.Where(x => x.Count < 3).ToList();
        if (undersized.Count > 0)
        {
            // Remove the boundary that isolates each undersized era, merging it into
            // its neighbour. finalSegs is a list of boundaries; removing a boundary
            // merges the two adjacent segments.
            var merged = MergeBoundaries(finalSegs, undersized.Select(x => x.Index).ToList());

            // Re-run with the coarser segmentation.
            stageTimer.Restart();
            map = BuildMap(normalized, merged);
            mapConstructionMs += stageTimer.ElapsedMilliseconds;

            eraAnalytics = CalculateEraAnalytics(map, enrichedGames, distinctGames);

            // If the merge produced a new undersized era (unlikely, but possible if
            // two small eras were adjacent), repeat, or accept the result.
        }
        var eraAnalyticsMs = eraAnalyticsTimer.ElapsedMilliseconds;

        // Determine map components (quiz questions etc) for each era based on the era analytics.
        ct.ThrowIfCancellationRequested();
        var populateMapTimer = Stopwatch.StartNew();
        var populatedMap = await PopulateMapAsync(map, eraAnalytics, ct);
        var populateMapMs = populateMapTimer.ElapsedMilliseconds;

        _logger.LogInformation(
            "Map build timings: games {GameCount}; distinct games {DistinctGameCount}; months {MonthCount}; " +
            "raw features {RawFeatureCount}; retained features {FeatureCount}; eras {EraCount}; " +
            "monthly analytics {MonthlyMs} ms; matrix build {MatrixBuildMs} ms; prune {PruneMs} ms; " +
            "smooth {SmoothMs} ms; normalize {NormalizeMs} ms; total SS {TotalSsMs} ms; " +
            "segmentation {SegmentationMs} ms; era share analysis {EraShareAnalysisMs} ms; " +
            "map construction {MapConstructionMs} ms; era analytics {EraAnalyticsMs} ms; " +
            "component/summary population {PopulateMapMs} ms; total {TotalMs} ms",
            enrichedGames.Count, distinctGames.Count, nMonths, matrix.FeatureNames.Count,
            normalized.FeatureNames.Count, populatedMap.Eras.Count,
            monthlyAnalyticsMs,
            matrixBuildMs, pruneMs, smoothMs, normalizeMs, totalSsMs, segmentationMs,
            eraShareAnalysisMs, mapConstructionMs, eraAnalyticsMs, populateMapMs,
            totalTimer.ElapsedMilliseconds);

        return populatedMap;
    }

    private sealed class MonthlyGameBucket
    {
        public List<(EnrichedPlayerGame Game, double Hours)> GamesWithHours { get; } = [];
        public int ActiveGamesCount { get; set; }
        public int GamesStarted { get; set; }
        public int GamesEnded { get; set; }
        public int PlatinumActiveCount { get; set; }
    }

    private List<MonthlyAnalytic> CalculateMonthlyAnalytics(List<EnrichedPlayerGame> enrichedGames)
    {
        var monthlyTimer = Stopwatch.StartNew();
        var rangeTimer = Stopwatch.StartNew();

        // Find the date range in one pass instead of repeatedly scanning the
        // filtered collection for each minimum and maximum.
        var datedGames = new List<EnrichedPlayerGame>();
        DateTime? firstMonth = null;
        DateTime? lastMonth = null;

        foreach (var game in enrichedGames)
        {
            var firstPlayed = game.PlayerGame.FirstPlayed;
            var lastPlayed = game.PlayerGame.LastPlayed;
            if (!firstPlayed.HasValue || !lastPlayed.HasValue) continue;

            datedGames.Add(game);

            var gameFirstMonth = new DateTime(firstPlayed.Value.Year, firstPlayed.Value.Month, 1);
            var gameLastMonth = new DateTime(lastPlayed.Value.Year, lastPlayed.Value.Month, 1);

            if (!firstMonth.HasValue || gameFirstMonth < firstMonth.Value)
                firstMonth = gameFirstMonth;

            if (!lastMonth.HasValue || gameLastMonth > lastMonth.Value)
                lastMonth = gameLastMonth;
        }

        if (datedGames.Count == 0 || !firstMonth.HasValue || !lastMonth.HasValue ||
            lastMonth.Value < firstMonth.Value)
        {
            _logger.LogInformation(
                "Map monthly analytics: no dated games among {GameCount} games; date scan {ElapsedMs} ms",
                enrichedGames.Count, rangeTimer.ElapsedMilliseconds);
            return [];
        }

        var rangeScanMs = rangeTimer.ElapsedMilliseconds;
        var monthCount = ((lastMonth.Value.Year - firstMonth.Value.Year) * 12) +
                         lastMonth.Value.Month - firstMonth.Value.Month + 1;

        var buckets = new MonthlyGameBucket[monthCount];
        for (var i = 0; i < buckets.Length; i++)
            buckets[i] = new MonthlyGameBucket();

        // Allocate each game to the months in which it is active once. The old
        // implementation scanned every dated game again for every month, and
        // recalculated the same monthly hours while calculating trophy progress.
        var allocationTimer = Stopwatch.StartNew();
        long gameMonthAllocations = 0;
        foreach (var game in datedGames)
        {
            var firstPlayed = game.PlayerGame.FirstPlayed!.Value;
            var lastPlayed = game.PlayerGame.LastPlayed!.Value;
            var firstGameMonth = new DateTime(firstPlayed.Year, firstPlayed.Month, 1);
            var lastGameMonth = new DateTime(lastPlayed.Year, lastPlayed.Month, 1);

            var startIndex = GetMonthOffset(firstMonth.Value, firstGameMonth);
            var endIndex = GetMonthOffset(firstMonth.Value, lastGameMonth);
            if (endIndex < startIndex) continue;

            var monthlyHours = EstimateMonthlyHours(game);
            var hasPlatinum = game.PlayerGame.TrophyData.Any(t => t.EarnedTrophies.Platinum > 0);
            gameMonthAllocations += endIndex - startIndex + 1;

            for (var monthIndex = startIndex; monthIndex <= endIndex; monthIndex++)
            {
                var month = firstMonth.Value.AddMonths(monthIndex);
                var bucket = buckets[monthIndex];
                bucket.ActiveGamesCount++;

                if (firstPlayed >= month && firstPlayed < month.AddMonths(1))
                    bucket.GamesStarted++;

                if (lastPlayed >= month && lastPlayed < month.AddMonths(1))
                    bucket.GamesEnded++;

                if (hasPlatinum)
                    bucket.PlatinumActiveCount++;

                if (monthlyHours > 0)
                    bucket.GamesWithHours.Add((game, monthlyHours));
            }
        }

        var allocationMs = allocationTimer.ElapsedMilliseconds;

        var aggregationTimer = Stopwatch.StartNew();
        var result = new List<MonthlyAnalytic>(monthCount);
        for (var i = 0; i < monthCount; i++)
            result.Add(CalculateMonth(buckets[i], firstMonth.Value.AddMonths(i)));
        var monthAggregationMs = aggregationTimer.ElapsedMilliseconds;

        _logger.LogInformation(
            "Map monthly analytics timings: {DatedGames}/{GameCount} dated games; {MonthCount} months; " +
            "{GameMonthAllocations} game-month allocations; date scan {DateScanMs} ms; " +
            "bucket allocation {AllocationMs} ms; monthly aggregation {MonthAggregationMs} ms; total {TotalMs} ms",
            datedGames.Count, enrichedGames.Count, monthCount, gameMonthAllocations,
            rangeScanMs, allocationMs, monthAggregationMs, monthlyTimer.ElapsedMilliseconds);

        return result;
    }

    private static int GetMonthOffset(DateTime firstMonth, DateTime month) =>
        ((month.Year - firstMonth.Year) * 12) + month.Month - firstMonth.Month;

    private static MonthlyAnalytic CalculateMonth(MonthlyGameBucket bucket, DateTime month)
    {
        var gameHours = bucket.GamesWithHours;
        var hoursPlayedEstimate = 0.0;
        foreach (var entry in gameHours)
            hoursPlayedEstimate += entry.Hours;

        var newGameCutoff = month.AddMonths(-1);
        var longTailCutoff = month.AddMonths(-6);

        var newGameHours = 0.0;
        var longTailHours = 0.0;
        var topGameHours = 0.0;
        var secondGameHours = 0.0;
        var thirdGameHours = 0.0;
        var hoursConcentration = 0.0;
        var weightedTrophyProgress = 0.0;

        if (hoursPlayedEstimate > 0)
        {
            foreach (var (game, hours) in gameHours)
            {
                var firstPlayed = game.PlayerGame.FirstPlayed!.Value;

                if (firstPlayed >= newGameCutoff)
                    newGameHours += hours;

                if (firstPlayed < longTailCutoff)
                    longTailHours += hours;

                // Maintain the three largest monthly allocations without
                // allocating and sorting a separate array of every game's hours.
                if (hours >= topGameHours)
                {
                    thirdGameHours = secondGameHours;
                    secondGameHours = topGameHours;
                    topGameHours = hours;
                }
                else if (hours >= secondGameHours)
                {
                    thirdGameHours = secondGameHours;
                    secondGameHours = hours;
                }
                else if (hours > thirdGameHours)
                {
                    thirdGameHours = hours;
                }

                var share = hours / hoursPlayedEstimate;
                hoursConcentration += share * share;
                weightedTrophyProgress += hours * (GetTrophyProgress(game) / 100.0);
            }
        }

        var newGameHoursShare = hoursPlayedEstimate > 0
            ? newGameHours / hoursPlayedEstimate
            : 0;

        var longTailHoursShare = hoursPlayedEstimate > 0
            ? longTailHours / hoursPlayedEstimate
            : 0;

        var topGameHoursShare = hoursPlayedEstimate > 0
            ? topGameHours / hoursPlayedEstimate
            : 0;

        var top3GamesHoursShare = hoursPlayedEstimate > 0
            ? (topGameHours + secondGameHours + thirdGameHours) / hoursPlayedEstimate
            : 0;

        var averageTrophyProgress = hoursPlayedEstimate > 0
            ? weightedTrophyProgress / hoursPlayedEstimate
            : 0;

        var platinumActiveRatio = bucket.ActiveGamesCount > 0
            ? (double)bucket.PlatinumActiveCount / bucket.ActiveGamesCount
            : 0;

        var platformShare = BuildCategoryShare(gameHours, g => g.PlayerGame.Platform, hoursPlayedEstimate);
        var franchiseShare = BuildCategoryShare(gameHours, g => g.IGDBGame?.Franchises, hoursPlayedEstimate);

        var gameModeShare = BuildCategoryShare(
            gameHours,
            g =>
            {
                var modes = g.IGDBGame?.GameModes;

                if (modes is null || modes.Count == 0) return null;

                var hasSinglePlayer = false;
                var hasMultiplayer = false;

                foreach (var mode in modes)
                {
                    if (string.IsNullOrWhiteSpace(mode)) continue;
                    if (mode.Equals("Single player", StringComparison.OrdinalIgnoreCase)) hasSinglePlayer = true;
                    else hasMultiplayer = true;
                }

                return (hasSinglePlayer, hasMultiplayer) switch
                {
                    (true, true) => ["Single player + Multiplayer"],
                    (true, false) => ["Single player only"],
                    (false, true) => ["Multiplayer only"],
                    (false, false) => null
                };
            },
            hoursPlayedEstimate);

        var genreShare = BuildCategoryShare(gameHours, g => g.IGDBGame?.Genres, hoursPlayedEstimate);
        var themeShare = BuildCategoryShare(gameHours, g => g.IGDBGame?.Themes, hoursPlayedEstimate);
        var developerShare = BuildCategoryShare(gameHours, g => g.IGDBGame?.Developers, hoursPlayedEstimate);
        var publisherShare = BuildCategoryShare(gameHours, g => g.IGDBGame?.Publishers, hoursPlayedEstimate);
        var esrbRatingShare = BuildCategoryShare(gameHours, g => g.IGDBGame?.ESRB_Rating, hoursPlayedEstimate);
        var pegiRatingShare = BuildCategoryShare(gameHours, g => g.IGDBGame?.PEGI_Rating?.ToString(), hoursPlayedEstimate);

        var releaseYearShare = BuildCategoryShare(
            gameHours,
            g =>
            {
                var releaseDates = g.IGDBGame?.ReleaseDates;

                if (releaseDates == null || releaseDates.Count == 0) return null;

                var earliest = releaseDates
                    .Where(r => r.Date.HasValue)
                    .OrderBy(r => r.Date!.Value)
                    .FirstOrDefault();

                return earliest?.Date?.Year.ToString();
            },
            hoursPlayedEstimate);

        return new MonthlyAnalytic
        {
            Month = month,
            ActiveGamesCount = bucket.ActiveGamesCount,
            GamesStarted = bucket.GamesStarted,
            GamesEnded = bucket.GamesEnded,
            HoursPlayedEstimate = hoursPlayedEstimate,
            NewGameHoursShare = newGameHoursShare,
            LongTailHoursShare = longTailHoursShare,
            TopGameHoursShare = topGameHoursShare,
            Top3GamesHoursShare = top3GamesHoursShare,
            HoursConcentration = hoursConcentration,
            AverageTrophyProgress = averageTrophyProgress,
            PlatinumActiveCount = bucket.PlatinumActiveCount,
            PlatinumActiveRatio = platinumActiveRatio,
            PlatformShare = platformShare,
            FranchiseShare = franchiseShare,
            GameModeShare = gameModeShare,
            GenreShare = genreShare,
            ThemeShare = themeShare,
            DeveloperShare = developerShare,
            PublisherShare = publisherShare,
            EsrbRatingShare = esrbRatingShare,
            PegiRatingShare = pegiRatingShare,
            ReleaseYearShare = releaseYearShare
        };
    }

    private static double EstimateMonthlyHours(EnrichedPlayerGame game)
    {
        var first = game.PlayerGame.FirstPlayed!.Value;
        var last = game.PlayerGame.LastPlayed!.Value;

        var firstMonth = new DateTime(first.Year, first.Month, 1);
        var lastMonth = new DateTime(last.Year, last.Month, 1);

        var activeMonthCount =
            ((lastMonth.Year - firstMonth.Year) * 12) +
            lastMonth.Month - firstMonth.Month + 1;

        if (activeMonthCount <= 0) return 0;

        return (game.PlayerGame.PlayHours ?? 0) / activeMonthCount;
    }

    private static double GetTrophyProgress(EnrichedPlayerGame game)
    {
        var sets = game.PlayerGame.TrophyData;

        if (sets == null || sets.Count == 0) return 0;

        var max = 0.0;

        foreach (var set in sets) if (set.Progress > max) max = set.Progress;

        if (max < 0) max = 0;
        if (max > 100) max = 100;

        return max;
    }

    private static CategoryShare BuildCategoryShare(List<(EnrichedPlayerGame Game, double Hours)> gameHours,
    Func<EnrichedPlayerGame, List<string>?> selector, double totalHoursForMonth)
    {
        var categoryHours = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        var hoursWithCategory = 0.0;

        foreach (var (Game, Hours) in gameHours)
        {
            var categories = selector(Game);

            if (categories == null || categories.Count == 0) continue;

            var hoursPerCategory = Hours / categories.Count;
            var contributed = false;

            foreach (var category in categories)
            {
                if (string.IsNullOrWhiteSpace(category)) continue;

                contributed = true;
                categoryHours.TryGetValue(category, out var existing);
                categoryHours[category] = existing + hoursPerCategory;
            }

            if (contributed) hoursWithCategory += Hours;
        }

        if (hoursWithCategory <= 0)
        {
            return new CategoryShare
            {
                Shares = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase),
                Coverage = 0
            };
        }

        var shares = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        foreach (var kvp in categoryHours) shares[kvp.Key] = kvp.Value / hoursWithCategory;

        var coverage = totalHoursForMonth > 0 ? hoursWithCategory / totalHoursForMonth : 0;

        return new CategoryShare
        {
            Shares = shares,
            Coverage = coverage
        };
    }

    private static CategoryShare BuildCategoryShare(List<(EnrichedPlayerGame Game, double Hours)> gameHours,
    Func<EnrichedPlayerGame, string?> selector, double totalHoursForMonth)
    {
        return BuildCategoryShare(
            gameHours,
            g =>
            {
                var value = selector(g);
                return string.IsNullOrWhiteSpace(value) ? null : [value];
            },
            totalHoursForMonth);
    }

    private static double TotalSS(FeatureMatrix m)
    {
        int n = m.Values.Length, d = m.FeatureNames.Count;
        double ss = 0;
        for (int j = 0; j < d; j++)
        {
            double mean = 0;
            for (int i = 0; i < n; i++) mean += m.Values[i][j];
            mean /= n;
            for (int i = 0; i < n; i++)
            {
                double diff = m.Values[i][j] - mean;
                ss += diff * diff;
            }
        }
        return ss;
    }

    private static double[] AnalyzeEras(FeatureMatrix matrix, IReadOnlyList<int> segStarts)
    {
        var monthCount = matrix.Values.Length;
        var featureCount = matrix.FeatureNames.Count;
        var eraCount = segStarts.Count;
        var eraWithinSumSquares = new double[eraCount];

        for (var eraIndex = 0; eraIndex < eraCount; eraIndex++)
        {
            var start = segStarts[eraIndex];
            var end = eraIndex < eraCount - 1 ? segStarts[eraIndex + 1] : monthCount;
            var sumSquares = 0.0;

            for (var featureIndex = 0; featureIndex < featureCount; featureIndex++)
            {
                var mean = 0.0;
                for (var monthIndex = start; monthIndex < end; monthIndex++)
                    mean += matrix.Values[monthIndex][featureIndex];

                mean /= end - start;

                for (var monthIndex = start; monthIndex < end; monthIndex++)
                {
                    var difference = matrix.Values[monthIndex][featureIndex] - mean;
                    sumSquares += difference * difference;
                }
            }

            eraWithinSumSquares[eraIndex] = sumSquares;
        }

        var totalWithinSumSquares = eraWithinSumSquares.Sum();
        var shares = new double[eraCount];

        for (var i = 0; i < eraCount; i++)
        {
            shares[i] = totalWithinSumSquares > 1e-9
                ? eraWithinSumSquares[i] / totalWithinSumSquares
                : 0;
        }

        return shares;
    }

    private static Map BuildMap(FeatureMatrix matrix, IReadOnlyList<int> segStarts)
    {
        int n = matrix.Months.Count;
        var eras = new List<Era>(segStarts.Count);

        for (int i = 0; i < segStarts.Count; i++)
        {
            int a = segStarts[i];
            int b = (i < segStarts.Count - 1) ? segStarts[i + 1] : n;
            DateTime start = matrix.Months[a];
            DateTime end = matrix.Months[b - 1].AddMonths(1);

            eras.Add(new Era
            {
                Start = start,
                End = end,
                MonthCount = ((end.Year - start.Year) * 12) + end.Month - start.Month,
            });
        }

        return new Map { Eras = eras };
    }

    // finalSegs is boundaries: [0, b1, b2, ..., nMonths] (K+1 values for K eras).
    // Merging era i (0-based) means removing the boundary at index i+1 (the start
    // of era i+1), which folds era i+1 into era i. For the last era, remove the
    // boundary at index i (the start of era i), folding era i into era i-1.
    private static List<int> MergeBoundaries(
        IReadOnlyList<int> boundaries,
        IReadOnlyList<int> eraIndicesToMerge)
    {
        // Collect the boundary indices to remove, dedupe, and remove them.
        // For era i, remove boundaries[i+1] unless i is the last era, in which
        // case remove boundaries[i].
        var remove = new HashSet<int>();
        foreach (var i in eraIndicesToMerge)
        {
            var boundaryIdx = i < boundaries.Count - 2 ? i + 1 : i;
            remove.Add(boundaryIdx);
        }

        return boundaries.Where((_, idx) => !remove.Contains(idx)).ToList();
    }

    private List<EraAnalytics> CalculateEraAnalytics(
        Map map,
        List<EnrichedPlayerGame> enrichedGames,
        List<EnrichedPlayerGame> distinctGames)
    {
        var analyticsTimer = Stopwatch.StartNew();
        var longTailTimer = Stopwatch.StartNew();
        var eraAnalytics = new List<EraAnalytics>(map.Eras.Count);

        // This candidate set is identical for every era, so filter it once.
        // Take(4) intentionally preserves the original input ordering.
        var longTailGames = distinctGames
            .Where(game =>
                game.PlayerGame.FirstPlayed.HasValue &&
                game.PlayerGame.LastPlayed.HasValue &&
                (game.PlayerGame.LastPlayed.Value - game.PlayerGame.FirstPlayed.Value).TotalDays >= 365)
            .Take(4)
            .ToList();
        var longTailPreparationMs = longTailTimer.ElapsedMilliseconds;

        foreach (var era in map.Eras)
        {
            var eraTimer = Stopwatch.StartNew();
            var classificationTimer = Stopwatch.StartNew();
            var gamesStartedInEra = new List<EnrichedPlayerGame>();
            var containedGames = new List<EnrichedPlayerGame>();
            var completedGames = new List<EnrichedPlayerGame>();

            var uniqueConceptIds = new HashSet<int>();
            var gamesWithoutConceptId = 0;

            var developers = new HashSet<string?>(StringComparer.OrdinalIgnoreCase);
            var publishers = new HashSet<string?>(StringComparer.OrdinalIgnoreCase);
            var franchises = new HashSet<string?>(StringComparer.OrdinalIgnoreCase);

            var ps3GamesPlayed = 0;
            var psVitaGamesPlayed = 0;
            var ps4GamesPlayed = 0;
            var ps5GamesPlayed = 0;

            EnrichedPlayerGame? lastGameBefore = null;
            DateTime? lastPlayedBefore = null;
            EnrichedPlayerGame? firstGameAfter = null;
            DateTime? firstPlayedAfter = null;

            // Classify each enriched game once for this era. Several former LINQ
            // pipelines independently scanned the same collection for these
            // overlapping sets and their summary counts.
            foreach (var game in enrichedGames)
            {
                var playerGame = game.PlayerGame;
                var firstPlayed = playerGame.FirstPlayed;
                var lastPlayed = playerGame.LastPlayed;

                if (firstPlayed.HasValue)
                {
                    var firstDate = firstPlayed.Value;

                    if (firstDate >= era.Start && firstDate < era.End)
                        gamesStartedInEra.Add(game);

                    // Retain the first item on equal dates, matching OrderBy(...)
                    // followed by FirstOrDefault().
                    if (firstDate >= era.End &&
                        (!firstPlayedAfter.HasValue || firstDate < firstPlayedAfter.Value))
                    {
                        firstPlayedAfter = firstDate;
                        firstGameAfter = game;
                    }
                }

                if (lastPlayed.HasValue)
                {
                    var lastDate = lastPlayed.Value;

                    if (lastDate < era.Start &&
                        (!lastPlayedBefore.HasValue || lastDate > lastPlayedBefore.Value))
                    {
                        lastPlayedBefore = lastDate;
                        lastGameBefore = game;
                    }

                    if (lastDate >= era.Start && lastDate < era.End)
                    {
                        if (playerGame.Platform?.Contains("PS3", StringComparison.OrdinalIgnoreCase) ?? false)
                            ps3GamesPlayed++;

                        if (playerGame.Platform?.Contains("PSVITA", StringComparison.OrdinalIgnoreCase) ?? false)
                            psVitaGamesPlayed++;
                    }
                }

                if (firstPlayed.HasValue && lastPlayed.HasValue)
                {
                    var firstDate = firstPlayed.Value;
                    var lastDate = lastPlayed.Value;

                    if (firstDate >= era.Start && lastDate < era.End)
                    {
                        containedGames.Add(game);

                        if (playerGame.ConceptId.HasValue)
                            uniqueConceptIds.Add(playerGame.ConceptId.Value);
                        else
                            gamesWithoutConceptId++;
                    }

                    if (firstDate < era.End && lastDate >= era.Start)
                    {
                        if (playerGame.Platform?.Contains("PS4", StringComparison.OrdinalIgnoreCase) ?? false)
                            ps4GamesPlayed++;

                        if (playerGame.Platform?.Contains("PS5", StringComparison.OrdinalIgnoreCase) ?? false)
                            ps5GamesPlayed++;

                        var igdbGame = game.IGDBGame;
                        AddCategories(developers, igdbGame?.Developers);
                        AddCategories(publishers, igdbGame?.Publishers);
                        AddCategories(franchises, igdbGame?.Franchises);
                    }
                }

                if (playerGame.TrophyData is { Count: > 0 } &&
                    playerGame.TrophyData.Any(trophy =>
                        (trophy.Progress >= 100 || trophy.EarnedTrophies.Platinum > 0) &&
                        trophy.LastTrophyEarned.HasValue &&
                        trophy.LastTrophyEarned.Value >= era.Start &&
                        trophy.LastTrophyEarned.Value < era.End))
                {
                    completedGames.Add(game);
                }
            }
            var classificationMs = classificationTimer.ElapsedMilliseconds;

            var coreMetricsTimer = Stopwatch.StartNew();
            var mergedGamesStarted = EnrichedGameHelper.MergeByConceptId(gamesStartedInEra);
            era.GamesPerMonth = era.MonthCount > 0
                ? mergedGamesStarted.Count / (double)era.MonthCount
                : 0;

            var longTailStarts = longTailGames
                .Where(game =>
                    game.PlayerGame.FirstPlayed!.Value >= era.Start &&
                    game.PlayerGame.FirstPlayed.Value < era.End)
                .ToList();
            var longTailEnds = longTailGames
                .Where(game =>
                    game.PlayerGame.LastPlayed!.Value <= DateTime.Now.AddDays(-60) &&
                    game.PlayerGame.LastPlayed!.Value >= era.Start &&
                    game.PlayerGame.LastPlayed.Value < era.End)
                .ToList();

            var eraAnalyticsItem = new EraAnalytics
            {
                Start = era.Start,
                End = era.End,
                MergedGamesStarted = mergedGamesStarted,
                TotalGamesPlayed = containedGames.Count,
                UniqueGamesPlayed = uniqueConceptIds.Count + gamesWithoutConceptId,
                TotalHoursPlayed = gamesStartedInEra.Sum(game => game.PlayerGame.PlayHours!.Value),
                TotalSessionsPlayed = containedGames
                    .Where(game => game.PlayerGame.PlayCount.HasValue)
                    .Sum(game => game.PlayerGame.PlayCount!.Value),
                MedianHoursPerGame = MapPlayerAnalyticsService.CalculateMedian(
                    containedGames.Select(game => game.PlayerGame.PlayHours!.Value)),
                PS3GamesPlayed = ps3GamesPlayed,
                PSVitaGamesPlayed = psVitaGamesPlayed,
                PS4GamesPlayed = ps4GamesPlayed,
                PS5GamesPlayed = ps5GamesPlayed,
                CompletedGames = [.. completedGames
                    .OrderBy(game => game.PlayerGame.TrophyData.FirstOrDefault()!.LastTrophyEarned)],
                LongTailStarts = longTailStarts,
                LongTailEnds = longTailEnds,
            };

            eraAnalyticsItem.AverageSessionLength = eraAnalyticsItem.TotalSessionsPlayed > 0
                ? eraAnalyticsItem.TotalHoursPlayed / eraAnalyticsItem.TotalSessionsPlayed
                : 0;

            eraAnalyticsItem.HoursPerMonth = era.MonthCount > 0
                ? eraAnalyticsItem.TotalHoursPlayed / era.MonthCount
                : 0;

            var coreMetricsMs = coreMetricsTimer.ElapsedMilliseconds;

            var igdbAnalyticsTimer = Stopwatch.StartNew();
            eraAnalyticsItem.IGDBAnalytics = MapIGDBAnalyticsService.CalculateEraAnalytics(
                gamesStartedInEra,
                franchiseCount: franchises.Count,
                developerCount: developers.Count,
                publisherCount: publishers.Count);
            var igdbAnalyticsMs = igdbAnalyticsTimer.ElapsedMilliseconds;

            var playerAnalyticsTimer = Stopwatch.StartNew();
            var gamesForDroughtDetection = new List<EnrichedPlayerGame>(gamesStartedInEra.Count + 2);
            if (lastGameBefore is not null) gamesForDroughtDetection.Add(lastGameBefore);
            gamesForDroughtDetection.AddRange(gamesStartedInEra);
            if (firstGameAfter is not null) gamesForDroughtDetection.Add(firstGameAfter);

            var newGameDrought = MapPlayerAnalyticsService
                .CalculateNewGameDroughts(gamesForDroughtDetection)
                .Where(drought => drought.StartDate >= era.Start && drought.StartDate < era.End)
                .OrderByDescending(drought => drought.DurationDays)
                .FirstOrDefault();

            if (newGameDrought is not null)
                eraAnalyticsItem.NewGameDroughts = newGameDrought;

            eraAnalyticsItem.MostPlayedGames = MapPlayerAnalyticsService.CalculateMostPlayedGames(mergedGamesStarted);
            eraAnalyticsItem.AbandonedGames = MapPlayerAnalyticsService.CalculateAbandonedGames(gamesStartedInEra);
            eraAnalyticsItem.SingleDayGames = MapPlayerAnalyticsService.CalculateSingleDayGames(gamesStartedInEra);
            var playerAnalyticsMs = playerAnalyticsTimer.ElapsedMilliseconds;

            eraAnalytics.Add(eraAnalyticsItem);

            _logger.LogInformation(
                "Map era analytics {EraStart:yyyy-MM}: classify {ClassificationMs} ms; " +
                "core metrics {CoreMetricsMs} ms; IGDB analytics {IgdbAnalyticsMs} ms; " +
                "player analytics {PlayerAnalyticsMs} ms; total {TotalMs} ms; " +
                "games started {StartedCount}; contained {ContainedCount}; completed {CompletedCount}",
                era.Start, classificationMs, coreMetricsMs, igdbAnalyticsMs, playerAnalyticsMs,
                eraTimer.ElapsedMilliseconds, gamesStartedInEra.Count, containedGames.Count, completedGames.Count);
        }

        _logger.LogInformation(
            "Map era analytics total: {EraCount} eras; {GameCount} enriched games; " +
            "long-tail preparation {LongTailMs} ms; total {TotalMs} ms",
            map.Eras.Count, enrichedGames.Count, longTailPreparationMs, analyticsTimer.ElapsedMilliseconds);

        return eraAnalytics;
    }

    private static void AddCategories(HashSet<string?> target, List<string>? categories)
    {
        if (categories is null) return;

        foreach (var category in categories)
            target.Add(category);
    }

    private async Task<Map> PopulateMapAsync(
        Map map,
        List<EraAnalytics> eraAnalytics,
        CancellationToken ct)
    {
        var populateTimer = Stopwatch.StartNew();
        var componentSelectionTimer = Stopwatch.StartNew();
        var pairs = map.Eras
            .Zip(eraAnalytics, (era, analytics) => (era, analytics))
            .ToList();

        var selected = EraComponentSelector.SelectDiverse(pairs);
        var componentSelectionMs = componentSelectionTimer.ElapsedMilliseconds;

        var spacingTimer = Stopwatch.StartNew();
        if (selected.Count == 0)
        {
            _logger.LogWarning("SelectDiverse returned 0, falling back to per-era selection");
            foreach (var era in map.Eras)
                era.Components = [];
            foreach (var (era, analytics) in pairs)
                era.Components = EraComponentSelector.Select(analytics);
        }
        else
        {
            foreach (var era in map.Eras)
                era.Components = [];
            foreach (var (era, component) in selected)
                era.Components.Add(component);
        }

        SpaceOutComponents(map.Eras);
        var spacingMs = spacingTimer.ElapsedMilliseconds;

        var factsTimer = Stopwatch.StartNew();
        // Facts are the canonical, summary-relevant representation of this map.
        // Hash them regardless of the development generation switch so an
        // existing database entry can still be reused without calling OpenAI.
        var factsList = pairs
            .Select(pair => EraFactsBuilder.Build(pair.analytics))
            .ToList();

        // Always include the summary component in the initial response. A cache
        // hit replaces its placeholder text immediately; a cache miss can be
        // populated later by the background job.
        AppendSummaries(map.Eras);

        var factsMs = factsTimer.ElapsedMilliseconds;

        if (factsList.Count == 0)
        {
            _logger.LogInformation(
                "Map population timings: component selection {ComponentSelectionMs} ms; spacing {SpacingMs} ms; " +
                "facts {FactsMs} ms; no summary lookup; total {TotalMs} ms",
                componentSelectionMs, spacingMs, factsMs, populateTimer.ElapsedMilliseconds);
            return map;
        }

        var hashTimer = Stopwatch.StartNew();
        var mapHash = EraSummaryMapHasher.Compute(
            factsList,
            _summaryCacheVersion);
        var hashMs = hashTimer.ElapsedMilliseconds;

        var summaryLookupTimer = Stopwatch.StartNew();
        var lookup = await _summaryCache.GetOrStartAsync(
            mapHash,
            [.. factsList.Select(fact => fact.Start)],
            _generateEraSummaries,
            ct);

        if (lookup.CachedResults is not null)
        {
            ApplySummaryUpdates(map, lookup.CachedResults);
            _logger.LogInformation(
                "Loaded cached era summaries for map {MapHash} ({EraCount} eras)",
                mapHash,
                lookup.CachedResults.Count);
        }
        else if (lookup.JobId is { } jobId)
        {
            map.SummaryJobId = jobId;

            if (lookup.ShouldEnqueue &&
                !_summaryWorkQueue.TryEnqueue(new EraSummaryWorkItem(jobId, mapHash, factsList)))
            {
                await _summaryCache.MarkFailedAsync(mapHash, jobId, CancellationToken.None);
                _logger.LogWarning(
                    "Could not queue era-summary generation for map {MapHash}, job {JobId}; the queue is full",
                    mapHash,
                    jobId);
            }
            else if (lookup.ShouldEnqueue)
            {
                _logger.LogInformation(
                    "Queued era-summary generation for map {MapHash}, job {JobId} ({EraCount} eras)",
                    mapHash,
                    jobId,
                    factsList.Count);
            }
            else
            {
                _logger.LogInformation(
                    "Reusing in-progress era-summary job {JobId} for map {MapHash}",
                    jobId,
                    mapHash);
            }
        }

        _logger.LogInformation(
            "Map population timings: eras {EraCount}; selected components {ComponentCount}; " +
            "component selection {ComponentSelectionMs} ms; spacing {SpacingMs} ms; " +
            "facts {FactsMs} ms; hash {HashMs} ms; summary cache/queue {SummaryLookupMs} ms; " +
            "total {TotalMs} ms",
            map.Eras.Count, selected.Count, componentSelectionMs, spacingMs, factsMs,
            hashMs, summaryLookupTimer.ElapsedMilliseconds, populateTimer.ElapsedMilliseconds);

        return map;
    }

    private static void SpaceOutComponents(List<Era> eras)
    {
        Type? previousEraLastType = null;

        foreach (var era in eras)
        {
            if (era.Components.Count == 0) continue;

            // 1. Group by type and order by count (descending).
            // This ensures the most common component type is spread out first.
            var groups = era.Components
                .GroupBy(c => c.GetType())
                .OrderByDescending(g => g.Count())
                .Select(g => new Queue<EraComponent>(g))
                .ToList();

            var placed = new List<EraComponent>();

            // 2. Deal out the components round-robin style
            while (groups.Any(g => g.Count > 0))
            {
                for (int i = 0; i < groups.Count; i++)
                {
                    if (groups[i].Count == 0) continue;

                    var next = groups[i].Peek();

                    // 3. Boundary Check:
                    // If the next component is the SAME type as the one we just placed, 
                    // we skip it and try to find a different type in the remaining groups.
                    if (placed.Count > 0 && next.GetType() == placed[^1].GetType() ||
                        placed.Count == 0 && next.GetType() == previousEraLastType)
                    {
                        // Look for a different group to swap with
                        var swapIndex = groups.FindIndex(g =>
                            g.Count > 0 && g.Peek().GetType() != next.GetType());

                        // If we find a different type, swap the groups for this turn
                        if (swapIndex != -1 && swapIndex != i)
                        {
                            (groups[swapIndex], groups[i]) = (groups[i], groups[swapIndex]);
                            next = groups[i].Peek();
                        }
                        else
                        {
                            // If no other group is available (e.g., all remaining are the same type),
                            // we have no choice but to place it.
                        }
                    }

                    placed.Add(groups[i].Dequeue());
                }
            }

            era.Components = placed;

            // Record the last type of this era for the next era's boundary check
            previousEraLastType = era.Components[^1].GetType();
        }
    }

    private static void AppendSummaries(List<Era> eras)
    {
        foreach (var era in eras)
            era.Components.Add(new SummaryComponent
            {
                Title = era.Label,
                Description = $"{era.Start:MMM yyyy} - {era.End.AddMonths(-1):MMM yyyy}",
                Summary = era.Summary,
            });
    }

    private static void ApplySummaryUpdates(
        Map map,
        IReadOnlyList<EraSummaryUpdate> updates)
    {
        var byStart = updates.ToDictionary(
            update => (update.Start.Year, update.Start.Month));

        foreach (var era in map.Eras)
        {
            if (!byStart.TryGetValue((era.Start.Year, era.Start.Month), out var update))
                continue;

            era.Label = update.Label;
            era.Summary = update.Summary;

            var summaryIndex = era.Components.FindIndex(component => component is SummaryComponent);
            if (summaryIndex < 0)
                continue;

            var existing = (SummaryComponent)era.Components[summaryIndex];
            era.Components[summaryIndex] = new SummaryComponent
            {
                Title = update.Label,
                Description = existing.Description,
                Summary = update.Summary,
            };
        }
    }
}