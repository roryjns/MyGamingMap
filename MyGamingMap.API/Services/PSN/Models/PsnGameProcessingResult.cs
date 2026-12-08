using MyGamingMap.API.Models.DTOs;

namespace MyGamingMap.API.Services.PSN.Models;

/// <summary>
/// Final processed games together with counts describing each processing
/// decision made while combining play history and trophy history.
/// </summary>
public sealed class PsnGameProcessingResult
{
    internal PsnGameProcessingResult(
        PsnGameProcessingContext context,
        IReadOnlyList<PlayerGame> games,
        int specificTitleSummariesReceived,
        int additionalTrophySetsAttached,
        int unmatchedPlayedGamesMatchedBySpecificLookup,
        int unmatchedPlayedGamesRetainedWithoutTrophies,
        int lowPlaytimeUnmatchedGamesRemoved,
        int lowProgressTrophyOnlySetsRemoved,
        int duplicatePlayedGameRecordsMerged,
        int trophyOnlyGamesAdded,
        int playHistoryGamesAfterDuplicateMerge)
    {
        RawPlayedGameCount = context.RawPlayedGameCount;
        ExcludedMediaGameCount = context.ExcludedMediaGameCount;
        EligiblePlayedGameCount = context.EligiblePlayedGameCount;
        RawTrophyTitleCount = context.RawTrophyTitleCount;
        ExcludedUnstartedLegacyTrophyCount = context.ExcludedUnstartedLegacyTrophyCount;
        EligibleTrophyTitleCount = context.EligibleTrophyTitleCount;
        FirstPassMatchedGameCount = context.FirstPassMatchedGameCount;
        FirstPassTrophySetCount = context.FirstPassGames.Sum(game => game.TrophyData.Count);
        UnmatchedPlayedGameCount = context.UnmatchedPlayedGameCount;
        DistinctTitleIdsRequested = context.TitleIdsToLookup.Count;

        SpecificTitleSummariesReceived = specificTitleSummariesReceived;
        AdditionalTrophySetsAttached = additionalTrophySetsAttached;
        UnmatchedPlayedGamesMatchedBySpecificLookup = unmatchedPlayedGamesMatchedBySpecificLookup;
        UnmatchedPlayedGamesRetainedWithoutTrophies = unmatchedPlayedGamesRetainedWithoutTrophies;
        LowPlaytimeUnmatchedGamesRemoved = lowPlaytimeUnmatchedGamesRemoved;
        LowProgressTrophyOnlySetsRemoved = lowProgressTrophyOnlySetsRemoved;
        DuplicatePlayedGameRecordsMerged = duplicatePlayedGameRecordsMerged;
        TrophyOnlyGamesAdded = trophyOnlyGamesAdded;
        PlayHistoryGamesAfterDuplicateMerge = playHistoryGamesAfterDuplicateMerge;
        Games = games;
    }

    public int RawPlayedGameCount { get; }
    public int ExcludedMediaGameCount { get; }
    public int EligiblePlayedGameCount { get; }

    public int RawTrophyTitleCount { get; }
    public int ExcludedUnstartedLegacyTrophyCount { get; }
    public int EligibleTrophyTitleCount { get; }

    /// <summary>Played games matched to trophy titles by normalised name and platform.</summary>
    public int FirstPassMatchedGameCount { get; }

    /// <summary>Individual trophy sets attached during the first name/platform pass.</summary>
    public int FirstPassTrophySetCount { get; }

    /// <summary>Played games not matched during the first name/platform pass.</summary>
    public int UnmatchedPlayedGameCount { get; }

    /// <summary>Distinct played-game title IDs sent to the specific-title endpoint.</summary>
    public int DistinctTitleIdsRequested { get; }

    /// <summary>All trophy summaries returned by the specific-title endpoint.</summary>
    public int SpecificTitleSummariesReceived { get; }

    /// <summary>Individual trophy summaries attached to unmatched played-game records.</summary>
    public int AdditionalTrophySetsAttached { get; }

    /// <summary>Unmatched played-game records that received one or more trophy summaries.</summary>
    public int UnmatchedPlayedGamesMatchedBySpecificLookup { get; }

    /// <summary>Unmatched played-game records retained with no trophy data.</summary>
    public int UnmatchedPlayedGamesRetainedWithoutTrophies { get; }

    /// <summary>Unmatched play-history records removed because they had no trophies and one hour or less.</summary>
    public int LowPlaytimeUnmatchedGamesRemoved { get; }

    /// <summary>Unmatched trophy sets excluded because progress was 5% or less.</summary>
    public int LowProgressTrophyOnlySetsRemoved { get; }

    /// <summary>Duplicate play-history records collapsed by identical trophy communication-ID sets.</summary>
    public int DuplicatePlayedGameRecordsMerged { get; }

    /// <summary>Trophy-only records appended to the final game collection.</summary>
    public int TrophyOnlyGamesAdded { get; }

    /// <summary>Play-history-backed games remaining after duplicate merging.</summary>
    public int PlayHistoryGamesAfterDuplicateMerge { get; }

    public IReadOnlyList<PlayerGame> Games { get; }
    public int FinalGameCount => Games.Count;
}
