using System.Text;
using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services.EraSummaries;

public static class EraFactsBuilder
{
    private const int MaxTopGames = 3;
    private const int MaxGenreNames = 2;

    public static EraFacts Build(EraAnalytics era)
    {
        var monthCount = GetMonthCount(era.Start, era.End);
        var totalHours = era.TotalHoursPlayed;
        var gameStartCount = era.MergedGamesStarted.Count;

        var rankedGames = era.MostPlayedGames
            .Where(g => g.Game?.PlayerGame is not null && g.PercentageOfTotalPlaytime > 0)
            .OrderByDescending(g => g.PercentageOfTotalPlaytime)
            .ThenBy(g => g.Game!.PlayerGame.Name, StringComparer.Ordinal)
            .ToList();

        var topGames = rankedGames
            .Take(MaxTopGames)
            .Select(g => new GameFocusFact
            {
                Name = g.Game.PlayerGame.Name,
                ShareBand = ShareBand(g.PercentageOfTotalPlaytime)
            })
            .ToList();

        var completedOrdered = era.CompletedGames
            .OrderByDescending(g => g.PlayerGame.PlayHours ?? 0)
            .ToList();

        var completedGameCount = completedOrdered
            .Select(g => g.PlayerGame.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var hundredPercentCount = completedOrdered
            .Where(g => !HasPlatinum(g) && IsHundredPercent(g))
            .Select(g => g.PlayerGame.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var platinumCount = completedOrdered
            .Where(HasPlatinum)
            .Select(g => g.PlayerGame.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var releaseAnalytics = era.IGDBAnalytics?.ReleaseDateAnalytics;
        var knownReleaseDateGameCount = releaseAnalytics?.ReleaseYearAnalytics.Sum(a => a.GamesPlayed) ?? 0;
        var backCatalogueGameCount = releaseAnalytics?.PlayedLongAfterRelease.Count ?? 0;
        var nearReleaseGameCount = releaseAnalytics?.PlayedSoonAfterRelease.Count ?? 0;
        var backCatalogueShare = knownReleaseDateGameCount > 0
            ? backCatalogueGameCount / (double)knownReleaseDateGameCount
            : (double?)null;

        return new EraFacts
        {
            Start = era.Start,
            End = era.End,
            MonthCount = monthCount,
            GameStartCount = gameStartCount,
            GamesPerMonth = gameStartCount / (double)monthCount,
            HoursPerMonth = totalHours / monthCount,
            MedianHoursPerGame = era.MedianHoursPerGame,

            CompletedGameCount = completedGameCount,
            HundredPercentCount = hundredPercentCount,
            PlatinumCount = platinumCount,

            SingleDayGameCount = era.SingleDayGames.Count,
            SingleDayShare = gameStartCount > 0
                ? Math.Min(1, era.SingleDayGames.Count / (double)gameStartCount)
                : 0,

            KnownReleaseDateGameCount = knownReleaseDateGameCount,
            BackCatalogueGameCount = backCatalogueGameCount,
            NearReleaseGameCount = nearReleaseGameCount,
            BackCatalogueShare = knownReleaseDateGameCount >= 3 ? backCatalogueShare : null,
            BackCatalogueProfile = BuildBackCatalogueProfile(backCatalogueShare, knownReleaseDateGameCount),

            TopGames = topGames,
            Genres = TopNames(
                era.IGDBAnalytics?.GenreAnalytics,
                MaxGenreNames,
                minimumGames: 2),
            Franchises = TopNames(
                era.IGDBAnalytics?.FranchiseAnalytics,
                maxCount: 2,
                minimumGames: 2,
                minimumHoursShare: 0.20,
                totalHours: totalHours),
            Platforms = GetPlatforms(era),
            NewGameGap = BuildNewGameGap(era)
        };
    }

    /// <summary>
    /// Builds a compact timeline brief with both behavioural and identity-led
    /// signals, allowing the model to choose what genuinely defines each era.
    /// </summary>
    public static string BuildBatchPrompt(IReadOnlyList<EraFacts> eras)
    {
        var sb = new StringBuilder();
        sb.AppendLine(
            "Timeline, oldest first. Counts are games, not sessions; launch-window = first played within 21 days of release; " +
            "back-catalogue = first played 5+ years after release. Within 5 years of release is a broad age band, not the launch window.");

        var startsPerMonth = eras.Select(f => f.GamesPerMonth).ToList();
        var hoursPerMonth = eras.Select(f => f.HoursPerMonth).ToList();
        var completionsPerMonth = eras.Select(f => f.CompletedGameCount / (double)f.MonthCount).ToList();
        var platinumsPerMonth = eras.Select(f => f.PlatinumCount / (double)f.MonthCount).ToList();

        for (var i = 0; i < eras.Count; i++)
        {
            var era = eras[i];
            var parts = new List<string>();

            AddRank(parts, "game-start pace", startsPerMonth, i);
            AddRank(parts, "playtime density", hoursPerMonth, i);

            parts.Add($"starts {era.GameStartCount}");

            if (era.CompletedGameCount > 0)
            {
                var completion = $"completed {era.CompletedGameCount}";
                var rank = ExtremeRank(completionsPerMonth, i);
                if (rank is not null) completion += $" ({rank} pace)";
                parts.Add(completion);
            }

            if (era.PlatinumCount > 0)
            {
                var platinum = $"platinums {era.PlatinumCount}";
                var rank = ExtremeRank(platinumsPerMonth, i);
                if (rank is not null) platinum += $" ({rank} pace)";
                parts.Add(platinum);
            }

            if (era.HundredPercentCount > 0)
                parts.Add($"100% games {era.HundredPercentCount}");

            if (era.SingleDayGameCount > 0)
            {
                var share = era.SingleDayShare switch
                {
                    >= 0.5 => "high share",
                    >= 0.25 => "notable share",
                    _ => "small share"
                };
                parts.Add($"same-day games {era.SingleDayGameCount} ({share})");
            }

            if (era.BackCatalogueProfile is not null)
            {
                parts.Add(
                    $"release-age mix {era.BackCatalogueProfile}; " +
                    $"back-catalogue {era.BackCatalogueGameCount}/{era.KnownReleaseDateGameCount} " +
                    "(first played 5+ years after release)");
            }
            if (era.NearReleaseGameCount >= 2)
                parts.Add($"launch-window titles (first played within 21 days of release) {era.NearReleaseGameCount}");

            var medianRank = ExtremeRank(eras.Select(f => f.MedianHoursPerGame).ToList(), i);
            if (medianRank is not null)
                parts.Add($"median time per game {medianRank}");

            AddNames(parts, "genres", era.Genres);
            AddNames(parts, "platforms", era.Platforms);

            var notableGames = era.TopGames
                .Where(g => g.ShareBand != "supporting")
                .Select(g => $"{g.Name} ({g.ShareBand})")
                .ToList();
            if (notableGames.Count > 0)
                parts.Add($"leading games {string.Join(", ", notableGames)}");

            AddNames(parts, "franchises", era.Franchises);

            if (era.NewGameGap is { } gap)
            {
                var endpoints = new[] { gap.PreviousGame, gap.NextGame }
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .ToList();
                var between = endpoints.Count == 2
                    ? $" between {endpoints[0]} and {endpoints[1]}"
                    : endpoints.Count == 1 ? $" near {endpoints[0]}" : string.Empty;
                parts.Add($"new-start gap {gap.Length}{between}");
            }

            var transition = i > 0 ? BuildTransition(eras, i) : null;
            if (!string.IsNullOrWhiteSpace(transition))
                parts.Add($"change {transition}");

            var endMonth = era.End.AddDays(-1);
            sb.AppendLine(
                $"{era.Start:yyyy-MM}..{endMonth:yyyy-MM} ({era.MonthCount}m) | {string.Join(" | ", parts)}");
        }

        return sb.ToString();
    }

    private static string? BuildTransition(IReadOnlyList<EraFacts> eras, int index)
    {
        var previous = eras[index - 1];
        var current = eras[index];
        var changes = new List<string>();

        var previousLead = previous.TopGames.FirstOrDefault(g => g.ShareBand != "supporting")?.Name;
        var currentLead = current.TopGames.FirstOrDefault(g => g.ShareBand != "supporting")?.Name;

        if (!string.IsNullOrWhiteSpace(previousLead) &&
            !string.IsNullOrWhiteSpace(currentLead) &&
            !string.Equals(previousLead, currentLead, StringComparison.OrdinalIgnoreCase))
        {
            changes.Add($"leading game shifts from {previousLead} to {currentLead}");
        }

        var addedPlatforms = current.Platforms
            .Except(previous.Platforms, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var removedPlatforms = previous.Platforms
            .Except(current.Platforms, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (addedPlatforms.Count > 0 || removedPlatforms.Count > 0)
        {
            var platformChange = new List<string>();
            if (addedPlatforms.Count > 0)
                platformChange.Add($"adds {string.Join("/", addedPlatforms)}");
            if (removedPlatforms.Count > 0)
                platformChange.Add($"drops {string.Join("/", removedPlatforms)}");
            changes.Add($"platform {string.Join("; ", platformChange)}");
        }

        if (RateChanges(previous.CompletedGameCount, previous.MonthCount,
                current.CompletedGameCount, current.MonthCount))
        {
            changes.Add(current.CompletedGameCount / (double)current.MonthCount >
                        previous.CompletedGameCount / (double)previous.MonthCount
                ? "completion pace picks up"
                : "completion pace eases");
        }

        if (Math.Abs(current.SingleDayShare - previous.SingleDayShare) >= 0.20 &&
            (current.SingleDayGameCount >= 2 || previous.SingleDayGameCount >= 2))
        {
            changes.Add(current.SingleDayShare > previous.SingleDayShare
                ? "same-day games become more common"
                : "same-day games become less common");
        }

        if (previous.BackCatalogueShare.HasValue && current.BackCatalogueShare.HasValue &&
            Math.Abs(current.BackCatalogueShare.Value - previous.BackCatalogueShare.Value) >= 0.25)
        {
            changes.Add(current.BackCatalogueShare.Value > previous.BackCatalogueShare.Value
                ? "older releases take a larger share"
                : "older releases recede");
        }

        if (changes.Count == 0) return null;
        return string.Join("; ", changes.Take(3));
    }

    private static bool RateChanges(int previousCount, int previousMonths, int currentCount, int currentMonths)
    {
        var previousRate = previousCount / (double)previousMonths;
        var currentRate = currentCount / (double)currentMonths;
        var difference = Math.Abs(currentRate - previousRate);
        return difference >= 0.25 &&
               (currentRate >= previousRate * 1.5 || previousRate >= currentRate * 1.5);
    }

    private static void AddRank(List<string> parts, string label, IReadOnlyList<double> values, int index)
    {
        var rank = ExtremeRank(values, index);
        if (rank is not null) parts.Add($"{label} {rank}");
    }

    private static void AddNames(List<string> parts, string heading, IReadOnlyList<string> names)
    {
        if (names.Count > 0)
            parts.Add($"{heading} {string.Join(", ", names)}");
    }

    private static string? ExtremeRank(IReadOnlyList<double> values, int index)
    {
        if (values.Count < 2) return null;

        var min = values.Min();
        var max = values.Max();
        if (Math.Abs(max - min) < 0.000001) return null;

        if (Math.Abs(values[index] - max) < 0.000001) return "highest";
        if (Math.Abs(values[index] - min) < 0.000001) return "lowest";
        return null;
    }

    private static string ShareBand(double percentage) => percentage switch
    {
        >= 55 => "dominant",
        >= 30 => "strong",
        >= 15 => "notable",
        _ => "supporting"
    };

    private static bool HasPlatinum(EnrichedPlayerGame game) =>
        game.PlayerGame.TrophyData.Any(t => t.EarnedTrophies.Platinum > 0);

    private static bool IsHundredPercent(EnrichedPlayerGame game) =>
        game.PlayerGame.TrophyData.Any(t => t.Progress >= 100);

    private static List<string> TopNames(
        IEnumerable<MapCategoryAnalytic>? analytics,
        int maxCount,
        int minimumGames,
        double minimumHoursShare = 0,
        double minimumRelevance = 0,
        double totalHours = 0)
    {
        if (analytics is null) return [];

        return [.. analytics
            .Where(a => a.GamesPlayed >= minimumGames && a.HoursPlayed > 0)
            .Where(a => minimumHoursShare <= 0 ||
                (totalHours > 0 && a.HoursPlayed / totalHours >= minimumHoursShare))
            .Where(a => a.CategoryRelevance >= minimumRelevance)
            .OrderByDescending(a => a.CategoryRelevance)
            .ThenByDescending(a => a.HoursPlayed)
            .ThenBy(a => a.Name, StringComparer.Ordinal)
            .Take(maxCount)
            .Select(a => a.Name)];
    }

    private static List<string> GetPlatforms(EraAnalytics era)
    {
        var startedGames = era.MergedGamesStarted;
        var platforms = new List<string>(4);

        if (HasPlatform("PS3")) platforms.Add("PS3");
        if (HasPlatform("PSVITA")) platforms.Add("PS Vita");
        if (HasPlatform("PS4")) platforms.Add("PS4");
        if (HasPlatform("PS5")) platforms.Add("PS5");

        return platforms;

        bool HasPlatform(string platform) => startedGames.Any(game =>
            game.PlayerGame.Platform?.Contains(platform, StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private static string? BuildBackCatalogueProfile(double? share, int knownCount)
    {
        if (!share.HasValue || knownCount < 3) return null;

        return share.Value switch
        {
            >= 0.65 => "mostly first played 5+ years after release",
            >= 0.40 => "leaning towards titles first played 5+ years after release",
            <= 0.15 => "mostly first played within 5 years of release",
            _ => "a mix of release ages"
        };
    }

    private static int GetMonthCount(DateTime start, DateTime end) =>
        Math.Max(1, (end.Year - start.Year) * 12 + end.Month - start.Month);

    private static NewGameGapFact? BuildNewGameGap(EraAnalytics era)
    {
        var drought = era.NewGameDroughts;
        if (GetMonthCount(era.Start, era.End) < 6 || drought is not { DurationDays: > 90 })
            return null;

        var length = drought.DurationDays switch
        {
            >= 300 => "very long",
            >= 180 => "long",
            _ => "multi-month"
        };

        return new NewGameGapFact
        {
            Length = length,
            PreviousGame = drought.LastGameBefore?.PlayerGame.Name,
            NextGame = drought.FirstGameAfter?.PlayerGame.Name
        };
    }
}
