using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

public sealed record SessionSummary(int Id, string Name, int? ProgramId, DateTime StartedUtc, DateTime StartedLocal,
    TimeSpan Duration, decimal Volume, int SetsDone, int SetsPlanned, int Prs, int Exercises, IReadOnlyList<RunLog> Runs)
{
    public DateOnly Date => DateOnly.FromDateTime(StartedLocal);
    public decimal Miles => Runs.Sum(r => r.Miles);
    public int RunSeconds => Runs.Sum(r => r.Seconds);
    /// <summary>Completed working sets other than runs and walks.</summary>
    public bool HasStrength => SetsDone > Runs.Count;
    public int RunCalories(CalorieSettings c) => Runs.Sum(r => r.Calories(c));
    /// <summary>The session's time less its runs, at the strength MET [CAR-06]. A session left open counts 4 hours at most.</summary>
    public int StrengthCalories(CalorieSettings c) => HasStrength
        ? Cardio.StrengthCalories((int)Math.Clamp(Duration.TotalSeconds - RunSeconds, 0, 4 * 3600), c) : 0;
    /// <summary>Calories burned: runs, walks and strength [NUT-04].</summary>
    public int Calories(CalorieSettings c) => RunCalories(c) + StrengthCalories(c);
}

/// <summary>One completed run or walk set [CAR-01, CAR-03].</summary>
public sealed record RunLog(string Exercise, decimal Miles, int Seconds)
{
    public int Calories(CalorieSettings c) => Cardio.Calories(Exercise, Miles, Seconds, c);
}

/// <summary>Training totals over a period [TRD-01, TOD-01]; <see cref="Calories"/> is everything burned [NUT-04].</summary>
public sealed record PeriodStats(DateOnly From, int Workouts, decimal Volume, int Sets, int Prs, decimal Miles, int RunSeconds,
    int RunCalories, int StrengthCalories, TimeSpan Time = default)
{
    public int Calories => RunCalories + StrengthCalories;

    public static PeriodStats Of(DateOnly from, IReadOnlyCollection<SessionSummary> s, CalorieSettings c) => new(from, s.Count,
        s.Sum(x => x.Volume), s.Sum(x => x.SetsDone), s.Sum(x => x.Prs), s.Sum(x => x.Miles), s.Sum(x => x.RunSeconds),
        s.Sum(x => x.RunCalories(c)), s.Sum(x => x.StrengthCalories(c)), TimeSpan.FromTicks(s.Sum(x => x.Duration.Ticks)));
}

/// <summary>
/// A personal record [HIS-04]. A running record [HIS-06] has <see cref="Run"/>: its <see cref="Seconds"/> are the time for
/// that distance, <see cref="Miles"/> the run it came from, and <see cref="From"/> that run's exercise.
/// </summary>
public sealed record PersonalRecord(int ExerciseId, string Exercise, TrackingType Tracking, int SessionId, DateTime Local,
    decimal? Weight, int? Reps, int? Seconds, decimal Score, decimal? Miles = null, RunDistance? Run = null, string? From = null)
{
    public string Display => Run is not null ? Format.Duration(Seconds ?? 0) : Tracking switch
    {
        TrackingType.Distance => $"{Format.Miles(Miles ?? 0)} mi",
        TrackingType.Time => Format.Seconds(Seconds ?? 0),
        TrackingType.WeightTime => $"{Format.Lb(Weight ?? 0)} × {Format.Seconds(Seconds ?? 0)}",
        TrackingType.Reps when Weight is > 0 => $"+{Format.Lb(Weight.Value)} × {Reps}",
        TrackingType.Reps => $"{Reps} reps",
        _ => $"{Format.Lb(Weight ?? 0)} × {Reps}",
    };

    public string Detail => Run is { } d
        ? (Cardio.Pace(d.Miles, Seconds) ?? "") + (Miles > d.Miles * 1.01m ? $" · in a {Format.Miles(Miles.Value)} mi {From?.ToLowerInvariant()}" : "")
        : Tracking switch
    {
        TrackingType.WeightReps => $"e1RM {Format.Lb(Score)} lb",
        TrackingType.Reps when Weight is > 0 => "Bodyweight +" + Format.Lb(Weight.Value),
        TrackingType.Reps => "Bodyweight",
        TrackingType.Distance => Cardio.Pace(Miles, Seconds) is { } pace ? $"Longest, {pace}" : "Longest",
        _ => "Longest hold",
    };
}

public sealed record SeriesPoint(DateTime Local, decimal Value, decimal E1rm, decimal Volume, int SessionId);

