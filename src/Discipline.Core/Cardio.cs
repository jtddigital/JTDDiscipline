namespace Discipline.Core;

/// <summary>Which ACSM equation a run or walk uses [CAR-03].</summary>
public enum Gait { Walk, Run }

/// <summary>How calories for runs and walks are worked out [CAR-05].</summary>
public enum CalorieMethod
{
    /// <summary>ACSM walking and running equations from speed, grade and body weight.</summary>
    Acsm,
    /// <summary>A fixed number of kcal per mile.</summary>
    PerMile,
}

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
    /// <summary>Scales the ACSM result, e.g. +10 to match a watch.</summary>
    public decimal AdjustPct { get; init; }
    public CalorieMethod Method { get; init; } = CalorieMethod.Acsm;
    /// <summary>Per mile method: kcal per mile run [CAR-05].</summary>
    public decimal RunKcalPerMile { get; init; } = 100;
    /// <summary>Per mile method: kcal per mile walked or hiked [CAR-05].</summary>
    public decimal WalkKcalPerMile { get; init; } = 80;
    /// <summary>ACSM: at or below this speed it is always a walk [CAR-05].</summary>
    public decimal WalkMaxMph { get; init; } = 3.7m;
    /// <summary>ACSM: above this speed it is always a run; in between the exercise decides [CAR-05].</summary>
    public decimal RunMinMph { get; init; } = 5m;
    /// <summary>ACSM: energy per litre of oxygen [CAR-05].</summary>
    public decimal KcalPerLitre { get; init; } = 5m;
    /// <summary>ACSM: average grade used for hikes, in percent [CAR-05].</summary>
    public decimal HikeGradePct { get; init; }
    /// <summary>MET for strength sessions; 0 leaves them out [CAR-06].</summary>
    public decimal StrengthMet { get; init; } = 5m;

    public static CalorieSettings Default { get; } = new();
}

/// <summary>Pace, speed and calories for runs and walks [CAR-01, CAR-03]. Pure, so it can be tested.</summary>
public static class Cardio
{
    private const decimal MetersPerMile = 1609.344m;
    private const decimal KgPerLb = 0.45359237m;
    private const decimal RestingVo2 = 3.5m;

    /// <summary>Walks and hikes use the walking equation; anything else is a run.</summary>
    public static Gait GaitOf(string exerciseName) =>
        exerciseName.Contains("walk", StringComparison.OrdinalIgnoreCase)
        || exerciseName.Contains("hike", StringComparison.OrdinalIgnoreCase)
        || exerciseName.Contains("ruck", StringComparison.OrdinalIgnoreCase) ? Gait.Walk : Gait.Run;

    public static bool IsTreadmill(string exerciseName) =>
        exerciseName.Contains("treadmill", StringComparison.OrdinalIgnoreCase);

    public static bool IsHike(string exerciseName) =>
        exerciseName.Contains("hike", StringComparison.OrdinalIgnoreCase);

    /// <summary>The grade from Settings for this exercise, in percent.</summary>
    public static decimal GradeFor(string exerciseName, CalorieSettings c) =>
        IsTreadmill(exerciseName) ? c.TreadmillGradePct : IsHike(exerciseName) ? c.HikeGradePct : c.OutdoorGradePct;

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
    /// with S in m/min and G the grade as a fraction. Up to <paramref name="walkMax"/> mph (3.7) is always walking and
    /// above <paramref name="runMin"/> mph (5) always running; in between the gait decides.
    /// </summary>
    public static decimal Vo2(decimal mph, decimal gradePct, Gait gait, decimal walkMax = 3.7m, decimal runMin = 5m)
    {
        var s = mph * MetersPerMile / 60m;
        var g = Math.Max(0, gradePct) / 100m;
        var run = mph > runMin || (mph > walkMax && gait == Gait.Run);
        return run ? 0.2m * s + 0.9m * s * g + RestingVo2 : 0.1m * s + 1.8m * s * g + RestingVo2;
    }

