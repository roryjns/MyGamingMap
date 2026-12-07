using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// Intermediate state between matching the played-game list against the
/// player's trophy-title list and fetching trophy summaries for unmatched
/// played-game title IDs.
/// </summary>
public sealed class PsnGameProcessingContext
{
    internal PsnGameProcessingContext(
        List<PlayerGame> firstPassGames,
        List<PlayerGame> unmatchedPlayedGames,
        List<TrophyData> normalisedTrophyTitles,
        HashSet<string> matchedCommunicationIds,
        IReadOnlyList<string> titleIdsToLookup,
        int rawPlayedGameCount,
        int excludedMediaGameCount,
        int rawTrophyTitleCount,
        int excludedUnstartedLegacyTrophyCount,
        int firstPassMatchedGameCount)
    {
        FirstPassGames = firstPassGames;
        UnmatchedPlayedGames = unmatchedPlayedGames;
        NormalisedTrophyTitles = normalisedTrophyTitles;
        MatchedCommunicationIds = matchedCommunicationIds;
        TitleIdsToLookup = titleIdsToLookup;
        RawPlayedGameCount = rawPlayedGameCount;
        ExcludedMediaGameCount = excludedMediaGameCount;
        RawTrophyTitleCount = rawTrophyTitleCount;
        ExcludedUnstartedLegacyTrophyCount = excludedUnstartedLegacyTrophyCount;
        FirstPassMatchedGameCount = firstPassMatchedGameCount;
    }

    internal List<PlayerGame> FirstPassGames { get; }
    internal List<PlayerGame> UnmatchedPlayedGames { get; }
    internal List<TrophyData> NormalisedTrophyTitles { get; }
    internal HashSet<string> MatchedCommunicationIds { get; }

    /// <summary>Distinct played-game title IDs requiring the second lookup pass.</summary>
    public IReadOnlyList<string> TitleIdsToLookup { get; }

    public int RawPlayedGameCount { get; }
    public int ExcludedMediaGameCount { get; }
    public int EligiblePlayedGameCount => FirstPassGames.Count + UnmatchedPlayedGames.Count;
    public int RawTrophyTitleCount { get; }
    public int ExcludedUnstartedLegacyTrophyCount { get; }
    public int EligibleTrophyTitleCount => NormalisedTrophyTitles.Count;
    public int FirstPassMatchedGameCount { get; }
    public int UnmatchedPlayedGameCount => UnmatchedPlayedGames.Count;
}