public sealed record LiftSeries(int ExerciseId, string Name, TrackingType Tracking, Equipment Equipment, string Unit, IReadOnlyList<SeriesPoint> Points);

public enum DayState { Rest, Planned, Done, Today, Missed }

public sealed record WeekDay(DateOnly Date, string Label, DayState State, bool IsToday);

/// <summary>Immutable history view, rebuilt when sessions change [HIS-01..05].</summary>
public sealed class HistorySnapshot
{
    public required IReadOnlyList<SessionSummary> Sessions { get; init; } // newest first
    public required IReadOnlyList<PersonalRecord> Records { get; init; }  // every PR, newest first
    public required IReadOnlyDictionary<int, PersonalRecord> Best { get; init; }
    /// <summary>The current running record at each distance, by <see cref="RunDistance.Key"/> [HIS-06].</summary>
    public IReadOnlyDictionary<string, PersonalRecord> RunBests { get; init; } = new Dictionary<string, PersonalRecord>();
    public required IReadOnlyDictionary<int, LiftSeries> Series { get; init; }
    public required IReadOnlyList<(int ExerciseId, string Name, int Count)> Frequent { get; init; }

    /// <summary>Totals over a period [TOD-01].</summary>
    public PeriodStats Stats(Period p, CalorieSettings c) =>
        PeriodStats.Of(p.From ?? (Sessions.Count > 0 ? Sessions[^1].Date : p.To), Sessions.Where(s => p.Contains(s.Date)).ToList(), c);

    /// <summary>Totals by week (Monday first) or by month across a period, oldest first [TRD-01].</summary>
    public IReadOnlyList<PeriodStats> Buckets(Period p, CalorieSettings c)
    {
        var first = p.From ?? (Sessions.Count > 0 ? Sessions[^1].Date : p.To);
        var monthly = p.ByMonth(first);
        DateOnly Key(DateOnly d) => monthly ? new DateOnly(d.Year, d.Month, 1) : Periods.WeekOf(d);
        var groups = Sessions.Where(s => p.Contains(s.Date)).GroupBy(s => Key(s.Date)).ToDictionary(g => g.Key, g => g.ToList());
        var result = new List<PeriodStats>();
        for (var k = Key(first); k <= p.To; k = monthly ? k.AddMonths(1) : k.AddDays(7))
            result.Add(PeriodStats.Of(k, groups.GetValueOrDefault(k) ?? [], c));
        return result;
    }

    public IEnumerable<SessionSummary> Between(DateOnly from, DateOnly toExclusive) =>
        Sessions.Where(s => DateOnly.FromDateTime(s.StartedLocal) >= from && DateOnly.FromDateTime(s.StartedLocal) < toExclusive);

    public static DateOnly WeekStart(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    /// <summary>Consecutive weeks (ending this week, or last week if this one is still empty) with at least one session.</summary>
    public int StreakWeeks(DateOnly today)
    {
        var weeks = Sessions.Select(s => WeekStart(DateOnly.FromDateTime(s.StartedLocal))).ToHashSet();
        var w = WeekStart(today);
        if (!weeks.Contains(w)) w = w.AddDays(-7);
        var n = 0;
        while (weeks.Contains(w)) { n++; w = w.AddDays(-7); }
        return n;
    }

    /// <summary>Sessions per day for the last <paramref name="weeks"/> weeks, Monday-first columns [HIS-04].</summary>
    public int[,] Heatmap(DateOnly today, int weeks)
    {
        var grid = new int[weeks, 7];
        var start = WeekStart(today).AddDays(-7 * (weeks - 1));
        foreach (var s in Sessions)
        {
            var d = DateOnly.FromDateTime(s.StartedLocal);
            var offset = d.DayNumber - start.DayNumber;
            if (offset < 0 || offset >= weeks * 7) continue;
            grid[offset / 7, offset % 7]++;
        }
        return grid;
    }

    public IReadOnlyList<WeekDay> Week(DateOnly today, string? schedule, DateOnly? since = null)
    {
        var start = WeekStart(today);
        var plan = (schedule ?? "").Split(',', StringSplitOptions.TrimEntries);
        var done = Between(start, start.AddDays(7)).Select(s => DateOnly.FromDateTime(s.StartedLocal)).ToHashSet();
        return Enumerable.Range(0, 7).Select(i =>
        {
            var d = start.AddDays(i);
            // Planned days before the program was started are not "missed".
            var planned = i < plan.Length && plan[i] is { Length: > 0 } p && p != "-" && (since is null || d >= since);
            var state = done.Contains(d) ? DayState.Done
                : d == today ? DayState.Today
                : planned && d < today ? DayState.Missed
                : planned ? DayState.Planned
                : DayState.Rest;
            return new WeekDay(d, d.DayOfWeek.ToString()[..3], state, d == today);
        }).ToList();
    }
}

public sealed class HistoryService : IDisposable
{
    private readonly IDbContextFactory<AppDb> _dbf;
    private readonly AppEvents _events;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private HistorySnapshot? _snapshot;

