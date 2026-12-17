using Discipline.Core;

namespace Discipline.Core.Tests;

/// <summary>[CAR-01..04, BW-02, TRD-01, TOD-01] Pace, calories, run progression, weight trends and periods.</summary>
public class CardioTests
{
    private static readonly CalorieSettings Lb180 = new() { BodyLb = 180 };

    [Fact] // CAR-01 acceptance: 3.1 mi in 27:00 is 8:43 /mi
    public void Pace_is_time_per_mile()
    {
        Assert.Equal("8:43 /mi", Cardio.Pace(3.1m, 27 * 60));
        Assert.Equal(523, Cardio.PaceSeconds(3.1m, 1620));
        Assert.Null(Cardio.Pace(0, 600));
        Assert.Null(Cardio.Pace(3, null));
        Assert.Equal("1:05:30", Format.Duration(3930));
        Assert.Equal("3.1", Format.Miles(3.10m));
        Assert.Equal("0.25", Format.Miles(0.25m));
    }

    [Fact] // CAR-03 and CAR-04 acceptance
    public void Calories_follow_the_ACSM_equations_and_the_settings()
    {
        // 6 mph running: VO2 = 0.2 × 160.9 + 3.5 = 35.7 ml/kg/min; × 81.6 kg × 5 kcal/L × 30 min.
        Assert.Equal(437, Cardio.Calories(Gait.Run, 3, 1800, 0, Lb180));
        Assert.Equal(394, Cardio.Calories(Gait.Run, 3, 1800, 0, Lb180 with { Net = true }));
        Assert.Equal(481, Cardio.Calories(Gait.Run, 3, 1800, 0, Lb180 with { AdjustPct = 10 }));
        // Grade adds cost; the treadmill grade only applies to treadmill exercises.
        var incline = Lb180 with { TreadmillGradePct = 5 };
        Assert.True(Cardio.Calories("Treadmill Run", 3, 1800, incline) > Cardio.Calories("Run", 3, 1800, incline));
        Assert.Equal(437, Cardio.Calories("Run", 3, 1800, incline));
        // Walking at 3 mph: 0.1 × 80.5 + 3.5 = 11.55 ml/kg/min × 81.65 kg × 5 × 40 min = 188.6.
        Assert.Equal(189, Cardio.Calories(Gait.Walk, 2, 2400, 0, Lb180));
        Assert.Equal(Gait.Walk, Cardio.GaitOf("Treadmill Walk"));
        Assert.Equal(Gait.Walk, Cardio.GaitOf("Hike"));
        Assert.Equal(Gait.Run, Cardio.GaitOf("Trail Run"));
        // Speed decides outside 3.7–5 mph whatever the name says.
        Assert.Equal(Cardio.Vo2(6, 0, Gait.Run), Cardio.Vo2(6, 0, Gait.Walk));
        Assert.Equal(0, Cardio.Calories(Gait.Run, 3, 0, 0, Lb180));
    }

    private static readonly LiftPrescription Run = new()
    {
        Tracking = TrackingType.Distance, Equipment = Equipment.Bodyweight, Rule = RuleType.Linear,
        Sets = 1, DistanceMi = 2, DistanceIncrementMi = 0.25m, MaxDistanceMi = 3,
    };

    private static List<PerformedSet> Ran(IEnumerable<PlannedSet> plan, decimal? miles = null, int? seconds = null) =>
        plan.Select(p => new PerformedSet(p.Kind, null, null, p.Seconds, null, null, seconds ?? p.Seconds ?? 1200, true,
            p.DistanceMi, miles ?? p.DistanceMi)).ToList();

    [Fact] // CAR-02 acceptance: 2 mi, +0.25 a session, cap 3
    public void A_run_adds_distance_up_to_its_cap()
    {
        var s = LiftState.Initial(Run, 0);
        var plan = SetPlanner.Plan(Run, s);
        Assert.Equal(2m, Assert.Single(plan).DistanceMi);
        Assert.Null(plan[0].Seconds);

        var r = ProgressionEngine.Evaluate(Run, s, Ran(plan));
        Assert.Equal(Outcome.Increase, r.Outcome);
        Assert.Equal(2.25m, r.Next.DistanceMi);
        Assert.Equal("+0.25 mi", r.Reason);

        var at = s with { DistanceMi = 2.9m };
        Assert.Equal(3m, ProgressionEngine.Evaluate(Run, at, Ran(SetPlanner.Plan(Run, at))).Next.DistanceMi);
        var cap = ProgressionEngine.Evaluate(Run, s with { DistanceMi = 3 }, Ran(SetPlanner.Plan(Run, s with { DistanceMi = 3 })));
        Assert.Equal(Outcome.AtCap, cap.Outcome);

        // Short of the distance: same target, and a deload after three misses.
        var miss = ProgressionEngine.Evaluate(Run, s, Ran(plan, miles: 1.5m));
        Assert.Equal(Outcome.Retry, miss.Outcome);
        var deload = ProgressionEngine.Evaluate(Run, s with { ConsecutiveMisses = 2 }, Ran(plan, miles: 1.5m));
        Assert.Equal(Outcome.Deload, deload.Outcome);
        Assert.Equal(1.8m, deload.Next.DistanceMi);
    }

