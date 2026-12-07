using Discipline.Core;

namespace Discipline.Core.Tests;

/// <summary>[GOAL-01, GOAL-03, GOAL-05] Goal measurement and forecasting.</summary>
public class GoalTests
{
    private static readonly LiftPrescription Squat5x5 = new()
    {
        Tracking = TrackingType.WeightReps, Equipment = Equipment.Barbell, Rule = RuleType.Linear,
        Sets = 5, RepsMin = 5, RepsMax = 5, IncrementLb = 5,
    };

    private static GoalSet S(decimal w, int r) => new(w, r, null);

    [Fact]
    public void Sets_reps_needs_every_set_at_the_weight()
    {
        var g = new GoalTarget(GoalKind.SetsReps, 315, Reps: 5, Sets: 5);
        Assert.Equal(305, GoalMath.Measure(g, [S(315, 5), S(315, 5), S(315, 5), S(315, 5), S(305, 5)]));
        Assert.False(GoalMath.Met(g, GoalMath.Measure(g, [S(315, 5), S(315, 5), S(315, 5), S(315, 5), S(305, 5)])));
        Assert.True(GoalMath.Met(g, GoalMath.Measure(g, Enumerable.Repeat(S(315, 5), 5))));
        // Short reps don't count, and too few sets measure nothing.
        Assert.Null(GoalMath.Measure(g, [S(315, 4), S(315, 5), S(315, 5), S(315, 5), S(315, 5)]));
        Assert.Equal("5 × 5 @ 315 lb", g.Describe());
    }

    [Fact]
    public void Other_kinds_measure_their_best_set()
    {
        Assert.Equal(262.5m, GoalMath.Measure(new(GoalKind.E1rm, 300), [S(225, 5), S(185, 8)]));
        Assert.Equal(12, GoalMath.Measure(new(GoalKind.Reps, Reps: 15), [new(null, 12, null), new(null, 9, null)]));
        // A weighted reps goal only counts sets with at least that much added.
        Assert.Equal(6, GoalMath.Measure(new(GoalKind.Reps, 25, Reps: 10), [new(null, 15, null), new(25, 6, null)]));
        Assert.Equal(95, GoalMath.Measure(new(GoalKind.Time, Seconds: 120), [new(null, null, 60), new(null, null, 95)]));
    }

    [Fact] // GOAL-03 acceptance: 300 → 305 → 310 → 315 is the 4th session
    public void Plan_forecast_simulates_the_programs_rule()
    {
        var g = new GoalTarget(GoalKind.SetsReps, 315, Reps: 5, Sets: 5);
        Assert.Equal(4, GoalMath.SessionsToGoal(g, Squat5x5, LiftState.Initial(Squat5x5, 300), LoadingProfile.Default));
        Assert.Equal(1, GoalMath.SessionsToGoal(g, Squat5x5, LiftState.Initial(Squat5x5, 315), LoadingProfile.Default));
    }

    [Fact]
    public void Plan_forecast_is_null_when_the_rule_does_not_progress()
    {
        var manual = Squat5x5 with { Rule = RuleType.None };
        var g = new GoalTarget(GoalKind.SetsReps, 315, Reps: 5, Sets: 5);
        Assert.Null(GoalMath.SessionsToGoal(g, manual, LiftState.Initial(manual, 300), LoadingProfile.Default));
        // A capped hold never passes its cap.
        var plank = new LiftPrescription { Tracking = TrackingType.Time, Rule = RuleType.Time, Sets = 3, Seconds = 60, SecondsIncrement = 5, MaxSeconds = 90 };
        Assert.Null(GoalMath.SessionsToGoal(new(GoalKind.Time, Seconds: 120), plank, LiftState.Initial(plank, 0), LoadingProfile.Default));
        Assert.Equal(7, GoalMath.SessionsToGoal(new(GoalKind.Time, Seconds: 90), plank, LiftState.Initial(plank, 0), LoadingProfile.Default));
    }

    [Fact]
    public void Wave_programs_reach_an_e1rm_goal_through_training_max_raises()
    {
        var wave = Squat5x5 with { Rule = RuleType.Wave, IncrementLb = 10 };
        var state = LiftState.Initial(wave, 0, trainingMaxLb: 300);
        // Week 3's top set is 95% × 1 of the training max: 285 at TM 300. Each clean cycle adds 10 lb.
        var n = GoalMath.SessionsToGoal(new(GoalKind.E1rm, 320), wave, state, LoadingProfile.Default);
        Assert.NotNull(n);
        var plan = GoalMath.Simulate(wave, state, LoadingProfile.Default).ElementAt(n!.Value - 1);
        Assert.True(GoalMath.Measure(new(GoalKind.E1rm, 320), GoalMath.AsDone(plan)) >= 320);
    }

    [Fact]
    public void Trend_projects_the_recent_rate()
    {
        var today = new DateOnly(2026, 12, 7);
        GoalPoint P(int daysAgo, decimal v) => new(today.AddDays(-daysAgo), v);
        var t = GoalMath.Trend([P(14, 200), P(7, 210), P(0, 220)], today, 250)!;
        Assert.Equal(10, t.PerWeek);
        Assert.Equal(today.AddDays(21), t.Eta);

        Assert.Null(GoalMath.Trend([P(7, 200), P(0, 220)], today, 250));           // too few points
        Assert.Null(GoalMath.Trend([P(6, 200), P(3, 210), P(0, 220)], today, 250)); // under two weeks
        Assert.Null(GoalMath.Trend([P(14, 220), P(7, 210), P(0, 200)], today, 250)!.Eta); // going backwards
        Assert.Equal(today, GoalMath.Trend([P(14, 200), P(7, 240), P(0, 260)], today, 250)!.Eta); // already there
    }
}
