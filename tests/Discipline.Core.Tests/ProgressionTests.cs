using Discipline.Core;

namespace Discipline.Core.Tests;

/// <summary>[PROG-01..07] success / miss / deload / rounding for every rule.</summary>
public class ProgressionTests
{
    private static List<PerformedSet> Done(IEnumerable<PlannedSet> plan, Func<PlannedSet, int, (decimal? w, int? r, int? s, bool done)>? f = null)
        => plan.Select((p, i) =>
        {
            var (w, r, s, d) = f?.Invoke(p, i) ?? (p.WeightLb, p.Reps, p.Seconds, true);
            return new PerformedSet(p.Kind, p.WeightLb, p.Reps, p.Seconds, w, r, s, d);
        }).ToList();

    private static readonly LiftPrescription Squat5x5 = new()
    {
        Tracking = TrackingType.WeightReps, Equipment = Equipment.Barbell, Rule = RuleType.Linear,
        Sets = 5, RepsMin = 5, RepsMax = 5, IncrementLb = 5,
    };

    [Fact]
    public void Linear_success_adds_increment() // PROG-01 acceptance: 235 → 240
    {
        var s = LiftState.Initial(Squat5x5, 235);
        var r = ProgressionEngine.Evaluate(Squat5x5, s, Done(SetPlanner.Plan(Squat5x5, s)));
        Assert.Equal(Outcome.Increase, r.Outcome);
        Assert.Equal(240, r.Next.WeightLb);
        Assert.Equal("+5 lb", r.Reason);
    }

    [Fact]
    public void Linear_miss_retries_then_deloads_on_third() // PROG-04
    {
        var s = LiftState.Initial(Squat5x5, 235);
        Func<PlannedSet, int, (decimal?, int?, int?, bool)> missLast = (p, i) => (p.WeightLb, i == 4 ? 3 : p.Reps, null, true);

        var r1 = ProgressionEngine.Evaluate(Squat5x5, s, Done(SetPlanner.Plan(Squat5x5, s), missLast));
        Assert.Equal(Outcome.Retry, r1.Outcome);
        Assert.Equal(235, r1.Next.WeightLb);
        Assert.Equal(1, r1.Next.ConsecutiveMisses);

        var r2 = ProgressionEngine.Evaluate(Squat5x5, r1.Next, Done(SetPlanner.Plan(Squat5x5, r1.Next), missLast));
        Assert.Equal(Outcome.Retry, r2.Outcome);

        var r3 = ProgressionEngine.Evaluate(Squat5x5, r2.Next, Done(SetPlanner.Plan(Squat5x5, r2.Next), missLast));
        Assert.Equal(Outcome.Deload, r3.Outcome);
        Assert.Equal(210, r3.Next.WeightLb); // 235 × 0.9 = 211.5 → 210 (barbell, 5 lb steps)
        Assert.Equal(0, r3.Next.ConsecutiveMisses);
    }

    [Fact]
    public void Linear_success_resets_miss_count()
    {
        var s = LiftState.Initial(Squat5x5, 235) with { ConsecutiveMisses = 2 };
        var r = ProgressionEngine.Evaluate(Squat5x5, s, Done(SetPlanner.Plan(Squat5x5, s)));
        Assert.Equal(0, r.Next.ConsecutiveMisses);
    }

    [Fact]
    public void Linear_uses_actual_weight_when_lifter_went_heavier()
    {
        var s = LiftState.Initial(Squat5x5, 45);
        var r = ProgressionEngine.Evaluate(Squat5x5, s, Done(SetPlanner.Plan(Squat5x5, s), (p, _) => (135, p.Reps, null, true)));
        Assert.Equal(140, r.Next.WeightLb);
    }

    [Fact]
    public void Linear_lighter_than_planned_and_missed_holds_at_used_weight_without_counting_a_miss()
    {
        var s = LiftState.Initial(Squat5x5, 235);
        var r = ProgressionEngine.Evaluate(Squat5x5, s, Done(SetPlanner.Plan(Squat5x5, s), (p, i) => (225, i == 4 ? 4 : 5, null, true)));
        Assert.Equal(Outcome.Hold, r.Outcome);
        Assert.Equal(225, r.Next.WeightLb);
        Assert.Equal(0, r.Next.ConsecutiveMisses);
    }

    [Fact]
    public void Incomplete_sets_count_as_a_miss()
    {
        var s = LiftState.Initial(Squat5x5, 235);
        var r = ProgressionEngine.Evaluate(Squat5x5, s, Done(SetPlanner.Plan(Squat5x5, s), (p, i) => (p.WeightLb, p.Reps, null, i < 3)));
        Assert.Equal(Outcome.Retry, r.Outcome);
    }