    /// <summary>
    /// Estimated kcal for a run or walk [CAR-03, CAR-05]. Per mile needs only the distance; ACSM needs a distance and
    /// a time, and is 0 without them.
    /// </summary>
    public static int Calories(Gait gait, decimal miles, int seconds, decimal gradePct, CalorieSettings c)
    {
        if (c.Method == CalorieMethod.PerMile)
            return Round(Math.Max(0, miles) * (gait == Gait.Walk ? c.WalkKcalPerMile : c.RunKcalPerMile));
        if (Mph(miles, seconds) is not { } mph || c.BodyLb <= 0) return 0;
        var vo2 = Vo2(mph, gradePct, gait, c.WalkMaxMph, c.RunMinMph) - (c.Net ? RestingVo2 : 0);
        return Round(vo2 * c.BodyLb * KgPerLb / 1000m * c.KcalPerLitre * (seconds / 60m) * (1 + c.AdjustPct / 100m));
    }

    /// <summary>
    /// Strength training by MET: MET × kg × hours, less one MET for net [CAR-06]. 0 when the MET is 0.
    /// </summary>
    public static int StrengthCalories(int seconds, CalorieSettings c)
    {
        if (c.StrengthMet <= 0 || seconds <= 0 || c.BodyLb <= 0) return 0;
        var met = c.Net ? c.StrengthMet - 1 : c.StrengthMet;
        return Round(met * c.BodyLb * KgPerLb * (seconds / 3600m));
    }

    private static int Round(decimal kcal) => (int)Math.Round(Math.Max(0, kcal), MidpointRounding.AwayFromZero);

    public static int Calories(string exerciseName, decimal miles, int seconds, CalorieSettings c) =>
        Calories(GaitOf(exerciseName), miles, seconds, GradeFor(exerciseName, c), c);
}

/// <summary>Food: kcal and macros [NUT-01].</summary>
public static class Nutrition
{
    /// <summary>kcal from macros at 4 kcal/g protein and carbs and 9 kcal/g fat; null with no macros.</summary>
    public static int? KcalFromMacros(decimal? proteinG, decimal? carbsG, decimal? fatG) =>
        proteinG is null && carbsG is null && fatG is null ? null
            : (int)Math.Round(4 * (proteinG ?? 0) + 4 * (carbsG ?? 0) + 9 * (fatG ?? 0), MidpointRounding.AwayFromZero);

    public static int KcalPerGram(Macro m) => m == Macro.Fat ? 9 : 4;

    // Servings [NUT-08]: an entry's kcal and macros are per serving and count times the servings
    public const decimal MinServings = 0.1m, MaxServings = 50m, ServingStep = 0.5m;

    public static int Kcal(int perServing, decimal servings) => (int)Math.Round(perServing * servings, MidpointRounding.AwayFromZero);

    public static decimal? Grams(decimal? perServing, decimal servings) =>
        perServing is { } g ? Math.Round(g * servings, 1, MidpointRounding.AwayFromZero) : null;

    /// <summary>The servings half a serving up or down from <paramref name="servings"/>, kept within range; null at the end.</summary>
    public static decimal? StepServings(decimal servings, int direction)
    {
        var next = direction > 0 ? Math.Floor(servings / ServingStep) * ServingStep + ServingStep
                                 : Math.Ceiling(servings / ServingStep) * ServingStep - ServingStep;
        return next < ServingStep || next > MaxServings ? null : next;
    }

    /// <summary>1, 1.5, 0.25.</summary>
    public static string ServingsText(decimal servings) => servings.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Grams a day for a macro target set as a % of the kcal target [NUT-02]; 0 with no kcal target.</summary>
    public static int GramsFromPct(Macro m, decimal pct, int kcalTarget) =>
        pct <= 0 || kcalTarget <= 0 ? 0 : (int)Math.Round(pct / 100 * kcalTarget / KcalPerGram(m), MidpointRounding.AwayFromZero);

    /// <summary>The % of the kcal target that grams of a macro make up; 0 with no kcal target.</summary>
    public static int PctFromGrams(Macro m, decimal grams, int kcalTarget) =>
        grams <= 0 || kcalTarget <= 0 ? 0 : (int)Math.Round(grams * KcalPerGram(m) * 100 / kcalTarget, MidpointRounding.AwayFromZero);
}

public enum Macro { Protein, Carbs, Fat }

