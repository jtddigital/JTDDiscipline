namespace Discipline.Core;

/// <summary>The programmed shape of one exercise in a workout day.</summary>
public sealed record LiftPrescription
{
    public TrackingType Tracking { get; init; } = TrackingType.WeightReps;
    public Equipment Equipment { get; init; } = Equipment.Barbell;
    public RuleType Rule { get; init; } = RuleType.Linear;
    public int Sets { get; init; } = 3;
    public int RepsMin { get; init; } = 5;
    /// <summary>Top of the rep range; equal to <see cref="RepsMin"/> for fixed reps.</summary>
    public int RepsMax { get; init; } = 5;
    public int Seconds { get; init; } = 30;
    public decimal IncrementLb { get; init; } = 5m;
    public int RepIncrement { get; init; } = 1;
    public int SecondsIncrement { get; init; } = 5;
    public int? MaxSeconds { get; init; }
    /// <summary>Reps-adding rules stop here [PROG-08]; null for no cap.</summary>
    public int? MaxReps { get; init; }
    /// <summary>Runs: the distance target in miles; 0 makes the target a time [CAR-02].</summary>
    public decimal DistanceMi { get; init; }
    public decimal DistanceIncrementMi { get; init; } = 0.25m;
    /// <summary>Adding distance stops here; null for no cap.</summary>
    public decimal? MaxDistanceMi { get; init; }
    public int MissesBeforeDeload { get; init; } = 3;
    public int DeloadPercent { get; init; } = 10;
    /// <summary>Tiered rule only: 1, 2 or 3.</summary>
    public int Tier { get; init; } = 1;
    public bool AutoWarmup { get; init; }
}

/// <summary>Where a lift currently stands: the next target [PROG-01].</summary>
public sealed record LiftState
{
    public decimal WeightLb { get; init; }
    public int Reps { get; init; }
    public int Seconds { get; init; }
    /// <summary>Runs: the distance target in miles [CAR-02].</summary>
    public decimal DistanceMi { get; init; }
    /// <summary>Wave rule: training max.</summary>
    public decimal TrainingMaxLb { get; init; }
    public int ConsecutiveMisses { get; init; }
    /// <summary>Wave rule: week 1-4 of the cycle.</summary>
    public int CycleWeek { get; init; } = 1;
    /// <summary>Tiered rule: 0..2 rep-scheme stage.</summary>
    public int TierStage { get; init; }

    public static LiftState Initial(LiftPrescription p, decimal startWeightLb, decimal? trainingMaxLb = null) => new()
    {
        WeightLb = startWeightLb,
        Reps = p.RepsMin,
        Seconds = p.Seconds,
        DistanceMi = p.DistanceMi,
        TrainingMaxLb = trainingMaxLb ?? startWeightLb,
        CycleWeek = 1,
    };
}

public sealed record PlannedSet(SetKind Kind, decimal? WeightLb, int? Reps, int? RepsMax, int? Seconds, decimal? DistanceMi = null)
{
    public bool IsWorking => Kind != SetKind.Warmup;
}

public sealed record PerformedSet(
    SetKind Kind,
    decimal? TargetWeightLb, int? TargetReps, int? TargetSeconds,
    decimal? ActualWeightLb, int? ActualReps, int? ActualSeconds,
    bool Completed, decimal? TargetDistanceMi = null, decimal? ActualDistanceMi = null);

public sealed record ProgressionResult(LiftState Next, Outcome Outcome, string Reason)
{
    public decimal WeightDelta(LiftState before) => Next.WeightLb - before.WeightLb;
}

/// <summary>Builds the sets for a session from prescription + state.</summary>
public static class SetPlanner
{
    // 5/3/1-style wave: (percent of TM, reps), last set is AMRAP except deload week.
    private static readonly (decimal Pct, int Reps)[][] Wave =
    [
        [(0.65m, 5), (0.75m, 5), (0.85m, 5)],
        [(0.70m, 3), (0.80m, 3), (0.90m, 3)],
        [(0.75m, 5), (0.85m, 3), (0.95m, 1)],
        [(0.40m, 5), (0.50m, 5), (0.60m, 5)],
    ];

