using Discipline.Web.Data;

namespace Discipline.Web.Services;

/// <summary>
/// How a program's workouts fall on the week [WD-07], over a cycle of 1 or 2 weeks [WD-09].
/// A slot is a day of the cycle: 0 is Monday of Week 1, 7 is Monday of Week 2.
/// Callers pass a program with its days loaded in order.
/// </summary>
public static class ProgramSchedule
{
    public const int Days = 7;

    /// <summary>Where a 2-week cycle stands when none was set: any Monday works as long as it stays put.</summary>
    private static readonly DateOnly DefaultAnchor = new(2024, 1, 1);

    /// <summary>Monday-based weekday index of a date.</summary>
    public static int Weekday(DateOnly date) => ((int)date.DayOfWeek + 6) % 7;

    public static DateOnly Monday(DateOnly date) => date.AddDays(-Weekday(date));

    /// <summary>Weeks in the cycle: 1 or 2.</summary>
    public static int Weeks(WorkoutProgram p) => p.ScheduleWeeks == 2 ? 2 : 1;

    /// <summary>Days in the cycle.</summary>
    public static int Slots(WorkoutProgram p) => Days * Weeks(p);

    /// <summary>The week of the cycle (0 or 1) that holds <paramref name="date"/>.</summary>
    public static int WeekOf(WorkoutProgram p, DateOnly date)
    {
        if (Weeks(p) == 1) return 0;
        var weeks = (Monday(date).DayNumber - Monday(p.ScheduleAnchor ?? DefaultAnchor).DayNumber) / 7;
        return ((weeks % 2) + 2) % 2;
    }

    /// <summary>The slot of the cycle that <paramref name="date"/> falls on.</summary>
    public static int Slot(WorkoutProgram p, DateOnly date) => WeekOf(p, date) * Days + Weekday(date);

    private static string[] Parts(string? s, int n)
    {
        var parts = (s ?? "").Split(',', StringSplitOptions.TrimEntries);
        return Enumerable.Range(0, n).Select(i => i < parts.Length && parts[i].Length > 0 ? parts[i] : "-").ToArray();
    }

    /// <summary>The workout set for each slot in Fixed days mode; null for rest or a workout since deleted.</summary>
    public static WorkoutDay?[] Fixed(WorkoutProgram p) =>
        Parts(p.FixedDays, Slots(p)).Select(x => int.TryParse(x, out var id) ? p.Days.FirstOrDefault(d => d.Id == id) : null).ToArray();

    /// <summary>Training days of the cycle, Monday of Week 1 first, in the program's mode.</summary>
    public static bool[] Training(WorkoutProgram p) => p.ScheduleMode == ScheduleMode.Fixed
        ? Fixed(p).Select(d => d is not null).ToArray()
        : Parts(p.Schedule, Slots(p)).Select(x => x != "-").ToArray();

    /// <summary>The week holding <paramref name="date"/> as seven labels, "-" for rest, for the week strip.</summary>
    public static string WeekLabels(WorkoutProgram p, DateOnly date) =>
        string.Join(',', Parts(p.Schedule, Slots(p)).Skip(WeekOf(p, date) * Days).Take(Days));

    /// <summary>Training days in the week holding <paramref name="date"/>.</summary>
    public static int TrainingThisWeek(WorkoutProgram p, DateOnly date) =>
        Training(p).Skip(WeekOf(p, date) * Days).Take(Days).Count(t => t);

