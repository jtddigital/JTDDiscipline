using Discipline.Core;

namespace Discipline.Web.Data;

public class Exercise
{
    public int Id { get; set; }
    /// <summary>Stable seed key (slug). Custom exercises get "custom-{guid}".</summary>
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public Muscle PrimaryMuscle { get; set; }
    /// <summary>Comma-separated <see cref="Muscle"/> names.</summary>
    public string SecondaryMuscles { get; set; } = "";
    public Equipment Equipment { get; set; }
    public TrackingType Tracking { get; set; }
    public decimal DefaultIncrement { get; set; } = 5;
    public bool Unilateral { get; set; }
    /// <summary>Accessories needed besides <see cref="Equipment"/> [EQ-06].</summary>
    public Gear Needs { get; set; }
    public bool IsCustom { get; set; }
    public bool IsHidden { get; set; }
    public string? Notes { get; set; }

    public IEnumerable<Muscle> Secondary => SecondaryMuscles
        .Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(s => Enum.TryParse<Muscle>(s, out var m) ? m : (Muscle?)null)
        .Where(m => m is not null).Select(m => m!.Value);

    public string Subtitle => string.Join(" · ", new[] { Equipment.Label(), PrimaryMuscle.Label() }
        .Concat(Secondary.Take(1).Select(m => m.Label())));
}

/// <summary>How a program's workouts fall on the week [WD-07].</summary>
public enum ScheduleMode
{
    /// <summary>Workouts go in order on the training days; a missed one waits.</summary>
    Rotation,
    /// <summary>A set workout on each weekday.</summary>
    Fixed,
}