    // Tiered schemes per stage: (sets, reps).
    private static readonly (int Sets, int Reps)[] Tier1 = [(5, 3), (6, 2), (10, 1)];
    private static readonly (int Sets, int Reps)[] Tier2 = [(3, 10), (3, 8), (3, 6)];

    public static IReadOnlyList<PlannedSet> Plan(LiftPrescription p, LiftState s, LoadingProfile? loading = null)
    {
        loading ??= LoadingProfile.Default;
        var sets = new List<PlannedSet>();
        switch (p.Tracking)
        {
            case TrackingType.Time:
                for (var i = 0; i < p.Sets; i++) sets.Add(new(SetKind.Working, null, null, null, s.Seconds));
                return sets;
            case TrackingType.WeightTime:
                for (var i = 0; i < p.Sets; i++) sets.Add(new(SetKind.Working, s.WeightLb, null, null, s.Seconds));
                return sets;
            case TrackingType.Distance:
                // A distance to cover, or a time to keep going for [CAR-02].
                var byTime = p.Rule == RuleType.Time || s.DistanceMi <= 0;
                for (var i = 0; i < p.Sets; i++)
                    sets.Add(byTime ? new(SetKind.Working, null, null, null, Math.Max(1, s.Seconds))
                                    : new(SetKind.Working, null, null, null, null, s.DistanceMi));
                return sets;
            case TrackingType.Reps:
                for (var i = 0; i < p.Sets; i++)
                    sets.Add(new(SetKind.Working, s.WeightLb > 0 ? s.WeightLb : null, s.Reps,
                        p.Rule == RuleType.DoubleProgression ? p.RepsMax : null, null));
                return sets;
        }

        // Weight × reps
        switch (p.Rule)
        {
            case RuleType.Wave:
            {
                var week = Math.Clamp(s.CycleWeek, 1, 4) - 1;
                var scheme = Wave[week];
                for (var i = 0; i < scheme.Length; i++)
                {
                    var amrap = week < 3 && i == scheme.Length - 1;
                    var w = loading.Round(s.TrainingMaxLb * scheme[i].Pct, p.Equipment);
                    sets.Add(new(amrap ? SetKind.Amrap : SetKind.Working, w, scheme[i].Reps, null, null));
                }
                break;
            }
            case RuleType.Tiered when p.Tier is 1 or 2:
            {
                var (n, reps) = (p.Tier == 1 ? Tier1 : Tier2)[Math.Clamp(s.TierStage, 0, 2)];
                for (var i = 0; i < n; i++)
                {
                    var amrap = p.Tier == 1 && i == n - 1;
                    sets.Add(new(amrap ? SetKind.Amrap : SetKind.Working, s.WeightLb, reps, null, null));
                }
                break;
            }
            case RuleType.Tiered:
                for (var i = 0; i < p.Sets; i++)
                    sets.Add(new(i == p.Sets - 1 ? SetKind.Amrap : SetKind.Working, s.WeightLb, s.Reps, null, null));
                break;
            default:
                for (var i = 0; i < p.Sets; i++)
                    sets.Add(new(SetKind.Working, s.WeightLb, s.Reps,
                        p.Rule == RuleType.DoubleProgression && p.RepsMax > p.RepsMin ? p.RepsMax : null, null));
                break;
        }

        if (p.AutoWarmup && p.Equipment == Equipment.Barbell && sets.Count > 0)
            sets.InsertRange(0, Warmups(sets[0].WeightLb ?? 0, p.Equipment, loading));
        return sets;
    }

    /// <summary>Empty bar ×5, then 50/70/85 % of the first working weight [WD-05].</summary>
    public static IReadOnlyList<PlannedSet> Warmups(decimal workingLb, Equipment equipment, LoadingProfile loading)
    {
        var result = new List<PlannedSet>();
        var bar = loading.BarWeightLb;
        if (workingLb <= bar) return result;
        var seen = new HashSet<decimal>();
        foreach (var (pct, reps) in new[] { (0m, 5), (0.5m, 5), (0.7m, 3), (0.85m, 2) })
        {
            var w = pct == 0 ? bar : loading.Round(workingLb * pct, equipment);
            if (w >= workingLb || w < bar || !seen.Add(w)) continue;
            result.Add(new(SetKind.Warmup, w, reps, null, null));
        }
        return result;
    }
}

