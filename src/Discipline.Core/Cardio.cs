namespace Discipline.Core;

/// <summary>Which ACSM equation a run or walk uses [CAR-03].</summary>
public enum Gait { Walk, Run }

/// <summary>The calorie parameters from Settings › Cardio [CAR-04].</summary>
public sealed record CalorieSettings
{
    /// <summary>Body weight the estimate uses, in lb.</summary>
    public decimal BodyLb { get; init; } = 180;
    /// <summary>Net leaves out the resting burn (3.5 ml/kg/min); gross counts everything.</summary>
    public bool Net { get; init; }
    /// <summary>Incline used for treadmill exercises, in percent.</summary>
    public decimal TreadmillGradePct { get; init; }
    /// <summary>Average grade used for outdoor runs and walks, in percent.</summary>
    public decimal OutdoorGradePct { get; init; }
    /// <summary>Scales the result, e.g. +10 to match a watch.</summary>
    public decimal AdjustPct { get; init; }

    public static CalorieSettings Default { get; } = new();
}

/// <summary>Pace, speed and calories for runs and walks [CAR-01, CAR-03]. Pure, so it can be tested.</summary>
public static class Cardio
{
    private const decimal MetersPerMile = 1609.344m;
    private const decimal KgPerLb = 0.45359237m;
    /// <summary>Energy per litre of oxygen (ACSM).</summary>
    private const decimal KcalPerLitre = 5m;
    private const decimal RestingVo2 = 3.5m;

    /// <summary>Walks and hikes use the walking equation; anything else is a run.</summary>
    public static Gait GaitOf(string exerciseName) =>
        exerciseName.Contains("walk", StringComparison.OrdinalIgnoreCase)
        || exerciseName.Contains("hike", StringComparison.OrdinalIgnoreCase)
        || exerciseName.Contains("ruck", StringComparison.OrdinalIgnoreCase) ? Gait.Walk : Gait.Run;

    public static bool IsTreadmill(string exerciseName) =>
        exerciseName.Contains("treadmill", StringComparison.OrdinalIgnoreCase);

    /// <summary>The grade from Settings for this exercise, in percent.</summary>
    public static decimal GradeFor(string exerciseName, CalorieSettings c) =>
        IsTreadmill(exerciseName) ? c.TreadmillGradePct : c.OutdoorGradePct;

    public static decimal? Mph(decimal miles, int seconds) =>
        miles > 0 && seconds > 0 ? miles / seconds * 3600m : null;

    /// <summary>Seconds per mile, rounded to the second.</summary>
    public static int? PaceSeconds(decimal miles, int seconds) =>
        miles > 0 && seconds > 0 ? (int)Math.Round(seconds / miles, MidpointRounding.AwayFromZero) : null;

    /// <summary>"8:43 /mi", or null without both a distance and a time.</summary>
    public static string? Pace(decimal? miles, int? seconds) =>
        miles is { } m && seconds is { } s && PaceSeconds(m, s) is { } p ? $"{Format.Duration(p)} /mi" : null;

    /// <summary>
    /// Oxygen cost in ml/kg/min by the ACSM equations: walking 0.1·S + 1.8·S·G + 3.5, running 0.2·S + 0.9·S·G + 3.5,
    /// with S in m/min and G the grade as a fraction. Below 3.7 mph is always walking and above 5 mph always running;
    /// in between the gait decides.
    /// </summary>
    public static decimal Vo2(decimal mph, decimal gradePct, Gait gait)
    {
        var s = mph * MetersPerMile / 60m;
        var g = Math.Max(0, gradePct) / 100m;
        var run = mph > 5m || (mph >= 3.7m && gait == Gait.Run);
        return run ? 0.2m * s + 0.9m * s * g + RestingVo2 : 0.1m * s + 1.8m * s * g + RestingVo2;
    }

    /// <summary>Estimated kcal for a run or walk; 0 without both a distance and a time [CAR-03].</summary>
    public static int Calories(Gait gait, decimal miles, int seconds, decimal gradePct, CalorieSettings c)
    {
        if (Mph(miles, seconds) is not { } mph || c.BodyLb <= 0) return 0;
        var vo2 = Vo2(mph, gradePct, gait) - (c.Net ? RestingVo2 : 0);
        var kcal = vo2 * c.BodyLb * KgPerLb / 1000m * KcalPerLitre * (seconds / 60m) * (1 + c.AdjustPct / 100m);
        return (int)Math.Round(Math.Max(0, kcal), MidpointRounding.AwayFromZero);
    }

    public static int Calories(string exerciseName, decimal miles, int seconds, CalorieSettings c) =>
        Calories(GaitOf(exerciseName), miles, seconds, GradeFor(exerciseName, c), c);
}
