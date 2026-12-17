namespace Discipline.Core;

/// <summary>
/// What weights can physically be loaded, from the equipment owned [PROG-05, LOG-06, EQ-05]. All values in lb [GEN-07].
/// </summary>
public sealed record LoadingProfile
{
    /// <summary>Plate sizes the app knows about, largest first [EQ-01].</summary>
    public static readonly decimal[] PlateSizes = [55m, 45m, 35m, 25m, 15m, 10m, 5m, 2.5m, 1.25m, 0.5m];

    public static readonly IReadOnlyDictionary<decimal, int> DefaultPlates = new Dictionary<decimal, int>
        { [45m] = 8, [35m] = 2, [25m] = 4, [10m] = 4, [5m] = 4, [2.5m] = 4 };

    public decimal BarWeightLb { get; init; } = 45m;

    /// <summary>Individual plates owned per size (not pairs).</summary>
    public IReadOnlyDictionary<decimal, int> PlateCounts { get; init; } = DefaultPlates;

    /// <summary>Plate sizes that can go on both sides of a bar (at least a pair), largest first.</summary>
    public IReadOnlyList<decimal> PlatesLb => PlateCounts.Where(p => p.Value >= 2 && p.Key > 0).Select(p => p.Key).OrderByDescending(p => p).ToList();

    public DumbbellSet Dumbbells { get; init; } = new();

    /// <summary>Kettlebells owned; empty means "round to <see cref="KettlebellStepLb"/>".</summary>
    public IReadOnlyList<decimal> KettlebellsLb { get; init; } = [];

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
        Equipment.Landmine => PlateCounts.Where(p => p.Value > 0).Select(p => p.Key).DefaultIfEmpty(2.5m).Min(),
        Equipment.Dumbbell => Dumbbells.Step,
        Equipment.Machine => MachineStepLb,
        Equipment.Cable => CableStepLb,
        Equipment.Kettlebell => KettlebellsLb.Count > 1 ? MinGap(KettlebellsLb) : KettlebellStepLb,
        _ => SmallStepLb,
    };

    /// <summary>Rounds to the nearest weight that can actually be loaded; exact ties round down.</summary>
    public decimal Round(decimal weightLb, Equipment equipment)
    {
        switch (equipment)
        {
            case Equipment.Barbell:
                if (weightLb <= BarWeightLb) return BarWeightLb;
                return PlateMath.Nearest(weightLb, PlateMath.Totals(BarWeightLb, PlateMath.PerSide(PlateCounts, 2)));
            case Equipment.Landmine: // one loaded sleeve; the bar itself isn't counted
                return weightLb <= 0 ? 0 : PlateMath.Nearest(weightLb, PlateMath.Totals(0, PlateCounts, sides: 1));
            case Equipment.Dumbbell:
                var dumbbells = Dumbbells.Weights();
                return dumbbells.Count == 0 ? Step(weightLb, Dumbbells.StepLb, Dumbbells.StepLb) : PlateMath.Nearest(Math.Max(weightLb, 0), dumbbells);
            case Equipment.Kettlebell:
                return KettlebellsLb.Count > 0 ? PlateMath.Nearest(Math.Max(weightLb, 0), KettlebellsLb.Order().ToList()) : Step(weightLb, KettlebellStepLb, KettlebellStepLb);
            case Equipment.Machine:
                return Step(weightLb, MachineStepLb, MachineStepLb);
            case Equipment.Cable:
                return Step(weightLb, CableStepLb, CableStepLb);
            default:
                return Step(weightLb, SmallStepLb, 0m);
        }
    }

    private static decimal Step(decimal weightLb, decimal step, decimal min)
    {
        if (weightLb <= 0) return 0m;
        if (step <= 0) return weightLb;
        var q = weightLb / step;
        var floor = Math.Floor(q);
        var steps = q - floor > 0.5m ? floor + 1 : floor;
        return Math.Max(min, steps * step);
    }

    private static decimal MinGap(IReadOnlyList<decimal> values)
    {
        var sorted = values.Distinct().Order().ToList();
        return sorted.Zip(sorted.Skip(1), (a, b) => b - a).DefaultIfEmpty(5m).Min();
    }

    /// <summary>Plates per side for a barbell load with the plates owned, largest first; null if it can't be made exactly.</summary>
    public IReadOnlyList<decimal>? PlatesPerSide(decimal totalLb, decimal? barLb = null)
    {
        var perSide = (totalLb - (barLb ?? BarWeightLb)) / 2m;
        return perSide < 0 ? null : PlateMath.Solve(perSide, PlateMath.PerSide(PlateCounts, 2));
    }

    /// <summary>Barbell calculator [EQ-02]: plates per side for a target, or the nearest loads either side.</summary>
    public BarLoad Barbell(decimal targetLb, decimal? barLb = null)
    {
        var bar = barLb ?? BarWeightLb;
        var perSide = PlateMath.PerSide(PlateCounts, 2);
        var totals = PlateMath.Totals(bar, perSide);
        var (below, above) = PlateMath.Around(targetLb, totals);
        var exact = targetLb >= bar ? PlateMath.Solve((targetLb - bar) / 2m, perSide) : null;
        return new BarLoad(targetLb, bar, exact, below, above, totals[^1]);
    }

    /// <summary>Dumbbell calculator [EQ-03], per dumbbell.</summary>
    public DumbbellLoad Dumbbell(decimal targetLb)
    {
        var d = Dumbbells;
        var isFixed = d.Fixed && d.FixedWeights().Contains(targetLb);
        IReadOnlyList<decimal>? handle = null;
        if (!isFixed && d.HandleLb is { } h && targetLb >= h)
            handle = PlateMath.Solve((targetLb - h) / 2m, PlateMath.PerSide(d.HandlePlates, 2 * Math.Max(1, d.Handles)));
        var (below, above) = PlateMath.Around(targetLb, d.Weights());
        return new DumbbellLoad(targetLb, isFixed, handle, below, above);
    }
}

