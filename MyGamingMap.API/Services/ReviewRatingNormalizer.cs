namespace MyGamingMap.API.Services;

/// <summary>
/// Controls how raw IGDB review ratings are adjusted for review volume and
/// release age. These settings are applied at runtime and never persisted.
/// </summary>
public sealed class ReviewRatingNormalizationOptions
{
    public const string SectionName = "ReviewRatingNormalization";

    /// <summary>
    /// Lowest multiplier applied to games with no recorded reviews.
    /// A value of 0.80 means the review-count adjustment cannot reduce a score
    /// below 80% of its raw value.
    /// </summary>
    public double MinimumReviewCountMultiplier { get; set; } = 0.80;

    /// <summary>
    /// Review count at which the review-count multiplier reaches 1.0.
    /// Games with at least this many reviews receive no count penalty.
    /// </summary>
    public int TargetReviewCount { get; set; } = 100;

    /// <summary>
    /// Maximum proportional uplift for a game released today.
    /// A value of 0.10 represents a maximum 10% uplift.
    /// </summary>
    public double MaximumRecentReleaseBoost { get; set; } = 0.10;

    /// <summary>
    /// Number of days over which the recent-release uplift linearly decays
    /// to zero.
    /// </summary>
    public int RecentReleaseBoostDurationDays { get; set; } = 365;
}

/// <summary>
/// Produces the in-memory review rating used by analytics. The database keeps
/// the original IGDB rating and review count, so these parameters can be tuned
/// without rescraping IGDB.
/// </summary>
public static class ReviewRatingNormalizer
{
    public static double Normalize(
        double rawRating,
        int? reviewCount,
        DateOnly? releaseDate,
        DateOnly today,
        ReviewRatingNormalizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var minimumCountMultiplier = Math.Clamp(
            options.MinimumReviewCountMultiplier,
            0.0,
            1.0);

        var targetReviewCount = Math.Max(1, options.TargetReviewCount);
        var count = Math.Max(0, reviewCount.GetValueOrDefault());

        // A square-root curve provides a gradual confidence increase: low-count
        // games are penalised, while the penalty disappears at the target count.
        var countRatio = Math.Clamp(count / (double)targetReviewCount, 0.0, 1.0);
        var countConfidence = Math.Sqrt(countRatio);
        var countMultiplier = minimumCountMultiplier +
            ((1.0 - minimumCountMultiplier) * countConfidence);

        var releaseMultiplier = 1.0;

        if (releaseDate is { } released && released <= today)
        {
            var durationDays = Math.Max(1, options.RecentReleaseBoostDurationDays);
            var daysSinceRelease = today.DayNumber - released.DayNumber;
            var recency = 1.0 - Math.Clamp(
                daysSinceRelease / (double)durationDays,
                0.0,
                1.0);

            var maximumBoost = Math.Max(0.0, options.MaximumRecentReleaseBoost);
            releaseMultiplier += maximumBoost * recency;
        }

        // IGDB ratings use a 0-100 scale. Keep adjusted values on that scale
        // for tier boundaries and API output.
        return Math.Clamp(rawRating * countMultiplier * releaseMultiplier, 0.0, 100.0);
    }
}
