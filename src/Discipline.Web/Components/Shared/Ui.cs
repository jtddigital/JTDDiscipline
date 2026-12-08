using System.Globalization;
using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;

namespace Discipline.Web.Components.Shared;

/// <summary>Display formatting shared by the pages.</summary>
public static class Ui
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    public static string Lb(decimal? v) => v is null ? "–" : Format.Lb(v.Value);
    public static string N(decimal v) => v.ToString("#,0", En);

    /// <summary>38,400 → "38.4k".</summary>
    public static string Volume(decimal lb) => lb >= 10000 ? (lb / 1000).ToString("0.#", En) + "k" : N(lb);

    public static string Minutes(TimeSpan t) => $"{Math.Max(0, (int)Math.Round(t.TotalMinutes))} min";

    /// <summary>"2:41" hours for weekly totals.</summary>
    public static string Hours(TimeSpan t) => $"{(int)t.TotalHours}:{t.Minutes:00}";

    public static string Day(DateTime local) => local.ToString("ddd", En);
    public static string Date(DateTime local) => local.ToString("ddd, MMM d", En);
    public static string LongDate(DateOnly d) => d.ToString("dddd · MMMM d", En);
    public static string Month(DateTime local) => local.ToString("MMM", En);

    /// <summary>"Thu", "Yesterday" or "Nov 27" relative to today.</summary>
    public static string When(DateTime local, DateOnly today)
    {
        var d = DateOnly.FromDateTime(local);
        var days = today.DayNumber - d.DayNumber;
        return days switch
        {
            0 => "Today",
            1 => "Yesterday",
            < 7 => local.ToString("ddd", En),
            _ => local.ToString("MMM d", En),
        };
    }

    // ───────── Back navigation [GEN-11] ─────────
    // A link into a drill-down page carries where it came from (back) and what to call it (backLabel),
    // so its Back button returns there. Paths are app-relative, which keeps them working under HA ingress.

    /// <summary><paramref name="href"/> with a way back to the current page, called <paramref name="label"/>.</summary>
    public static string Via(NavigationManager nav, string href, string label) =>
        WithQuery(href, $"back={Uri.EscapeDataString(nav.ToBaseRelativePath(nav.Uri))}&backLabel={Uri.EscapeDataString(label)}");

    public static string WithQuery(string href, string query) => href + (href.Contains('?') ? '&' : '?') + query;

    /// <summary>The page to go back to and its label, when this page was opened with one.</summary>
    public static (string Href, string Label)? BackTarget(NavigationManager nav)
    {
        var q = QueryHelpers.ParseQuery(new Uri(nav.Uri).Query);
        if (!q.TryGetValue("back", out var back) || SafePath(back.ToString()) is not { } href) return null;
        var label = q.TryGetValue("backLabel", out var l) && l.ToString().Trim() is { Length: > 0 } t ? t : "Back";
        return (href, label);
    }

    /// <summary>An app-relative path, or null for anything that could leave the app (another site, a script).</summary>
    public static string? SafePath(string? path)
    {
        if (path is null) return null;
        path = path.Trim();
        if (path.StartsWith('/') || path.StartsWith('\\') || path.Contains(':') || path.Contains('\\')) return null;
        return Uri.TryCreate(path, UriKind.Relative, out _) ? path : null;
    }

    public static long Epoch(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

    public static string Rest(int seconds) => seconds % 60 == 0 || seconds >= 60 ? Format.Clock(seconds) : $"{seconds} s";

    public static string Unit(TrackingType t) => t switch { TrackingType.Time => "s", TrackingType.Reps => "reps", TrackingType.Distance => "mi", _ => "lb" };

    public static string TrackingIcon(TrackingType t) => t switch
    {
        TrackingType.Time or TrackingType.WeightTime => "timer",
        TrackingType.Distance => "run",
        _ => "dumbbell",
    };

    /// <summary>"3.1", "0.25": miles for inputs and labels.</summary>
    public static string Mi(decimal? v) => v is { } x ? Format.Miles(x) : "";

    /// <summary>Parses "27:00", "1:05:30" or plain minutes ("27", "27.5") into seconds; null when it can't [CAR-01].</summary>
    public static int? ParseDuration(string? text)
    {
        var t = (text ?? "").Trim();
        if (t.Length == 0) return null;
        var parts = t.Split(':');
        if (parts.Length == 1)
            return decimal.TryParse(t, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var min) && min >= 0
                ? (int)Math.Round(min * 60) : null;
        if (parts.Length > 3 || parts.Any(p => !int.TryParse(p, out var n) || n < 0)) return null;
        return parts.Select(int.Parse).Aggregate(0, (acc, n) => acc * 60 + n);
    }

    public static string TrackingText(TrackingType t) => t switch
    {
        TrackingType.WeightReps => "Weight × reps",
        TrackingType.Reps => "Reps",
        TrackingType.Time => "Timed",
        TrackingType.WeightTime => "Weight × time",
        TrackingType.Distance => "Distance & time",
        _ => "",
    };

    /// <summary>Rule names say what goes up [PROG-08].</summary>
    public static string RuleText(RuleType r, TrackingType t) => r switch
    {
        RuleType.Linear when t == TrackingType.Reps => "Linear: add reps",
        RuleType.Linear when t == TrackingType.Distance => "Linear: add distance",
        RuleType.Linear => "Linear: add weight",
        RuleType.LinearReps => "Linear: add reps",
        RuleType.DoubleProgression => "Double progression",
        RuleType.Time => "Linear: add time",
        RuleType.Wave => "5·3·1 wave",
        RuleType.Tiered => "Tiered",
        _ => "None",
    };

    public static string CategoryTag(string category) => category.ToUpperInvariant() switch
    {
        var c when c.Contains("HYPER") || c.Contains("SIZE") && !c.Contains("STRENGTH") => "vio",
        var c when c.Contains("STRENGTH") || c.Contains("POWER") => "cy",
        var c when c.Contains("NO EQUIP") || c.Contains("BODYWEIGHT") || c.Contains("CONDITION") => "warn",
        var c when c.Contains("HOME") || c.Contains("DUMBBELL") || c.Contains("KETTLE") => "vio",
        _ => "",
    };

    /// <summary>Monday-first weekday labels used on every day grid.</summary>
    public static readonly string[] Weekdays = ["M", "T", "W", "Th", "F", "Sa", "Su"];

    public static string Weekday(DateOnly date) => Weekdays[((int)date.DayOfWeek + 6) % 7];

    /// <summary>Short labels for a 7-day schedule string ("A,-,B,-,A,-,-").</summary>
    public static string[] Schedule(string schedule)
    {
        var parts = (schedule ?? "").Split(',', StringSplitOptions.TrimEntries);
        return Enumerable.Range(0, 7).Select(i => i < parts.Length && parts[i] != "-" ? parts[i] : "").ToArray();
    }

    /// <summary>What a prescription means in plain words, for the builder and program pages.</summary>
    public static string RuleSummary(DayExercise l) => l.Rule switch
    {
        RuleType.Linear when l.Exercise.Tracking == TrackingType.Reps => $"+{l.RepIncrement} rep{(l.RepIncrement == 1 ? "" : "s")} when every set is hit{RepCap(l)}",
        RuleType.LinearReps => $"+{l.RepIncrement} rep{(l.RepIncrement == 1 ? "" : "s")} at the same weight when every set is hit{RepCap(l)}",
        RuleType.Linear when l.Exercise.Tracking == TrackingType.Distance =>
            $"+{Format.Miles(l.DistanceIncrementMi)} mi when the run is done{(l.MaxDistanceMi is { } cap ? $", up to {Format.Miles(cap)} mi" : "")}",
        RuleType.Time when l.Exercise.Tracking == TrackingType.Distance =>
            l.MaxSeconds is { } mx ? $"+{Format.Seconds(l.SecondsIncrement)} per session, up to {Format.Seconds(mx)}" : $"+{Format.Seconds(l.SecondsIncrement)} per session",
        RuleType.Linear => $"Add +{Format.Lb(l.IncrementLb)} lb when all {l.Sets} × {l.RepsMin} are completed",
        RuleType.DoubleProgression when l.Exercise.Tracking == TrackingType.Reps => $"Add reps up to {l.RepsMax}, then add weight",
        RuleType.DoubleProgression => $"Add reps up to {l.RepsMax}, then +{Format.Lb(l.IncrementLb)} lb and back to {l.RepsMin}",
        RuleType.Time => l.MaxSeconds is { } max ? $"+{l.SecondsIncrement} s per session, up to {Format.Seconds(max)}" : $"+{l.SecondsIncrement} s per session",
        RuleType.Wave => $"65/75/85% → 70/80/90% → 75/85/95% → deload; training max +{Format.Lb(l.IncrementLb)} lb per cycle",
        RuleType.Tiered => l.Tier switch
        {
            1 => $"T1: 5×3+ → 6×2+ → 10×1+ on a miss; +{Format.Lb(l.IncrementLb)} lb per success",
            2 => $"T2: 3×10 → 3×8 → 3×6 on a miss; +{Format.Lb(l.IncrementLb)} lb per success",
            _ => $"T3: +{Format.Lb(l.IncrementLb)} lb when the last set reaches 25 reps",
        },
        _ => "Stays the same; change it when you want",
    };

    private static string RepCap(DayExercise l) => l.MaxReps is { } cap ? $", up to {cap}" : "";

    public static string RuleTag(DayExercise l) => l.Rule switch
    {
        RuleType.Linear when l.Exercise.Tracking == TrackingType.Reps => $"+{l.RepIncrement} rep",
        RuleType.LinearReps => $"+{l.RepIncrement} rep",
        RuleType.Linear when l.Exercise.Tracking == TrackingType.Distance => $"+{Format.Miles(l.DistanceIncrementMi)} mi",
        RuleType.Time when l.Exercise.Tracking == TrackingType.Distance => $"+{Format.Seconds(l.SecondsIncrement)}",
        RuleType.Linear => $"Linear +{Format.Lb(l.IncrementLb)}",
        RuleType.DoubleProgression => "Double",
        RuleType.Time => $"+{l.SecondsIncrement} s / session",
        RuleType.Wave => "5·3·1",
        RuleType.Tiered => $"T{l.Tier}",
        _ => "Fixed",
    };

    public static string OutcomeClass(Outcome? o) => o switch
    {
        Outcome.Increase or Outcome.RepUp or Outcome.TimeUp or Outcome.CycleAdvance => "up",
        Outcome.Retry or Outcome.StageDown => "warn",
        Outcome.Deload => "bad",
        _ => "",
    };
}
