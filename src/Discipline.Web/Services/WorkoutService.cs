using System.Text.Json;
using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

public sealed record PlannedLift(DayExercise Lift, LiftState State, IReadOnlyList<PlannedSet> Sets, string Scheme,
    Outcome? LastOutcome, string? LastDelta)
{
    public Exercise Exercise => Lift.Exercise;
}

/// <param name="On">Fixed days mode: the date the workout is set for (today or a later weekday) [WD-07].</param>
public sealed record NextWorkout(WorkoutProgram Program, WorkoutDay Day, int Week, IReadOnlyList<PlannedLift> Lifts, DateOnly? On = null)
{
    public int TotalSets => Lifts.Sum(l => l.Sets.Count(s => s.IsWorking));
    public int WentUp => Lifts.Count(l => l.LastOutcome is Outcome.Increase or Outcome.RepUp or Outcome.TimeUp);
    public int Minutes => Program.Minutes;
}

/// <summary>Everything about running a session: plan, start, log, rest, finish [LOG-*, PROG-*].</summary>
public sealed class WorkoutService(IDbContextFactory<AppDb> dbf, SettingsService settings, AppEvents events, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Serializes the only writers of progression state (finish, override), so a track is created once.</summary>
    private readonly SemaphoreSlim _progressGate = new(1, 1);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    // ───────────────────────── Planning ─────────────────────────

    public async Task<NextWorkout?> GetNextAsync(int? dayId = null)
    {
        if (settings.ActiveProgramId is not { } pid) return null;
        await using var db = await dbf.CreateDbContextAsync();
        var program = await LoadProgram(db, pid);
        if (program is null || program.Days.Count == 0) return null;
        var day = dayId is { } d ? program.Days.FirstOrDefault(x => x.Id == d) : null;
        DateOnly? on = null;
        if (program.ScheduleMode == ScheduleMode.Fixed)
        {
            // Fixed days: today's workout, or the next weekday that has one once today's is done [WD-07].
            var zone = clock.LocalTimeZone;
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Now, zone));
            on = today;
            if (day is null)
            {
                var midnight = today.ToDateTime(TimeOnly.MinValue);
                var startUtc = zone.IsInvalidTime(midnight) ? Now.AddHours(-24) : TimeZoneInfo.ConvertTimeToUtc(midnight, zone);
                var doneToday = await db.Sessions.AnyAsync(s => s.ProgramId == program.Id && s.Status == SessionStatus.Completed && s.StartedAt >= startUtc);
                if (ProgramSchedule.NextFixed(program, today, doneToday) is { } next)
                {
                    day = next.Day;
                    on = today.AddDays(next.InDays);
                }
            }
        }
        day ??= program.Days[Math.Clamp(settings.ActiveNextDay, 0, program.Days.Count - 1)];
        var lifts = new List<PlannedLift>();
        foreach (var lift in day.Exercises.OrderBy(e => e.Order))
        {
            var state = await StateFor(db, program.Id, lift);
            var plan = SetPlanner.Plan(lift.ToPrescription(), state, settings.Loading);
            var last = await db.SessionExercises.AsNoTracking()
                .Where(se => se.Session.ProgramId == program.Id && se.ExerciseId == lift.ExerciseId && se.Track == lift.Track
                             && se.Session.Status == SessionStatus.Completed && se.Outcome != null)
                .OrderByDescending(se => se.Session.FinishedAt).FirstOrDefaultAsync();
            lifts.Add(new(lift, state, plan, Describe(lift.Exercise, plan), last?.Outcome, DeltaLabel(last)));
        }
        var done =await db.Sessions.CountAsync(s => s.ProgramId == program.Id && s.Status == SessionStatus.Completed
                                                     && (settings.ActiveSince == null || s.StartedAt >= settings.ActiveSince));
        var week = done / Math.Max(1, program.DaysPerWeek) + 1;
        return new(program, day, week, lifts, on);
    }

    public static async Task<WorkoutProgram?> LoadProgram(AppDb db, int id) =>
        await db.Programs
            .Include(p => p.Days.OrderBy(d => d.Order)).ThenInclude(d => d.Exercises.OrderBy(e => e.Order)).ThenInclude(e => e.Exercise)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id);

    /// <summary>
    /// Read-only: the lift's current progression state, or its starting state if it has never been finished.
    /// Planning must not write: Today, the HA bridge and other devices plan concurrently.
    /// </summary>
    public static async Task<LiftState> StateFor(AppDb db, int programId, DayExercise lift)
    {
        var track = await db.LiftTracks.AsNoTracking()
            .FirstOrDefaultAsync(t => t.ProgramId == programId && t.ExerciseId == lift.ExerciseId && t.Track == lift.Track);
        return track?.ToState() ?? InitialState(lift);
    }

    public static LiftState InitialState(DayExercise lift) =>
        LiftState.Initial(lift.ToPrescription(), lift.StartWeightLb, lift.TrainingMaxLb) with { Seconds = lift.Seconds };

    /// <summary>The tracked row for a lift, created if missing. Call only inside <see cref="_progressGate"/>.</summary>
    public static async Task<LiftTrack> TrackFor(AppDb db, int programId, DayExercise lift)
    {
        var track = db.LiftTracks.Local.FirstOrDefault(t => t.ProgramId == programId && t.ExerciseId == lift.ExerciseId && t.Track == lift.Track)
                    ?? await db.LiftTracks.FirstOrDefaultAsync(t => t.ProgramId == programId && t.ExerciseId == lift.ExerciseId && t.Track == lift.Track);
        if (track is not null) return track;
        track = new LiftTrack { ProgramId = programId, ExerciseId = lift.ExerciseId, Track = lift.Track };
        track.Apply(InitialState(lift));
        db.LiftTracks.Add(track);
        return track;
    }

    public static string Describe(Exercise ex, IReadOnlyList<PlannedSet> plan)
    {
        var w = plan.Where(s => s.IsWorking).ToList();
        if (w.Count == 0) return "";
        var amrap = w[^1].Kind == SetKind.Amrap ? "+" : "";
        switch (ex.Tracking)
        {
            case TrackingType.Time:
                return $"{w.Count} × {Format.Seconds(w[0].Seconds ?? 0)}";
            case TrackingType.WeightTime:
                return $"{w.Count} × {Format.Seconds(w[0].Seconds ?? 0)} @ {Format.Lb(w[0].WeightLb ?? 0)} lb";
            case TrackingType.Distance:
                var each = w[0].DistanceMi is { } mi ? $"{Format.Miles(mi)} mi" : Format.Seconds(w[0].Seconds ?? 0);
                return w.Count == 1 ? each : $"{w.Count} × {each}";
            case TrackingType.Reps:
                var added = w[0].WeightLb is > 0 ? $" +{Format.Lb(w[0].WeightLb!.Value)} lb" : "";
                return $"{w.Count} × {w[0].Reps}{amrap}{added}";
        }
        var uniform = w.All(s => s.WeightLb == w[0].WeightLb && s.Reps == w[0].Reps);
        if (uniform) return $"{w.Count} × {w[0].Reps}{amrap} @ {Format.Lb(w[0].WeightLb ?? 0)} lb";
        var top = w.MaxBy(s => s.WeightLb)!;
        return $"{w.Count} sets · top {Format.Lb(top.WeightLb ?? 0)} × {top.Reps}{(top.Kind == SetKind.Amrap ? "+" : "")}";
    }

    public static string? DeltaLabel(SessionExercise? se)
    {
        if (se?.Outcome is null) return null;
        var before = Deserialize(se.StateBeforeJson);
        var after = Deserialize(se.StateAfterJson);
        return se.Outcome switch
        {
            Outcome.Increase when before is not null && after is not null && after.TrainingMaxLb != before.TrainingMaxLb && se.Rule == RuleType.Wave
                => $"TM +{Format.Lb(after.TrainingMaxLb - before.TrainingMaxLb)}",
            Outcome.Increase when before is not null && after is not null && after.DistanceMi > before.DistanceMi
                => $"+{Format.Miles(after.DistanceMi - before.DistanceMi)} mi",
            Outcome.Increase when before is not null && after is not null && after.WeightLb > before.WeightLb
                => $"+{Format.Lb(after.WeightLb - before.WeightLb)} lb",
            Outcome.Increase => "up",
            Outcome.RepUp => "+1 rep",
            Outcome.TimeUp when before is not null && after is not null => $"+{after.Seconds - before.Seconds} s",
            Outcome.TimeUp => "+time",
            Outcome.Retry => "retry",
            Outcome.Deload => "deload",
            Outcome.StageDown => "new scheme",
            Outcome.CycleAdvance when after is not null => $"week {after.CycleWeek}",
            Outcome.AtCap => "at cap",
            _ => null,
        };
    }

    public static LiftState? Deserialize(string? json) => json is null ? null : JsonSerializer.Deserialize<LiftState>(json, Json);
    private static string Serialize(LiftState s) => JsonSerializer.Serialize(s, Json);

    // ───────────────────────── Session lifecycle ─────────────────────────

    public async Task<Session?> GetActiveAsync()
    {
        await using var db = await dbf.CreateDbContextAsync();
        var id = await db.Sessions.Where(s => s.Status == SessionStatus.InProgress)
            .OrderByDescending(s => s.StartedAt).Select(s => (int?)s.Id).FirstOrDefaultAsync();
        return id is null ? null : await LoadSession(db, id.Value);
    }

    public async Task<Session?> GetSessionAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        return await LoadSession(db, id);
    }

    private static Task<Session?> LoadSession(AppDb db, int id) =>
        db.Sessions.AsNoTracking()
            .Include(s => s.Exercises.OrderBy(e => e.Order)).ThenInclude(e => e.Exercise)
            .Include(s => s.Exercises).ThenInclude(e => e.Sets.OrderBy(x => x.Index))
            .AsSplitQuery()
            .FirstOrDefaultAsync(s => s.Id == id);

    /// <summary>Starts the next (or a chosen) day of the active program. Returns the in-progress session if one exists.</summary>
    public async Task<int> StartAsync(int? dayId = null)
    {
        if (await GetActiveAsync() is { } existing) return existing.Id;
        var next = await GetNextAsync(dayId) ?? throw new InvalidOperationException("No active program");
        await using var db = await dbf.CreateDbContextAsync();
        var session = new Session
        {
            ProgramId = next.Program.Id,
            WorkoutDayId = next.Day.Id,
            Name = next.Day.Name,
            StartedAt = Now,
        };
        var order = 0;
        foreach (var l in next.Lifts)
        {
            session.Exercises.Add(new SessionExercise
            {
                ExerciseId = l.Lift.ExerciseId,
                Order = order++,
                DayExerciseId = l.Lift.Id,
                Track = l.Lift.Track,
                Rule = l.Lift.Rule,
                RestSeconds = l.Lift.RestSeconds,
                Sets = l.Sets.Select((p, i) => ToSet(p, i)).ToList(),
            });
        }
        db.Sessions.Add(session);
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.WorkoutStarted, session.Id, session.Name));
        return session.Id;
    }

    /// <summary>An ad-hoc session with no program [WD-06].</summary>
    public async Task<int> StartQuickAsync()
    {
        if (await GetActiveAsync() is { } existing) return existing.Id;
        await using var db = await dbf.CreateDbContextAsync();
        var session = new Session { Name = "Quick workout", StartedAt = Now };
        db.Sessions.Add(session);
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.WorkoutStarted, session.Id, session.Name));
        return session.Id;
    }

    private static SessionSet ToSet(PlannedSet p, int index) => new()
    {
        Index = index,
        Kind = p.Kind,
        TargetWeightLb = p.WeightLb,
        TargetReps = p.Reps,
        TargetRepsMax = p.RepsMax,
        TargetSeconds = p.Seconds,
        TargetDistanceMi = p.DistanceMi,
    };

    /// <summary>Logs (or re-logs) a set and saves immediately [LOG-02, LOG-05].</summary>
    public async Task LogSetAsync(int setId, decimal? weight, int? reps, int? seconds, decimal? miles = null)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var set = await db.SessionSets.Include(s => s.SessionExercise).ThenInclude(se => se.Session)
            .FirstAsync(s => s.Id == setId);
        var firstTime = !set.Completed;
        set.ActualWeightLb = weight ?? set.ActualWeightLb ?? set.TargetWeightLb;
        set.ActualReps = reps ?? set.ActualReps ?? set.TargetReps;
        set.ActualSeconds = seconds ?? set.ActualSeconds ?? set.TargetSeconds;
        set.ActualDistanceMi = miles ?? set.ActualDistanceMi ?? set.TargetDistanceMi;
        set.CompletedAt ??= Now;
        var session = set.SessionExercise.Session;
        if (firstTime && settings.AutoRest)
        {
            var remaining = await db.SessionSets.AnyAsync(s => s.SessionExercise.SessionId == session.Id
                                                              && !s.SessionExercise.Skipped && s.CompletedAt == null && s.Id != setId);
            if (remaining)
            {
                var rest = set.Kind == SetKind.Warmup ? Math.Min(60, set.SessionExercise.RestSeconds) : set.SessionExercise.RestSeconds;
                session.RestTotalSeconds = rest;
                session.RestEndsAt = Now.AddSeconds(rest);
            }
            else
            {
                session.RestEndsAt = null;
            }
        }
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SetLogged, session.Id, new { set.SessionExercise.ExerciseId, set.ActualWeightLb, set.ActualReps, set.ActualSeconds }));
        events.Raise(new(AppEventKind.RestChanged, session.Id, session.RestEndsAt));
    }

    public async Task UndoSetAsync(int setId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var set = await db.SessionSets.Include(s => s.SessionExercise).FirstAsync(s => s.Id == setId);
        set.CompletedAt = null;
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SessionChanged, set.SessionExercise.SessionId));
    }

    public async Task AdjustRestAsync(int sessionId, int? addSeconds)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var s = await db.Sessions.FirstAsync(x => x.Id == sessionId);
        if (addSeconds is { } add && s.RestEndsAt is { } ends)
        {
            s.RestEndsAt = (ends < Now ? Now : ends).AddSeconds(add);
            s.RestTotalSeconds = (int)Math.Max(s.RestTotalSeconds ?? 0, (s.RestEndsAt.Value - Now).TotalSeconds);
        }
        else
        {
            s.RestEndsAt = null;
        }
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.RestChanged, sessionId, s.RestEndsAt));
    }

    /// <summary>Rates how an exercise felt, or clears it, until the workout is finished [LOG-10].</summary>
    public async Task SetFeelAsync(int sessionExerciseId, Feel? feel)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var se = await db.SessionExercises.Include(x => x.Session).FirstAsync(x => x.Id == sessionExerciseId);
        if (se.Session.Status != SessionStatus.InProgress) return;
        se.Feel = feel;
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SessionChanged, se.SessionId));
    }

    public async Task SkipExerciseAsync(int sessionExerciseId, bool skipped)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var se = await db.SessionExercises.FirstAsync(x => x.Id == sessionExerciseId);
        se.Skipped = skipped;
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SessionChanged, se.SessionId));
    }

    public async Task AddSetAsync(int sessionExerciseId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var se = await db.SessionExercises.Include(x => x.Sets).Include(x => x.Exercise).FirstAsync(x => x.Id == sessionExerciseId);
        var last = se.Sets.Where(s => s.Kind != SetKind.Warmup).OrderBy(s => s.Index).LastOrDefault();
        se.Sets.Add(new SessionSet
        {
            Index = se.Sets.Count == 0 ? 0 : se.Sets.Max(s => s.Index) + 1,
            Kind = SetKind.Working,
            TargetWeightLb = last?.ActualWeightLb ?? last?.TargetWeightLb ?? DefaultsFor(se.Exercise).Weight,
            TargetReps = last?.TargetReps ?? DefaultsFor(se.Exercise).Reps,
            TargetSeconds = last?.TargetSeconds ?? DefaultsFor(se.Exercise).Seconds,
            TargetDistanceMi = last is null ? DefaultsFor(se.Exercise).Miles : last.TargetDistanceMi,
        });
        se.Skipped = false;
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SessionChanged, se.SessionId));
    }

    public async Task RemoveSetAsync(int setId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var set = await db.SessionSets.Include(s => s.SessionExercise).FirstAsync(s => s.Id == setId);
        db.SessionSets.Remove(set);
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SessionChanged, set.SessionExercise.SessionId));
    }

    /// <summary>Adds an exercise mid-session, seeded from the last time it was done [LOG-07].</summary>
    public async Task AddExerciseAsync(int sessionId, int exerciseId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var ex = await db.Exercises.FirstAsync(e => e.Id == exerciseId);
        var order = await db.SessionExercises.Where(x => x.SessionId == sessionId).Select(x => (int?)x.Order).MaxAsync() ?? -1;
        var (w, r, s, mi) = await LastPerformance(db, exerciseId) ?? DefaultsFor(ex);
        db.SessionExercises.Add(new SessionExercise
        {
            SessionId = sessionId,
            ExerciseId = exerciseId,
            Order = order + 1,
            RestSeconds = 90,
            Sets = Enumerable.Range(0, 3).Select(i => new SessionSet
            {
                Index = i, Kind = SetKind.Working, TargetWeightLb = w, TargetReps = r, TargetSeconds = s, TargetDistanceMi = mi,
            }).Take(ex.Tracking == TrackingType.Distance ? 1 : 3).ToList(),
        });
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SessionChanged, sessionId));
    }

    /// <summary>Replaces the exercise; progression is not applied to a swapped lift [LOG-07].</summary>
    public async Task SwapExerciseAsync(int sessionExerciseId, int exerciseId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var se = await db.SessionExercises.Include(x => x.Sets).FirstAsync(x => x.Id == sessionExerciseId);
        var ex = await db.Exercises.FirstAsync(e => e.Id == exerciseId);
        var (w, r, s, mi) = await LastPerformance(db, exerciseId) ?? DefaultsFor(ex);
        se.ExerciseId = exerciseId;
        se.DayExerciseId = null;
        se.Rule = RuleType.None;
        foreach (var set in se.Sets.Where(x => !x.Completed))
        {
            set.TargetWeightLb = w;
            set.TargetReps = r;
            set.TargetSeconds = s;
            set.TargetDistanceMi = mi;
            set.Kind = set.Kind == SetKind.Warmup ? SetKind.Warmup : SetKind.Working;
        }
        se.Sets.RemoveAll(x => x.Kind == SetKind.Warmup && !x.Completed);
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SessionChanged, se.SessionId));
    }

    public async Task SetNotesAsync(int sessionId, string? notes)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var s = await db.Sessions.FirstAsync(x => x.Id == sessionId);
        s.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        await db.SaveChangesAsync();
    }

    private static async Task<(decimal?, int?, int?, decimal?)?> LastPerformance(AppDb db, int exerciseId)
    {
        var last = await db.SessionSets.AsNoTracking()
            .Where(s => s.SessionExercise.ExerciseId == exerciseId && s.CompletedAt != null && s.Kind != SetKind.Warmup)
            .OrderByDescending(s => s.CompletedAt).FirstOrDefaultAsync();
        if (last is null) return null;
        // A run repeats its distance, or its time when it had no distance target.
        return last.TargetDistanceMi is { } || last.ActualDistanceMi is { } && last.TargetSeconds is null
            ? (null, null, null, last.ActualDistanceMi ?? last.TargetDistanceMi)
            : (last.ActualWeightLb, last.ActualReps, last.ActualSeconds, null);
    }

    /// <summary>"230 × 5, 5, 4" from the previous session of each exercise, for the workout screen.</summary>
    public async Task<Dictionary<int, string>> LastTimeAsync(int sessionId, IReadOnlyCollection<int> exerciseIds)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var result = new Dictionary<int, string>();
        foreach (var id in exerciseIds.Distinct())
        {
            var last = await db.SessionExercises.AsNoTracking()
                .Include(se => se.Sets).Include(se => se.Exercise)
                .Where(se => se.ExerciseId == id && se.SessionId != sessionId && se.Session.Status == SessionStatus.Completed
                             && se.Sets.Any(x => x.CompletedAt != null && x.Kind != SetKind.Warmup))
                .OrderByDescending(se => se.Session.StartedAt).FirstOrDefaultAsync();
            if (last is null) continue;
            var sets = last.Sets.Where(x => x.Completed && x.Kind != SetKind.Warmup).OrderBy(x => x.Index).ToList();
            result[id] = Summarize(last.Exercise.Tracking, sets);
        }
        return result;
    }

    public static string Summarize(TrackingType tracking, IReadOnlyList<SessionSet> sets)
    {
        if (sets.Count == 0) return "";
        var weights = sets.Select(x => x.ActualWeightLb ?? 0).Distinct().ToList();
        var w = weights.Count == 1 ? Format.Lb(weights[0]) : $"{Format.Lb(weights.Min())}–{Format.Lb(weights.Max())}";
        return tracking switch
        {
            TrackingType.Time => string.Join(", ", sets.Select(x => Format.Seconds(x.ActualSeconds ?? 0))),
            TrackingType.WeightTime => $"{w} lb × " + string.Join(", ", sets.Select(x => Format.Seconds(x.ActualSeconds ?? 0))),
            TrackingType.Reps when weights.Max() > 0 => $"+{w} × " + string.Join(", ", sets.Select(x => x.ActualReps)),
            TrackingType.Reps => string.Join(", ", sets.Select(x => x.ActualReps)) + " reps",
            TrackingType.Distance => string.Join(", ", sets.Select(Run)),
            _ => $"{w} × " + string.Join(", ", sets.Select(x => x.ActualReps)),
        };
    }

    /// <summary>"3.1 mi in 27:00", or just the distance or the time.</summary>
    public static string Run(SessionSet x)
    {
        var mi = x.ActualDistanceMi ?? x.TargetDistanceMi;
        var sec = x.ActualSeconds ?? x.TargetSeconds;
        return mi is > 0 && sec is > 0 ? $"{Format.Miles(mi.Value)} mi in {Format.Duration(sec.Value)}"
            : mi is > 0 ? $"{Format.Miles(mi.Value)} mi" : Format.Duration(sec ?? 0);
    }

    public static (decimal? Weight, int? Reps, int? Seconds, decimal? Miles) DefaultsFor(Exercise ex) => ex.Tracking switch
    {
        TrackingType.Time => (null, null, 30, null),
        TrackingType.WeightTime => (Seeder.DefaultWeight(ex), null, 30, null),
        TrackingType.Reps => (null, 8, null, null),
        TrackingType.Distance => (null, null, null, 1m),
        _ => (Seeder.DefaultWeight(ex), 10, null, null),
    };

    /// <summary>
    /// Sets how long a session has run [LOG-09]: one in progress gets an earlier or later start, so its clock reads that and
    /// counts on; a finished one gets a new end.
    /// </summary>
    public async Task SetDurationAsync(int sessionId, int seconds)
    {
        if (seconds is < 1 or > 24 * 3600) throw new ArgumentException("Enter a time between 0:01 and 24:00:00.");
        await using var db = await dbf.CreateDbContextAsync();
        var s = await db.Sessions.FirstAsync(x => x.Id == sessionId);
        if (s.Status == SessionStatus.InProgress) s.StartedAt = Now.AddSeconds(-seconds);
        else s.FinishedAt = s.StartedAt.AddSeconds(seconds);
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SessionChanged, sessionId));
    }

    /// <summary>Discards an in-progress session entirely.</summary>
    public async Task DiscardAsync(int sessionId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var s = await db.Sessions.FirstAsync(x => x.Id == sessionId);
        db.Sessions.Remove(s);
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.WorkoutDiscarded, sessionId));
    }

    /// <summary>Finishes the session, applies progression and advances the program [PROG-01, PROG-06].</summary>
    public async Task FinishAsync(int sessionId)
    {
        await _progressGate.WaitAsync();
        try { await FinishCoreAsync(sessionId); }
        finally { _progressGate.Release(); }
    }

    private async Task FinishCoreAsync(int sessionId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var session = await db.Sessions
            .Include(s => s.Exercises).ThenInclude(e => e.Sets)
            .Include(s => s.Exercises).ThenInclude(e => e.Exercise)
            .AsSplitQuery()
            .FirstAsync(s => s.Id == sessionId);
        if (session.Status != SessionStatus.InProgress) return;

        session.Status = SessionStatus.Completed;
        session.FinishedAt = Now;
        session.RestEndsAt = null;

        if (session.ProgramId is { } pid)
        {
            var loading = settings.Loading;
            foreach (var se in session.Exercises.Where(e => e.DayExerciseId != null).OrderBy(e => e.Order))
            {
                var lift = await db.DayExercises.Include(d => d.Exercise).FirstOrDefaultAsync(d => d.Id == se.DayExerciseId);
                if (lift is null) continue;
                var track = await TrackFor(db, pid, lift);
                var before = track.ToState();
                var performed = se.Skipped ? [] : se.Sets.OrderBy(s => s.Index).Select(s => s.ToPerformed()).ToList();
                // How it felt can hold progress or count as a miss [PROG-10]
                var effect = se.Feel is { } feel ? settings.FeelEffect(feel) : FeelEffect.Progress;
                var result = ProgressionEngine.Evaluate(lift.ToPrescription(), before, performed, loading, se.Feel, effect);
                track.Apply(result.Next);
                se.Outcome = result.Outcome;
                se.OutcomeReason = result.Reason;
                se.StateBeforeJson = Serialize(before);
                se.StateAfterJson = Serialize(result.Next);
            }

            if (pid == settings.ActiveProgramId && session.WorkoutDayId is { } dayId)
            {
                var days = await db.Days.Where(d => d.ProgramId == pid).OrderBy(d => d.Order).Select(d => d.Id).ToListAsync();
                var idx = days.IndexOf(dayId);
                await db.SaveChangesAsync();
                await settings.SetAsync(SettingsService.Keys.ActiveNextDay, (idx + 1) % Math.Max(1, days.Count));
            }
        }
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.WorkoutFinished, sessionId, session.Name));
    }

    /// <summary>Overrides the next target from the summary screen [PROG-06].</summary>
    public async Task OverrideNextAsync(int sessionExerciseId, decimal? weight, int? reps, int? seconds, decimal? miles = null)
    {
        await _progressGate.WaitAsync();
        try { await OverrideNextCoreAsync(sessionExerciseId, weight, reps, seconds, miles); }
        finally { _progressGate.Release(); }
    }

    private async Task OverrideNextCoreAsync(int sessionExerciseId, decimal? weight, int? reps, int? seconds, decimal? miles)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var se = await db.SessionExercises.Include(x => x.Session).FirstAsync(x => x.Id == sessionExerciseId);
        if (se.Session.ProgramId is not { } pid || se.DayExerciseId is null) return;
        var lift = await db.DayExercises.Include(d => d.Exercise).FirstAsync(d => d.Id == se.DayExerciseId);
        var track = await TrackFor(db, pid, lift);
        var s = track.ToState();
        s = se.Rule == RuleType.Wave
            ? s with { TrainingMaxLb = weight ?? s.TrainingMaxLb }
            : s with { WeightLb = weight ?? s.WeightLb, Reps = reps ?? s.Reps, Seconds = seconds ?? s.Seconds, DistanceMi = miles ?? s.DistanceMi };
        track.Apply(s);
        se.StateAfterJson = Serialize(s);
        se.OutcomeReason = "Adjusted by you";
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SessionChanged, se.SessionId));
    }

    /// <summary>
    /// Sets where a program lift starts or now stands: weight (training max on the wave), reps, seconds.
    /// Any program, built-in included; progression carries on from here [PROG-09].
    /// </summary>
    public async Task SetTargetAsync(int dayExerciseId, decimal? weight, int? reps, int? seconds, decimal? miles = null)
    {
        await _progressGate.WaitAsync();
        try
        {
            await using var db = await dbf.CreateDbContextAsync();
            var lift = await db.DayExercises.Include(d => d.Exercise).Include(d => d.WorkoutDay).FirstAsync(d => d.Id == dayExerciseId);
            var track = await TrackFor(db, lift.WorkoutDay.ProgramId, lift);
            var s = track.ToState() with { ConsecutiveMisses = 0 };
            if (weight is { } w) s = lift.Rule == RuleType.Wave ? s with { TrainingMaxLb = Math.Max(0, w) } : s with { WeightLb = Math.Max(0, w) };
            if (reps is { } r) s = s with { Reps = Math.Clamp(r, 1, 500) };
            if (seconds is { } sec) s = s with { Seconds = Math.Clamp(sec, 1, 36000) };
            if (miles is { } mi) s = s with { DistanceMi = Math.Clamp(Math.Round(mi, 2), 0, 500) };
            track.Apply(s);
            await db.SaveChangesAsync();
        }
        finally { _progressGate.Release(); }
        events.Raise(new(AppEventKind.ProgramsChanged));
    }

    /// <summary>Deletes a finished session; rolls back its progression if nothing has changed it since.</summary>
    public async Task DeleteSessionAsync(int sessionId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var session = await db.Sessions.Include(s => s.Exercises).FirstAsync(s => s.Id == sessionId);
        if (session.ProgramId is { } pid)
        {
            foreach (var se in session.Exercises.Where(e => e.StateBeforeJson != null))
            {
                var track = await db.LiftTracks.FirstOrDefaultAsync(t => t.ProgramId == pid && t.ExerciseId == se.ExerciseId && t.Track == se.Track);
                if (track is null) continue;
                if (Deserialize(se.StateAfterJson) == track.ToState() && Deserialize(se.StateBeforeJson) is { } before)
                    track.Apply(before);
            }
        }
        db.Sessions.Remove(session);
        await db.SaveChangesAsync();
        events.Raise(new(AppEventKind.SessionChanged, sessionId));
    }
}
