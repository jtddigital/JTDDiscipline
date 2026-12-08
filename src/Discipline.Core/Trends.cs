using System.Globalization;

namespace Discipline.Core;

/// <summary>A span of days ending today, picked from a menu [TRD-01, TOD-01].</summary>
public sealed record Period(string Key, DateOnly? From, DateOnly To)
{
    /// <summary>Days covered, or null for all time.</summary>
    public int? Days => From is { } f ? To.DayNumber - f.DayNumber + 1 : null;

    /// <summary>Long periods chart by month rather than by week.</summary>
    public bool ByMonth(DateOnly firstData) => (To.DayNumber - (From ?? firstData).DayNumber) > 120;

    public bool Contains(DateOnly d) => d <= To && (From is not { } f || d >= f);
}

public static class Periods
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Today's choices, in menu order [TOD-01].</summary>
    public static readonly (string Key, string Label)[] TodayOptions =
    [
        ("week", "This week"), ("7d", "Last 7 days"), ("4w", "Last 4 weeks"), ("3m", "Last 3 months"),
        ("6m", "Last 6 months"), ("1y", "Last year"), ("all", "All time"), ("since", "Since a date"),
    ];

    /// <summary>The trend chips [TRD-01].</summary>
    public static readonly (string Key, string Label)[] TrendOptions =
        [("7d", "1W"), ("4w", "4W"), ("3m", "3M"), ("6m", "6M"), ("1y", "1Y"), ("all", "All")];

    public static Period Of(string key, DateOnly today, DateOnly? since = null) => new(key, key switch
    {
        "week" => today.AddDays(-(((int)today.DayOfWeek + 6) % 7)), // Monday
        "7d" => today.AddDays(-6),
        "4w" => today.AddDays(-27),
        "3m" => today.AddMonths(-3).AddDays(1),
        "6m" => today.AddMonths(-6).AddDays(1),
        "1y" => today.AddYears(-1).AddDays(1),
        "since" => since is { } s && s <= today ? s : today,
        _ => null,
    }, today);

    /// <summary>"This week", "Since Nov 1", "Last 3 months".</summary>
    public static string Label(Period p)
    {
        if (p.Key == "since" && p.From is { } f)
            return "Since " + f.ToString(f.Year == p.To.Year ? "MMM d" : "MMM d, yyyy", En);
        foreach (var (k, l) in TodayOptions) if (k == p.Key) return l;
        return "All time";
    }

    /// <summary>The Monday of the week holding <paramref name="d"/>.</summary>
    public static DateOnly WeekOf(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
}

/// <summary>Body weight over a period [TRD-01].</summary>
public sealed record WeightTrend(
    decimal First, decimal Last, decimal Change, decimal? PerWeek, decimal Low, decimal High, decimal Average,
    IReadOnlyList<(DateOnly Date, decimal Lb)> Daily, IReadOnlyList<(DateOnly Date, decimal Lb)> Smoothed);

public static class WeightTrends
{
    /// <summary>
    /// The readings of a period, one per day (the day's last), the trailing 7-day average of those, and the change
    /// and the least-squares rate per week. Null with no readings in the period.
    /// </summary>
    public static WeightTrend? Compute(IEnumerable<(DateOnly Date, decimal Lb)> readings, Period period)
    {
        var all = readings.OrderBy(r => r.Date).GroupBy(r => r.Date).Select(g => (Date: g.Key, Lb: g.Last().Lb)).ToList();
        var daily = all.Where(r => period.Contains(r.Date)).ToList();
        if (daily.Count == 0) return null;
        // The average looks back 7 days, including readings just before the period.
        var smoothed = daily.Select(d =>
        {
            var window = all.Where(r => r.Date <= d.Date && r.Date > d.Date.AddDays(-7)).Select(r => r.Lb).ToList();
            return (d.Date, Math.Round(window.Average(), 1));
        }).ToList();
        decimal? perWeek = null;
        var span = daily[^1].Date.DayNumber - daily[0].Date.DayNumber;
        if (daily.Count >= 2 && span >= 2)
        {
            var xs = daily.Select(r => (double)(r.Date.DayNumber - daily[0].Date.DayNumber)).ToList();
            var ys = daily.Select(r => (double)r.Lb).ToList();
            double mx = xs.Average(), my = ys.Average();
            var sxx = xs.Sum(x => (x - mx) * (x - mx));
            if (sxx > 0) perWeek = (decimal)Math.Round(xs.Zip(ys).Sum(t => (t.First - mx) * (t.Second - my)) / sxx * 7, 1);
        }
        return new(daily[0].Lb, daily[^1].Lb, daily[^1].Lb - daily[0].Lb, perWeek,
            daily.Min(r => r.Lb), daily.Max(r => r.Lb), Math.Round(daily.Average(r => r.Lb), 1), daily, smoothed);
    }

    /// <summary>Converts a sensor reading to lb; null when the unit isn't a weight [BW-02].</summary>
    public static decimal? ToLb(decimal value, string? unit) => (unit ?? "").Trim().ToLowerInvariant() switch
    {
        "kg" => Math.Round(value * 2.20462262m, 1),
        "g" => Math.Round(value / 453.59237m, 1),
        "lb" or "lbs" or "pounds" or "" => Math.Round(value, 1),
        "st" => Math.Round(value * 14m, 1),
        _ => null,
    };
}