/// <summary>Dumbbells owned: a fixed set (a range) and/or plate-loaded handles [EQ-01].</summary>
public sealed record DumbbellSet
{
    public bool Fixed { get; init; } = true;
    public decimal MinLb { get; init; } = 5m;
    public decimal MaxLb { get; init; } = 100m;
    public decimal StepLb { get; init; } = 5m;

    /// <summary>Weight of one empty loadable handle; null if there are none.</summary>
    public decimal? HandleLb { get; init; }
    /// <summary>Number of loadable handles (usually a pair).</summary>
    public int Handles { get; init; } = 2;
    /// <summary>Individual plates for the handles, per size.</summary>
    public IReadOnlyDictionary<decimal, int> HandlePlates { get; init; } = new Dictionary<decimal, int>();

    public IReadOnlyList<decimal> FixedWeights()
    {
        if (!Fixed || StepLb <= 0 || MaxLb < MinLb) return [];
        var list = new List<decimal>();
        for (var w = MinLb; w <= MaxLb && list.Count < 400; w += StepLb) list.Add(w);
        return list;
    }

    public IReadOnlyList<decimal> HandleWeights() => HandleLb is { } h
        ? PlateMath.Totals(h, PlateMath.PerSide(HandlePlates, 2 * Math.Max(1, Handles)))
        : [];

    /// <summary>Every weight a single dumbbell can be, ascending.</summary>
    public IReadOnlyList<decimal> Weights() => FixedWeights().Concat(HandleWeights()).Distinct().Order().ToList();

    /// <summary>Stepper step: the smaller of the fixed-set step and the smallest handle jump.</summary>
    public decimal Step
    {
        get
        {
            var steps = new List<decimal>();
            if (Fixed && StepLb > 0) steps.Add(StepLb);
            var small = PlateMath.PerSide(HandlePlates, 2 * Math.Max(1, Handles)).Where(p => p.Value > 0).Select(p => p.Key).DefaultIfEmpty(0).Min();
            if (HandleLb is not null && small > 0) steps.Add(small * 2);
            return steps.Count > 0 ? steps.Min() : 5m;
        }
    }
}

/// <param name="PerSide">Plates per side if the target can be made exactly, largest first.</param>
public sealed record BarLoad(decimal TargetLb, decimal BarLb, IReadOnlyList<decimal>? PerSide, decimal? BelowLb, decimal? AboveLb, decimal MaxLb)
{
    public bool Exact => PerSide is not null;
}

/// <param name="HandlePerSide">Plates per side of a loadable handle, when the target is made that way.</param>
public sealed record DumbbellLoad(decimal TargetLb, bool IsFixed, IReadOnlyList<decimal>? HandlePerSide, decimal? BelowLb, decimal? AboveLb)
{
    public bool Exact => IsFixed || HandlePerSide is not null;
}

/// <summary>Plate arithmetic with a limited number of each plate [EQ-02, EQ-03, EQ-05].</summary>
public static class PlateMath
{
    // Work in quarter pounds so 1.25 and 0.5 lb plates stay exact.
    private const decimal Unit = 0.25m;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int[]> SumCache = new();

    /// <summary>Plates available on each of <paramref name="sides"/> sides that share an inventory.</summary>
    public static IReadOnlyDictionary<decimal, int> PerSide(IReadOnlyDictionary<decimal, int> counts, int sides) =>
        counts.Where(p => p.Key > 0 && p.Value >= sides).ToDictionary(p => p.Key, p => p.Value / Math.Max(1, sides));

    /// <summary>Every load (base + sides × per-side sum) that can be made, ascending.</summary>
    public static IReadOnlyList<decimal> Totals(decimal baseLb, IReadOnlyDictionary<decimal, int> perSide, int sides = 2) =>
        Sums(perSide).Select(u => baseLb + sides * u * Unit).ToList();

