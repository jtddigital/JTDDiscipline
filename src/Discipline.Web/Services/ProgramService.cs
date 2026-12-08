using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

/// <summary>Programs, the builder and the exercise library [WD-01..04, PRG-01..03, EX-04, EX-05].</summary>
public sealed class ProgramService(IDbContextFactory<AppDb> dbf, SettingsService settings, AppEvents events, TimeProvider clock)
{
    private void Changed() => events.Raise(new(AppEventKind.ProgramsChanged));

    public async Task<List<WorkoutProgram>> ListAsync()
    {
        await using var db = await dbf.CreateDbContextAsync();
        return await db.Programs.AsNoTracking()
            .Include(p => p.Days.OrderBy(d => d.Order)).ThenInclude(d => d.Exercises.OrderBy(e => e.Order)).ThenInclude(e => e.Exercise)
            .AsSplitQuery()
            .OrderBy(p => p.IsBuiltIn).ThenBy(p => p.Order).ThenBy(p => p.Name)
            .ToListAsync();
    }

    public async Task<WorkoutProgram?> GetAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        return await WorkoutService.LoadProgram(db, id);
    }

    /// <summary>Current progression state per lift track, for showing "next" targets in the program view.</summary>
    public async Task<Dictionary<(int ExerciseId, string Track), LiftTrack>> TracksAsync(int programId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        return await db.LiftTracks.AsNoTracking().Where(t => t.ProgramId == programId)
            .ToDictionaryAsync(t => (t.ExerciseId, t.Track));
    }

    /// <summary>Makes a program active; Today shows its first day (or where you left off) [PRG-01].</summary>
    public async Task ActivateAsync(int id, bool restart = false)
    {
        var resume = !restart && settings.ActiveProgramId == id;
        await settings.SetAsync(SettingsService.Keys.ActiveProgram, id);
        if (!resume)
        {
            await settings.SetAsync(SettingsService.Keys.ActiveNextDay, 0);
            await settings.SetAsync(SettingsService.Keys.ActiveSince, clock.GetUtcNow().UtcDateTime.ToString("O"));
        }
        if (restart)
        {
            await using var db = await dbf.CreateDbContextAsync();
            await db.LiftTracks.Where(t => t.ProgramId == id).ExecuteDeleteAsync();
        }
        Changed();
    }

    public async Task SetNextDayAsync(int index) => await settings.SetAsync(SettingsService.Keys.ActiveNextDay, index);

    // ───────────────────────── Week schedule (any program, built-ins too) [WD-07] ─────────────────────────

    /// <summary>Applies a schedule change. Built-ins allow it: which days you train is yours, not the program's.</summary>
    public async Task EditScheduleAsync(int programId, Action<WorkoutProgram> edit)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var p = await db.Programs.Include(x => x.Days.OrderBy(d => d.Order)).FirstAsync(x => x.Id == programId);
        edit(p);
        await db.SaveChangesAsync();
        Changed();
    }

    public Task SetScheduleModeAsync(int programId, ScheduleMode mode) => EditScheduleAsync(programId, p => ProgramSchedule.SetMode(p, mode));
    /// <summary>Rotation: toggles a day of the cycle (0–6 Week 1, 7–13 Week 2).</summary>
    public Task ToggleTrainingDayAsync(int programId, int slot) => EditScheduleAsync(programId, p => ProgramSchedule.Toggle(p, slot));
    /// <summary>Fixed days: sets the workout for a day of the cycle (0–6 Week 1, 7–13 Week 2).</summary>
    public Task SetFixedDayAsync(int programId, int slot, int? dayId) => EditScheduleAsync(programId, p => ProgramSchedule.Assign(p, slot, dayId));
    /// <summary>A 1- or 2-week cycle; going to 2 weeks makes this week Week 1 [WD-09].</summary>
    public Task SetScheduleWeeksAsync(int programId, int weeks) => EditScheduleAsync(programId, p => ProgramSchedule.SetWeeks(p, weeks, Today));
    /// <summary>Says which week of the cycle this week is (0 or 1) [WD-09].</summary>
    public Task SetCurrentWeekAsync(int programId, int week) => EditScheduleAsync(programId, p => ProgramSchedule.SetCurrentWeek(p, week, Today));

    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, clock.LocalTimeZone));

    /// <summary>Re-derives the week labels after the program's workouts change.</summary>
    private static async Task SyncScheduleAsync(AppDb db, int programId)
    {
        var p = await db.Programs.Include(x => x.Days.OrderBy(d => d.Order)).FirstAsync(x => x.Id == programId);
        ProgramSchedule.Sync(p);
        await db.SaveChangesAsync();
    }

    /// <summary>Copies a program (built-in or custom) into an editable custom program [PRG-03].</summary>
    public async Task<int> CopyAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var src = await WorkoutService.LoadProgram(db, id) ?? throw new KeyNotFoundException();
        // Each lift starts where it stands in the original, so weights you set or earned carry over [PROG-09].
        var tracks = await db.LiftTracks.AsNoTracking().Where(t => t.ProgramId == id).ToDictionaryAsync(t => (t.ExerciseId, t.Track));
        DayExercise CloneAt(DayExercise e)
        {
            var c = Clone(e);
            if (!tracks.TryGetValue((e.ExerciseId, e.Track), out var t)) return c;
            if (e.Rule == RuleType.Wave) c.TrainingMaxLb = t.TrainingMaxLb;
            else c.StartWeightLb = t.WeightLb;
            c.Seconds = t.Seconds > 0 ? t.Seconds : c.Seconds;
            if (e.Rule is RuleType.LinearReps || (e.Exercise.Tracking == TrackingType.Reps && e.Rule == RuleType.Linear))
                c.RepsMin = c.RepsMax = Math.Max(1, t.Reps);
            return c;
        }
        var copy = new WorkoutProgram
        {
            Name = src.Name + " (copy)",
            Description = src.Description,
            Category = src.Category,
            Level = src.Level,
            DaysPerWeek = src.DaysPerWeek,
            Weeks = src.Weeks,
            Minutes = src.Minutes,
            Schedule = src.Schedule,
            ScheduleMode = src.ScheduleMode,
            ScheduleWeeks = src.ScheduleWeeks,
            ScheduleAnchor = src.ScheduleAnchor,
            ProgressionSummary = src.ProgressionSummary,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            Days = src.Days.Select(d => new WorkoutDay
            {
                Name = d.Name,
                Short = d.Short,
                Order = d.Order,
                Exercises = d.Exercises.Select(CloneAt).ToList(),
            }).ToList(),
        };
        db.Programs.Add(copy);
        await db.SaveChangesAsync();
        // Fixed days point at workouts by id: point them at the copies [WD-07].
        var map = src.Days.Zip(copy.Days).ToDictionary(x => x.First.Id, x => x.Second.Id);
        copy.FixedDays = string.Join(',', ProgramSchedule.Fixed(src).Select(d => d is not null ? map[d.Id].ToString() : "-"));
        ProgramSchedule.Sync(copy);
        await db.SaveChangesAsync();
        Changed();
        return copy.Id;
    }

    private static DayExercise Clone(DayExercise e) => new()
    {
        ExerciseId = e.ExerciseId,
        Order = e.Order,
        Sets = e.Sets,
        RepsMin = e.RepsMin,
        RepsMax = e.RepsMax,
        Seconds = e.Seconds,
        StartWeightLb = e.StartWeightLb,
        TrainingMaxLb = e.TrainingMaxLb,
        RestSeconds = e.RestSeconds,
        Rule = e.Rule,
        IncrementLb = e.IncrementLb,
        RepIncrement = e.RepIncrement,
        SecondsIncrement = e.SecondsIncrement,
        MaxSeconds = e.MaxSeconds,
        MaxReps = e.MaxReps,
        MissesBeforeDeload = e.MissesBeforeDeload,
        DeloadPercent = e.DeloadPercent,
        Tier = e.Tier,
        AutoWarmup = e.AutoWarmup,
        Track = e.Track,
    };

    public async Task<int> CreateAsync()
    {
        await using var db = await dbf.CreateDbContextAsync();
        var p = new WorkoutProgram
        {
            Name = "My program",
            Description = "",
            Category = "Custom",
            DaysPerWeek = 3,
            Minutes = 45,
            Schedule = "A,-,B,-,A,-,-",
            ProgressionSummary = "Custom",
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            Days = [new WorkoutDay { Name = "Day A", Short = "A", Order = 0 }],
        };
        ProgramSchedule.Sync(p);
        db.Programs.Add(p);
        await db.SaveChangesAsync();
        Changed();
        return p.Id;
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var p = await db.Programs.FirstAsync(x => x.Id == id);
        if (p.IsBuiltIn) throw new InvalidOperationException("Built-in programs cannot be deleted.");
        // Sessions keep their history; just detach them.
        await db.Sessions.Where(s => s.ProgramId == id).ExecuteUpdateAsync(u => u.SetProperty(s => s.ProgramId, (int?)null).SetProperty(s => s.WorkoutDayId, (int?)null));
        await db.SessionExercises.Where(se => se.Session.ProgramId == null && se.DayExerciseId != null &&
                                              db.DayExercises.Any(d => d.Id == se.DayExerciseId && d.WorkoutDay.ProgramId == id))
            .ExecuteUpdateAsync(u => u.SetProperty(se => se.DayExerciseId, (int?)null));
        await db.LiftTracks.Where(t => t.ProgramId == id).ExecuteDeleteAsync();
        db.Programs.Remove(p);
        await db.SaveChangesAsync();
        if (settings.ActiveProgramId == id) await settings.SetAsync(SettingsService.Keys.ActiveProgram, (string?)null);
        Changed();
    }

    // ───────────────────────── Builder (custom programs only) ─────────────────────────

    private static async Task<WorkoutProgram> Editable(AppDb db, int programId)
    {
        var p = await db.Programs.FirstAsync(x => x.Id == programId);
        if (p.IsBuiltIn) throw new InvalidOperationException("Copy a built-in program to edit it.");
        return p;
    }

    public async Task UpdateProgramAsync(int id, Action<WorkoutProgram> edit)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var p = await Editable(db, id);
        edit(p);
        await db.SaveChangesAsync();
        Changed();
    }

    public async Task<int> AddDayAsync(int programId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        await Editable(db, programId);
        var count = await db.Days.CountAsync(d => d.ProgramId == programId);
        var letter = ((char)('A' + count % 26)).ToString();
        var day = new WorkoutDay { ProgramId = programId, Name = $"Day {letter}", Short = letter, Order = count };
        db.Days.Add(day);
        await db.SaveChangesAsync();
        await SyncScheduleAsync(db, programId);
        Changed();
        return day.Id;
    }

    public async Task UpdateDayAsync(int dayId, string name, string shortName)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var d = await db.Days.FirstAsync(x => x.Id == dayId);
        await Editable(db, d.ProgramId);
        d.Name = string.IsNullOrWhiteSpace(name) ? d.Name : name.Trim();
        d.Short = string.IsNullOrWhiteSpace(shortName) ? d.Short : shortName.Trim()[..Math.Min(3, shortName.Trim().Length)];
        await db.SaveChangesAsync();
        await SyncScheduleAsync(db, d.ProgramId);
        Changed();
    }

    public async Task RemoveDayAsync(int dayId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var d = await db.Days.Include(x => x.Exercises).FirstAsync(x => x.Id == dayId);
        await Editable(db, d.ProgramId);
        await DetachSessions(db, d.Exercises.Select(e => e.Id));
        await db.Sessions.Where(s => s.WorkoutDayId == dayId).ExecuteUpdateAsync(u => u.SetProperty(s => s.WorkoutDayId, (int?)null));
        db.Days.Remove(d);
        await db.SaveChangesAsync();
        var rest = await db.Days.Where(x => x.ProgramId == d.ProgramId).OrderBy(x => x.Order).ToListAsync();
        for (var i = 0; i < rest.Count; i++) rest[i].Order = i;
        await db.SaveChangesAsync();
        await SyncScheduleAsync(db, d.ProgramId); // frees the weekdays it had in Fixed days mode
        if (settings.ActiveProgramId == d.ProgramId && settings.ActiveNextDay >= rest.Count)
            await settings.SetAsync(SettingsService.Keys.ActiveNextDay, 0);
        Changed();
    }

    private static Task DetachSessions(AppDb db, IEnumerable<int> dayExerciseIds)
    {
        var ids = dayExerciseIds.ToList();
        return db.SessionExercises.Where(se => se.DayExerciseId != null && ids.Contains(se.DayExerciseId.Value))
            .ExecuteUpdateAsync(u => u.SetProperty(se => se.DayExerciseId, (int?)null));
    }

    public async Task MoveDayAsync(int dayId, int delta)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var d = await db.Days.FirstAsync(x => x.Id == dayId);
        await Editable(db, d.ProgramId);
        var all = await db.Days.Where(x => x.ProgramId == d.ProgramId).OrderBy(x => x.Order).ToListAsync();
        Move(all, all.FindIndex(x => x.Id == dayId), delta, (x, i) => x.Order = i);
        await db.SaveChangesAsync();
        await SyncScheduleAsync(db, d.ProgramId);
        Changed();
    }

    /// <summary>Adds an exercise to a day with sensible defaults for its tracking type [WD-01, WD-02].</summary>
    public async Task<int> AddLiftAsync(int dayId, int exerciseId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var d = await db.Days.FirstAsync(x => x.Id == dayId);
        await Editable(db, d.ProgramId);
        var ex = await db.Exercises.FirstAsync(e => e.Id == exerciseId);
        var order = await db.DayExercises.Where(x => x.WorkoutDayId == dayId).Select(x => (int?)x.Order).MaxAsync() ?? -1;
        var reps = ex.Tracking is TrackingType.WeightReps ? (ex.Equipment == Equipment.Barbell ? "5" : "8-12") : ex.Tracking == TrackingType.Reps ? "8-12" : null;
        var lift = Seeder.Lift(new Seeder.LiftSeed(ex.Key, Sets: ex.Tracking == TrackingType.Distance ? 1 : 3, Reps: reps), order + 1, ex);
        lift.Exercise = null!;
        lift.ExerciseId = ex.Id;
        lift.WorkoutDayId = dayId;
        db.DayExercises.Add(lift);
        await db.SaveChangesAsync();
        Changed();
        return lift.Id;
    }

    public async Task UpdateLiftAsync(int liftId, Action<DayExercise> edit)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var lift = await db.DayExercises.Include(x => x.WorkoutDay).Include(x => x.Exercise).FirstAsync(x => x.Id == liftId);
        await Editable(db, lift.WorkoutDay.ProgramId);
        var before = (lift.StartWeightLb, lift.TrainingMaxLb, lift.Seconds, lift.RepsMin, lift.Rule, lift.DistanceMi);
        edit(lift);
        lift.RepsMax = Math.Max(lift.RepsMin, lift.RepsMax);
        lift.Sets = Math.Clamp(lift.Sets, 1, 20);
        var track = await db.LiftTracks.FirstOrDefaultAsync(t => t.ProgramId == lift.WorkoutDay.ProgramId && t.ExerciseId == lift.ExerciseId && t.Track == lift.Track);
        if (track is not null)
        {
            var trained = await db.SessionExercises.AnyAsync(se => se.Session.ProgramId == lift.WorkoutDay.ProgramId && se.ExerciseId == lift.ExerciseId && se.Outcome != null);
            if (!trained)
            {
                // Not started yet: the lift starts from what's written.
                db.LiftTracks.Remove(track);
            }
            else
            {
                // Already trained: a changed start moves where the lift is now [PROG-09].
                var s = track.ToState();
                if (lift.StartWeightLb != before.StartWeightLb) s = s with { WeightLb = lift.StartWeightLb, ConsecutiveMisses = 0 };
                if (lift.TrainingMaxLb != before.TrainingMaxLb && lift.TrainingMaxLb is { } tm) s = s with { TrainingMaxLb = tm, ConsecutiveMisses = 0 };
                if (lift.Seconds != before.Seconds) s = s with { Seconds = lift.Seconds, ConsecutiveMisses = 0 };
                if (lift.DistanceMi != before.DistanceMi) s = s with { DistanceMi = lift.DistanceMi, ConsecutiveMisses = 0 };
                if (lift.RepsMin != before.RepsMin || lift.Rule != before.Rule)
                    s = s with { Reps = lift.Rule == RuleType.DoubleProgression ? Math.Clamp(s.Reps, lift.RepsMin, lift.RepsMax) : lift.RepsMin };
                track.Apply(s);
            }
        }
        await db.SaveChangesAsync();
        Changed();
    }

    public async Task RemoveLiftAsync(int liftId)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var lift = await db.DayExercises.Include(x => x.WorkoutDay).FirstAsync(x => x.Id == liftId);
        await Editable(db, lift.WorkoutDay.ProgramId);
        await DetachSessions(db, [liftId]);
        db.DayExercises.Remove(lift);
        await db.SaveChangesAsync();
        Changed();
    }

    public async Task MoveLiftAsync(int liftId, int delta)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var lift = await db.DayExercises.Include(x => x.WorkoutDay).FirstAsync(x => x.Id == liftId);
        await Editable(db, lift.WorkoutDay.ProgramId);
        var all = await db.DayExercises.Where(x => x.WorkoutDayId == lift.WorkoutDayId).OrderBy(x => x.Order).ToListAsync();
        Move(all, all.FindIndex(x => x.Id == liftId), delta, (x, i) => x.Order = i);
        await db.SaveChangesAsync();
        Changed();
    }

    private static void Move<T>(List<T> items, int index, int delta, Action<T, int> setOrder)
    {
        var target = Math.Clamp(index + delta, 0, items.Count - 1);
        if (index < 0 || target == index) return;
        var item = items[index];
        items.RemoveAt(index);
        items.Insert(target, item);
        for (var i = 0; i < items.Count; i++) setOrder(items[i], i);
    }

    // ───────────────────────── Exercise library ─────────────────────────

    public async Task<List<Exercise>> ExercisesAsync(bool includeHidden = false)
    {
        await using var db = await dbf.CreateDbContextAsync();
        return await db.Exercises.AsNoTracking().Where(e => includeHidden || !e.IsHidden).OrderBy(e => e.Name).ToListAsync();
    }

    public async Task<Exercise?> ExerciseAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        return await db.Exercises.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id);
    }

    public async Task<int> SaveExerciseAsync(Exercise input)
    {
        await using var db = await dbf.CreateDbContextAsync();
        Exercise e;
        if (input.Id == 0)
        {
            e = new Exercise { Key = $"custom-{Guid.NewGuid():N}", IsCustom = true };
            db.Exercises.Add(e);
        }
        else
        {
            e = await db.Exercises.FirstAsync(x => x.Id == input.Id);
        }
        if (e.IsCustom)
        {
            e.Name = string.IsNullOrWhiteSpace(input.Name) ? "New exercise" : input.Name.Trim();
            e.PrimaryMuscle = input.PrimaryMuscle;
            e.SecondaryMuscles = input.SecondaryMuscles;
            e.Equipment = input.Equipment;
            e.Tracking = input.Tracking;
            e.DefaultIncrement = input.DefaultIncrement <= 0 ? 5 : input.DefaultIncrement;
            e.Unilateral = input.Unilateral;
        }
        e.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
        e.IsHidden = input.IsHidden;
        await db.SaveChangesAsync();
        Changed();
        return e.Id;
    }

    /// <summary>Last few sessions of an exercise, for the library detail view.</summary>
    public async Task<List<SessionExercise>> RecentForExerciseAsync(int exerciseId, int take = 8)
    {
        await using var db = await dbf.CreateDbContextAsync();
        return await db.SessionExercises.AsNoTracking()
            .Include(se => se.Session).Include(se => se.Sets.OrderBy(s => s.Index))
            .Where(se => se.ExerciseId == exerciseId && se.Session.Status == SessionStatus.Completed && se.Sets.Any(s => s.CompletedAt != null))
            .OrderByDescending(se => se.Session.StartedAt).Take(take)
            .AsSplitQuery()
            .ToListAsync();
    }
}
