using System.Globalization;
using System.Text.RegularExpressions;
using MyGamingMap.API.Models.DTOs;
using MyGamingMap.API.Services.PSN.Models;

namespace MyGamingMap.API.Services.PSN;

/// <summary>
/// Converts raw PSN responses into MyGamingMap DTOs and combines play-history
/// and trophy-history records. It deliberately performs no HTTP requests;
/// retrieval remains the responsibility of PsnPlayerDataService.
/// </summary>
public sealed class PsnGameProcessor
{
    private static readonly HashSet<string> s_excludedMediaTitles = new(StringComparer.Ordinal)
    {
        "SHAREfactory™",
        "Share Factory Studio",
        "Apple TV",
        "BBC iPlayer",
        "Channel 4",
        "Crunchyroll",
        "Disney+",
        "Netflix",
        "NOW",
        "Prime Video",
        "Spotify",
        "YouTube",
        "Media-Player",
        "ITVX",
        "Apple Music",
        "IGN",
        "Media Player",
        "Rad TV",
        "Sky Go",
        "SONY PICTURES CORE",
        "Twitch",
        "MUBI",
        "Tubi: Free Movies & TV",
        "EA Play Hub",
        "Demand 5",
        "PlayStationHome",
        "DAZN",
        "Amazon Freevee",
        "Animax",
        "HBO Max",
        "HBO GO",
        "Hulu",
        "PlayStationVR Demo Disc",
        "PlayStation Home"
    };