    /// <summary>
    /// Brings <see cref="WorkoutProgram.Schedule"/> (labels for the week views) and
    /// <see cref="WorkoutProgram.DaysPerWeek"/> in line with the mode's data.
    /// </summary>
    public static void Sync(WorkoutProgram p)
    {
        var n = Slots(p);
        var days = p.Days.OrderBy(d => d.Order).ToList();
        var training = Training(p);
        var labels = new string[n];
        if (p.ScheduleMode == ScheduleMode.Fixed)
        {
            var fixedDays = Fixed(p);
            p.FixedDays = string.Join(',', fixedDays.Select(d => d?.Id.ToString() ?? "-"));
            for (var i = 0; i < n; i++) labels[i] = fixedDays[i] is { } d ? Label(d) : "-";
        }
        else
        {
            // Labelled in rotation order so the strip reads like the program (A, B, A…).
            var k = 0;
            for (var i = 0; i < n; i++)
                labels[i] = !training[i] ? "-" : days.Count == 0 ? "•" : Label(days[k++ % days.Count]);
        }
        p.Schedule = string.Join(',', labels);
        // Over two weeks, the busier week: what a "days a week" filter should go by.
        p.DaysPerWeek = Math.Max(1, Enumerable.Range(0, Weeks(p)).Max(w => training.Skip(w * Days).Take(Days).Count(t => t)));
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

    /// <summary>
    /// Sets a 1- or 2-week cycle [WD-09]. Going to 2 weeks copies Week 1 into Week 2 and makes this week Week 1;
    /// going back to 1 week keeps Week 1.
    /// </summary>
    public static void SetWeeks(WorkoutProgram p, int weeks, DateOnly today)
    {
        weeks = weeks == 2 ? 2 : 1;
        if (Weeks(p) == weeks) return;
        string Cycle(string s)
        {
            var week1 = Parts(s, Days);
            return string.Join(',', weeks == 2 ? week1.Concat(week1) : week1);
        }
        p.Schedule = Cycle(p.Schedule);
        p.FixedDays = Cycle(p.FixedDays);
        p.ScheduleWeeks = weeks;
        p.ScheduleAnchor = weeks == 2 ? Monday(today) : null;
        Sync(p);
    }

    /// <summary>Says which week of a 2-week cycle the week of <paramref name="today"/> is (0 or 1) [WD-09].</summary>
    public static void SetCurrentWeek(WorkoutProgram p, int week, DateOnly today)
    {
        if (Weeks(p) != 2) return;
        p.ScheduleAnchor = Monday(today).AddDays(-Days * (week == 1 ? 1 : 0));
    }

    /// <summary>Rotation mode: makes a slot a training day or a rest day.</summary>
    public static void Toggle(WorkoutProgram p, int slot)
    {
        var parts = Parts(p.Schedule, Slots(p));
        if (slot < 0 || slot >= parts.Length) return;
        parts[slot] = parts[slot] == "-" ? "x" : "-";
        p.Schedule = string.Join(',', parts);
        Sync(p);
    }

    /// <summary>Fixed days mode: sets the workout for a slot (null for rest).</summary>
    public static void Assign(WorkoutProgram p, int slot, int? dayId)
    {
        var parts = Parts(p.FixedDays, Slots(p));
        if (slot < 0 || slot >= parts.Length) return;
        parts[slot] = dayId is { } id && p.Days.Any(d => d.Id == id) ? id.ToString() : "-";
        p.FixedDays = string.Join(',', parts);
        Sync(p);
    }

    /// <summary>
    /// Fixed days mode: the next workout from <paramref name="today"/>, and how many days away it is.
    /// Today's workout counts unless one was already done today. Null when no day of the cycle has a workout.
    /// </summary>
    public static (WorkoutDay Day, int InDays)? NextFixed(WorkoutProgram p, DateOnly today, bool doneToday)
    {
        var fixedDays = Fixed(p);
        for (var k = doneToday ? 1 : 0; k <= fixedDays.Length; k++)
            if (fixedDays[Slot(p, today.AddDays(k))] is { } d) return (d, k);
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
        if (!training.Any(t => t)) training = Enumerable.Range(0, training.Length).Select(i => i % Days is 0 or 2 or 4).ToArray();
        var fixedDays = p.ScheduleMode == ScheduleMode.Fixed ? Fixed(p) : null;
        if (fixedDays is not null && fixedDays.All(d => d is null)) yield break;
        var idx = nextIndex;
        for (var k = doneToday ? 1 : 0; k < maxDays; k++)
        {
            var date = today.AddDays(k);
            var slot = Slot(p, date);
            if (fixedDays is not null)
            {
                if (fixedDays[slot] is { } d) yield return (date, d);
            }
            else if (training[slot])
            {
                yield return (date, days[((idx % days.Count) + days.Count) % days.Count]);
                idx++;
            }
        }
    }
}