    [Fact] // CAR-02: a time target, +1 min a session
    public void A_run_can_add_time_instead()
    {
        var p = Run with { Rule = RuleType.Time, DistanceMi = 0, Seconds = 1200, SecondsIncrement = 60, MaxSeconds = 1800 };
        var s = LiftState.Initial(p, 0);
        var plan = SetPlanner.Plan(p, s);
        Assert.Equal(1200, plan[0].Seconds);
        Assert.Null(plan[0].DistanceMi);
        var r = ProgressionEngine.Evaluate(p, s, Ran(plan, miles: 2.1m));
        Assert.Equal(Outcome.TimeUp, r.Outcome);
        Assert.Equal(1260, r.Next.Seconds);
        Assert.Equal(Outcome.Retry, ProgressionEngine.Evaluate(p, s, Ran(plan, seconds: 1100)).Outcome);
    }

    [Fact] // GOAL-01 for runs: the longest run
    public void A_distance_goal_counts_the_longest_run()
    {
        var g = new GoalTarget(GoalKind.Distance, DistanceMi: 3.1m);
        Assert.Equal("3.1 mi", g.Describe());
        Assert.Equal(2.5m, GoalMath.Measure(g, [new(null, null, 1500, 2.5m), new(null, null, 600, 1m)]));
        // 2 mi + 0.25 a session reaches 3.1 on the 6th run (2, 2.25, 2.5, 2.75, 3, 3.25).
        var noCap = Run with { MaxDistanceMi = null };
        Assert.Equal(6, GoalMath.SessionsToGoal(g, noCap, LiftState.Initial(noCap, 0), LoadingProfile.Default));
    }

    [Fact] // BW-02: sensor units become lb
    public void Sensor_readings_convert_to_lb()
    {
        Assert.Equal(181.9m, WeightTrends.ToLb(82.5m, "kg"));
        Assert.Equal(181.9m, WeightTrends.ToLb(181.94m, "lb"));
        Assert.Equal(182m, WeightTrends.ToLb(13m, "st"));
        Assert.Null(WeightTrends.ToLb(70, "%"));
    }

    [Fact] // TRD-01 acceptance: losing 4 lb over 4 weeks is −4 lb, −1 lb/wk
    public void Weight_trend_reports_change_rate_and_average()
    {
        var today = new DateOnly(2026, 12, 8);
        var period = Periods.Of("4w", today);
        var readings = Enumerable.Range(0, 28).Select(i => (today.AddDays(-27 + i), 184m - 4m * i / 27)).ToList();
        readings.Add((today.AddDays(-60), 190m)); // before the period
        var t = WeightTrends.Compute(readings, period)!;
        Assert.Equal(184m, t.First);
        Assert.Equal(180m, t.Last);
        Assert.Equal(-4m, t.Change);
        Assert.Equal(-1m, t.PerWeek);
        Assert.Equal(28, t.Daily.Count);
        Assert.Equal(180m, t.Low);
        // The 7-day average lags the readings on the way down.
        Assert.True(t.Smoothed[^1].Lb > t.Last);
        Assert.Null(WeightTrends.Compute(readings, Periods.Of("7d", today.AddDays(-40))));
    }

    [Fact] // TOD-01
    public void Periods_start_where_the_menu_says()
    {
        var tue = new DateOnly(2026, 12, 8);
        Assert.Equal(new DateOnly(2026, 12, 7), Periods.Of("week", tue).From);
        Assert.Equal(new DateOnly(2026, 12, 2), Periods.Of("7d", tue).From);
        Assert.Equal(new DateOnly(2026, 9, 9), Periods.Of("3m", tue).From);
        Assert.Null(Periods.Of("all", tue).From);
        var since = Periods.Of("since", tue, new DateOnly(2026, 11, 1));
        Assert.Equal(new DateOnly(2026, 11, 1), since.From);
        Assert.Equal("Since Nov 1", Periods.Label(since));
        Assert.Equal("Last 3 months", Periods.Label(Periods.Of("3m", tue)));
        Assert.True(Periods.Of("6m", tue).ByMonth(tue));
        Assert.False(Periods.Of("3m", tue).ByMonth(tue));
    }
}