/// <summary>
/// A day's calories in and out [NUT-03]: net is eaten less burned, and with a target the day allows the target plus
/// what was burned. The bar shows all that was eaten, split into the net part (up to the target), the part burned off,
/// and any part over what the day allows.
/// </summary>
public sealed record CalorieBalance(int Eaten, int Burned, int Target)
{
    public int Net => Eaten - Burned;
    public bool HasTarget => Target > 0;
    /// <summary>What can be eaten today: the target plus calories burned.</summary>
    public int Allowed => Target + Burned;
    /// <summary>What is left of <see cref="Allowed"/>; negative when over.</summary>
    public int Left => Allowed - Eaten;

    public int NetPart => Math.Clamp(Net, 0, Target);
    public int BurnedOffPart => Math.Clamp(Math.Min(Eaten, Burned), 0, int.MaxValue);
    public int OverPart => Math.Max(0, -Left);
    /// <summary>The full length of the bar: what the day allows, or what was eaten when that is more.</summary>
    public int Scale => Math.Max(Allowed, Eaten);

    /// <summary>A part as a share of the bar, in percent.</summary>
    public decimal Pct(int part) => Scale <= 0 ? 0 : Math.Round(100m * part / Scale, 2);
}

/// <summary>Sex, as the BMR equation uses it [BW-04].</summary>
public enum Sex { Male, Female }

/// <summary>Basal metabolic rate: what the body burns at rest in a day [BW-04].</summary>
public static class Bmr
{
    /// <summary>The Mifflin-St Jeor equation: 10 × kg + 6.25 × cm − 5 × age, +5 for men and −161 for women.</summary>
    public static int MifflinStJeor(decimal lb, decimal heightIn, int age, Sex sex)
    {
        var kg = lb * 0.45359237m;
        var cm = heightIn * 2.54m;
        var kcal = 10 * kg + 6.25m * cm - 5 * age + (sex == Sex.Male ? 5 : -161);
        return (int)Math.Max(0, Math.Round(kcal, MidpointRounding.AwayFromZero));
    }

    /// <summary>Whole years from a birth date to a day.</summary>
    public static int Age(DateOnly born, DateOnly on)
    {
        var age = on.Year - born.Year;
        return on < born.AddYears(age) ? age - 1 : age;
    }

    /// <summary>A height in inches as feet and inches: 70 is 5′ 10″.</summary>
    public static string Height(decimal inches) => $"{(int)(inches / 12)}′ {Format.Lb(inches % 12)}″";
}

/// <summary>A race distance for running records [HIS-06].</summary>
public sealed record RunDistance(string Key, string Name, decimal Miles);

/// <summary>
/// Running records [HIS-06]: the fastest mile, 5K, 10K, half marathon and marathon. A run counts for every distance it
/// covers (within 1 %), timed at its average pace, since a set holds only its total distance and time.
/// </summary>
public static class RunRecords
{
    public static readonly IReadOnlyList<RunDistance> Distances =
    [
        new("mile", "Mile", 1m),
        new("5k", "5K", 3.10686m),
        new("10k", "10K", 6.21371m),
        new("half", "Half marathon", 13.1094m),
        new("marathon", "Marathon", 26.2188m),
    ];

    /// <summary>A run may be up to 1 % short of a distance and still count, so 3.1 mi is a 5K.</summary>
    public const decimal Tolerance = 0.99m;

    /// <summary>Faster than 3:30 a mile is taken as a typo.</summary>
    public const int FastestPaceSeconds = 210;

    /// <summary>Runs and jogs; walks, hikes, rucks and other distance exercises don't count.</summary>
    public static bool Counts(string exerciseName) =>
        (exerciseName.Contains("run", StringComparison.OrdinalIgnoreCase) || exerciseName.Contains("jog", StringComparison.OrdinalIgnoreCase))
        && Cardio.GaitOf(exerciseName) == Gait.Run;

    /// <summary>The time for <paramref name="d"/> within a run, at its average pace; null if it's too short or implausibly fast.</summary>
    public static int? TimeFor(RunDistance d, decimal miles, int seconds)
    {
        if (miles <= 0 || seconds <= 0 || miles < d.Miles * Tolerance || seconds / miles < FastestPaceSeconds) return null;
        return (int)Math.Round(seconds * d.Miles / miles, MidpointRounding.AwayFromZero);
    }
}
