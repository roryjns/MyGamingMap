using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services;

public sealed class OptimalPartitioningOptions
{
    public int K { get; init; } = 7;

    public int MinEraMonths { get; init; } = 3;

    /// Per-feature weights applied inside the cost function. If null,
    /// every feature is weighted equally. If provided, must have the
    /// same length as the feature matrix's column count.
    public double[]? FeatureWeights { get; init; }
}

public sealed class OptimalPartitioningSegmenter(OptimalPartitioningOptions? options = null)
{
    private readonly OptimalPartitioningOptions _options = options ?? new OptimalPartitioningOptions();

    /// Returns the start indices (0-based) of each segment. The first
    /// segment always starts at 0, so the returned array has length K
    /// and its first element is 0.
    public (IReadOnlyList<int> segments, double WithinCost) Segment(FeatureMatrix matrix)
    {
        var n = matrix.Values.Length;
        var d = matrix.FeatureNames.Count;
        var k = _options.K;

        if (n == 0 || d == 0 || k < 2) return ([], 0);

        var results = SegmentRange(
            matrix,
            minK: k,
            maxK: k,
            minEraMonths: _options.MinEraMonths,
            featureWeights: _options.FeatureWeights);

        return results[k];
    }

    /// <summary>
    /// Calculates the optimal segmentation for every K in the requested range
    /// in one dynamic-programming pass. Prefix sums and interval costs are
    /// shared across K values instead of being rebuilt for every candidate.
    /// </summary>
    public static IReadOnlyDictionary<int, (IReadOnlyList<int> Segments, double WithinCost)> SegmentRange(
        FeatureMatrix matrix,
        int minK,
        int maxK,
        int minEraMonths,
        double[]? featureWeights = null)
    {
        ArgumentNullException.ThrowIfNull(matrix);

        var n = matrix.Values.Length;
        var d = matrix.FeatureNames.Count;

        if (n == 0 || d == 0 || maxK < 2)
            return new Dictionary<int, (IReadOnlyList<int>, double)>();

        if (minK < 2)
            throw new ArgumentOutOfRangeException(nameof(minK), "The minimum K must be at least 2.");

        if (maxK < minK)
            throw new ArgumentOutOfRangeException(nameof(maxK), "The maximum K must be greater than or equal to the minimum K.");

        if (minEraMonths < 1)
            throw new ArgumentOutOfRangeException(nameof(minEraMonths), "Minimum era length must be at least one month.");

        if (n < maxK * minEraMonths)
            throw new InvalidOperationException(
                $"Cannot partition {n} months into {maxK} segments with min length {minEraMonths}.");

        // Feature weights: 1.0 for each column by default.
        var weights = featureWeights ?? [.. Enumerable.Repeat(1.0, d)];

        if (weights.Length != d)
            throw new InvalidOperationException(
                $"FeatureWeights length {weights.Length} does not match feature count {d}.");

        var l = minEraMonths;

        // Precompute weighted prefix sums and prefix sums of squares once.
        var prefixW = new double[n + 1, d];
        var prefixWX = new double[n + 1, d];
        var prefixWXX = new double[n + 1, d];

        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < d; j++)
            {
                var w = weights[j];
                var x = matrix.Values[i][j];

                prefixW[i + 1, j] = prefixW[i, j] + w;
                prefixWX[i + 1, j] = prefixWX[i, j] + w * x;
                prefixWXX[i + 1, j] = prefixWXX[i, j] + w * x * x;
            }
        }

        // A segment's cost depends only on its [start, end) interval.
        // Calculate every valid interval once and reuse it across all K values.
        var segmentCosts = new double[n + 1, n + 1];

        for (var start = 0; start <= n - l; start++)
        {
            for (var end = start + l; end <= n; end++)
            {
                var length = end - start;
                double cost = 0;

                for (var j = 0; j < d; j++)
                {
                    var w = prefixW[end, j] - prefixW[start, j];
                    if (w <= 0) continue;

                    var wx = prefixWX[end, j] - prefixWX[start, j];
                    var wxx = prefixWXX[end, j] - prefixWXX[start, j];

                    var mean = wx / w;
                    var variance = (wxx / w) - (mean * mean);
                    if (variance < 0) variance = 0;

                    // Preserve the existing weighted within-segment cost.
                    cost += variance * weights[j] * length;
                }

                segmentCosts[start, end] = cost;
            }
        }

        // One DP table serves every requested K. For each row, calculate
        // all valid end positions; the result at [K, n] is identical to
        // running the original constrained DP specifically for that K.
        var costTable = new double[maxK + 1, n + 1];
        var boundaryTable = new int[maxK + 1, n + 1];

        for (var kk = 0; kk <= maxK; kk++)
        {
            for (var i = 0; i <= n; i++)
            {
                costTable[kk, i] = double.PositiveInfinity;
                boundaryTable[kk, i] = -1;
            }
        }

        costTable[0, 0] = 0;

        for (var kk = 1; kk <= maxK; kk++)
        {
            var minEnd = kk * l;
            var minStart = (kk - 1) * l;

            for (var end = minEnd; end <= n; end++)
            {
                for (var start = minStart; start <= end - l; start++)
                {
                    var previousCost = costTable[kk - 1, start];
                    if (double.IsPositiveInfinity(previousCost)) continue;

                    var totalCost = previousCost + segmentCosts[start, end];

                    if (totalCost < costTable[kk, end])
                    {
                        costTable[kk, end] = totalCost;
                        boundaryTable[kk, end] = start;
                    }
                }
            }
        }

        // Backtrack once for each requested K.
        var results = new Dictionary<int, (IReadOnlyList<int> Segments, double WithinCost)>(
            maxK - minK + 1);

        for (var targetK = minK; targetK <= maxK; targetK++)
        {
            var segments = new int[targetK];
            var pos = n;

            for (var kk = targetK; kk >= 1; kk--)
            {
                var start = boundaryTable[kk, pos];
                if (start < 0)
                {
                    throw new InvalidOperationException(
                        "DP failed to find a valid partition. Check K and MinEraMonths.");
                }

                segments[kk - 1] = start;
                pos = start;
            }

            results.Add(targetK, (segments, costTable[targetK, n]));
        }

        return results;
    }
}
