namespace Discipline.Core;

/// <summary>Accessories an exercise needs besides its main equipment [EQ-06].</summary>
[Flags]
public enum Gear
{
    None = 0,
    Bench = 1 << 0,
    Rack = 1 << 1,
    PullUpBar = 1 << 2,
    DipStation = 1 << 3,
    Box = 1 << 4,
    EzBar = 1 << 5,
    TrapBar = 1 << 6,
    Sled = 1 << 7,
    JumpRope = 1 << 8,
    BattleRopes = 1 << 9,
    AbWheel = 1 << 10,
    Ghd = 1 << 11,
    /// <summary>Loose plates (plate pinch, Svend press). Owned when any plate is.</summary>
    Plates = 1 << 12,
    Treadmill = 1 << 13,
}

public static class GearInfo
{
    /// <summary>Accessories the user toggles in Settings › Equipment, in display order.</summary>
    public static readonly Gear[] Toggles =
        [Gear.Bench, Gear.Rack, Gear.PullUpBar, Gear.DipStation, Gear.Box, Gear.Ghd, Gear.Sled, Gear.JumpRope, Gear.BattleRopes, Gear.AbWheel, Gear.Treadmill];

    public static string Label(this Gear g) => g switch
    {
        Gear.Rack => "Squat rack",
        Gear.PullUpBar => "Pull-up bar",
        Gear.DipStation => "Dip station",
        Gear.Box => "Plyo box",
        Gear.EzBar => "EZ bar",
        Gear.TrapBar => "Trap bar",
        Gear.JumpRope => "Jump rope",
        Gear.BattleRopes => "Battle ropes",
        Gear.AbWheel => "Ab wheel",
        Gear.Ghd => "Back-extension / GHD",
        _ => g.ToString(),
    };

    public static IEnumerable<Gear> Flags(this Gear g) => Enum.GetValues<Gear>().Where(f => f != Gear.None && g.HasFlag(f));
}

/// <summary>Everything the user owns [EQ-01]. Stored as one JSON setting.</summary>
public sealed record Inventory
{
    public bool Barbell { get; init; } = true;
    public decimal BarLb { get; init; } = 45m;
    public decimal EzBarLb { get; init; } = 25m;
    public decimal TrapBarLb { get; init; } = 55m;

    /// <summary>Individual plates owned per size.</summary>
    public IReadOnlyDictionary<decimal, int> Plates { get; init; } = LoadingProfile.DefaultPlates;

    public DumbbellSet Dumbbells { get; init; } = new();

    /// <summary>Kettlebells owned, by weight. Empty means none.</summary>
    public IReadOnlyList<decimal> Kettlebells { get; init; } = [];

    public bool Machines { get; init; } = true;
    public bool Cable { get; init; } = true;
    public bool Bands { get; init; } = true;
    public bool Landmine { get; init; } = true;

    /// <summary>Accessories owned. EZ and trap bars live here too.</summary>
    public Gear Gear { get; init; } = Gear.Bench | Gear.Rack | Gear.PullUpBar | Gear.DipStation | Gear.Box | Gear.Ghd | Gear.EzBar | Gear.TrapBar;

    public decimal MachineStepLb { get; init; } = 5m;
    public decimal CableStepLb { get; init; } = 5m;
    public decimal KettlebellStepLb { get; init; } = 5m;

    public static Inventory Default { get; } = new();

    public bool HasDumbbells => Dumbbells.Fixed || Dumbbells.HandleLb is not null;

    /// <summary>Gear owned, including what follows from the rest of the inventory.</summary>
    public Gear Owned => Gear | (Plates.Any(p => p.Value > 0) ? Gear.Plates : Gear.None);

    public bool Owns(Equipment e) => e switch
    {
        Equipment.Barbell => Barbell,
        Equipment.Dumbbell => HasDumbbells,
        Equipment.Kettlebell => Kettlebells.Count > 0,
        Equipment.Machine => Machines,
        Equipment.Cable => Cable,
        Equipment.Band => Bands,
        Equipment.Landmine => Landmine,
        _ => true, // bodyweight and other: only accessories matter
    };

    /// <summary>Can an exercise on this equipment, needing these accessories, be done here [EQ-06]?</summary>
    public bool CanDo(Equipment equipment, Gear needs)
    {
        if ((Owned & needs) != needs) return false;
        // An EZ-bar or trap-bar lift needs that bar, not a straight barbell.
        if ((needs & (Gear.EzBar | Gear.TrapBar)) != 0) return true;
        return Owns(equipment);
    }

    /// <summary>Bars available for the calculator, straight bar first.</summary>
    public IReadOnlyList<(string Name, decimal Lb)> Bars()
    {
        var bars = new List<(string, decimal)>();
        if (Barbell) bars.Add(("Barbell", BarLb));
        if (Gear.HasFlag(Gear.EzBar)) bars.Add(("EZ bar", EzBarLb));
        if (Gear.HasFlag(Gear.TrapBar)) bars.Add(("Trap bar", TrapBarLb));
        return bars;
    }

    /// <summary>Bar weight for a lift: the EZ or trap bar when the lift needs one.</summary>
    public decimal BarFor(Gear needs) =>
        needs.HasFlag(Gear.EzBar) ? EzBarLb : needs.HasFlag(Gear.TrapBar) ? TrapBarLb : BarLb;

    public LoadingProfile ToLoading() => new()
    {
        BarWeightLb = BarLb,
        PlateCounts = Plates,
        Dumbbells = Dumbbells,
        KettlebellsLb = Kettlebells,
        MachineStepLb = MachineStepLb,
        CableStepLb = CableStepLb,
        KettlebellStepLb = KettlebellStepLb,
    };
}