    private static readonly Regex s_trophySuffixRegex = new(
        @"\s*(Trophy Set|Trophy Pack|Trophies|trophies.|Trophy|Set [12])\s*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex s_multipleWhitespaceRegex = new(
        @"\s{2,}",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex s_durationRegex = new(
        @"^PT(?:(?<hours>\d+)H)?(?:(?<minutes>\d+)M)?(?:(?<seconds>\d+)S)?$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// Maps the raw play and trophy lists and performs the first-pass exact
    /// name/platform match. The returned context contains the distinct title
    /// IDs that should be sent to the specific-title trophy endpoint.
    /// </summary>
    public PsnGameProcessingContext Prepare(
        IReadOnlyCollection<PsnPlayedGame> playedGames,
        IReadOnlyCollection<PsnTrophyTitle> trophyTitles)
    {
        ArgumentNullException.ThrowIfNull(playedGames);
        ArgumentNullException.ThrowIfNull(trophyTitles);

        var mappedPlayedGames = new List<PlayerGame>(playedGames.Count);
        var excludedMediaCount = 0;

        foreach (var rawGame in playedGames)
        {
            var rawName = rawGame.Concept?.Name
                ?? rawGame.Name
                ?? rawGame.LocalizedName
                ?? string.Empty;

            // Preserve the existing exact-name media exclusion list.
            if (s_excludedMediaTitles.Contains(rawName))
            {
                excludedMediaCount++;
                continue;
            }

            var playHours = DurationToHours(rawGame.PlayDuration);
            var playCount = rawGame.PlayCount is > 0
                ? rawGame.PlayCount.Value
                : playHours > 0 ? 1 : 0;

            var conceptId = rawGame.Concept?.Id is long id &&
                            id >= int.MinValue && id <= int.MaxValue
                ? (int?)id
                : null;

            var gameHubCoverUrl = rawGame.Concept?.Media?.Images?
                .FirstOrDefault(image => string.Equals(
                    image.Type,
                    "GAMEHUB_COVER_ART",
                    StringComparison.Ordinal))?
                .Url;

            mappedPlayedGames.Add(new PlayerGame
            {
                TitleId = rawGame.TitleId,
                Name = NormaliseName(rawName),
                Platform = TitleIdToPlatform(rawGame.TitleId) ?? string.Empty,
                ConceptId = conceptId,
                GameHubCoverUrl = gameHubCoverUrl,
                ImageUrl = rawGame.ImageUrl,
                PlayHours = playHours,
                PlayCount = playCount,
                FirstPlayed = rawGame.FirstPlayedDateTime?.UtcDateTime,
                LastPlayed = rawGame.LastPlayedDateTime?.UtcDateTime,
                TrophyData = []
            });
        }

        mappedPlayedGames.Sort((left, right) =>
            StringComparer.CurrentCulture.Compare(left.Name, right.Name));

        var normalisedTrophyTitles = new List<TrophyData>(trophyTitles.Count);
        var excludedUnstartedLegacyTrophyCount = 0;

        foreach (var rawTrophy in trophyTitles)
        {
            var platform = rawTrophy.TrophyTitlePlatform;
            var progress = rawTrophy.Progress.GetValueOrDefault();

            // Preserve the original rule: ignore unstarted PS3 and PS Vita
            // trophy sets because these platforms do not have matching
            // played-game records in the play-history endpoint.
            if ((string.Equals(platform, "PS3", StringComparison.Ordinal) ||
                 string.Equals(platform, "PSVITA", StringComparison.Ordinal)) &&
                progress == 0)
            {
                excludedUnstartedLegacyTrophyCount++;
                continue;
            }

            normalisedTrophyTitles.Add(MapTrophyTitle(rawTrophy, platform));
        }

        normalisedTrophyTitles.Sort((left, right) =>
            StringComparer.CurrentCulture.Compare(left.Name, right.Name));

        var trophyTitleMap = new Dictionary<string, List<TrophyData>>(StringComparer.Ordinal);
        foreach (var trophy in normalisedTrophyTitles)
        {
            var key = BuildNamePlatformKey(trophy.Name, trophy.Platform);
            if (!trophyTitleMap.TryGetValue(key, out var matches))
            {
                matches = [];
                trophyTitleMap.Add(key, matches);
            }

            matches.Add(trophy);
        }

        var firstPassGames = new List<PlayerGame>(mappedPlayedGames.Count);
        var unmatchedPlayedGames = new List<PlayerGame>();
        var matchedCommunicationIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var game in mappedPlayedGames)
        {
            var key = BuildNamePlatformKey(game.Name, game.Platform);
            if (!trophyTitleMap.TryGetValue(key, out var matches) || matches.Count == 0)
            {
                unmatchedPlayedGames.Add(game);
                continue;
            }

            game.TrophyData = NormaliseTrophyData(matches);

            // Retain the existing naming rule: a single trophy set can supply
            // the canonical title name; multiple sets retain the play-history name.
            if (matches.Count == 1)
            {
                game.Name = NormaliseName(matches[0].Name);
            }

            foreach (var trophy in matches)
            {
                if (!string.IsNullOrWhiteSpace(trophy.NpCommunicationId))
                {
                    matchedCommunicationIds.Add(trophy.NpCommunicationId);
                }
            }

            firstPassGames.Add(game);
        }

        var titleIdsToLookup = unmatchedPlayedGames
            .Select(game => game.TitleId?.Trim())
            .Where(titleId => !string.IsNullOrWhiteSpace(titleId))
            .Select(titleId => titleId!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new PsnGameProcessingContext(
            firstPassGames,
            unmatchedPlayedGames,
            normalisedTrophyTitles,
            matchedCommunicationIds,
            titleIdsToLookup,
            playedGames.Count,
            excludedMediaCount,
            trophyTitles.Count,
            excludedUnstartedLegacyTrophyCount,
            firstPassGames.Count);
    }

    /// <summary>
    /// Completes the merge using summaries retrieved from the specific-title
    /// endpoint. The result preserves play-only, play-plus-trophy and
    /// trophy-only games in the existing PlayerGame DTO shape.
    /// </summary>
    public IReadOnlyList<PlayerGame> Complete(
        PsnGameProcessingContext context,
        IReadOnlyCollection<PsnSpecificTitleTrophy> specificTitleTrophies) =>
        CompleteWithStatistics(context, specificTitleTrophies).Games;

    /// <summary>
    /// Completes processing and returns both the final games and a breakdown
    /// of how play-history and trophy-history records were combined.
    /// </summary>
    public PsnGameProcessingResult CompleteWithStatistics(
        PsnGameProcessingContext context,
        IReadOnlyCollection<PsnSpecificTitleTrophy> specificTitleTrophies)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(specificTitleTrophies);

        var mergedGames = new List<PlayerGame>(
            context.FirstPassGames.Count + context.UnmatchedPlayedGames.Count);
        mergedGames.AddRange(context.FirstPassGames);

        var matchedCommunicationIds = new HashSet<string>(
            context.MatchedCommunicationIds,
            StringComparer.Ordinal);

        var specificTrophyMap = new Dictionary<string, List<TrophyData>>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var specificTrophy in specificTitleTrophies)
        {
            if (string.IsNullOrWhiteSpace(specificTrophy.SourceTitleId))
            {
                continue;
            }

            var trophy = MapTrophyTitle(
                specificTrophy.TrophyTitle,
                TitleIdToPlatform(specificTrophy.SourceTitleId));

            var sourceTitleId = specificTrophy.SourceTitleId.Trim();
            if (!specificTrophyMap.TryGetValue(sourceTitleId, out var summaries))
            {
                summaries = [];
                specificTrophyMap.Add(sourceTitleId, summaries);
            }

            summaries.Add(trophy);
        }

        var lowPlaytimeGamesRemoved = 0;
        var additionalTrophySetsAttached = 0;
        var unmatchedGamesMatchedBySpecificLookup = 0;
        var unmatchedPlayOnlyGamesRetained = 0;

        foreach (var game in context.UnmatchedPlayedGames)
        {
            var titleId = game.TitleId?.Trim();
            List<TrophyData> trophyMatches = [];
            if (!string.IsNullOrWhiteSpace(titleId) &&
                specificTrophyMap.TryGetValue(titleId, out var summaries))
            {
                trophyMatches = summaries;
            }

            additionalTrophySetsAttached += trophyMatches.Count;

            foreach (var trophy in trophyMatches)
            {
                if (!string.IsNullOrWhiteSpace(trophy.NpCommunicationId))
                {
                    matchedCommunicationIds.Add(trophy.NpCommunicationId);
                }
            }

            // Preserve the old threshold: remove play-history-only games at
            // one hour or less, but retain low-playtime games when trophies exist.
            if (trophyMatches.Count == 0 && game.PlayHours.GetValueOrDefault() <= 1)
            {
                lowPlaytimeGamesRemoved++;
                continue;
            }

            if (trophyMatches.Count > 0)
            {
                unmatchedGamesMatchedBySpecificLookup++;
            }
            else
            {
                unmatchedPlayOnlyGamesRetained++;
            }

            game.TrophyData = NormaliseTrophyData(trophyMatches);
            if (game.TrophyData.Count == 1)
            {
                game.Name = game.TrophyData[0].Name;
            }

            mergedGames.Add(game);
        }

        var lowProgressTrophyOnlyRemoved = 0;
        var trophyOnlyGames = new List<TrophyData>();

        foreach (var trophy in context.NormalisedTrophyTitles)
        {
            if (!string.IsNullOrWhiteSpace(trophy.NpCommunicationId) &&
                matchedCommunicationIds.Contains(trophy.NpCommunicationId))
            {
                continue;
            }

            // Preserve the original rule: trophy-only sets at 5% or less are
            // considered irrelevant and are not added to the player's history.
            if (trophy.Progress <= 5)
            {
                lowProgressTrophyOnlyRemoved++;
                continue;
            }

            trophyOnlyGames.Add(trophy);
        }

        var beforeDuplicateMerge = mergedGames.Count;
        mergedGames = MergeGamesWithSameTrophies(mergedGames);
        var duplicateGamesMerged = beforeDuplicateMerge - mergedGames.Count;
        var playHistoryGamesAfterDuplicateMerge = mergedGames.Count;
        var trophyOnlyGamesAdded = trophyOnlyGames.Count;

        foreach (var trophy in trophyOnlyGames)
        {
            mergedGames.Add(new PlayerGame
            {
                TitleId = null,
                Name = NormaliseName(trophy.Name),
                Platform = trophy.Platform ?? string.Empty,
                ConceptId = null,
                GameHubCoverUrl = null,
                ImageUrl = trophy.TrophyTitleIconUrl,
                PlayHours = null,
                PlayCount = null,
                FirstPlayed = null,
                LastPlayed = trophy.LastTrophyEarned,
                TrophyData = [CloneTrophyData(trophy)]
            });
        }

        // The original JavaScript sort treats a null firstPlayed date as the
        // Unix epoch (new Date(null) === 0). DateTime.MinValue preserves that
        // ordering, with lastPlayed acting as the tie-breaker.
        var finalGames = mergedGames
            .OrderBy(game => game.FirstPlayed ?? DateTime.MinValue)
            .ThenBy(game => game.LastPlayed ?? DateTime.MinValue)
            .ToArray();

        return new PsnGameProcessingResult(
            context,
            finalGames,
            specificTitleTrophies.Count,
            additionalTrophySetsAttached,
            unmatchedGamesMatchedBySpecificLookup,
            unmatchedPlayOnlyGamesRetained,
            lowPlaytimeGamesRemoved,
            lowProgressTrophyOnlyRemoved,
            duplicateGamesMerged,
            trophyOnlyGamesAdded,
            playHistoryGamesAfterDuplicateMerge);
    }