    public HistoryService(IDbContextFactory<AppDb> dbf, AppEvents events, TimeProvider clock)
    {
        _dbf = dbf;
        _events = events;
        _clock = clock;
        _events.Raised += OnEvent;
    }

    public void Dispose() => _events.Raised -= OnEvent;

    private void OnEvent(AppEvent e)
    {
        if (e.Kind is AppEventKind.WorkoutFinished or AppEventKind.SessionChanged or AppEventKind.WorkoutDiscarded
            or AppEventKind.ProgramsChanged)
            _snapshot = null;
    }

    public TimeZoneInfo Zone => _clock.LocalTimeZone;
    public DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);
    public DateOnly Today => DateOnly.FromDateTime(ToLocal(_clock.GetUtcNow().UtcDateTime));

    public async Task<HistorySnapshot> GetAsync()
    {
        if (_snapshot is { } s) return s;
        await _lock.WaitAsync();
        try
        {
            return _snapshot ??= await BuildAsync();
        }
        finally { _lock.Release(); }
    }

    /// <summary>Score used to rank sets of one exercise; higher is better.</summary>
    public static decimal? Score(TrackingType t, decimal? w, int? r, int? s, decimal? mi = null) => t switch
    {
        TrackingType.Distance when mi is > 0 => mi.Value,
        TrackingType.WeightReps when w is > 0 && r is > 0 => Strength.EstimatedOneRepMax(w.Value, r.Value),
        TrackingType.Reps when r is > 0 => (w ?? 0) * 1000 + r.Value,
        TrackingType.Time when s is > 0 => s.Value,
        TrackingType.WeightTime when s is > 0 => (w ?? 0) * 10000 + s.Value,
        _ => null,
    };