    [Fact]
    public void Skipped_exercise_changes_nothing()
    {
        var s = LiftState.Initial(Squat5x5, 235);
        var r = ProgressionEngine.Evaluate(Squat5x5, s, Done(SetPlanner.Plan(Squat5x5, s), (p, _) => (p.WeightLb, p.Reps, null, false)));
        Assert.Equal(Outcome.None, r.Outcome);
        Assert.Equal(s, r.Next);
    }

    [Fact]
    public void Warmup_sets_are_ignored_for_success()
    {
        var p = Squat5x5 with { AutoWarmup = true };
        var s = LiftState.Initial(p, 235);
        var plan = SetPlanner.Plan(p, s);
        Assert.Contains(plan, x => x.Kind == SetKind.Warmup);
        var r = ProgressionEngine.Evaluate(p, s, Done(plan, (x, _) => (x.WeightLb, x.Kind == SetKind.Warmup ? 0 : x.Reps, null, true)));
        Assert.Equal(Outcome.Increase, r.Outcome);
    }

    private static readonly LiftPrescription Bss = new()
    {
        Tracking = TrackingType.WeightReps, Equipment = Equipment.Dumbbell, Rule = RuleType.DoubleProgression,
        Sets = 3, RepsMin = 8, RepsMax = 12, IncrementLb = 5,
    };

    [Fact]
    public void Double_adds_a_rep_until_top_of_range_then_weight()
    {
        var s = LiftState.Initial(Bss, 40);
        Assert.Equal(8, s.Reps);
        for (var expected = 9; expected <= 12; expected++)
        {
            var r = ProgressionEngine.Evaluate(Bss, s, Done(SetPlanner.Plan(Bss, s)));
            Assert.Equal(Outcome.RepUp, r.Outcome);
            Assert.Equal(expected, r.Next.Reps);
            Assert.Equal(40, r.Next.WeightLb);
            s = r.Next;
        }
        var top = ProgressionEngine.Evaluate(Bss, s, Done(SetPlanner.Plan(Bss, s)));
        Assert.Equal(Outcome.Increase, top.Outcome);
        Assert.Equal(45, top.Next.WeightLb);
        Assert.Equal(8, top.Next.Reps);
    }

    [Fact]
    public void Double_deload_resets_reps_to_bottom()
    {
        var s = LiftState.Initial(Bss, 40) with { Reps = 11, ConsecutiveMisses = 2 };
        var r = ProgressionEngine.Evaluate(Bss, s, Done(SetPlanner.Plan(Bss, s), (p, i) => (p.WeightLb, i == 2 ? 10 : p.Reps, null, true)));
        Assert.Equal(Outcome.Deload, r.Outcome);
        Assert.Equal(35, r.Next.WeightLb); // 40 × 0.9 = 36 → 35
        Assert.Equal(8, r.Next.Reps);
    }

    private static readonly LiftPrescription Plank = new()
    {
        Tracking = TrackingType.Time, Equipment = Equipment.Bodyweight, Rule = RuleType.Time,
        Sets = 3, Seconds = 60, SecondsIncrement = 5, MaxSeconds = 70,
    };

    [Fact]
    public void Time_adds_seconds_up_to_cap()
    {
        var s = LiftState.Initial(Plank, 0);
        var r1 = ProgressionEngine.Evaluate(Plank, s, Done(SetPlanner.Plan(Plank, s)));
        Assert.Equal((Outcome.TimeUp, 65), (r1.Outcome, r1.Next.Seconds));
        var r2 = ProgressionEngine.Evaluate(Plank, r1.Next, Done(SetPlanner.Plan(Plank, r1.Next)));
        Assert.Equal(70, r2.Next.Seconds);
        var r3 = ProgressionEngine.Evaluate(Plank, r2.Next, Done(SetPlanner.Plan(Plank, r2.Next)));
        Assert.Equal((Outcome.AtCap, 70), (r3.Outcome, r3.Next.Seconds));
    }

    [Fact]
    public void Time_short_hold_is_a_miss()
    {
        var s = LiftState.Initial(Plank, 0);
        var r = ProgressionEngine.Evaluate(Plank, s, Done(SetPlanner.Plan(Plank, s), (p, i) => (null, null, i == 2 ? 45 : 60, true)));
        Assert.Equal(Outcome.Retry, r.Outcome);
        Assert.Equal(60, r.Next.Seconds);
    }