    private static List<PlayerGame> MergeGamesWithSameTrophies(
        IReadOnlyCollection<PlayerGame> games)
    {
        var mergedGames = new List<PlayerGame>(games.Count);
        var gamesByTrophySet = new Dictionary<string, PlayerGame>(StringComparer.Ordinal);

        foreach (var game in games)
        {
            var trophyKey = GetTrophyKey(game);
            if (trophyKey is null)
            {
                // Keep games without trophy data as individual records. This
                // avoids overwriting records that happen to share a title ID.
                mergedGames.Add(game);
                continue;
            }

            if (!gamesByTrophySet.TryGetValue(trophyKey, out var existing))
            {
                gamesByTrophySet.Add(trophyKey, game);
                mergedGames.Add(game);
                continue;
            }

            existing.PlayHours = (existing.PlayHours ?? 0) + (game.PlayHours ?? 0);
            existing.PlayCount = (existing.PlayCount ?? 0) + (game.PlayCount ?? 0);

            if (game.FirstPlayed is DateTime firstPlayed &&
                (existing.FirstPlayed is null || firstPlayed < existing.FirstPlayed.Value))
            {
                existing.FirstPlayed = firstPlayed;
            }

            if (game.LastPlayed is DateTime lastPlayed &&
                (existing.LastPlayed is null || lastPlayed > existing.LastPlayed.Value))
            {
                existing.LastPlayed = lastPlayed;
            }
        }

        return mergedGames;
    }

