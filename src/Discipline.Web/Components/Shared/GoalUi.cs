using System.Globalization;
using Discipline.Core;
using Discipline.Web.Services;

namespace Discipline.Web.Components.Shared;

/// <summary>Wording for goals and forecasts [GOAL-01..06].</summary>
public static class GoalUi
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    /// <summary>A measurement in the goal's unit: "300 lb", "12 reps", "1:30".</summary>
    public static string Value(GoalTarget t, decimal? v) => v is not { } x ? "–" : t.Kind switch
    {
        GoalKind.Reps => $"{x:0} reps",
        GoalKind.Time => Format.Seconds((int)x),
        GoalKind.Distance => $"{Format.Miles(x)} mi",
        _ => $"{Format.Lb(Math.Round(x, 1))} lb",
    };

    /// <summary>What "best" means for the kind.</summary>
    public static string BestLabel(GoalTarget t) => t.Kind switch
    {
        GoalKind.SetsReps => $"Best {t.Sets ?? 1} × {t.Reps ?? 1}",
        GoalKind.E1rm => "Best e1RM",
        GoalKind.Reps => t.WeightLb is > 0 ? $"Most reps @ +{Format.Lb(t.WeightLb.Value)} lb" : "Most reps",
        GoalKind.Distance => "Longest",
        _ => "Longest hold",
    };

    public static string Ordinal(int n) => (n % 100) switch
    {
        11 or 12 or 13 => $"{n}th",
        _ => (n % 10) switch { 1 => $"{n}st", 2 => $"{n}nd", 3 => $"{n}rd", _ => $"{n}th" },
    };

    /// <summary>"Today", "Tomorrow", "Fri, Dec 18", or "Mar 4, 2027" in another year.</summary>
    public static string Date(DateOnly d, DateOnly today) => (d.DayNumber - today.DayNumber) switch
    {
        0 => "Today",
        1 => "Tomorrow",
        _ when d.Year != today.Year => d.ToString("MMM d, yyyy", En),
        _ => d.ToString("ddd, MMM d", En),
    };

    /// <summary>"Next session", "4th session" of the lift in the program.</summary>
    public static string Sessions(int n) => n == 1 ? "Next session" : $"{Ordinal(n)} session";

    /// <summary>One line on when the program gets there, or why it doesn't.</summary>
    public static string Plan(GoalView v, DateOnly today, string? program) =>
        v.Plan is { } p ? $"{Sessions(p.Sessions)} · {Date(p.Date, today)}"
        : !v.InProgram ? program is null ? "No active program" : "Not in your program"
        : "The program's rule doesn't get there";

    public static string Trend(GoalView v, DateOnly today)
    {
        if (v.Trend is not { } t) return "Needs 3 sessions over 2 weeks";
        var rate = t.PerWeek == 0 ? "Flat" : $"{(t.PerWeek > 0 ? "+" : "")}{RateValue(v.Target, t.PerWeek)}/wk";
        return t.Eta is { } eta ? $"{rate} · {Date(eta, today)}" : $"{rate} · not getting closer";
    }

    private static string RateValue(GoalTarget t, decimal perWeek) => t.Kind switch
    {
        GoalKind.Reps => $"{perWeek:0.#} reps",
        GoalKind.Time => $"{perWeek:0.#} s",
        GoalKind.Distance => $"{perWeek:0.##} mi",
        _ => $"{perWeek:0.#} lb",
    };

    public static int Percent(GoalView v) => (int)Math.Round(v.Progress * 100);
}
