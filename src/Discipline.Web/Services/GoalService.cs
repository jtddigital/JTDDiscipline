using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

/// <summary>What the user types into the goal form.</summary>
public sealed record GoalInput(int ExerciseId, GoalKind Kind, decimal? WeightLb, int? Reps, int? Sets, int? Seconds, DateOnly? TargetDate, decimal? DistanceMi = null);

/// <summary>When the program gets there if every session is hit [GOAL-03].</summary>
public sealed record PlanForecast(int Sessions, DateOnly Date, bool AfterProgramEnds);

/// <summary>The next session of a lift in the active program.</summary>
public sealed record NextLift(DateOnly Date, string Scheme);

/// <summary>A goal with its progress and forecast [GOAL-03, GOAL-04].</summary>
/// <param name="Progress">Best so far as a share of the target, 0–1.</param>
/// <param name="Start">Where it stood when the goal was set, as a share of the target.</param>
public sealed record GoalView(
    Goal Goal, Exercise Exercise, decimal? Best, double Progress, double Start,
    int? ReachedSessionId, DateOnly? ReachedOn,
    bool InProgram, PlanForecast? Plan, GoalTrend? Trend, NextLift? Next)
{
    public GoalTarget Target => Goal.Target;
    public bool Reached => ReachedSessionId is not null;

    /// <summary>The forecast that counts against a target date: the plan when there is one, else the trend.</summary>
    public DateOnly? Eta => Plan?.Date ?? Trend?.Eta;

    /// <summary>Null without a target date or a forecast.</summary>
    public bool? OnTime => Goal.TargetDate is { } due && Eta is { } eta ? eta <= due : null;
}

public enum ForecastWhen { Next, In4Weeks, In8Weeks, End }

/// <summary>A forecast column: the next session, or the last session on or before a date.</summary>
public sealed record ForecastColumn(ForecastWhen When, DateOnly? Date);

/// <summary>One planned session of a lift, measured as History charts it [GOAL-08].</summary>
public sealed record PlanPoint(DateOnly Date, decimal Value, decimal E1rm, decimal Volume);

public sealed record ForecastRow(string Exercise, int ExerciseId, IReadOnlyList<string> Values);

/// <summary>The active program run forward, every session hit [GOAL-05]. Columns are in date order.</summary>
public sealed record ProgramForecast(WorkoutProgram Program, DateOnly? EndsOn, IReadOnlyList<ForecastColumn> Columns, IReadOnlyList<ForecastRow> Rows);

/// <summary>Goals and forecasts [GOAL-01..06].</summary>
public sealed class GoalService(IDbContextFactory<AppDb> dbf, SettingsService settings, HistoryService history, AppEvents events)
{
    private void Changed() => events.Raise(new(AppEventKind.GoalsChanged));

    /// <summary>Goal kinds that fit an exercise's tracking.</summary>
    public static GoalKind[] KindsFor(TrackingType t) => t switch
    {
        TrackingType.WeightReps => [GoalKind.SetsReps, GoalKind.E1rm],
        TrackingType.Reps => [GoalKind.Reps],
        TrackingType.Distance => [GoalKind.Distance],
        _ => [GoalKind.Time],
    };

    public static string KindLabel(GoalKind k) => k switch
    {
        GoalKind.SetsReps => "Sets × reps",
        GoalKind.E1rm => "Estimated 1RM",
        GoalKind.Reps => "Reps",
        GoalKind.Distance => "Distance",
        _ => "Hold time",
    };

    // ───────────────────────── Editing ─────────────────────────

