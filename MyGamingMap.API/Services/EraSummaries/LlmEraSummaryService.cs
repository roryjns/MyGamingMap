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

            var usage = response.Usage;

            _logger.LogInformation(
                "LLM batch completed: {EraCount} eras | Input: {InputTokens} tokens | " +
                "Output: {OutputTokens} tokens | Total: {TotalTokens} tokens",
                eras.Count,
                usage?.InputTokenCount ?? 0,
                usage?.OutputTokenCount ?? 0,
                usage?.TotalTokenCount ?? 0);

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
    Read the full timeline, then name and caption each era as part of one
    connected PlayStation history. Show progression, carry-over, reversals and
    change; eras need not all represent a major turning point.

    Choose what genuinely makes each era distinctive. It may be a game or
    franchise, a way of playing (completion/platinum runs, same-day bursts,
    older games, rapid turnover, deep investment), or a combination. Neither
    titles nor behaviour takes priority. Name a game or franchise when it is
    prominent, shapes the period or makes the story more specific. It need not
    account for a majority of playtime: a strong or notable title can matter.
    Equally, do not name one just because it appears in the facts. Do not hide
    a meaningful title behind a generic behavioural label.

    Make eras distinct. Vary focus, openings, grammar and rhythm. Choose one
    clear thread per caption; connect it naturally to what came before where
    the facts support a transition. Do not force a transition when the pattern
    continues steadily.

    Labels: 2-5 words, specific and memorable. Choose one defining idea and
    express it as a continuous, natural descriptor, not a headline plus tagline.
    A leading game and an era-wide behaviour are separate signals: do not join
    them just because they occur in the same era. Completion/platinum counts,
    same-day bursts, release-age mix and play pace describe the era overall, not
    the leading game. Never imply a title owns or embodies one of these patterns
    (e.g. "Red Dead's trophy turn", "Rogue Company's platinum run" or "Ghost of
    Yotei's wider orbit") unless the facts explicitly link that specific game
    to that behaviour. The supplied facts do not provide per-game completion or
    behaviour metrics, so do not make those links. If the game itself defines
    the era, use a game-led label without attaching an unrelated pattern. If a
    behaviour defines it, use a behaviour-led label and leave the game out.
    Combine both only when a direct connection is supported. Avoid generic
    formulas like "The X Era".
    Captions: 2-3 natural sentences, usually 280-350 characters, second
    person, UK English. Each must stand alone because readers may see them
    minutes apart. Do not open with a bare sequence connector such as "Then",
    "After that" or "Next". If opening with a link to the prior era, briefly
    remind the reader what defined it (for example, a platinum-heavy stretch
    or a period led by a named game); never assume they remember its caption.
    Prefer a direct opening when no useful contrast exists. Explain what made
    this period distinctive and how it relates to your wider history. A
    relevant title may appear in the label, caption or both. Do not list facts
    or simply repeat the label.

    Game-share bands: dominant >=55%, strong >=30%, notable >=15%, supporting
    <15%. Same-day means first-to-last recorded play within 24 hours, not
    necessarily 100% completion. Back-catalogue means first played 5+ years
    after release. "New release" means first played within 21 days after
    release. Games first played within five years of release are not necessarily
    new releases; describe that wider age band literally. Do not use "recent"
    as a release-age label or use "new games" ambiguously. Release-age ratios
    use games with known release dates.
    Completion counts are distinct games with 100% trophy completion or a
    platinum recorded in that era. Platform lists describe games started there.

    Ground every claim in the facts. Do not invent events, dates or motives,
    infer month-specific activity, or quote raw hours/percentages. Avoid generic
    personality claims, hype, clichés, statistics-led prose, em/en dashes,
    exclamations and rhetorical questions. Not every fact needs mentioning.

    Return one entry per era in chronological order, keyed by start month:
    { "eras": [{ "start": "YYYY-MM", "label": "...", "summary": "..." }] }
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

        // Leave a small tolerance above the target length.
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
