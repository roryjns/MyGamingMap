namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

internal static class Quiz
{
    public const int OptionCount = 4;

    public static bool HasClearFirst(IReadOnlyList<double> values, double ratio = 1.5)
    {
        if (values.Count < 2) return false;
        var ordered = values.OrderByDescending(v => v).ToList();
        return ordered[0] >= ratio * ordered[1];
    }

    public static QuizComponent Build(
    string question,
    EnrichedPlayerGame correct,
    string? explanation,
    IEnumerable<EnrichedPlayerGame> distractors,
    int seed)
    {
        // Build the option list with an isCorrect flag, so the shuffle carries
        // the answer with the option rather than relying on label matching.
        var entries = new List<(QuizOption Option, bool IsCorrect)>
    {
        (new QuizOption
        {
            Label = correct.PlayerGame.Name,
            ImageUrl = correct.IGDBGame?.CoverId,
        }, true),
    };

        entries.AddRange(distractors.Select(d => (
            new QuizOption
            {
                Label = d.PlayerGame.Name,
                ImageUrl = d.IGDBGame?.CoverId,
            },
            false
        )));

        // Seeded Fisher–Yates: stable per era, random to the user.
        var rng = new Random(seed);
        for (var i = entries.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (entries[i], entries[j]) = (entries[j], entries[i]);
        }

        var correctIndex = entries.FindIndex(e => e.IsCorrect);

        return new QuizComponent
        {
            Title = question,
            Description = "Test your memory.",
            Options = [.. entries.Select(e => e.Option)],
            CorrectIndex = correctIndex,
            Explanation = explanation,
        };
    }
}

public abstract class QuizRule : IEraComponentRule
{
    protected abstract string EntityKey { get; }
    protected abstract string Question { get; }
        protected abstract string Explanation { get; } 
    protected abstract IReadOnlyList<EnrichedPlayerGame> Accepted(EraAnalytics era);
    protected abstract bool NearMiss(EraAnalytics era, EnrichedPlayerGame g);
    protected abstract double Proximity(EnrichedPlayerGame g);

    /// The best proximity this rule can produce, used to normalise quality
    /// into [0, 1]. E.g. SingleDayQuizRule's Proximity = 7 - span, so the
    /// best possible is 7 - 0 = 7 (or 6 if the span is at least 1 day).
    protected abstract double MaxProximity { get; }

    private const int MinNearMisses = 2;
    private const int PreferredNearMisses = 3;

    public string DataSource => $"quiz:{EntityKey}";

    public double Strength(EraAnalytics era)
    {
        var accepted = Accepted(era);
        if (accepted.Count != 1) return 0;

        var nearMisses = NearMisses(era);
        if (nearMisses.Count < MinNearMisses) return 0;

        // Quantity: 2 near-misses is the eligibility floor (barely a quiz),
        // 3 is "preferred" (full complement of distractors), and 3+ saturates.
        // A 2-near-miss quiz is still buildable (2 distractors + 1 correct = 3
        // options), but it's a weaker quiz than a full 4-option one.
        var quantity = Math.Min((nearMisses.Count - 1) / (PreferredNearMisses - 1.0), 1.0);

        // Quality: average proximity of the distractors we'd actually show.
        // With 2 near-misses, average over 2; with 3+, average over 3.
        var topProximity = nearMisses
            .OrderByDescending(Proximity)
            .Take(Quiz.OptionCount - 1)
            .Average(Proximity);

        var quality = MaxProximity > 0
            ? Math.Clamp(topProximity / MaxProximity, 0, 1)
            : 0;

        var acceptedProximity = Proximity(accepted[0]);
        var closestNearMiss = nearMisses.Min(Proximity);
        var sharpness = MaxProximity > 0
            ? Math.Clamp((acceptedProximity - closestNearMiss) / MaxProximity, 0, 1)
            : 0;

        return 0.4 * quantity + 0.4 * quality + 0.2 * sharpness;
    }

    public bool IsEligible(EraAnalytics era)
    {
        if (Accepted(era).Count != 1) return false;
        return NearMisses(era).Count >= MinNearMisses;
    }

    public EraComponent Build(EraAnalytics era)
    {
        var correct = Accepted(era)[0];
        var distractors = NearMisses(era)
            .OrderByDescending(Proximity)
            .Take(Quiz.OptionCount - 1);

        return Quiz.Build(
            Question,
            correct,
            Explanation,
            distractors,
            seed: HashCode.Combine(EntityKey, era.Start));
    }

    private List<EnrichedPlayerGame> NearMisses(EraAnalytics era)
    {
        var accepted = Accepted(era).ToHashSet(new GameByIdentity());
        return [.. era.MergedGamesStarted
            .Where(g => !accepted.Contains(g))
            .Where(g => NearMiss(era, g))];
    }

    internal sealed class GameByIdentity : IEqualityComparer<EnrichedPlayerGame>
    {
        public bool Equals(EnrichedPlayerGame? x, EnrichedPlayerGame? y) =>
            x is not null && y is not null &&
            string.Equals(x.PlayerGame.Name, y.PlayerGame.Name, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode(EnrichedPlayerGame g) =>
            StringComparer.OrdinalIgnoreCase.GetHashCode(g.PlayerGame.Name);
    }
}