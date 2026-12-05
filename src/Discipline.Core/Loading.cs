namespace Discipline.Core;

/// <summary>
/// What weights can physically be loaded [PROG-05, LOG-06]. All values in lb [GEN-07].
/// </summary>
public sealed record LoadingProfile
{
    public decimal BarWeightLb { get; init; } = 45m;

    /// <summary>Plate sizes available, as pairs (one per side), largest first.</summary>
    public IReadOnlyList<decimal> PlatesLb { get; init; } = [45m, 35m, 25m, 10m, 5m, 2.5m];

    public decimal DumbbellStepLb { get; init; } = 5m;
    public decimal MachineStepLb { get; init; } = 5m;
    public decimal CableStepLb { get; init; } = 5m;
    public decimal KettlebellStepLb { get; init; } = 5m;
    /// <summary>Step for added weight on bodyweight movements, bands and anything else.</summary>
    public decimal SmallStepLb { get; init; } = 2.5m;

    public static LoadingProfile Default { get; } = new();

    public decimal SmallestPlate => PlatesLb.Count == 0 ? 2.5m : PlatesLb.Min();

    /// <summary>The +/− step for a weight stepper on this equipment [LOG-02].</summary>
    public decimal StepFor(Equipment equipment) => equipment switch
    {
        Equipment.Barbell => SmallestPlate * 2,
        Equipment.Landmine => SmallestPlate,
        Equipment.Dumbbell => DumbbellStepLb,
        Equipment.Machine => MachineStepLb,
        Equipment.Cable => CableStepLb,
        Equipment.Kettlebell => KettlebellStepLb,
        _ => SmallStepLb,
    };

    /// <summary>Rounds to the nearest loadable weight; exact ties round down.</summary>
    public decimal Round(decimal weightLb, Equipment equipment)
    {
        if (weightLb <= 0) return equipment == Equipment.Barbell ? BarWeightLb : 0m;
        var (origin, step, min) = equipment switch
        {
            Equipment.Barbell => (BarWeightLb, SmallestPlate * 2, BarWeightLb),
            Equipment.Landmine => (0m, SmallestPlate, 0m),
            Equipment.Dumbbell => (0m, DumbbellStepLb, DumbbellStepLb),
            Equipment.Machine => (0m, MachineStepLb, MachineStepLb),
            Equipment.Cable => (0m, CableStepLb, CableStepLb),
            Equipment.Kettlebell => (0m, KettlebellStepLb, KettlebellStepLb),
            _ => (0m, SmallStepLb, 0m),
        };
        if (step <= 0) return weightLb;
        var q = (weightLb - origin) / step;
        var floor = Math.Floor(q);
        var steps = q - floor > 0.5m ? floor + 1 : floor;
        return Math.Max(min, origin + steps * step);
    }

    /// <summary>Plates per side for a barbell load, largest first; null if it can't be made exactly.</summary>
    public IReadOnlyList<decimal>? PlatesPerSide(decimal totalLb)
    {
        var perSide = (totalLb - BarWeightLb) / 2m;
        if (perSide < 0) return null;
        var result = new List<decimal>();
        foreach (var plate in PlatesLb.OrderByDescending(p => p))
        {
            while (perSide >= plate)
            {
                result.Add(plate);
                perSide -= plate;
            }
        }
        return perSide == 0 ? result : null;
    }
}

public static class Strength
{
    /// <summary>Estimated one-rep max (Epley) [HIS-04].</summary>
    public static decimal EstimatedOneRepMax(decimal weightLb, int reps)
    {
        if (weightLb <= 0 || reps <= 0) return 0;
        if (reps == 1) return weightLb;
        return Math.Round(weightLb * (1m + reps / 30m), 1);
    }
}

public static class Format
{
    public static string Lb(decimal v) => v.ToString(v % 1 == 0 ? "0" : "0.##");

    public static string Seconds(int s) => s < 120 ? $"{s} s"
        : s % 60 == 0 ? $"{s / 60} min" : $"{s / 60}:{s % 60:00}";

    public static string Clock(int s) => $"{s / 60}:{s % 60:00}";
}
