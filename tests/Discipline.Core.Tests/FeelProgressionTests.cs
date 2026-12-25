namespace Discipline.Core.Tests;

/// <summary>[PROG-10] How an exercise felt holds progress or counts as a miss toward the deload.</summary>
public class FeelProgressionTests
{
    private static List<PerformedSet> AllHit(IEnumerable<PlannedSet> plan) =>
        plan.Select(p => new PerformedSet(p.Kind, p.WeightLb, p.Reps, p.Seconds, p.WeightLb, p.Reps, p.Seconds, true)).ToList();

    private static readonly LiftPrescription Squat5x5 = new()
    {
        Tracking = TrackingType.WeightReps, Equipment = Equipment.Barbell, Rule = RuleType.Linear,
        Sets = 5, RepsMin = 5, RepsMax = 5, IncrementLb = 5,
    };

    private static ProgressionResult Rate(LiftPrescription p, LiftState s, Feel feel) =>
        ProgressionEngine.Evaluate(p, s, AllHit(SetPlanner.Plan(p, s)), null, feel, Feels.DefaultEffect(feel));

    [Fact] // PROG-10 acceptance
    public void Pain_or_bad_form_holds_and_the_third_deloads()
    {
        var s = LiftState.Initial(Squat5x5, 235);
        var r1 = Rate(Squat5x5, s, Feel.Pain);
        Assert.Equal((Outcome.Retry, 235m, 1, "Pain: miss 1 of 3. Same target"), (r1.Outcome, r1.Next.WeightLb, r1.Next.ConsecutiveMisses, r1.Reason));

        var r2 = Rate(Squat5x5, r1.Next, Feel.BadForm);
        Assert.Equal((Outcome.Retry, 2, "Bad form: miss 2 of 3. Same target"), (r2.Outcome, r2.Next.ConsecutiveMisses, r2.Reason));

        var r3 = Rate(Squat5x5, r2.Next, Feel.Pain);
        Assert.Equal((Outcome.Deload, 210m, 0), (r3.Outcome, r3.Next.WeightLb, r3.Next.ConsecutiveMisses)); // 235 × 0.9 → 210
        Assert.Equal("Pain, 3 misses in a row: deload 10%", r3.Reason);
    }

    [Fact] // PROG-10: Off holds without a strike; Good progresses and clears strikes
    public void Off_holds_and_good_progresses()
    {
        var s = LiftState.Initial(Squat5x5, 235) with { ConsecutiveMisses = 1 };
        var off = Rate(Squat5x5, s, Feel.Off);
        Assert.Equal((Outcome.Hold, 235m, 1, "Off: holding the same target"), (off.Outcome, off.Next.WeightLb, off.Next.ConsecutiveMisses, off.Reason));
        var good = Rate(Squat5x5, s, Feel.Good);
        Assert.Equal((Outcome.Increase, 240m, 0), (good.Outcome, good.Next.WeightLb, good.Next.ConsecutiveMisses));
        // Unrated works as before
        Assert.Equal(240m, ProgressionEngine.Evaluate(Squat5x5, s, AllHit(SetPlanner.Plan(Squat5x5, s))).Next.WeightLb);
    }

    [Fact] // PROG-10: missed sets and pain are one miss, not two
    public void A_missed_set_rated_pain_counts_once()
    {
        var s = LiftState.Initial(Squat5x5, 235);
        var sets = SetPlanner.Plan(Squat5x5, s).Select((p, i) => new PerformedSet(p.Kind, p.WeightLb, p.Reps, null, p.WeightLb, i == 4 ? 3 : p.Reps, null, true)).ToList();
        var r = ProgressionEngine.Evaluate(Squat5x5, s, sets, null, Feel.Pain, FeelEffect.Miss);
        Assert.Equal((Outcome.Retry, 1, "Pain: miss 1 of 3. Same target"), (r.Outcome, r.Next.ConsecutiveMisses, r.Reason));
    }

    [Fact] // PROG-10: other rules
    public void Reps_time_wave_and_tiered_follow_the_rating()
    {
        var dp = new LiftPrescription { Rule = RuleType.DoubleProgression, Sets = 3, RepsMin = 8, RepsMax = 12, IncrementLb = 5, Equipment = Equipment.Dumbbell };
        var ds = LiftState.Initial(dp, 50);
        Assert.Equal((Outcome.Hold, 8), (Rate(dp, ds, Feel.Off).Outcome, Rate(dp, ds, Feel.Off).Next.Reps));
        Assert.Equal(9, Rate(dp, ds, Feel.Grind).Next.Reps);

        var plank = new LiftPrescription { Tracking = TrackingType.Time, Rule = RuleType.Linear, Sets = 3, Seconds = 60, SecondsIncrement = 5 };
        var ps = LiftState.Initial(plank, 0);
        Assert.Equal((Outcome.Retry, 60), (Rate(plank, ps, Feel.BadForm).Outcome, Rate(plank, ps, Feel.BadForm).Next.Seconds));

        var wave = new LiftPrescription { Rule = RuleType.Wave, Sets = 3, IncrementLb = 10 };
        var ws = LiftState.Initial(wave, 200, 250) with { CycleWeek = 4 };
        Assert.Equal((Outcome.Hold, 250m), (Rate(wave, ws, Feel.Pain).Outcome, Rate(wave, ws, Feel.Pain).Next.TrainingMaxLb));
        Assert.Equal(260m, Rate(wave, ws, Feel.Great).Next.TrainingMaxLb);

        var t1 = new LiftPrescription { Rule = RuleType.Tiered, Tier = 1, IncrementLb = 5 };
        var ts = LiftState.Initial(t1, 200);
        var a = Rate(t1, ts, Feel.Pain);
        Assert.Equal((Outcome.Retry, 200m, 0, 1), (a.Outcome, a.Next.WeightLb, a.Next.TierStage, a.Next.ConsecutiveMisses));
        var c = Rate(t1, Rate(t1, a.Next, Feel.Pain).Next, Feel.Pain);
        Assert.Equal((Outcome.Deload, 170m), (c.Outcome, c.Next.WeightLb)); // 200 × 0.85
    }

    [Fact] // LOG-10
    public void Ratings_have_labels_and_defaults()
    {
        Assert.Equal(["Easy", "Great", "Good", "Okay", "Grind", "Off", "Bad form", "Pain"], Feels.All.Select(Feels.Label));
        Assert.Equal([Feel.Off, Feel.BadForm, Feel.Pain], Feels.All.Where(f => Feels.DefaultEffect(f) != FeelEffect.Progress));
    }
}
