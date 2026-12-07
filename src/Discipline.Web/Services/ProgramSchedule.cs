using Discipline.Web.Data;

namespace Discipline.Web.Services;

/// <summary>
/// How a program's workouts fall on the week [WD-07]. Weekday index 0 is Monday.
/// Callers pass a program with its days loaded in order.
/// </summary>
public static class ProgramSchedule
{
    public const int Days = 7;

    /// <summary>Monday-based weekday index of a date.</summary>
    public static int Weekday(DateOnly date) => ((int)date.DayOfWeek + 6) % 7;

    private static string[] Parts(string? s)
    {
        var parts = (s ?? "").Split(',', StringSplitOptions.TrimEntries);
        return Enumerable.Range(0, Days).Select(i => i < parts.Length && parts[i].Length > 0 ? parts[i] : "-").ToArray();
    }

    /// <summary>The workout set for each weekday in Fixed days mode; null for rest or a workout since deleted.</summary>
    public static WorkoutDay?[] Fixed(WorkoutProgram p) =>
        Parts(p.FixedDays).Select(x => int.TryParse(x, out var id) ? p.Days.FirstOrDefault(d => d.Id == id) : null).ToArray();

    /// <summary>Training days, Monday first, in the program's mode.</summary>
    public static bool[] Training(WorkoutProgram p) => p.ScheduleMode == ScheduleMode.Fixed
        ? Fixed(p).Select(d => d is not null).ToArray()
        : Parts(p.Schedule).Select(x => x != "-").ToArray();

    /// <summary>
    /// Brings <see cref="WorkoutProgram.Schedule"/> (labels for the week views) and
    /// <see cref="WorkoutProgram.DaysPerWeek"/> in line with the mode's data.
    /// </summary>
    public static void Sync(WorkoutProgram p)
    {
        var days = p.Days.OrderBy(d => d.Order).ToList();
        var training = Training(p);
        var labels = new string[Days];
        if (p.ScheduleMode == ScheduleMode.Fixed)
        {
            var fixedDays = Fixed(p);
            p.FixedDays = string.Join(',', fixedDays.Select(d => d?.Id.ToString() ?? "-"));
            for (var i = 0; i < Days; i++) labels[i] = fixedDays[i] is { } d ? Label(d) : "-";
        }
        else
        {
            // Labelled in rotation order so the strip reads like the program (A, B, A…).
            var k = 0;
            for (var i = 0; i < Days; i++)
                labels[i] = !training[i] ? "-" : days.Count == 0 ? "•" : Label(days[k++ % days.Count]);
        }
        p.Schedule = string.Join(',', labels);
        p.DaysPerWeek = Math.Max(1, training.Count(t => t));
    }

    private static string Label(WorkoutDay d) => (d.Short is { Length: > 0 } s ? s : d.Name.Length > 0 ? d.Name[..1] : "•").Replace(",", "");

    /// <summary>Changes mode, carrying the training days across.</summary>
    public static void SetMode(WorkoutProgram p, ScheduleMode mode)
    {
        if (p.ScheduleMode == mode) return;
        var training = Training(p);
        var days = p.Days.OrderBy(d => d.Order).ToList();
        if (mode == ScheduleMode.Fixed)
        {
            // Lay the rotation onto its training days: first training day gets the first workout, and so on.
            var k = 0;
            p.FixedDays = string.Join(',', training.Select(t => t && days.Count > 0 ? days[k++ % days.Count].Id.ToString() : "-"));
        }
        else
        {
            p.Schedule = string.Join(',', training.Select(t => t ? "x" : "-"));
        }
        p.ScheduleMode = mode;
        Sync(p);
    }

    /// <summary>Rotation mode: makes a weekday a training day or a rest day.</summary>
    public static void Toggle(WorkoutProgram p, int weekday)
    {
        var parts = Parts(p.Schedule);
        parts[weekday] = parts[weekday] == "-" ? "x" : "-";
        p.Schedule = string.Join(',', parts);
        Sync(p);
    }

    /// <summary>Fixed days mode: sets the workout for a weekday (null for rest).</summary>
    public static void Assign(WorkoutProgram p, int weekday, int? dayId)
    {
        var parts = Parts(p.FixedDays);
        parts[weekday] = dayId is { } id && p.Days.Any(d => d.Id == id) ? id.ToString() : "-";
        p.FixedDays = string.Join(',', parts);
        Sync(p);
    }

    /// <summary>
    /// Fixed days mode: the next workout from <paramref name="today"/>, and how many days away it is.
    /// Today's workout counts unless one was already done today. Null when no weekday has a workout.
    /// </summary>
    public static (WorkoutDay Day, int InDays)? NextFixed(WorkoutProgram p, DateOnly today, bool doneToday)
    {
        var fixedDays = Fixed(p);
        var w = Weekday(today);
        for (var k = doneToday ? 1 : 0; k <= Days; k++)
            if (fixedDays[(w + k) % Days] is { } d) return (d, k);
        return null;
    }

    /// <summary>
    /// Upcoming workouts by date, from <paramref name="today"/> (tomorrow if one was done today), for forecasts
    /// [GOAL-03, GOAL-05]. Rotation starts at <paramref name="nextIndex"/> and moves on one workout per training day.
    /// A program without training days is taken as Monday, Wednesday and Friday.
    /// </summary>
    public static IEnumerable<(DateOnly Date, WorkoutDay Day)> Upcoming(WorkoutProgram p, DateOnly today, int nextIndex, bool doneToday, int maxDays = 730)
    {
        var days = p.Days.OrderBy(d => d.Order).ToList();
        if (days.Count == 0) yield break;
        var training = Training(p);
        if (!training.Any(t => t)) training = [true, false, true, false, true, false, false];
        var fixedDays = p.ScheduleMode == ScheduleMode.Fixed ? Fixed(p) : null;
        if (fixedDays is not null && fixedDays.All(d => d is null)) yield break;
        var idx = nextIndex;
        for (var k = doneToday ? 1 : 0; k < maxDays; k++)
        {
            var date = today.AddDays(k);
            var w = Weekday(date);
            if (fixedDays is not null)
            {
                if (fixedDays[w] is { } d) yield return (date, d);
            }
            else if (training[w])
            {
                yield return (date, days[((idx % days.Count) + days.Count) % days.Count]);
                idx++;
            }
        }
    }
}