    [Fact]
    public void Bodyweight_reps_linear_adds_reps()
    {
        var p = new LiftPrescription { Tracking = TrackingType.Reps, Equipment = Equipment.Bodyweight, Rule = RuleType.Linear, Sets = 3, RepsMin = 8, RepsMax = 8, RepIncrement = 1 };
        var s = LiftState.Initial(p, 0);
        var r = ProgressionEngine.Evaluate(p, s, Done(SetPlanner.Plan(p, s)));
        Assert.Equal((Outcome.RepUp, 9), (r.Outcome, r.Next.Reps));
    }

    [Fact]
    public void Bodyweight_double_progression_adds_external_weight_at_top()
    {
        var p = new LiftPrescription { Tracking = TrackingType.Reps, Equipment = Equipment.Bodyweight, Rule = RuleType.DoubleProgression, Sets = 3, RepsMin = 6, RepsMax = 10, IncrementLb = 5 };
        var s = LiftState.Initial(p, 0) with { Reps = 10 };
        var r = ProgressionEngine.Evaluate(p, s, Done(SetPlanner.Plan(p, s)));
        Assert.Equal(Outcome.Increase, r.Outcome);
        Assert.Equal(5, r.Next.WeightLb);
        Assert.Equal(6, r.Next.Reps);
    }

    private static readonly LiftPrescription Wave531 = new()
    {
        Tracking = TrackingType.WeightReps, Equipment = Equipment.Barbell, Rule = RuleType.Wave, IncrementLb = 10,
    };

    [Fact]
    public void Wave_plans_percentages_of_training_max()
    {
        var s = LiftState.Initial(Wave531, 0, trainingMaxLb: 300);
        var w1 = SetPlanner.Plan(Wave531, s);
        Assert.Equal([195m, 225m, 255m], w1.Select(x => x.WeightLb!.Value));
        Assert.Equal(SetKind.Amrap, w1[^1].Kind);
        var w4 = SetPlanner.Plan(Wave531, s with { CycleWeek = 4 });
        Assert.All(w4, x => Assert.Equal(SetKind.Working, x.Kind));
        Assert.Equal(180m, w4[^1].WeightLb);
    }

    [Fact]
    public void Wave_advances_weeks_and_raises_training_max_after_clean_cycle()
    {
        var s = LiftState.Initial(Wave531, 0, trainingMaxLb: 300);
        for (var week = 1; week <= 3; week++)
        {
            var r = ProgressionEngine.Evaluate(Wave531, s, Done(SetPlanner.Plan(Wave531, s)));
            Assert.Equal(Outcome.CycleAdvance, r.Outcome);
            s = r.Next;
        }
        Assert.Equal(4, s.CycleWeek);
        var end = ProgressionEngine.Evaluate(Wave531, s, Done(SetPlanner.Plan(Wave531, s)));
        Assert.Equal(Outcome.Increase, end.Outcome);
        Assert.Equal((1, 310m), (end.Next.CycleWeek, end.Next.TrainingMaxLb));
    }

    [Fact]
    public void Wave_holds_training_max_if_any_week_missed()
    {
        var s = LiftState.Initial(Wave531, 0, trainingMaxLb: 300);
        var miss = ProgressionEngine.Evaluate(Wave531, s, Done(SetPlanner.Plan(Wave531, s), (p, i) => (p.WeightLb, i == 2 ? 3 : p.Reps, null, true)));
        s = miss.Next;
        for (var i = 0; i < 3; i++) s = ProgressionEngine.Evaluate(Wave531, s, Done(SetPlanner.Plan(Wave531, s))).Next;
        Assert.Equal((1, 300m), (s.CycleWeek, s.TrainingMaxLb));
    }

    [Fact]
    public void Tier1_steps_through_schemes_then_resets_to_85_percent()
    {
        var p = new LiftPrescription { Rule = RuleType.Tiered, Tier = 1, Equipment = Equipment.Barbell, IncrementLb = 10 };
        var s = LiftState.Initial(p, 200);
        Assert.Equal(5, SetPlanner.Plan(p, s).Count);
        Func<PlannedSet, int, (decimal?, int?, int?, bool)> fail = (x, i) => (x.WeightLb, 0, null, true);

        var r1 = ProgressionEngine.Evaluate(p, s, Done(SetPlanner.Plan(p, s), fail));
        Assert.Equal((Outcome.StageDown, 1, 200m), (r1.Outcome, r1.Next.TierStage, r1.Next.WeightLb));
        Assert.Equal(6, SetPlanner.Plan(p, r1.Next).Count);
        var r2 = ProgressionEngine.Evaluate(p, r1.Next, Done(SetPlanner.Plan(p, r1.Next), fail));
        Assert.Equal(10, SetPlanner.Plan(p, r2.Next).Count);
        var r3 = ProgressionEngine.Evaluate(p, r2.Next, Done(SetPlanner.Plan(p, r2.Next), fail));
        Assert.Equal((Outcome.Deload, 0, 170m), (r3.Outcome, r3.Next.TierStage, r3.Next.WeightLb));
    }