public class WorkoutProgram
{
    public int Id { get; set; }
    /// <summary>Seed key for built-ins; null for custom programs.</summary>
    public string? Key { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "General";
    public string Level { get; set; } = "All levels";
    public int DaysPerWeek { get; set; } = 3;
    public int? Weeks { get; set; }
    public int Minutes { get; set; } = 45;
    /// <summary>
    /// Comma-separated day labels Mon..Sun, seven a week of the cycle, "-" for rest. In <see cref="ScheduleMode.Rotation"/> it is the
    /// source of the training days; in <see cref="ScheduleMode.Fixed"/> it mirrors <see cref="FixedDays"/>.
    /// Kept in step by <c>ProgramSchedule.Sync</c> [WD-07].
    /// </summary>
    public string Schedule { get; set; } = "";
    public ScheduleMode ScheduleMode { get; set; }
    /// <summary>Comma-separated <see cref="WorkoutDay"/> ids Mon..Sun, seven a week of the cycle, "-" for rest (Fixed days mode) [WD-07].</summary>
    public string FixedDays { get; set; } = "";
    /// <summary>Weeks in the schedule cycle: 1 or 2 [WD-09].</summary>
    public int ScheduleWeeks { get; set; } = 1;
    /// <summary>The Monday of a Week 1, which sets where a 2-week cycle stands [WD-09].</summary>
    public DateOnly? ScheduleAnchor { get; set; }
    public string ProgressionSummary { get; set; } = "";
    public bool IsBuiltIn { get; set; }
    public int Order { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<WorkoutDay> Days { get; set; } = [];
}

public class WorkoutDay
{
    public int Id { get; set; }
    public int ProgramId { get; set; }
    public WorkoutProgram Program { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Short { get; set; } = "";
    public int Order { get; set; }
    public List<DayExercise> Exercises { get; set; } = [];
}

public class DayExercise
{
    public int Id { get; set; }
    public int WorkoutDayId { get; set; }
    public WorkoutDay WorkoutDay { get; set; } = null!;
    public int ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;
    public int Order { get; set; }
    public int Sets { get; set; } = 3;
    public int RepsMin { get; set; } = 5;
    public int RepsMax { get; set; } = 5;
    public int Seconds { get; set; } = 30;
    public decimal StartWeightLb { get; set; }
    public decimal? TrainingMaxLb { get; set; }
    public int RestSeconds { get; set; } = 90;
    public RuleType Rule { get; set; } = RuleType.Linear;
    public decimal IncrementLb { get; set; } = 5;
    public int RepIncrement { get; set; } = 1;
    public int SecondsIncrement { get; set; } = 5;
    public int? MaxSeconds { get; set; }
    /// <summary>Reps-adding rules stop here [PROG-08]; null for no cap.</summary>
    public int? MaxReps { get; set; }
    /// <summary>Runs: distance target in miles; 0 makes the target a time [CAR-02].</summary>
    public decimal DistanceMi { get; set; }
    public decimal DistanceIncrementMi { get; set; } = 0.25m;
    public decimal? MaxDistanceMi { get; set; }
    public int MissesBeforeDeload { get; set; } = 3;
    public int DeloadPercent { get; set; } = 10;
    public int Tier { get; set; } = 1;
    public bool AutoWarmup { get; set; }
    /// <summary>Lifts in the same program with the same exercise and track share progression.</summary>
    public string Track { get; set; } = "";

    public LiftPrescription ToPrescription() => new()
    {
        Tracking = Exercise.Tracking,
        Equipment = Exercise.Equipment,
        Rule = Rule,
        Sets = Sets,
        RepsMin = RepsMin,
        RepsMax = Math.Max(RepsMin, RepsMax),
        Seconds = Seconds,
        IncrementLb = IncrementLb,
        RepIncrement = RepIncrement,
        SecondsIncrement = SecondsIncrement,
        MaxSeconds = MaxSeconds,
        MaxReps = MaxReps,
        DistanceMi = DistanceMi,
        DistanceIncrementMi = DistanceIncrementMi,
        MaxDistanceMi = MaxDistanceMi,
        MissesBeforeDeload = MissesBeforeDeload,
        DeloadPercent = DeloadPercent,
        Tier = Tier,
        AutoWarmup = AutoWarmup,
    };
}

/// <summary>Current progression state for one lift track in one program [PROG-01].</summary>
public class LiftTrack
{
    public int Id { get; set; }
    public int ProgramId { get; set; }
    public int ExerciseId { get; set; }
    public string Track { get; set; } = "";
    public decimal WeightLb { get; set; }
    public int Reps { get; set; }
    public int Seconds { get; set; }
    public decimal DistanceMi { get; set; }
    public decimal TrainingMaxLb { get; set; }
    public int ConsecutiveMisses { get; set; }
    public int CycleWeek { get; set; } = 1;
    public int TierStage { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public LiftState ToState() => new()
    {
        WeightLb = WeightLb, Reps = Reps, Seconds = Seconds, DistanceMi = DistanceMi, TrainingMaxLb = TrainingMaxLb,
        ConsecutiveMisses = ConsecutiveMisses, CycleWeek = CycleWeek, TierStage = TierStage,
    };

    public void Apply(LiftState s)
    {
        WeightLb = s.WeightLb; Reps = s.Reps; Seconds = s.Seconds; DistanceMi = s.DistanceMi; TrainingMaxLb = s.TrainingMaxLb;
        ConsecutiveMisses = s.ConsecutiveMisses; CycleWeek = s.CycleWeek; TierStage = s.TierStage;
        UpdatedAt = DateTime.UtcNow;
    }
}

public enum SessionStatus { InProgress, Completed, Discarded }

public class Session
{
    public int Id { get; set; }
    public int? ProgramId { get; set; }
    public int? WorkoutDayId { get; set; }
    public string Name { get; set; } = "";
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public SessionStatus Status { get; set; } = SessionStatus.InProgress;
    public string? Notes { get; set; }
    /// <summary>Persisted so the rest timer survives reloads [LOG-05].</summary>
    public DateTime? RestEndsAt { get; set; }
    public int? RestTotalSeconds { get; set; }
    public List<SessionExercise> Exercises { get; set; } = [];

    public TimeSpan Duration => (FinishedAt ?? DateTime.UtcNow) - StartedAt;
}

public class SessionExercise
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public Session Session { get; set; } = null!;
    public int ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;
    public int Order { get; set; }
    public int? DayExerciseId { get; set; }
    public string Track { get; set; } = "";
    public RuleType Rule { get; set; } = RuleType.None;
    public int RestSeconds { get; set; } = 90;
    public bool Skipped { get; set; }
    public string? Notes { get; set; }
    /// <summary>How it felt [LOG-10]; it can hold progress or count as a miss [PROG-10].</summary>
    public Feel? Feel { get; set; }
    /// <summary>Progression decided at finish [PROG-06].</summary>
    public Outcome? Outcome { get; set; }
    public string? OutcomeReason { get; set; }
    public string? StateBeforeJson { get; set; }
    public string? StateAfterJson { get; set; }
    public List<SessionSet> Sets { get; set; } = [];
}

public class SessionSet
{
    public int Id { get; set; }
    public int SessionExerciseId { get; set; }
    public SessionExercise SessionExercise { get; set; } = null!;
    public int Index { get; set; }
    public SetKind Kind { get; set; }
    public decimal? TargetWeightLb { get; set; }
    public int? TargetReps { get; set; }
    public int? TargetRepsMax { get; set; }
    public int? TargetSeconds { get; set; }
    public decimal? ActualWeightLb { get; set; }
    public int? ActualReps { get; set; }
    public int? ActualSeconds { get; set; }
    /// <summary>Runs and walks, in miles [CAR-01].</summary>
    public decimal? TargetDistanceMi { get; set; }
    public decimal? ActualDistanceMi { get; set; }
    public DateTime? CompletedAt { get; set; }

    public bool Completed => CompletedAt is not null;

    public PerformedSet ToPerformed() => new(Kind, TargetWeightLb, TargetReps, TargetSeconds,
        ActualWeightLb, ActualReps, ActualSeconds, Completed, TargetDistanceMi, ActualDistanceMi);

    /// <summary>Miles covered, for completed sets.</summary>
    public decimal Miles => Completed ? ActualDistanceMi ?? 0 : 0;

    /// <summary>Volume in lb (weight × reps) for completed sets.</summary>
    public decimal Volume => Completed && ActualWeightLb is { } w && ActualReps is { } r ? w * r : 0;
}

public class AppSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>A target on one exercise [GOAL-01].</summary>
public class Goal
{
    public int Id { get; set; }
    public int ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;
    public GoalKind Kind { get; set; }
    public decimal? WeightLb { get; set; }
    public int? Reps { get; set; }
    public int? Sets { get; set; }
    public int? Seconds { get; set; }
    public decimal? DistanceMi { get; set; }
    /// <summary>Optional date to reach it by.</summary>
    public DateOnly? TargetDate { get; set; }
    /// <summary>Best so far when the goal was set, the start of its progress bar.</summary>
    public decimal StartValue { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public GoalTarget Target => new(Kind, WeightLb, Reps, Sets, Seconds, DistanceMi);
}

/// <summary>One body weight reading [BW-01, BW-02].</summary>
public class BodyWeight
{
    public const string Manual = "manual";
    /// <summary>Read from the Home Assistant sensor.</summary>
    public const string Sensor = "ha";

    public int Id { get; set; }
    public DateTime AtUtc { get; set; } = DateTime.UtcNow;
    public decimal WeightLb { get; set; }
    public string Source { get; set; } = Manual;
    /// <summary>A deleted sensor reading is kept hidden, so the next sync doesn't bring it back.</summary>
    public bool Hidden { get; set; }
}

/// <summary>Something eaten [NUT-01]: kcal and macros are per serving, and it counts them times the servings [NUT-08].</summary>
public class FoodEntry
{
    public int Id { get; set; }
    public DateTime AtUtc { get; set; } = DateTime.UtcNow;
    public string Name { get; set; } = "";
    public int Kcal { get; set; }
    public decimal? ProteinG { get; set; }
    public decimal? CarbsG { get; set; }
    public decimal? FatG { get; set; }
    public decimal Servings { get; set; } = 1;
    /// <summary>The saved food or recipe it was logged from, for "last used" [NUT-11, NUT-12, NUT-14]; its values are its own.</summary>
    public int? SavedFoodId { get; set; }
    public int? RecipeId { get; set; }
}

/// <summary>A food in My foods [NUT-11]: kcal and macros per serving, and labels [NUT-13].</summary>
public class SavedFood
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>What one serving is, such as "1 cup"; optional.</summary>
    public string Serving { get; set; } = "";
    public int Kcal { get; set; }
    public decimal? ProteinG { get; set; }
    public decimal? CarbsG { get; set; }
    public decimal? FatG { get; set; }
    /// <summary>Comma-separated labels [NUT-13].</summary>
    public string Labels { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>A recipe [NUT-12]: saved foods, each with servings, making <see cref="Yield"/> servings.</summary>
public class Recipe
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Labels { get; set; } = "";
    public decimal Yield { get; set; } = 1;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public List<RecipeItem> Items { get; set; } = [];
}

public class RecipeItem
{
    public int Id { get; set; }
    public int RecipeId { get; set; }
    public Recipe? Recipe { get; set; }
    public int SavedFoodId { get; set; }
    public SavedFood? Food { get; set; }
    public decimal Servings { get; set; } = 1;
    public int Order { get; set; }
}
