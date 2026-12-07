namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class TopDevelopersRule : CardinalityRule<CompanyAnalytic>
{
    protected override string EntityKey => "developers";

    protected override IReadOnlyList<CompanyAnalytic> Entities(EraAnalytics era) =>
        era.IGDBAnalytics.DeveloperAnalytics;

    protected override EnrichedPlayerGame? RepresentativeGame(
        EraAnalytics era, CompanyAnalytic d) =>
        IEraComponentRule.FindRepresentativeGame(era, developer: d.Name);

    protected override string Title => "Your Top Developers";

    protected override string DescriptionFor(RankingMetric metric) => metric switch
    {
        RankingMetric.Hours => "The developers behind your most played games.",
        RankingMetric.GamesPlayed => "The developers you returned to most.",
        _ => "Top developers",
    };

    protected override List<Stat> BuildStats(EraAnalytics era, CompanyAnalytic d, RankingMetric metric)
    {
        return
        [
            new Stat
            {
                Value = Math.Floor(d.HoursPlayed),
                Unit = Math.Floor(d.HoursPlayed) > 1 ? "hours" : "hour"
            },
            new Stat
            {
                Value = d.GamesPlayed,
                Unit = d.GamesPlayed > 1 ? "games" : "game"
            }
        ];
    }
}