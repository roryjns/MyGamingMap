namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class TopGenresRule : ChartRule
{
    protected override string EntityKey => "genres";

    protected override IReadOnlyList<(string Label, int Value)> Slices(EraAnalytics era) =>
        era.IGDBAnalytics.GenreAnalytics
            .Where(g => g.GamesPlayed > 0)
            .Select(g => (g.Name, g.GamesPlayed))
            .ToList();

    protected override string Unit => "games";

    protected override string Title => "Genre Breakdown";
    
    protected override string DescriptionFor(IReadOnlyList<(string Label, int Value)> slices)
    {
        // Because ChartMerge has already ordered the slices descending, the first slice is the top genre.
        var topGenre = slices[0].Label;
        return $"{topGenre} was your most-played genre during this era.";
    }
}