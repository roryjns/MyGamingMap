namespace MyGamingMap.API.Models.DTOs;

public class TierList
{
    public double AverageReviewRating { get; set; }
    public string AverageReviewTier { get; set; } = "F";
    public List<ReviewRatingTier> RatingTiers { get; set; } = [];
}

public class ReviewRatingTier
{
    public required string Name { get; set; }

    public int GamesPlayed { get; set; }
    public double HoursPlayed { get; set; }
    public int SessionsPlayed { get; set; }

    public double AverageHoursPerGame { get; set; }
    public double MedianHoursPerGame { get; set; }

    public double AverageSessionsPerGame { get; set; }
    public double MedianSessionsPerGame { get; set; }

    public double AverageSessionLength { get; set; }

    public double TotalCompletion { get; set; }
    public double AverageCompletion { get; set; }
    public int GamesCompleted { get; set; }
    public int PlatinumsEarned { get; set; }
    public int PlatinumsAvailable { get; set; }
    public double PlatinumRate { get; set; }

    public double Breadth { get; set; }
    public double Investment { get; set; }
    public double CategoryRelevance { get; set; }

    public List<TierListEntry> Games { get; set; } = [];
}

public class TierListEntry
{
    public required string Label { get; init; }
    public string? CoverId { get; init; }
    public required double ReviewRating { get; init; }
}