    /// <summary>The nearest value in an ascending list; exact ties go to the lower one.</summary>
    public static decimal Nearest(decimal target, IReadOnlyList<decimal> ascending)
    {
        if (ascending.Count == 0) return target;
        var (below, above) = Around(target, ascending);
        if (below is null) return above!.Value;
        if (above is null) return below.Value;
        return above.Value - target < target - below.Value ? above.Value : below.Value;
    }

    /// <summary>Closest values at or below and at or above the target.</summary>
    public static (decimal? Below, decimal? Above) Around(decimal target, IReadOnlyList<decimal> ascending)
    {
        decimal? below = null, above = null;
        foreach (var v in ascending)
        {
            if (v <= target) below = v;
            if (v >= target) { above = v; break; }
        }
        return (below, above);
    }

    /// <summary>The fewest plates that make <paramref name="perSideLb"/> exactly, largest first; null if impossible.</summary>
    public static IReadOnlyList<decimal>? Solve(decimal perSideLb, IReadOnlyDictionary<decimal, int> available)
    {
        if (perSideLb < 0 || perSideLb % Unit != 0) return null;
        if (perSideLb == 0) return [];
        var sizes = available.Where(p => p.Value > 0).OrderByDescending(p => p.Key).ToArray();
        var memo = new Dictionary<(int, int), List<decimal>?>();

        List<decimal>? Best(int i, int remaining)
        {
            if (remaining == 0) return [];
            if (i == sizes.Length) return null;
            if (memo.TryGetValue((i, remaining), out var cached)) return cached;
            List<decimal>? best = null;
            var size = (int)(sizes[i].Key / Unit);
            // Most of this size first, so ties in plate count prefer bigger plates.
            for (var n = Math.Min(sizes[i].Value, remaining / size); n >= 0; n--)
            {
                var rest = Best(i + 1, remaining - n * size);
                if (rest is null || (best is not null && n + rest.Count >= best.Count)) continue;
                best = [.. Enumerable.Repeat(sizes[i].Key, n), .. rest];
            }
            return memo[(i, remaining)] = best;
        }

        return Best(0, (int)(perSideLb / Unit));
    }

    /// <summary>All per-side sums (in quarter pounds) the available plates can make, ascending.</summary>
    private static int[] Sums(IReadOnlyDictionary<decimal, int> perSide)
    {
        var key = string.Join(',', perSide.Where(p => p.Value > 0).OrderBy(p => p.Key).Select(p => $"{p.Key}x{p.Value}"));
        return SumCache.GetOrAdd(key, _ =>
        {
            var sums = new HashSet<int> { 0 };
            foreach (var (size, count) in perSide.Where(p => p.Value > 0 && p.Key % Unit == 0))
            {
                var u = (int)(size / Unit);
                foreach (var s in sums.ToArray())
                    for (var n = 1; n <= count; n++) sums.Add(s + n * u);
            }
            return sums.Order().ToArray();
        });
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

    /// <summary>"3.1", "0.25", "5": miles to two places at most [CAR-01].</summary>
    public static string Miles(decimal v) => Math.Round(v, 2).ToString(v % 1 == 0 ? "0" : "0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Elapsed time as "27:00", or "1:05:30" past the hour.</summary>
    public static string Duration(int s) => s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : Clock(s);

    /// <summary>
    /// A time as typed for the workout clock [LOG-09], in seconds: "45" (minutes), "28:30" (m:ss, as the clock shows it),
    /// "1:05:30" (h:mm:ss) or "1h 5m". Null when it isn't one, or isn't between 1 s and 24 h.
    /// </summary>
    public static int? ParseClock(string? text)
    {
        var t = (text ?? "").Trim().ToLowerInvariant();
        if (t.Length == 0) return null;
        double? secs = null;
        if (double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var min)) secs = min * 60;
        else if (t.Split(':') is { Length: 2 or 3 } parts && parts.All(p => p.Length > 0 && p.All(char.IsDigit)))
        {
            var n = parts.Select(int.Parse).ToArray();
            if (n[^1] < 60 && (n.Length == 2 || n[1] < 60)) secs = n.Length == 2 ? n[0] * 60 + n[1] : n[0] * 3600 + n[1] * 60 + n[2];
        }
        else if (System.Text.RegularExpressions.Regex.Match(t, @"^(?:(\d+)\s*h)?\s*(?:(\d+)\s*m(?:in)?)?\s*(?:(\d+)\s*s)?$") is { Success: true } m
                 && (m.Groups[1].Success || m.Groups[2].Success || m.Groups[3].Success))
        {
            int G(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
            secs = G(1) * 3600 + G(2) * 60 + G(3);
        }
        return secs is >= 1 and <= 24 * 3600 ? (int)Math.Round(secs.Value) : null;
    }
}
