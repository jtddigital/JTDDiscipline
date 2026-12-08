namespace Discipline.Core;

/// <summary>What a goal measures [GOAL-01].</summary>
public enum GoalKind
{
    /// <summary>Sets × reps at a weight in one session, e.g. 5 × 5 @ 315 lb (1 × 1 is a single).</summary>
    SetsReps,
    /// <summary>Estimated one-rep max (Epley) from any set.</summary>
    E1rm,
    /// <summary>Reps in one set, optionally with added weight.</summary>
    Reps,
    /// <summary>Seconds held in one set.</summary>
    Time,
    /// <summary>Miles in one run or walk [CAR-01].</summary>
    Distance,
}

/// <summary>A goal's target. Unused fields are null.</summary>
public sealed record GoalTarget(GoalKind Kind, decimal? WeightLb = null, int? Reps = null, int? Sets = null, int? Seconds = null, decimal? DistanceMi = null)
{
    /// <summary>The number a measurement must reach: lb for SetsReps and E1rm, reps, or seconds.</summary>
    public decimal Value => Kind switch
    {
        GoalKind.SetsReps or GoalKind.E1rm => WeightLb ?? 0,
        GoalKind.Reps => Reps ?? 0,
        GoalKind.Distance => DistanceMi ?? 0,
        _ => Seconds ?? 0,
    };

    public string Unit => Kind switch { GoalKind.Reps => "reps", GoalKind.Time => "s", GoalKind.Distance => "mi", _ => "lb" };

    /// <summary>"5 × 5 @ 315 lb", "e1RM 405 lb", "20 reps", "2 min".</summary>
    public string Describe() => Kind switch
    {
        GoalKind.SetsReps => $"{Sets ?? 1} × {Reps ?? 1} @ {Format.Lb(WeightLb ?? 0)} lb",
        GoalKind.E1rm => $"e1RM {Format.Lb(WeightLb ?? 0)} lb",
        GoalKind.Reps when WeightLb is > 0 => $"{Reps} reps @ +{Format.Lb(WeightLb.Value)} lb",
        GoalKind.Reps => $"{Reps} reps",
        GoalKind.Distance => $"{Format.Miles(DistanceMi ?? 0)} mi",
        _ => Format.Seconds(Seconds ?? 0),
    };
}

/// <summary>One completed working set, as the goal math sees it.</summary>
public readonly record struct GoalSet(decimal? WeightLb, int? Reps, int? Seconds, decimal? DistanceMi = null);

/// <summary>A dated measurement, for the trend.</summary>
public readonly record struct GoalPoint(DateOnly Date, decimal Value);

/// <summary>The recent rate of progress and where it lands.</summary>
public sealed record GoalTrend(decimal PerWeek, DateOnly? Eta);

/// <summary>Goal measurement and forecasting, pure so it can be tested [GOAL-01, GOAL-03, GOAL-05].</summary>
public static class GoalMath
{
    /// <summary>
    /// What one session's completed working sets score against the goal, in the goal's unit; null when nothing counts.
    /// SetsReps: the heaviest weight lifted for the goal's reps on at least the goal's number of sets.
    /// </summary>
    public static decimal? Measure(GoalTarget g, IEnumerable<GoalSet> sets)
    {
        var list = sets.ToList();
        switch (g.Kind)
        {
            case GoalKind.SetsReps:
            {
                var need = Math.Max(1, g.Sets ?? 1);
                var heavy = list.Where(s => s.Reps >= (g.Reps ?? 1) && s.WeightLb is > 0)
                    .Select(s => s.WeightLb!.Value).OrderDescending().ToList();
                return heavy.Count >= need ? heavy[need - 1] : null;
            }
            case GoalKind.E1rm:
            {
                var best = list.Where(s => s.WeightLb is > 0 && s.Reps is > 0)
                    .Select(s => Strength.EstimatedOneRepMax(s.WeightLb!.Value, s.Reps!.Value)).DefaultIfEmpty(0).Max();
                return best > 0 ? best : null;
            }
            case GoalKind.Reps:
            {
                var min = g.WeightLb ?? 0;
                var reps = list.Where(s => (s.WeightLb ?? 0) >= min && s.Reps is > 0).Select(s => s.Reps!.Value).DefaultIfEmpty(0).Max();
                return reps > 0 ? reps : null;
            }
            case GoalKind.Distance:
            {
                var mi = list.Where(s => s.DistanceMi is > 0).Select(s => s.DistanceMi!.Value).DefaultIfEmpty(0).Max();
                return mi > 0 ? mi : null;
            }
            default:
            {
                var secs = list.Where(s => s.Seconds is > 0).Select(s => s.Seconds!.Value).DefaultIfEmpty(0).Max();
                return secs > 0 ? secs : null;
            }
        }
    }