/// <summary>[CAR-05, CAR-06, NUT-01] Calorie methods, settable constants, strength and food.</summary>
public class CalorieMethodTests
{
    private static readonly CalorieSettings Lb180 = new() { BodyLb = 180 };

    [Fact] // CAR-05 acceptance: per mile
    public void Per_mile_counts_distance_only()
    {
        var c = Lb180 with { Method = CalorieMethod.PerMile };
        Assert.Equal(300, Cardio.Calories("Run", 3, 1800, c));
        Assert.Equal(160, Cardio.Calories("Walk", 2, 2400, c));
        Assert.Equal(300, Cardio.Calories("Run", 3, 0, c)); // no time needed
        Assert.Equal(330, Cardio.Calories("Run", 3, 1800, c with { RunKcalPerMile = 110 }));
    }

    [Fact] // CAR-05 acceptance: the ACSM constants
    public void Acsm_constants_can_be_changed()
    {
        // 2 mi in 26:05 is 4.6 mph: a walk by default, a run once runs start above 4.5 mph.
        var walk = Cardio.Calories("Walk", 2, 1565, Lb180);
        var asRun = Cardio.Calories("Walk", 2, 1565, Lb180 with { RunMinMph = 4.5m });
        Assert.True(asRun > walk);
        Assert.Equal(Cardio.Calories("Run", 2, 1565, Lb180), asRun);
        // Below the walking limit a run uses the walking equation.
        Assert.Equal(Cardio.Calories("Walk", 2, 1800, Lb180 with { WalkMaxMph = 4.5m }), Cardio.Calories("Run", 2, 1800, Lb180 with { WalkMaxMph = 4.5m }));
        Assert.Equal(424, Cardio.Calories(Gait.Run, 3, 1800, 0, Lb180 with { KcalPerLitre = 4.85m }));
        Assert.True(Cardio.Calories("Hike", 3, 3600, Lb180 with { HikeGradePct = 8 }) > Cardio.Calories("Walk", 3, 3600, Lb180 with { HikeGradePct = 8 }));
    }

    [Fact] // CAR-06 acceptance: 60 minutes at MET 5
    public void Strength_counts_by_met()
    {
        Assert.Equal(408, Cardio.StrengthCalories(3600, Lb180));
        Assert.Equal(327, Cardio.StrengthCalories(3600, Lb180 with { Net = true }));
        Assert.Equal(0, Cardio.StrengthCalories(3600, Lb180 with { StrengthMet = 0 }));
        Assert.Equal(204, Cardio.StrengthCalories(1800, Lb180));
    }

    [Fact] // NUT-01 acceptance
    public void Kcal_come_from_macros()
    {
        Assert.Equal(495, Nutrition.KcalFromMacros(40, 50, 15));
        Assert.Equal(120, Nutrition.KcalFromMacros(30, null, null));
        Assert.Null(Nutrition.KcalFromMacros(null, null, null));
    }
}

/// <summary>[NUT-03] Net calories on Today.</summary>
public class CalorieBalanceTests
{
    [Fact] // NUT-03 acceptance: 2,400 target, 1,850 eaten, 450 burned
    public void Net_is_eaten_less_burned_against_the_target_plus_burned()
    {
        var b = new CalorieBalance(1850, 450, 2400);
        Assert.Equal((1400, 2850, 1000), (b.Net, b.Allowed, b.Left));
        Assert.Equal((1400, 450, 0), (b.NetPart, b.BurnedOffPart, b.OverPart));
        Assert.Equal(b.Eaten, b.NetPart + b.BurnedOffPart + b.OverPart); // the bar shows all that was eaten
        Assert.Equal(2850, b.Scale);
        Assert.Equal(49.12m, b.Pct(b.NetPart));
    }

