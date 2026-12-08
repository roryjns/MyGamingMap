namespace MyGamingMap.API.Services.EraSummaries;

using Microsoft.Extensions.AI;

public sealed class LlmEraSummaryService(IChatClient client, ILogger<LlmEraSummaryService> logger) : IEraSummaryService
{
    private readonly IChatClient _client = client;
    private readonly ILogger<LlmEraSummaryService> _logger = logger;

    public async Task<IReadOnlyList<(string Label, string Summary)?>> SummariseAllAsync(
        IReadOnlyList<EraFacts> eras, CancellationToken ct = default)
    {
        if (eras.Count == 0) return [];

        var userPrompt = EraFactsBuilder.BuildBatchPrompt(eras);
        Console.WriteLine($"Batch user prompt ({userPrompt.Length} chars):\n{userPrompt}");

        try
        {
            var messages = new List<ChatMessage>
            {
                new(ChatRole.System, SystemPrompt),
                new(ChatRole.User, userPrompt),
            };

            var response = await _client.GetResponseAsync<EraSummariesResponse>(
                messages,
                new ChatOptions
                {
                    ResponseFormat = ChatResponseFormat.ForJsonSchema<EraSummariesResponse>(),
                },
                cancellationToken: ct);

            var results = Reconcile(response.Result, eras, out var invalidCount);

            if (invalidCount > 0)
            {
                _logger.LogWarning(
                    "LLM batch: {Invalid} of {Total} era(s) invalid, using fallback for those",
                    invalidCount, eras.Count);
            }

            return results;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex,
                "LLM batch call failed for {Count} eras; using fallback for all",
                eras.Count);

            return Enumerable.Repeat<(string, string)?>(null, eras.Count).ToList();
        }
    }


    private const string SystemPrompt = """
    You are writing a chronicle of a player's PlayStation history. You will
    receive facts about all their eras in chronological order. Write one
    distinctive label and one narrative summary for each era.

    The result should read like a thoughtful retrospective of someone's
    gaming history. Be observant, specific, confident in identifying patterns,
    and occasionally wry when the facts genuinely warrant it.

    Your job is not to list statistics or describe every fact. Find the most
    interesting, defensible story in each era and tell it naturally.

    # Editorial approach

    Before writing, consider the entire set of eras.

    For each era, identify its strongest distinguishing feature. This might be:

    - A particular game's dominance or sustained presence.
    - A franchise or developer becoming prominent.
    - A return to a previously important game or series.
    - A change in platform or gaming generation.
    - A concentrated period of completing games or earning platinums.
    - A particularly broad rotation of games.
    - A shift between different kinds of games.
    - A long period of playing the same titles.
    - A quiet or unusually short period.
    - A change in release habits, such as playing new releases close to launch.
    - Its relative density compared with other eras.

    These are possible angles, not a checklist. Use only those supported
    by the facts.

    Choose the angle that makes the era interesting. Do not try to fit
    multiple unrelated observations into every summary, and do not force
    an arc where there is none.

    Some eras will have a clear story. Others will simply describe a
    particular game, a stretch of consistent play, or a period of little
    activity. That is perfectly acceptable.

    # Variation across eras

    The summaries must feel like individual pieces of writing, not
    repeated variations of the same template.

    Vary:
    - What the opening sentence focuses on.
    - Whether the player, a game, a platform, or a particular behaviour
    is the grammatical subject.
    - The order in which observations are introduced.
    - Sentence length and construction.
    - Whether the summary explains a transition, describes a sustained
    pattern, or simply makes an observation.

    Do not repeatedly open with "You [verb]".
    Do not repeatedly introduce a game, explain its playtime, and then
    mention a platinum.
    Do not repeatedly describe a game as an "anchor".
    Do not end every summary with a concluding observation or comparison.

    Compare all generated summaries before returning them. Avoid reusing
    the same opening construction, sentence structure, or distinctive
    phrasing in adjacent eras. If two eras genuinely have similar stories,
    do not invent differences merely to make them sound different.

    Variation must come from the facts, not from forced creativity.

    # Labels

    Two to five words. Each label should give the era a recognisable
    identity and relate to something specific in its facts.

    Apply the following rules in order:

    1. If `dominantGames` has exactly one entry, the label MUST name that
    game or reference it unmistakably.

    2. If `dominantGames` is empty and `topFranchises` has exactly one
    entry, the label MUST name or clearly reference that franchise.

    3. If `dominantGames` is empty and `otherTopGames` has exactly one
    entry, the label MUST name that game.

    4. If `dominantGames` is empty, `otherTopGames` has multiple entries,
    and `topDevelopers` has exactly one entry, the label MUST name
    that developer.

    5. Otherwise, describe the era's distinguishing character using
    something concrete from the facts.

    Vary the construction of labels across the set. Do not mechanically
    produce "The [Game] Years" or "The [Game] Era". Use different natural
    constructions where appropriate.

    Avoid generic labels, player archetypes, and value judgements.

    Examples of unsuitable labels:
    "Mixed Bag", "The Completionist", "A Diffuse Adventure",
    "The Expansive Narrative", "The Future Awaits".

    A label must not name a game other than the dominant game when one
    exists.

    # Summaries

    Write two or three sentences, generally around 300–350 characters.
    Do not pad a summary to reach the target length. A shorter, specific
    summary is preferable to a longer one containing filler.

    ## Finding the story

    Open with the most interesting supported observation. This could be
    a game, a change in platform, a particular behaviour, a completion
    pattern, or something else distinctive about the era.

    Do not default to opening with a game title. Equally, do not avoid
    doing so when the game is genuinely the most interesting part.

    Every summary must mention at least one game from `dominantGames`,
    `otherTopGames`, `acclaimedTitles`, or `platinumGames`.

    Give named games context. Explain their significance when the facts
    make that significance interesting, but do not mechanically attach
    a statistic or achievement to every title.

    A game might matter because it dominated playtime, persisted across
    the era, returned after an absence, received a platinum, or formed
    part of a broader pattern. Use the actual evidence rather than
    repeating the same explanation.

    For eras without a dominant game, describe the actual games played.
    Do not simply characterise the period as varied or widespread.
    Mention at least two named titles when the facts provide them.

    ## Arcs and continuity

    Only describe a transition when the facts support one.

    An arc might involve a platform change, a franchise emerging or
    fading, a dominant game appearing or disappearing, or a change in
    completion behaviour.

    If there is no transition, describe what persisted. A steady period
    does not need an invented beginning, middle, or end.

    Do not manufacture contradictions between unrelated events. A
    player can play many games and earn many platinums in the same era.
    Present compatible facts together rather than framing them as
    surprising opposites.

    Do not force comparisons using words such as "despite", "yet", or
    "still" unless the facts genuinely establish a contradiction.

    ## Platform changes

    Platform transitions are important when they occur.

    When the primary platform changes between eras, describe the
    transition naturally. Consider the wider sequence: a platform
    becoming primary and remaining so is more meaningful than treating
    every era as an isolated switch.

    Do not mention platform mix when it has not changed and is not
    otherwise relevant.

    ## Relative comparisons

    Use relative density and comparisons between eras when they add
    something meaningful. For example, a period might be the busiest,
    quietest, or most concentrated in the entire history.

    Use the rankings and comparisons supplied in the facts. Do not
    invent numerical values or comparisons.

    # Grounding and accuracy

    Every proper noun (game, developer, franchise, publisher) must
    appear verbatim in the facts.

    Do not invent games, events, dates, achievements, or relationships.
    Do not assume a game was played simply because its platform or
    genre suggests it should have been.

    The fact lists are independent. A game in `acclaimedTitles` is not
    necessarily in `platinumGames`, and vice versa. Only connect facts
    from different lists when the same title appears in both.

    The `platinums` count refers to the titles in `platinumGames`.
    Do not imply that one list caused or produced a fact in another.

    You may compare eras and identify patterns across the player's
    history, but only when the supplied facts support the comparison.

    Do not cite raw estimated playtime in hours.

    Avoid numeric values from the facts, except for platinum counts.
    Use relative descriptions instead. For example, describe a share
    as "nearly half your time" rather than quoting a percentage.

    Do not invent month-level events. The only month-granular facts
    are the era start and end, `dominantGameMonthCoverage`, and
    `longestNewGameDrought`. Do not infer that a particular game was
    played in a particular month without supporting data.

    Do not introduce outside historical context, such as the pandemic,
    unless it is explicitly represented in the supplied facts.

    # Voice and style

    Second person when referring to the player. UK English.

    Observational, thoughtful, and natural. Not a hype-man, coach,
    reviewer, or statistical report.

    Be confident when identifying a clear pattern, but do not
    overinterpret weak evidence.

    Avoid:
    - Value judgements about game quality or the player's performance.
    - Praise words such as "impressive", "remarkable", "staggering",
    "exceptional", and "outstanding".
    - Clichés such as "defined your time", "left in the dust",
    "kept things fresh", "had their charm", and "gems like".
    - Abstract openers such as "A blend of experiences" or
    "A diverse array of".
    - Generic claims about the player's personality or state of mind.
    - Referring to the output as "this era", "this chapter", or
    "this summary".
    - Em dashes and en dashes.
    - Exclamations and rhetorical questions.
    - Repeatedly using the same descriptive words or phrases.

    Do not personify a lack of dominant game. It means playtime was
    spread across several titles, not that the player was unfocused,
    restless, or indecisive.

    # Output

    Return JSON:
    {
    "eras": [
        {
        "start": "YYYY-MM",
        "label": "...",
        "summary": "..."
        }
    ]
    }

    Return exactly one entry per input era, in chronological order.
    Use the era's supplied start month. Do not omit eras.
    """;


    private static List<(string Label, string Summary)?> Reconcile(
        EraSummariesResponse? raw,
        IReadOnlyList<EraFacts> eras,
        out int invalidCount)
    {
        invalidCount = 0;
        var results = new List<(string, string)?>(eras.Count);

        var byStart = new Dictionary<(int Year, int Month), EraSummaryEntry>();
        foreach (var entry in raw?.Eras ?? [])
        {
            var parsed = ParseStart(entry.Start);
            if (parsed is { } dt) byStart[(dt.Year, dt.Month)] = entry;
        }

        foreach (var facts in eras)
        {
            var key = (facts.Start.Year, facts.Start.Month);

            if (byStart.TryGetValue(key, out var entry) && IsValid(entry, facts))
            {
                results.Add((entry.Label, entry.Summary));
            }
            else
            {
                invalidCount++;
                results.Add(null);
            }
        }

        return results;
    }

    private static DateTime? ParseStart(string? s)
    {
        if (string.IsNullOrWhiteSpace(s) || s.Length < 7) return null;
        if (!int.TryParse(s.AsSpan(0, 4), out var y)) return null;
        if (!int.TryParse(s.AsSpan(5, 2), out var m)) return null;
        if (m is < 1 or > 12) return null;
        return new DateTime(y, m, 1);
    }

    private static bool IsValid(EraSummaryEntry r, EraFacts facts)
    {
        var reason = ValidationError(r);
        if (reason is null) return true;

        Console.WriteLine(
            $"[Validation] era {facts.Start:yyyy-MM} rejected: {reason} | " +
            $"label={Truncate(r.Label, 60)} | summary={Truncate(r.Summary, 80)}");
        return false;
    }

    private static string? ValidationError(EraSummaryEntry r)
    {
        if (string.IsNullOrWhiteSpace(r.Label))
            return "label is empty";

        var words = r.Label.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (words.Length < 2 || words.Length > 5)
            return $"label has {words.Length} words (expected 2-5)";

        if (string.IsNullOrWhiteSpace(r.Summary))
            return "summary is empty";

        // 70 chars leeway since gpt-4o-mini can't count
        if (r.Summary.Length > 420)
            return $"summary is {r.Summary.Length} chars (max 420)";

        var sentenceCount = r.Summary
            .Split(['.', '!', '?'], StringSplitOptions.RemoveEmptyEntries)
            .Length;

        if (sentenceCount is < 2 or > 4)
            return $"summary has {sentenceCount} sentence(s) (expected 2-4)";

        return null;
    }

    private static string Truncate(string? value, int max)
    {
        if (string.IsNullOrEmpty(value)) return "<empty>";
        value = value.ReplaceLineEndings(" ");
        return value.Length <= max ? value : value[..max] + "…";
    }

}