    [Fact]
    public void Tier3_moves_up_only_with_25_on_last_set()
    {
        var p = new LiftPrescription { Rule = RuleType.Tiered, Tier = 3, Equipment = Equipment.Cable, Sets = 3, RepsMin = 15, RepsMax = 15, IncrementLb = 5 };
        var s = LiftState.Initial(p, 50);
        var hold = ProgressionEngine.Evaluate(p, s, Done(SetPlanner.Plan(p, s), (x, i) => (x.WeightLb, i == 2 ? 20 : 15, null, true)));
        Assert.Equal(Outcome.Hold, hold.Outcome);
        var up = ProgressionEngine.Evaluate(p, s, Done(SetPlanner.Plan(p, s), (x, i) => (x.WeightLb, i == 2 ? 26 : 15, null, true)));
        Assert.Equal((Outcome.Increase, 55m), (up.Outcome, up.Next.WeightLb));
    }

    [Fact]
    public void None_rule_adopts_what_was_used()
    {
        var p = Squat5x5 with { Rule = RuleType.None };
        var s = LiftState.Initial(p, 100);
        var r = ProgressionEngine.Evaluate(p, s, Done(SetPlanner.Plan(p, s), (x, _) => (110, x.Reps, null, true)));
        Assert.Equal((Outcome.None, 110m), (r.Outcome, r.Next.WeightLb));
    }

    // ───────── PROG-08: Linear by reps alone, at the same weight ─────────

    private static readonly LiftPrescription CurlReps = new()
    {
        Tracking = TrackingType.WeightReps, Equipment = Equipment.Dumbbell, Rule = RuleType.LinearReps,
        Sets = 3, RepsMin = 10, RepsMax = 10, RepIncrement = 1, MaxReps = 12, IncrementLb = 5,
    };

    [Fact]
    public void Linear_reps_adds_reps_at_the_same_weight_up_to_the_cap()
    {
        var s = LiftState.Initial(CurlReps, 25);
        Assert.All(SetPlanner.Plan(CurlReps, s), x => Assert.Equal((25m, 10), (x.WeightLb!.Value, x.Reps!.Value)));
        var r1 = ProgressionEngine.Evaluate(CurlReps, s, Done(SetPlanner.Plan(CurlReps, s)));
        Assert.Equal((Outcome.RepUp, 25m, 11), (r1.Outcome, r1.Next.WeightLb, r1.Next.Reps));
        var r2 = ProgressionEngine.Evaluate(CurlReps, r1.Next, Done(SetPlanner.Plan(CurlReps, r1.Next)));
        Assert.Equal((25m, 12), (r2.Next.WeightLb, r2.Next.Reps));
        var r3 = ProgressionEngine.Evaluate(CurlReps, r2.Next, Done(SetPlanner.Plan(CurlReps, r2.Next)));
        Assert.Equal((Outcome.AtCap, 25m, 12), (r3.Outcome, r3.Next.WeightLb, r3.Next.Reps));
    }

    [Fact]
    public void Linear_reps_miss_repeats_and_three_misses_deload_the_reps()
    {
        var p = CurlReps with { MaxReps = null };
        var s = LiftState.Initial(p, 25) with { Reps = 20 };
        LiftState Miss(LiftState st) => ProgressionEngine.Evaluate(p, st,
            Done(SetPlanner.Plan(p, st), (x, i) => (x.WeightLb, i == 2 ? x.Reps - 3 : x.Reps, null, true))).Next;
        var m1 = Miss(s);
        Assert.Equal((25m, 20, 1), (m1.WeightLb, m1.Reps, m1.ConsecutiveMisses));
        var m3 = Miss(Miss(m1));
        Assert.Equal((25m, 18, 0), (m3.WeightLb, m3.Reps, m3.ConsecutiveMisses)); // 20 × 0.9
    }

    [Fact]
    public void Bodyweight_linear_reps_and_holds_respect_their_caps()
    {
        var pullups = new LiftPrescription { Tracking = TrackingType.Reps, Equipment = Equipment.Bodyweight, Rule = RuleType.Linear, Sets = 3, RepsMin = 8, RepsMax = 8, RepIncrement = 2, MaxReps = 9 };
        var s = LiftState.Initial(pullups, 0);
        var r = ProgressionEngine.Evaluate(pullups, s, Done(SetPlanner.Plan(pullups, s)));
        Assert.Equal(9, r.Next.Reps);
        Assert.Equal(Outcome.AtCap, ProgressionEngine.Evaluate(pullups, r.Next, Done(SetPlanner.Plan(pullups, r.Next))).Outcome);
    }
}
