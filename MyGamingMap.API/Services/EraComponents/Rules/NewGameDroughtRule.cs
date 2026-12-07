namespace MyGamingMap.API.Services.EraComponents.Rules;

using MyGamingMap.API.Models.DTOs;

public sealed class NewGameDroughtRule : IEraComponentRule
{
    public string DataSource => "callout:new-game-drought";

    public double Strength(EraAnalytics era)
    {
        var days = era.NewGameDroughts.DurationDays;
        if (days <= 0) return 0;
        return 1.0 - Math.Exp(-days / 180.0);
    }

    public bool IsEligible(EraAnalytics era)
    {
        var drought = era.NewGameDroughts;

        if (drought.DurationDays <= 0)
        {
            Log(era, "ineligible (no drought)");
            return false;
        }

        Log(era, $"callout ({drought.DurationDays} days)");
        return true;
    }

    public EraComponent Build(EraAnalytics era)
    {
        var drought = era.NewGameDroughts!;

        var entries = new List<CalloutEntry>();

        if (drought.LastGameBefore is not null)
        {
            entries.Add(CreateEntry(drought.LastGameBefore, "Last game before", isBefore: true));
        }

        if (drought.FirstGameAfter is not null)
        {
            entries.Add(CreateEntry(drought.FirstGameAfter, "First game after", isBefore: false));
        }

        return new DroughtComponent
        {
            Title = "A Quiet Time",
            Description = "A long stretch with no new games.",
            Entries = entries,
            DurationLabel = FormatDurationLabel(drought.LastGameBefore, drought.FirstGameAfter, drought.DurationDays),
        };
    }

    private static CalloutEntry CreateEntry(
        EnrichedPlayerGame game,
        string caption,
        bool isBefore)
    {
        var playedDate = isBefore
            ? game.PlayerGame.LastPlayed
            : game.PlayerGame.FirstPlayed;

        return new CalloutEntry
        {
            Label = game.PlayerGame.Name,
            ImageUrl = game.IGDBGame?.CoverId,
            Stats =
            [
                new Stat
                {
                    Label = playedDate?.ToString("d MMM yyyy") ?? "Unknown date",
                    Value = 0,
                    Unit = "",
                },
                new Stat
                {
                    Label = caption,
                    Value = 0,
                    Unit = "",
                },
            ],
        };
    }

    private void Log(EraAnalytics era, string decision) =>
        Console.WriteLine(
            $"{GetType().Name} [{era.Start:yyyy-MM} – {era.End:yyyy-MM}]: {decision}");

    private static string FormatDurationLabel(
    EnrichedPlayerGame? lastBefore,
    EnrichedPlayerGame? firstAfter,
    double fallbackDays)
    {
        var start = lastBefore?.PlayerGame.LastPlayed;
        var end = firstAfter?.PlayerGame.FirstPlayed;

        if (start is not null && end is not null && end.Value > start.Value)
        {
            return FormatCalendarSpan(start.Value, end.Value);
        }

        return FormatApproximateSpan(fallbackDays);
    }

    private static string FormatCalendarSpan(DateTime start, DateTime end)
    {
        // Calendar-accurate year/month/day breakdown: advance year by year, then
        // month by month, then count the remaining days. This handles month-end
        // and leap-year edges correctly (unlike dividing a day count).
        var years = 0;
        var cursor = start;
        while (cursor.AddYears(1) <= end)
        {
            cursor = cursor.AddYears(1);
            years++;
        }

        var months = 0;
        while (cursor.AddMonths(1) <= end)
        {
            cursor = cursor.AddMonths(1);
            months++;
        }

        var days = (end.Date - cursor.Date).Days;

        return Compose(years, months, days);
    }

    private static string FormatApproximateSpan(double days)
    {
        if (days < 1) return "less than a day";

        var years = (int)(days / 365);
        var afterYears = days - years * 365;
        var months = (int)(afterYears / 30);
        var remainingDays = (int)Math.Round(afterYears - months * 30);

        return Compose(years, months, remainingDays);
    }

    /// <summary>
    /// "X years and Y months" when there are years, "Y months and Z days" when
    /// there are no years, single unit when only one is non-zero.
    /// </summary>
    private static string Compose(int years, int months, int days)
    {
        var parts = new List<string>();

        if (years > 0)
        {
            parts.Add($"{years} {(years == 1 ? "year" : "years")}");
        }

        if (months > 0)
        {
            parts.Add($"{months} {(months == 1 ? "month" : "months")}");
        }

        // Only surface days when there are no years — the "X years and Y months"
        // form is the requested wording; days are only used in the months+days form.
        if (years == 0 && days > 0)
        {
            parts.Add($"{days} {(days == 1 ? "day" : "days")}");
        }

        return parts.Count switch
        {
            0 => "less than a day",
            1 => parts[0],
            _ => string.Join(" and ", parts),
        };
    }
}