    private static List<TrophyData> NormaliseTrophyData(
        IEnumerable<TrophyData> trophies) => trophies
        .Select(CloneTrophyData)
        .ToList();

    private static TrophyData CloneTrophyData(TrophyData trophy) => new()
    {
        Name = NormaliseName(trophy.Name),
        NpCommunicationId = StripCommunicationIdSuffix(trophy.NpCommunicationId),
        TrophyTitleIconUrl = trophy.TrophyTitleIconUrl,
        Platform = trophy.Platform,
        Progress = trophy.Progress,
        EarnedTrophies = new TrophyCounts
        {
            Bronze = trophy.EarnedTrophies.Bronze,
            Silver = trophy.EarnedTrophies.Silver,
            Gold = trophy.EarnedTrophies.Gold,
            Platinum = trophy.EarnedTrophies.Platinum
        },
        DefinedTrophies = new TrophyCounts
        {
            Bronze = trophy.DefinedTrophies.Bronze,
            Silver = trophy.DefinedTrophies.Silver,
            Gold = trophy.DefinedTrophies.Gold,
            Platinum = trophy.DefinedTrophies.Platinum
        },
        LastTrophyEarned = trophy.LastTrophyEarned
    };

    private static TrophyData MapTrophyTitle(
        PsnTrophyTitle trophy,
        string? platformOverride)
    {
        return new TrophyData
        {
            Name = NormaliseTrophyTitleName(trophy.TrophyTitleName),
            NpCommunicationId = StripCommunicationIdSuffix(trophy.NpCommunicationId),
            TrophyTitleIconUrl = trophy.TrophyTitleIconUrl,
            Platform = platformOverride ?? trophy.TrophyTitlePlatform,
            Progress = ToProgressValue(trophy.Progress),
            EarnedTrophies = MapTrophyCounts(trophy.EarnedTrophies),
            DefinedTrophies = MapTrophyCounts(trophy.DefinedTrophies),
            LastTrophyEarned = trophy.LastUpdatedDateTime?.UtcDateTime
        };
    }

    private static TrophyCounts MapTrophyCounts(PsnTrophyCounts? counts) => new()
    {
        Bronze = counts?.Bronze ?? 0,
        Silver = counts?.Silver ?? 0,
        Gold = counts?.Gold ?? 0,
        Platinum = counts?.Platinum ?? 0
    };

    private static int ToProgressValue(double? progress)
    {
        if (progress is null || double.IsNaN(progress.Value) || double.IsInfinity(progress.Value))
        {
            return 0;
        }

        return (int)Math.Round(progress.Value, MidpointRounding.AwayFromZero);
    }

