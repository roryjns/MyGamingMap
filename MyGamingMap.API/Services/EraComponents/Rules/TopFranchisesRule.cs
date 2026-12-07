namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class TopFranchisesRule : CardinalityRule<FranchiseAnalytic>
{
    protected override string EntityKey => "franchises";

    protected override IReadOnlyList<FranchiseAnalytic> Entities(EraAnalytics era) =>
        era.IGDBAnalytics.FranchiseAnalytics;

    protected override EnrichedPlayerGame? RepresentativeGame(
        EraAnalytics era, FranchiseAnalytic f) =>
        IEraComponentRule.FindRepresentativeGame(era, franchise: f.Name);

    protected override string Title => "Your Top Franchises";

    protected override string DescriptionFor(RankingMetric metric) => metric switch
    {
        RankingMetric.Hours       => "The franchises whose games took the most time.",
        RankingMetric.GamesPlayed => "The franchises you sampled most.",
        _ => "Top franchises",
    };

    protected override List<Stat> BuildStats(EraAnalytics era, FranchiseAnalytic f, RankingMetric metric)
    {
        return
        [
            new Stat
            {
                Value = Math.Floor(f.HoursPlayed),
                Unit = Math.Floor(f.HoursPlayed) > 1 ? "hours" : "hour"
            }, new Stat
            {
                Value = f.GamesPlayed,
                Unit = f.GamesPlayed > 1 ? "games" : "game"
            }
        ];
    }
}