    [Theory]
    [InlineData(3100, 450, 2400, 2400, 450, 250)] // over: the bar runs to what was eaten
    [InlineData(300, 450, 2400, 0, 300, 0)]       // burned more than eaten: net is negative
    [InlineData(0, 0, 2400, 0, 0, 0)]
    public void The_bar_parts_add_up_to_what_was_eaten(int eaten, int burned, int target, int net, int off, int over)
    {
        var b = new CalorieBalance(eaten, burned, target);
        Assert.Equal((net, off, over), (b.NetPart, b.BurnedOffPart, b.OverPart));
        Assert.Equal(eaten, b.NetPart + b.BurnedOffPart + b.OverPart);
        Assert.Equal(Math.Max(eaten, target + burned), b.Scale);
    }
}

/// <summary>[BW-04] Basal metabolic rate.</summary>
public class BmrTests
{
    [Fact] // BW-04 acceptance: 180 lb, 5 ft 10 in, 40 years
    public void Mifflin_St_Jeor_from_lb_and_inches()
    {
        // 10 × 81.65 kg + 6.25 × 177.8 cm − 5 × 40 + 5 = 1,732.8
        Assert.Equal(1733, Bmr.MifflinStJeor(180, 70, 40, Sex.Male));
        Assert.Equal(1567, Bmr.MifflinStJeor(180, 70, 40, Sex.Female));
        Assert.Equal(1683, Bmr.MifflinStJeor(180, 70, 50, Sex.Male)); // 5 a year less
    }

    [Fact]
    public void Age_counts_whole_years_and_height_reads_in_feet()
    {
        Assert.Equal(40, Bmr.Age(new DateOnly(1986, 12, 9), new DateOnly(2026, 12, 9)));
        Assert.Equal(39, Bmr.Age(new DateOnly(1986, 12, 10), new DateOnly(2026, 12, 9)));
        Assert.Equal("5′ 10″", Bmr.Height(70));
        Assert.Equal("6′ 0″", Bmr.Height(72));
        Assert.Equal("5′ 9.5″", Bmr.Height(69.5m));
    }
}

/// <summary>[HIS-06] Running records: which runs count, and the time for each distance at the run's average pace.</summary>
public class RunRecordsTests
{
    private static RunDistance D(string key) => RunRecords.Distances.Single(d => d.Key == key);

    [Fact]
    public void A_run_counts_for_every_distance_it_covers_at_its_average_pace()
    {
        Assert.Equal(480, RunRecords.TimeFor(D("mile"), 3.2m, 1536));  // 8:00 /mi
        Assert.Equal(1491, RunRecords.TimeFor(D("5k"), 3.2m, 1536));   // 24:51
        Assert.Null(RunRecords.TimeFor(D("10k"), 3.2m, 1536));
        Assert.Equal(1500, RunRecords.TimeFor(D("5k"), 3.1m, 1497));  // 3.1 mi is a 5K, scaled up to the full distance
        Assert.Null(RunRecords.TimeFor(D("5k"), 3.0m, 1440));         // more than 1 % short
        Assert.Equal(13 * 3600 / 13, RunRecords.TimeFor(D("half"), 13.1094m, 3600));
        Assert.Null(RunRecords.TimeFor(D("mile"), 1m, 60));            // 1:00 /mi is a typo
        Assert.Null(RunRecords.TimeFor(D("mile"), 1m, 0));
    }

    [Fact]
    public void Runs_and_jogs_count_walks_and_others_dont()
    {
        Assert.True(RunRecords.Counts("Run"));
        Assert.True(RunRecords.Counts("Treadmill Run"));
        Assert.True(RunRecords.Counts("Morning jog"));
        Assert.False(RunRecords.Counts("Walk"));
        Assert.False(RunRecords.Counts("Hike"));
        Assert.False(RunRecords.Counts("Bike"));
        Assert.False(RunRecords.Counts("Run/walk intervals"));
    }
}

/// <summary>[LOG-09] Times typed for the workout clock.</summary>
public class ClockParseTests
{
    [Theory]
    [InlineData("45", 2700)]
    [InlineData("28:30", 1710)]       // m:ss, as the clock shows it
    [InlineData("1:05:30", 3930)]
    [InlineData("90:00", 5400)]
    [InlineData("1h 5m", 3900)]
    [InlineData("45 min", 2700)]
    [InlineData("30s", 30)]
    [InlineData(" 0.5 ", 30)]
    public void Times_parse_to_seconds(string text, int seconds) => Assert.Equal(seconds, Format.ParseClock(text));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("28:75")]   // no 75 seconds
    [InlineData("0")]
    [InlineData("25:00:00")] // over a day
    [InlineData("1:2:3:4")]
    public void Nonsense_is_null(string text) => Assert.Null(Format.ParseClock(text));
}