/// <summary>Decides the next target after a session [PROG-01..07]. Pure and deterministic.</summary>
public static class ProgressionEngine
{
    /// <param name="feel">How it felt [LOG-10], named in the reason.</param>
    /// <param name="effect">What that rating does [PROG-10]: hold the target, or count as a miss even when every set was hit.</param>
    public static ProgressionResult Evaluate(
        LiftPrescription p, LiftState s, IReadOnlyList<PerformedSet> performed, LoadingProfile? loading = null,
        Feel? feel = null, FeelEffect effect = FeelEffect.Progress)
    {
        loading ??= LoadingProfile.Default;
        var working = performed.Where(x => x.Kind != SetKind.Warmup).ToList();
        var done = working.Where(x => x.Completed).ToList();
        if (done.Count == 0) return new(s, Outcome.None, "Skipped. No change");

        var success = done.Count == working.Count && working.All(Hit);
        var usesWeight = p.Tracking is TrackingType.WeightReps or TrackingType.WeightTime
                         || (p.Tracking == TrackingType.Reps && p.Rule == RuleType.DoubleProgression);
        // Reps go up instead of weight: bodyweight lifts on Linear, and Linear: add reps [PROG-08].
        var addsReps = (p.Tracking == TrackingType.Reps && p.Rule == RuleType.Linear)
                       || (p.Tracking == TrackingType.WeightReps && p.Rule == RuleType.LinearReps);
        var targetWeight = working.Select(x => x.TargetWeightLb ?? 0).DefaultIfEmpty(0).Min();
        var usedWeight = done.Select(x => x.ActualWeightLb ?? x.TargetWeightLb ?? 0).Min();
        var round = (decimal w) => p.Tracking == TrackingType.Reps && w <= 0 ? 0 : loading.Round(w, p.Equipment);
        var felt = feel is { } fl ? Feels.Label(fl) : "Felt";

        switch (p.Rule)
        {
            case RuleType.None:
                return new(s with { WeightLb = usesWeight ? usedWeight : s.WeightLb }, Outcome.None, "Manual. Set your own targets");

            case RuleType.Wave:
                // A held or missed rating counts as a missed set: the training max holds at the end of the cycle [PROG-10].
                return Wave(p, s, success && effect == FeelEffect.Progress, loading);

            case RuleType.Tiered:
                if (success && effect == FeelEffect.Hold)
                    return new(s with { WeightLb = round(usedWeight) }, Outcome.Hold, $"{felt}: holding the same target");
                if (success && effect == FeelEffect.Miss)
                {
                    var strikes = s.ConsecutiveMisses + 1;
                    if (strikes >= p.MissesBeforeDeload)
                        return new(s with { TierStage = 0, WeightLb = round(Math.Max(usedWeight, s.WeightLb) * 0.85m), ConsecutiveMisses = 0 },
                            Outcome.Deload, $"{felt}, {strikes} times: reset to 85%");
                    return new(s with { WeightLb = round(usedWeight), ConsecutiveMisses = strikes }, Outcome.Retry,
                        $"{felt}: miss {strikes} of {p.MissesBeforeDeload}. Same target");
                }
                var tiered = Tiered(p, s, success, usedWeight, working, round);
                return success ? tiered with { Next = tiered.Next with { ConsecutiveMisses = 0 } } : tiered;
        }

        // Linear, DoubleProgression and Time
        // Seconds progress for timed holds, and for loaded holds only when the rule says Time.
        var time = p.Tracking == TrackingType.Time
                   || (p.Tracking is TrackingType.WeightTime or TrackingType.Distance && p.Rule == RuleType.Time);
        // Runs on Linear add distance [CAR-02].
        var distance = p.Tracking == TrackingType.Distance && !time;

        // Every set hit, but the rating holds the target or counts as a miss [PROG-10].
        if (success && effect == FeelEffect.Hold)
            return new(s with { WeightLb = usesWeight ? round(usedWeight) : s.WeightLb }, Outcome.Hold, $"{felt}: holding the same target");
        if (success && effect == FeelEffect.Miss)
            return Missed(s.ConsecutiveMisses + 1, felt);

        if (success)
        {
            if (time)
            {
                if (p.MaxSeconds is { } cap && s.Seconds >= cap)
                    return new(s with { ConsecutiveMisses = 0 }, Outcome.AtCap, $"At {cap} s cap. Try a harder variation");
                var next = p.MaxSeconds is { } c ? Math.Min(c, s.Seconds + p.SecondsIncrement) : s.Seconds + p.SecondsIncrement;
                return new(s with { Seconds = next, ConsecutiveMisses = 0 }, Outcome.TimeUp, $"+{next - s.Seconds} s");
            }
            if (distance)
            {
                if (p.MaxDistanceMi is { } cap && s.DistanceMi >= cap)
                    return new(s with { ConsecutiveMisses = 0 }, Outcome.AtCap, $"At {Format.Miles(cap)} mi cap. Try a faster pace");
                var mi = s.DistanceMi + p.DistanceIncrementMi;
                if (p.MaxDistanceMi is { } c) mi = Math.Min(c, mi);
                return new(s with { DistanceMi = mi, ConsecutiveMisses = 0 }, Outcome.Increase, $"+{Format.Miles(mi - s.DistanceMi)} mi");
            }
            if (p.Rule == RuleType.DoubleProgression)
            {
                if (s.Reps >= p.RepsMax)
                {
                    var w = round(usedWeight + p.IncrementLb);
                    return new(s with { WeightLb = w, Reps = p.RepsMin, ConsecutiveMisses = 0 }, Outcome.Increase,
                        $"Top of range: +{Format.Lb(w - usedWeight)} lb, back to {p.RepsMin} reps");
                }
                return new(s with { WeightLb = usesWeight ? usedWeight : s.WeightLb, Reps = s.Reps + 1, ConsecutiveMisses = 0 },
                    Outcome.RepUp, "+1 rep");
            }
            if (addsReps)
            {
                // Same weight next time (what was actually used if it was lighter), more reps.
                var keep = usesWeight ? round(usedWeight) : s.WeightLb;
                if (p.MaxReps is { } cap && s.Reps >= cap)
                    return new(s with { WeightLb = keep, ConsecutiveMisses = 0 }, Outcome.AtCap, $"At {cap} reps cap. Add weight when you're ready");
                var reps = p.MaxReps is { } c ? Math.Min(c, s.Reps + p.RepIncrement) : s.Reps + p.RepIncrement;
                return new(s with { WeightLb = keep, Reps = reps, ConsecutiveMisses = 0 }, Outcome.RepUp,
                    $"+{reps - s.Reps} rep{(reps - s.Reps == 1 ? "" : "s")}");
            }
            var nw = round(usedWeight + p.IncrementLb);
            return new(s with { WeightLb = nw, ConsecutiveMisses = 0 }, Outcome.Increase, $"+{Format.Lb(nw - usedWeight)} lb");
        }

        // Missed. If the lifter deliberately went lighter, just adopt what they used.
        if (usesWeight && !time && usedWeight < targetWeight)
            return new(s with { WeightLb = round(usedWeight) }, Outcome.Hold, "Lighter than planned. Holding");

        return Missed(s.ConsecutiveMisses + 1, feel is { } f0 && effect == FeelEffect.Miss ? Feels.Label(f0) : null);

        // A miss, by the sets or by the rating (named in the reason): same target, or a deload at the Nth in a row [PROG-04, PROG-10].
        ProgressionResult Missed(int misses, string? why)
        {
            var lead = why is null ? "" : why + ": ";
            if (misses >= p.MissesBeforeDeload)
            {
                var what = why is null ? $"{misses} misses" : $"{why}, {misses} misses in a row";
                var f = 1m - p.DeloadPercent / 100m;
                if (time)
                    return new(s with { Seconds = Math.Max(5, (int)Math.Round(s.Seconds * f)), ConsecutiveMisses = 0 },
                        Outcome.Deload, $"{what}: −{p.DeloadPercent}%");
                if (distance)
                    return new(s with { DistanceMi = Math.Max(0.1m, Math.Round(s.DistanceMi * f, 2)), ConsecutiveMisses = 0 },
                        Outcome.Deload, $"{what}: −{p.DeloadPercent}%");
                if (!usesWeight || addsReps)
                    return new(s with { Reps = Math.Max(1, (int)Math.Round(s.Reps * f)), ConsecutiveMisses = 0 },
                        Outcome.Deload, $"{what}: −{p.DeloadPercent}%");
                var dw = round(Math.Max(usedWeight, targetWeight) * f);
                return new(s with { WeightLb = dw, Reps = p.Rule == RuleType.DoubleProgression ? p.RepsMin : s.Reps, ConsecutiveMisses = 0 },
                    Outcome.Deload, $"{what}: deload {p.DeloadPercent}%");
            }
            var keep = usesWeight && !time && !distance ? round(usedWeight) : s.WeightLb;
            return new(s with { ConsecutiveMisses = misses, WeightLb = why is null ? s.WeightLb : keep }, Outcome.Retry,
                $"{lead}{(why is null ? "Miss" : "miss")} {misses} of {p.MissesBeforeDeload}. Same target");
        }
    }

