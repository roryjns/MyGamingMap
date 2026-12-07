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
        var l = _options.MinEraMonths;

        if (n == 0 || d == 0 || k < 2) return ([], 0);

        if (n < k * l)
            throw new InvalidOperationException($"Cannot partition {n} months into {k} segments with min length {l}.");

        // Feature weights: 1.0 for each column by default.
        var weights = _options.FeatureWeights ?? [.. Enumerable.Repeat(1.0, d)];

        if (weights.Length != d)
            throw new InvalidOperationException($"FeatureWeights length {weights.Length} does not match feature count {d}.");

        // Precompute prefix sums and prefix sums of squares per column,
        // weighted, so segment cost is O(d) instead of O(d * length).
        var prefixW = new double[n + 1, d];
        var prefixWX = new double[n + 1, d];
        var prefixWXX = new double[n + 1, d];
        var prefixWeight = new double[n + 1];

        for (var i = 0; i < n; i++)
        {
            prefixWeight[i + 1] = prefixWeight[i];

            for (var j = 0; j < d; j++)
            {
                var w = weights[j];
                var x = matrix.Values[i][j];

                prefixW[i + 1, j] = prefixW[i, j] + w;
                prefixWX[i + 1, j] = prefixWX[i, j] + w * x;
                prefixWXX[i + 1, j] = prefixWXX[i, j] + w * x * x;

                // Accumulate total weight once, on the first column.
                if (j == 0) prefixWeight[i + 1] += w;
            }
        }

        // Cost of segment [start, end). Weighted sum of within-segment
        // variances across all features.
        double SegmentCost(int start, int end)
        {
            var length = end - start;
            if (length <= 0) return 0;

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

                // Weight by feature weight times segment length,
                // so length affects cost comparably across segments.
                cost += variance * weights[j] * length;
            }

            return cost;
        }

        // DP table: cost[k][i] = min cost to partition months [0, i)
        // into k segments. Boundaries[k][i] = the start index of the
        // last segment in that optimal partition.
        var costTable = new double[k + 1, n + 1];
        var boundaryTable = new int[k + 1, n + 1];

        for (var kk = 0; kk <= k; kk++)
        {
            for (var i = 0; i <= n; i++)
            {
                costTable[kk, i] = double.PositiveInfinity;
                boundaryTable[kk, i] = -1;
            }
        }

        costTable[0, 0] = 0;

        for (var kk = 1; kk <= k; kk++)
        {
            for (var i = kk * l; i <= n - (k - kk) * l; i++)
            {
                // The last segment spans [j, i), where j is chosen so
                // that the first kk-1 segments fit in [0, j) with each
                // at least l months.
                for (var j = (kk - 1) * l; j <= i - l; j++)
                {
                    var prev = costTable[kk - 1, j];

                    if (double.IsPositiveInfinity(prev)) continue;

                    var total = prev + SegmentCost(j, i);

                    if (total < costTable[kk, i])
                    {
                        costTable[kk, i] = total;
                        boundaryTable[kk, i] = j;
                    }
                }
            }
        }

        // Backtrack from (k, n).
        var segments = new int[k];
        var pos = n;

        for (var kk = k; kk >= 1; kk--)
        {
            var j = boundaryTable[kk, pos];
            if (j < 0) throw new InvalidOperationException("DP failed to find a valid partition. Check K and MinEraMonths.");
            segments[kk - 1] = j;
            pos = j;
        }

        return (segments, costTable[k, n]);
    }


}