    private async Task<HistorySnapshot> BuildAsync()
    {
        await using var db = await _dbf.CreateDbContextAsync();
        var sessions = await db.Sessions.AsNoTracking()
            .Where(s => s.Status == SessionStatus.Completed)
            .Include(s => s.Exercises).ThenInclude(e => e.Exercise)
            .Include(s => s.Exercises).ThenInclude(e => e.Sets)
            .AsSplitQuery()
            .OrderBy(s => s.StartedAt)
            .ToListAsync();

        var best = new Dictionary<int, PersonalRecord>();
        var runBest = new Dictionary<string, PersonalRecord>();
        var records = new List<PersonalRecord>();
        var series = new Dictionary<int, List<SeriesPoint>>();
        var summaries = new List<SessionSummary>();

        foreach (var s in sessions)
        {
            var local = ToLocal(s.StartedAt);
            var prs = 0;
            foreach (var se in s.Exercises)
            {
                var ex = se.Exercise;
                var working = se.Sets.Where(x => x.Completed && x.Kind != SetKind.Warmup).ToList();
                if (working.Count == 0) continue;

                // PRs: the best set of this session vs the best before it. A first attempt is a baseline, not a PR.
                var top = working.Select(x => (Set: x, Score: Score(ex.Tracking, x.ActualWeightLb, x.ActualReps, x.ActualSeconds, x.ActualDistanceMi)))
                    .Where(x => x.Score is not null).MaxBy(x => x.Score);
                if (top.Set is not null)
                {
                    var rec = new PersonalRecord(ex.Id, ex.Name, ex.Tracking, s.Id, local, top.Set.ActualWeightLb,
                        top.Set.ActualReps, top.Set.ActualSeconds, top.Score!.Value, top.Set.ActualDistanceMi);
                    if (!best.TryGetValue(ex.Id, out var prev)) best[ex.Id] = rec;
                    else if (rec.Score > prev.Score)
                    {
                        best[ex.Id] = rec;
                        records.Add(rec);
                        prs++;
                    }
                }

                // Progress series: heaviest working weight, or most reps / longest time.
                decimal? value = ex.Tracking switch
                {
                    TrackingType.WeightReps or TrackingType.WeightTime => working.Max(x => x.ActualWeightLb),
                    TrackingType.Reps => working.Max(x => x.ActualReps),
                    TrackingType.Time => working.Max(x => x.ActualSeconds),
                    TrackingType.Distance => working.Max(x => x.ActualDistanceMi),
                    _ => null,
                };
                if (value is { } v)
                {
                    if (!series.TryGetValue(ex.Id, out var list)) series[ex.Id] = list = [];
                    var e1rm = ex.Tracking == TrackingType.WeightReps
                        ? working.Where(x => x.ActualWeightLb is > 0 && x.ActualReps is > 0)
                            .Select(x => Strength.EstimatedOneRepMax(x.ActualWeightLb!.Value, x.ActualReps!.Value)).DefaultIfEmpty(0).Max()
                        : 0;
                    list.Add(new SeriesPoint(local, v, e1rm, working.Sum(x => x.Volume), s.Id));
                }
            }

            // Running records: the session's fastest effort at each distance vs the fastest before it. A first is a record [HIS-06].
            var runs = s.Exercises.Where(e => e.Exercise.Tracking == TrackingType.Distance && RunRecords.Counts(e.Exercise.Name))
                .SelectMany(e => e.Sets.Where(x => x.Completed && x.Kind != SetKind.Warmup && x.ActualDistanceMi is > 0 && x.ActualSeconds is > 0)
                    .Select(x => (e.Exercise, Miles: x.ActualDistanceMi!.Value, Seconds: x.ActualSeconds!.Value)))
                .ToList();
            foreach (var d in RunRecords.Distances)
            {
                var effort = runs.Select(r => (r.Exercise, r.Miles, Time: RunRecords.TimeFor(d, r.Miles, r.Seconds)))
                    .Where(r => r.Time is not null).OrderBy(r => r.Time).FirstOrDefault(); // MinBy throws on none
                if (effort.Exercise is null || (runBest.TryGetValue(d.Key, out var prevRun) && effort.Time >= prevRun.Seconds)) continue;
                var title = "Fastest " + (char.IsDigit(d.Name[0]) ? d.Name : d.Name.ToLowerInvariant());
                var rec = new PersonalRecord(effort.Exercise.Id, title, TrackingType.Distance, s.Id, local, null, null, effort.Time,
                    -effort.Time!.Value, effort.Miles, d, effort.Exercise.Name);
                runBest[d.Key] = rec;
                records.Add(rec);
                prs++;
            }

            var active = s.Exercises.Where(e => !e.Skipped).SelectMany(e => e.Sets).Where(x => x.Kind != SetKind.Warmup).ToList();
            summaries.Add(new SessionSummary(s.Id, s.Name, s.ProgramId, s.StartedAt, local,
                (s.FinishedAt ?? s.StartedAt) - s.StartedAt,
                s.Exercises.SelectMany(e => e.Sets).Where(x => x.Kind != SetKind.Warmup).Sum(x => x.Volume),
                active.Count(x => x.Completed), active.Count, prs, s.Exercises.Count(e => e.Sets.Any(x => x.Completed)),
                s.Exercises.Where(e => e.Exercise.Tracking == TrackingType.Distance)
                    .SelectMany(e => e.Sets.Where(x => x.Completed && x.Kind != SetKind.Warmup)
                        .Select(x => new RunLog(e.Exercise.Name, x.ActualDistanceMi ?? 0, x.ActualSeconds ?? 0))).ToList()));
        }

        var exercises = sessions.SelectMany(s => s.Exercises).Select(e => e.Exercise).DistinctBy(e => e.Id).ToDictionary(e => e.Id);
        var since = _clock.GetUtcNow().UtcDateTime.AddDays(-120);
        var frequent = sessions.Where(s => s.StartedAt >= since)
            .SelectMany(s => s.Exercises.Where(e => e.Sets.Any(x => x.Completed)))
            .GroupBy(e => e.ExerciseId)
            .Select(g => (g.Key, exercises[g.Key].Name, g.Count()))
            .OrderByDescending(x => x.Item3).ThenBy(x => x.Name)
            .ToList();

        records.Reverse();
        summaries.Reverse();
        return new HistorySnapshot
        {
            Sessions = summaries,
            Records = records,
            Best = best,
            RunBests = runBest,
            Series = series.ToDictionary(kv => kv.Key, kv =>
            {
                var ex = exercises[kv.Key];
                var unit = ex.Tracking switch { TrackingType.Reps => "reps", TrackingType.Time => "s", TrackingType.Distance => "mi", _ => "lb" };
                return new LiftSeries(ex.Id, ex.Name, ex.Tracking, ex.Equipment, unit, kv.Value);
            }),
            Frequent = frequent,
        };
    }
}