    public static bool Met(GoalTarget g, decimal? value) => value is { } v && g.Value > 0 && v >= g.Value;

    /// <summary>A plan's sets as if every one were done as written.</summary>
    public static IEnumerable<GoalSet> AsDone(IEnumerable<PlannedSet> plan) =>
        plan.Where(p => p.IsWorking).Select(p => new GoalSet(p.WeightLb, p.Reps, p.Seconds, p.DistanceMi));

    /// <summary>
    /// Runs the program forward, every session hit as planned. Returns the plan of each session in turn,
    /// starting with the next one, until <paramref name="max"/> sessions.
    /// </summary>
    public static IEnumerable<IReadOnlyList<PlannedSet>> Simulate(LiftPrescription p, LiftState state, LoadingProfile loading, int max = 300)
    {
        var s = state;
        for (var i = 0; i < max; i++)
        {
            var plan = SetPlanner.Plan(p, s, loading);
            yield return plan;
            var performed = plan.Select(x => new PerformedSet(x.Kind, x.WeightLb, x.Reps, x.Seconds, x.WeightLb, x.Reps, x.Seconds, true, x.DistanceMi, x.DistanceMi)).ToList();
            var next = ProgressionEngine.Evaluate(p, s, performed, loading).Next;
            if (next == s) yield break; // the rule no longer moves (manual, or at a cap)
            s = next;
        }
    }

    /// <summary>
    /// Which upcoming session of this lift first meets the goal under the plan: 1 is the next one.
    /// Null when the program's rule never gets there.
    /// </summary>
    public static int? SessionsToGoal(GoalTarget g, LiftPrescription p, LiftState state, LoadingProfile loading, int max = 300)
    {
        var i = 0;
        foreach (var plan in Simulate(p, state, loading, max))
        {
            i++;
            if (Met(g, Measure(g, AsDone(plan)))) return i;
        }
        return null;
    }

    /// <summary>
    /// Least-squares rate over the points of the last <paramref name="days"/> days, and the date it reaches the
    /// target from the best so far. Needs at least 3 points spanning 14 days; null otherwise.
    /// </summary>
    public static GoalTrend? Trend(IEnumerable<GoalPoint> points, DateOnly today, decimal target, int days = 56)
    {
        var recent = points.Where(p => p.Date > today.AddDays(-days)).OrderBy(p => p.Date).ToList();
        if (recent.Count < 3 || recent[^1].Date.DayNumber - recent[0].Date.DayNumber < 14) return null;
        var xs = recent.Select(p => (double)(p.Date.DayNumber - recent[0].Date.DayNumber)).ToList();
        var ys = recent.Select(p => (double)p.Value).ToList();
        double mx = xs.Average(), my = ys.Average();
        var sxx = xs.Sum(x => (x - mx) * (x - mx));
        if (sxx <= 0) return null;
        var slope = xs.Zip(ys).Sum(t => (t.First - mx) * (t.Second - my)) / sxx; // per day
        var perWeek = (decimal)Math.Round(slope * 7, 1);
        var best = recent.Max(p => p.Value);
        if (best >= target) return new(perWeek, today);
        if (slope <= 0) return new(perWeek, null);
        var daysLeft = (double)(target - best) / slope;
        return new(perWeek, daysLeft > 3650 ? null : today.AddDays((int)Math.Ceiling(daysLeft)));
    }
}
