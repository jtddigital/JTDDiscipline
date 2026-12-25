namespace Discipline.Core;

/// <summary>How a set is measured [EX-03].</summary>
public enum TrackingType
{
    /// <summary>Load × repetitions (squat).</summary>
    WeightReps,
    /// <summary>Repetitions, with optional added weight (push-up, pull-up).</summary>
    Reps,
    /// <summary>Seconds held or worked (plank).</summary>
    Time,
    /// <summary>Load carried or held for seconds (farmer's carry).</summary>
    WeightTime,
    /// <summary>Distance in miles and time: runs and walks [CAR-01]. The target is a distance or a time.</summary>
    Distance,
}

public enum Equipment { Barbell, Dumbbell, Machine, Cable, Bodyweight, Kettlebell, Band, Landmine, Other }

public enum Muscle { Chest, Back, Shoulders, Biceps, Triceps, Forearms, Quads, Hamstrings, Glutes, Calves, Core, FullBody, Cardio }

/// <summary>
/// How a lift moves on. Linear adds weight (bodyweight lifts: reps); LinearReps adds reps at the same weight;
/// Time adds seconds [PROG-02, PROG-08]. On a run, Linear adds distance and Time adds time [CAR-02]. Stored by name, so new rules go at the end.
/// </summary>
public enum RuleType { None, Linear, DoubleProgression, Time, Wave, Tiered, LinearReps }

public enum SetKind { Warmup, Working, Amrap }

/// <summary>What the engine decided for the next session.</summary>
public enum Outcome
{
    /// <summary>Nothing changed (skipped, or rule is manual).</summary>
    None,
    Increase,
    RepUp,
    TimeUp,
    /// <summary>Kept the same target (e.g. lighter than planned, or tier-3 not yet earned).</summary>
    Hold,
    /// <summary>Missed: same target again.</summary>
    Retry,
    Deload,
    /// <summary>Tiered: same weight, next (lower-rep) scheme.</summary>
    StageDown,
    /// <summary>Wave: moved to next week of the cycle.</summary>
    CycleAdvance,
    /// <summary>Time rule reached its cap.</summary>
    AtCap,
}

public static class EnumText
{
    public static string Label(this Equipment e) => e switch
    {
        Equipment.Bodyweight => "Bodyweight",
        _ => e.ToString(),
    };

    public static string Label(this Muscle m) => m switch
    {
        Muscle.FullBody => "Full body",
        _ => m.ToString(),
    };

    public static string Label(this RuleType r) => r switch
    {
        RuleType.None => "Manual",
        RuleType.Linear => "Linear",
        RuleType.DoubleProgression => "Double progression",
        RuleType.Time => "Time",
        RuleType.Wave => "Percentage wave",
        RuleType.Tiered => "Tiered",
        _ => r.ToString(),
    };
}

/// <summary>How an exercise felt in a workout [LOG-10].</summary>
public enum Feel { Easy, Great, Good, Okay, Grind, Off, BadForm, Pain }

/// <summary>What a rating does to progression [PROG-10]: progress as earned, hold the target, or count as a miss.</summary>
public enum FeelEffect { Progress, Hold, Miss }