    private static bool Hit(PerformedSet x)
    {
        if (!x.Completed) return false;
        if (x.TargetDistanceMi is { } td) return (x.ActualDistanceMi ?? 0) >= td;
        if (x.TargetSeconds is { } ts) return (x.ActualSeconds ?? 0) >= ts;
        if (x.TargetReps is { } tr) return (x.ActualReps ?? 0) >= tr;
        return true;
    }

    private static ProgressionResult Wave(LiftPrescription p, LiftState s, bool success, LoadingProfile loading)
    {
        var misses = s.ConsecutiveMisses + (success ? 0 : 1);
        if (s.CycleWeek < 4)
            return new(s with { CycleWeek = s.CycleWeek + 1, ConsecutiveMisses = misses }, Outcome.CycleAdvance,
                $"Week {s.CycleWeek + 1} of the cycle next{(success ? "" : " (missed a set)")}");
        if (misses == 0)
        {
            var tm = s.TrainingMaxLb + p.IncrementLb;
            return new(s with { CycleWeek = 1, ConsecutiveMisses = 0, TrainingMaxLb = tm }, Outcome.Increase,
                $"New cycle: training max +{Format.Lb(p.IncrementLb)} lb");
        }
        return new(s with { CycleWeek = 1, ConsecutiveMisses = 0 }, Outcome.Hold,
            "New cycle: training max held (missed sets this cycle)");
    }

    private static ProgressionResult Tiered(LiftPrescription p, LiftState s, bool success, decimal used,
        List<PerformedSet> working, Func<decimal, decimal> round)
    {
        if (p.Tier == 3)
        {
            var last = working.LastOrDefault();
            if (success && (last?.ActualReps ?? 0) >= 25)
            {
                var w = round(used + p.IncrementLb);
                return new(s with { WeightLb = w }, Outcome.Increase, $"25+ on the last set: +{Format.Lb(w - used)} lb");
            }
            return new(s with { WeightLb = round(used) }, Outcome.Hold, "Hit 25 reps on the last set to move up");
        }
        if (success)
        {
            var w = round(used + p.IncrementLb);
            return new(s with { WeightLb = w }, Outcome.Increase, $"+{Format.Lb(w - used)} lb");
        }
        if (s.TierStage < 2)
            return new(s with { TierStage = s.TierStage + 1 }, Outcome.StageDown, "Missed: same weight, next rep scheme");
        var reset = round(Math.Max(used, s.WeightLb) * 0.85m);
        return new(s with { TierStage = 0, WeightLb = reset }, Outcome.Deload, "Missed final scheme: reset to 85%");
    }
}
