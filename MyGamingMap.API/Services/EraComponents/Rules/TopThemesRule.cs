namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class TopThemesRule : ChartRule
{
    protected override string EntityKey => "themes";

    protected override IReadOnlyList<(string Label, int Value)> Slices(EraAnalytics era) =>
        era.IGDBAnalytics.ThemeAnalytics
            .Where(g => g.GamesPlayed > 0)
            .Select(g => (g.Name, g.GamesPlayed))
            .ToList();

    protected override string Unit => "games";

    protected override string Title => "Theme Breakdown";

    protected override string DescriptionFor(IReadOnlyList<(string Label, int Value)> slices)
    {
        // Because ChartMerge has already ordered the slices descending, the first slice is the top theme.
        var topTheme = slices[0].Label;
        return $"{topTheme} was the defining theme of this era.";
    }
}