    public async Task<int> CreateAsync(GoalInput input)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var goal = new Goal { CreatedAt = DateTime.UtcNow };
        await Apply(db, goal, input);
        db.Goals.Add(goal);
        await db.SaveChangesAsync();
        Changed();
        return goal.Id;
    }

    public async Task UpdateAsync(int id, GoalInput input)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var goal = await db.Goals.FirstAsync(g => g.Id == id);
        var restart = goal.ExerciseId != input.ExerciseId || goal.Kind != input.Kind;
        await Apply(db, goal, input, restart);
        await db.SaveChangesAsync();
        Changed();
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        await db.Goals.Where(g => g.Id == id).ExecuteDeleteAsync();
        Changed();
    }

    private async Task Apply(AppDb db, Goal goal, GoalInput input, bool measureStart = true)
    {
        var ex = await db.Exercises.FirstAsync(e => e.Id == input.ExerciseId);
        var kind = KindsFor(ex.Tracking).Contains(input.Kind) ? input.Kind : KindsFor(ex.Tracking)[0];
        goal.ExerciseId = ex.Id;
        goal.Kind = kind;
        goal.WeightLb = kind is GoalKind.SetsReps or GoalKind.E1rm or GoalKind.Reps ? Math.Max(0, input.WeightLb ?? 0) : null;
        goal.Reps = kind is GoalKind.SetsReps or GoalKind.Reps ? Math.Clamp(input.Reps ?? 1, 1, 500) : null;
        goal.Sets = kind == GoalKind.SetsReps ? Math.Clamp(input.Sets ?? 1, 1, 20) : null;
        goal.Seconds = kind == GoalKind.Time ? Math.Clamp(input.Seconds ?? 30, 1, 36000) : null;
        goal.DistanceMi = kind == GoalKind.Distance ? Math.Clamp(Math.Round(input.DistanceMi ?? 1, 2), 0.05m, 500) : null;
        goal.TargetDate = input.TargetDate;
        if (measureStart)
        {
            // Progress is shown from where you stand when the goal is set.
            var sets = await Sets(db, [ex.Id]);
            goal.StartValue = sets.TryGetValue(ex.Id, out var sessions)
                ? sessions.Select(s => GoalMath.Measure(goal.Target, s.Sets)).Max() ?? 0
                : 0;
        }
    }

    /// <summary>A sensible starting goal for an exercise, from the active program's lift when it has one [GOAL-02].</summary>
    public async Task<GoalInput> SuggestAsync(int exerciseId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var ex = await db.Exercises.FirstAsync(e => e.Id == exerciseId);
        var kind = KindsFor(ex.Tracking)[0];
        var lift = await ProgramLift(db, exerciseId);
        var plan = lift is null ? null
            : SetPlanner.Plan(lift.Value.Lift.ToPrescription(), lift.Value.State, settings.Loading).Where(p => p.IsWorking).ToList();
        var top = plan?.Where(p => p.Kind == SetKind.Working).DefaultIfEmpty(plan.FirstOrDefault()).First();
        var round = (decimal w) => settings.Loading.Round(w, ex.Equipment);
        return kind switch
        {
            GoalKind.SetsReps => new(ex.Id, kind,
                round(Math.Max(ex.Equipment == Equipment.Barbell ? 135 : 25, (top?.WeightLb ?? 0) * 1.15m)),
                top?.Reps ?? lift?.Lift.RepsMin ?? 5, lift is { } l ? Math.Max(1, plan!.Count(p => p.Kind == SetKind.Working || p.Kind == SetKind.Amrap)) : 5,
                null, null),
            GoalKind.Reps => new(ex.Id, kind, null, Math.Max(10, (int)Math.Ceiling((top?.Reps ?? 8) * 1.5)), null, null, null),
            GoalKind.Distance => new(ex.Id, kind, null, null, null, null, null, Math.Max(3.1m, Math.Ceiling((top?.DistanceMi ?? 1) * 2))),
            _ => new(ex.Id, kind, null, null, null, Math.Max(60, (int)Math.Ceiling((top?.Seconds ?? 30) * 1.5 / 15) * 15), null),
        };
    }

    /// <summary>Exercises in the active program, in order, for the goal picker [GOAL-02].</summary>
    public async Task<(string? Program, List<Exercise> Lifts)> ProgramExercisesAsync()
    {
        if (settings.ActiveProgramId is not { } pid) return (null, []);
        await using var db = await dbf.CreateDbContextAsync();
        var p = await WorkoutService.LoadProgram(db, pid);
        if (p is null) return (null, []);
        return (p.Name, p.Days.OrderBy(d => d.Order).SelectMany(d => d.Exercises.OrderBy(e => e.Order)).Select(e => e.Exercise).DistinctBy(e => e.Id).ToList());
    }

    // ───────────────────────── Reading ─────────────────────────

    private sealed record DoneSession(int Id, DateOnly Date, List<GoalSet> Sets);

    /// <summary>Completed working sets per finished session, oldest first, for each exercise.</summary>
    private async Task<Dictionary<int, List<DoneSession>>> Sets(AppDb db, IReadOnlyCollection<int> exerciseIds)
    {
        var rows = await db.SessionExercises.AsNoTracking()
            .Where(se => exerciseIds.Contains(se.ExerciseId) && se.Session.Status == SessionStatus.Completed && !se.Skipped)
            .Select(se => new
            {
                se.ExerciseId, se.SessionId, se.Session.StartedAt,
                Sets = se.Sets.Where(s => s.CompletedAt != null && s.Kind != SetKind.Warmup)
                    .Select(s => new { s.ActualWeightLb, s.ActualReps, s.ActualSeconds, s.ActualDistanceMi }).ToList(),
            })
            .ToListAsync();
        return rows.OrderBy(r => r.StartedAt)
            .GroupBy(r => r.ExerciseId)
            .ToDictionary(g => g.Key, g => g
                .GroupBy(r => r.SessionId) // an exercise twice in one session counts together
                .Select(s => new DoneSession(s.Key, DateOnly.FromDateTime(history.ToLocal(s.First().StartedAt)),
                    s.SelectMany(r => r.Sets).Select(x => new GoalSet(x.ActualWeightLb, x.ActualReps, x.ActualSeconds, x.ActualDistanceMi)).ToList()))
                .ToList());
    }

    /// <summary>The active program with its schedule context, for plan forecasts.</summary>
    private sealed record ProgramContext(
        WorkoutProgram Program, Dictionary<(int, string), LiftTrack> Tracks, List<(DateOnly Date, WorkoutDay Day)> Upcoming, DateOnly? EndsOn);

    private async Task<ProgramContext?> ActiveProgram(AppDb db)
    {
        if (settings.ActiveProgramId is not { } pid) return null;
        var p = await WorkoutService.LoadProgram(db, pid);
        if (p is null || p.Days.Count == 0) return null;
        var today = history.Today;
        var zone = history.Zone;
        var midnight = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(today.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified),
            zone.IsInvalidTime(today.ToDateTime(TimeOnly.MinValue)) ? TimeZoneInfo.Utc : zone);
        var doneToday = await db.Sessions.AnyAsync(s => s.ProgramId == pid && s.Status == SessionStatus.Completed && s.StartedAt >= midnight);
        var tracks = await db.LiftTracks.AsNoTracking().Where(t => t.ProgramId == pid).ToDictionaryAsync(t => (t.ExerciseId, t.Track));
        DateOnly? ends = p.Weeks is { } weeks && settings.ActiveSince is { } since
            ? DateOnly.FromDateTime(history.ToLocal(since)).AddDays(weeks * 7 - 1)
            : null;
        return new(p, tracks, ProgramSchedule.Upcoming(p, today, settings.ActiveNextDay, doneToday).ToList(), ends);
    }

    /// <summary>One progression track of a lift in the program: the days it is on, its rule and where it stands.</summary>
    private sealed record Track(Exercise Exercise, string Key, DayExercise Lift, LiftState State, HashSet<int> DayIds);

    private static IEnumerable<Track> Tracks(ProgramContext ctx) =>
        ctx.Program.Days.OrderBy(d => d.Order).SelectMany(d => d.Exercises.OrderBy(e => e.Order))
            .GroupBy(e => (e.ExerciseId, e.Track))
            .Select(g =>
            {
                var lift = g.First();
                var state = ctx.Tracks.TryGetValue(g.Key, out var t) ? t.ToState() : WorkoutService.InitialState(lift);
                return new Track(lift.Exercise, g.Key.Track, lift, state, g.Select(e => e.WorkoutDayId).ToHashSet());
            });

    private static IEnumerable<DateOnly> Dates(ProgramContext ctx, Track t) =>
        ctx.Upcoming.Where(u => t.DayIds.Contains(u.Day.Id)).Select(u => u.Date);

    private async Task<(DayExercise Lift, LiftState State)?> ProgramLift(AppDb db, int exerciseId)
    {
        if (await ActiveProgram(db) is not { } ctx) return null;
        return Tracks(ctx).Where(t => t.Exercise.Id == exerciseId).Select(t => ((DayExercise, LiftState)?)(t.Lift, t.State)).FirstOrDefault();
    }

    /// <summary>Every goal with progress and forecasts: open goals first, then reached ones, newest first [GOAL-03, GOAL-04].</summary>
    public async Task<List<GoalView>> ListAsync()
    {
        await using var db = await dbf.CreateDbContextAsync();
        var goals = await db.Goals.AsNoTracking().Include(g => g.Exercise).OrderBy(g => g.CreatedAt).ToListAsync();
        if (goals.Count == 0) return [];
        var sets = await Sets(db, goals.Select(g => g.ExerciseId).Distinct().ToList());
        var ctx = await ActiveProgram(db);
        var tracks = ctx is null ? [] : Tracks(ctx).ToList();
        var today = history.Today;
        var loading = settings.Loading;

        var views = new List<GoalView>();
        foreach (var g in goals)
        {
            var target = g.Target;
            var done = sets.TryGetValue(g.ExerciseId, out var list) ? list : [];
            var points = done.Select(s => (s.Id, s.Date, Value: GoalMath.Measure(target, s.Sets))).Where(x => x.Value is not null).ToList();
            decimal? best = points.Count > 0 ? points.Max(p => p.Value) : null;
            var reached = points.FirstOrDefault(p => GoalMath.Met(target, p.Value));
            var hit = reached.Value is not null;
            double Share(decimal v) => target.Value <= 0 ? 0 : Math.Clamp((double)(v / target.Value), 0, 1);
            var progress = hit ? 1 : Share(best ?? 0);
            var start = Math.Min(progress, Share(g.StartValue));

            var mine = tracks.Where(t => t.Exercise.Id == g.ExerciseId).ToList();
            PlanForecast? plan = null;
            NextLift? next = null;
            if (!hit && ctx is not null)
            {
                foreach (var t in mine)
                {
                    var dates = Dates(ctx, t).ToList();
                    if (next is null && dates.Count > 0)
                        next = new(dates[0], WorkoutService.Describe(t.Exercise, SetPlanner.Plan(t.Lift.ToPrescription(), t.State, loading)));
                    if (GoalMath.SessionsToGoal(target, t.Lift.ToPrescription(), t.State, loading) is { } n && n <= dates.Count)
                    {
                        var date = dates[n - 1];
                        if (plan is null || date < plan.Date) plan = new(n, date, ctx.EndsOn is { } end && date > end);
                    }
                }
            }
            var trend = hit ? null : GoalMath.Trend(points.Select(p => new GoalPoint(p.Date, p.Value!.Value)), today, target.Value);
            views.Add(new(g, g.Exercise, best, progress, start, hit ? reached.Id : null, hit ? reached.Date : null,
                mine.Count > 0, plan, trend, next));
        }
        return views.OrderBy(v => v.Reached).ThenBy(v => v.Reached ? DateOnly.MaxValue.DayNumber - v.ReachedOn!.Value.DayNumber : 0)
            .ThenBy(v => v.Goal.CreatedAt).ToList();
    }

    /// <summary>Goals this session reached for the first time, for the summary [GOAL-04].</summary>
    public async Task<List<GoalView>> ReachedInAsync(int sessionId) =>
        (await ListAsync()).Where(v => v.ReachedSessionId == sessionId).ToList();

    /// <summary>Each lift of the active program now, in 4 and 8 weeks and at the end, every session hit [GOAL-05].</summary>
    public async Task<ProgramForecast?> ProgramForecastAsync()
    {
        await using var db = await dbf.CreateDbContextAsync();
        if (await ActiveProgram(db) is not { } ctx) return null;
        var today = history.Today;
        var loading = settings.Loading;
        List<ForecastColumn> columns = [new(ForecastWhen.Next, null), new(ForecastWhen.In4Weeks, today.AddDays(28)), new(ForecastWhen.In8Weeks, today.AddDays(56))];
        if (ctx.EndsOn is { } end && end >= today) columns.Add(new(ForecastWhen.End, end));
        columns = columns.OrderBy(c => c.Date ?? DateOnly.MinValue).ToList();
        var horizon = columns.Max(c => c.Date)!.Value;

        var rows = new List<ForecastRow>();
        foreach (var t in Tracks(ctx))
        {
            var dates = Dates(ctx, t).ToList();
            var needed = Math.Max(1, dates.Count(d => d <= horizon));
            var plans = GoalMath.Simulate(t.Lift.ToPrescription(), t.State, loading, Math.Min(300, needed)).ToList();
            // The target of the last session on or before the column's date; the next session for "Next".
            string At(DateOnly? when)
            {
                var n = when is { } w ? dates.Count(d => d <= w) : 0;
                return WorkoutService.Describe(t.Exercise, plans[Math.Clamp(n - 1, 0, plans.Count - 1)]);
            }
            rows.Add(new(t.Exercise.Name, t.Exercise.Id, columns.Select(c => At(c.Date)).ToList()));
        }
        // A lift on two tracks (e.g. heavy and light days) shows each once.
        return new(ctx.Program, ctx.EndsOn, columns, rows.DistinctBy(r => (r.ExerciseId, string.Join('|', r.Values))).ToList());
    }

    /// <summary>
    /// Each program lift's upcoming sessions for the next <paramref name="days"/> days, every session hit as planned,
    /// measured like History's chart points: top working weight (reps or seconds without weight), e1RM and volume [GOAL-08].
    /// A lift on two tracks uses its first.
    /// </summary>
    public async Task<Dictionary<int, List<PlanPoint>>> ProjectAsync(int days = 56)
    {
        await using var db = await dbf.CreateDbContextAsync();
        if (await ActiveProgram(db) is not { } ctx) return [];
        var until = history.Today.AddDays(days);
        var loading = settings.Loading;
        var result = new Dictionary<int, List<PlanPoint>>();
        foreach (var t in Tracks(ctx).DistinctBy(t => t.Exercise.Id))
        {
            var dates = Dates(ctx, t).TakeWhile(d => d <= until).ToList();
            if (dates.Count == 0) continue;
            var plans = GoalMath.Simulate(t.Lift.ToPrescription(), t.State, loading, dates.Count).ToList();
            result[t.Exercise.Id] = dates.Select((d, i) => Measure(t.Exercise.Tracking, d, plans[Math.Min(i, plans.Count - 1)])).ToList();
        }
        return result;
    }

    private static PlanPoint Measure(TrackingType tracking, DateOnly date, IReadOnlyList<PlannedSet> plan)
    {
        var w = plan.Where(p => p.IsWorking).ToList();
        if (w.Count == 0) return new(date, 0, 0, 0);
        decimal value = tracking switch
        {
            TrackingType.WeightReps or TrackingType.WeightTime => w.Max(x => x.WeightLb ?? 0),
            TrackingType.Reps => w.Max(x => x.Reps ?? 0),
            TrackingType.Distance => w.Max(x => x.DistanceMi ?? 0),
            _ => w.Max(x => x.Seconds ?? 0),
        };
        var e1rm = tracking == TrackingType.WeightReps
            ? w.Where(x => x.WeightLb is > 0 && x.Reps is > 0).Select(x => Strength.EstimatedOneRepMax(x.WeightLb!.Value, x.Reps!.Value)).DefaultIfEmpty(0).Max()
            : 0;
        var volume = w.Sum(x => (x.WeightLb ?? 0) * (x.Reps ?? 0));
        return new(date, value, e1rm, volume);
    }
}