    private static string NormaliseTrophyTitleName(string? rawName)
    {
        var name = (rawName ?? string.Empty).Trim();
        if (name.Length >= 2 && name[0] == '(' && name[^1] == ')')
        {
            name = name[1..^1];
        }

        name = s_trophySuffixRegex.Replace(name, " ");
        name = Regex.Replace(
            name,
            @"\s*-\s*$",
            string.Empty,
            RegexOptions.CultureInvariant);
        name = s_multipleWhitespaceRegex.Replace(name, " ");

        return NormaliseName(name);
    }

    private static string NormaliseName(string? rawName)
    {
        var name = rawName ?? string.Empty;
        name = Regex.Replace(name, "[™®©]", string.Empty, RegexOptions.CultureInvariant);
        name = Regex.Replace(
            name,
            @"\s*:?\s*(PlayStationVita|PlayStation\s*3|PlayStation\s*4|PlayStation\s*5)\s+Edition",
            string.Empty,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        name = Regex.Replace(
            name,
            @"\s*\(?\s*(for\s+PS5|PS4|PS5|PS4\s*&\s*PS5|PlayStationVita|PS Vita|PlayStation\s*3|PlayStation\s*4|PlayStation\s*5)\s*\)?",
            string.Empty,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        name = Regex.Replace(
            name,
            @"\s*:?\s*(Game of the Year Edition|Ultimate Edition|Deluxe Edition|Deluxe Editiom|Collector's Edition|Limited Edition|Extended Edition|Console Edition|PlayStationVita Edition|PlayStation3 Edition|PlayStation4 Edition|Playstation5 Edition|Premium Edition|Special Edition)\s*$",
            string.Empty,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        name = Regex.Replace(
            name,
            @"\s+\(?\s*(ASIA|EU|JA|NA|JP)\s*\)?$",
            string.Empty,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        name = Regex.Replace(
            name,
            @"\s*:\s*Edition\s*$",
            string.Empty,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        name = Regex.Replace(
            name,
            @"\s+editon$",
            " edition",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        name = Regex.Replace(
            name,
            @"\s+HD\s*$",
            string.Empty,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        return name
            .Replace('‘', '\'')
            .Replace('’', '\'')
            .Replace('“', '"')
            .Replace('”', '"')
            .Trim();
    }

    private static string BuildNamePlatformKey(string? name, string? platform) =>
        $"{(name ?? string.Empty).ToLowerInvariant()}|{platform ?? string.Empty}";

    private static string? GetTrophyKey(PlayerGame game)
    {
        if (game.TrophyData.Count == 0)
        {
            return null;
        }

        return string.Join(
            "|",
            game.TrophyData
                .Select(trophy => trophy.NpCommunicationId ?? string.Empty)
                .OrderBy(id => id, StringComparer.Ordinal));
    }

    private static string? StripCommunicationIdSuffix(string? communicationId)
    {
        if (string.IsNullOrEmpty(communicationId))
        {
            return communicationId;
        }

        return communicationId.EndsWith("_00", StringComparison.OrdinalIgnoreCase)
            ? communicationId[..^3]
            : communicationId;
    }

    private static string? TitleIdToPlatform(string? titleId)
    {
        if (string.IsNullOrWhiteSpace(titleId))
        {
            return null;
        }

        if (titleId.StartsWith("CUSA", StringComparison.OrdinalIgnoreCase)) return "PS4";
        if (titleId.StartsWith("PPSA", StringComparison.OrdinalIgnoreCase)) return "PS5";
        if (titleId.StartsWith("PCSA", StringComparison.OrdinalIgnoreCase)) return "PS Vita";
        return null;
    }

    private static double DurationToHours(string? duration)
    {
        if (string.IsNullOrWhiteSpace(duration))
        {
            return 0;
        }

        var match = s_durationRegex.Match(duration);
        if (!match.Success)
        {
            return 0;
        }

        static double ParseGroup(Group group) =>
            group.Success && double.TryParse(
                group.Value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var value)
                ? value
                : 0;

        var hours = ParseGroup(match.Groups["hours"]);
        var minutes = ParseGroup(match.Groups["minutes"]);
        var seconds = ParseGroup(match.Groups["seconds"]);
        var totalHours = hours + minutes / 60d + seconds / 3600d;

        return Math.Round(totalHours, 2, MidpointRounding.AwayFromZero);
    }
}
