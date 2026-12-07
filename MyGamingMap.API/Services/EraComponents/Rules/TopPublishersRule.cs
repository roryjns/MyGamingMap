namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class TopPublishersRule : CardinalityRule<CompanyAnalytic>
{
    protected override string EntityKey => "publishers";

    protected override IReadOnlyList<CompanyAnalytic> Entities(EraAnalytics era) =>
        era.IGDBAnalytics.PublisherAnalytics;

    protected override EnrichedPlayerGame? RepresentativeGame(
        EraAnalytics era, CompanyAnalytic p) =>
        IEraComponentRule.FindRepresentativeGame(era, publisher: p.Name);

    protected override string Title => "Your Top Publishers";

    protected override string DescriptionFor(RankingMetric metric) => metric switch
    {
        RankingMetric.Hours => "The publishers whose games took the most time.",
        RankingMetric.GamesPlayed => "The publishers you played the most games from.",
        _ => "Top publishers",
    };

    // Replaces the old CalloutStatLabel method
    protected override List<Stat> BuildStats(EraAnalytics era, CompanyAnalytic p, RankingMetric metric)
    {
        return
        [
            new Stat
            {
                Value = Math.Floor(p.HoursPlayed),
                Unit = Math.Floor(p.HoursPlayed) > 1 ? "hours" : "hour"
            },
            new Stat
            {
                Value = p.GamesPlayed,
                Unit = p.GamesPlayed > 1 ? "games" : "game"
            }
        ];
    }
}