using Discipline.Core;
using Discipline.Web.Data;
using Discipline.Web.Services;

namespace Discipline.Web.Tests;

/// <summary>[GOAL-01..05] Goals tied to the program: progress, plan forecast and reaching them.</summary>
public class GoalServiceTests
{
    private static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.Local));

    /// <summary>An active one-workout program: back squat 5 × 5 from 300 lb, +5 lb a session, Mon / Wed / Fri.</summary>
    private static async Task<(int ProgramId, int SquatId)> SquatProgram(AppFactory app)
    {
        var programs = app.Get<ProgramService>();
        var id = await programs.CreateAsync();
        var day = (await programs.GetAsync(id))!.Days.Single();
        var squat = (await programs.ExercisesAsync()).Single(e => e.Key == "back-squat");
        var liftId = await programs.AddLiftAsync(day.Id, squat.Id);
        await programs.UpdateLiftAsync(liftId, l =>
        {
            l.Sets = 5; l.RepsMin = 5; l.RepsMax = 5; l.StartWeightLb = 300;
            l.Rule = RuleType.Linear; l.IncrementLb = 5; l.AutoWarmup = false;
        });
        await programs.ActivateAsync(id);
        return (id, squat.Id);
    }

    private static GoalInput FiveByFive(int exerciseId, decimal lb, DateOnly? due = null) =>
        new(exerciseId, GoalKind.SetsReps, lb, 5, 5, null, due);

    private static async Task<int> DoNextSessionAsync(WorkoutService workouts)
    {
        var sessionId = await workouts.StartAsync();
        var session = (await workouts.GetSessionAsync(sessionId))!;
        foreach (var set in session.Exercises.SelectMany(e => e.Sets))
            await workouts.LogSetAsync(set.Id, set.TargetWeightLb, set.TargetReps, set.TargetSeconds);
        await workouts.FinishAsync(sessionId);
        return sessionId;
    }

    [Fact] // GOAL-03 acceptance: 300, 305, 310, 315: the 4th upcoming squat session, on its date
    public async Task Plan_forecast_counts_the_programs_sessions_and_dates()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var goals = app.Get<GoalService>();
        var (programId, squat) = await SquatProgram(app);
        await goals.CreateAsync(FiveByFive(squat, 315, Today.AddDays(6)));

        var g = (await goals.ListAsync()).Single();
        Assert.True(g.InProgram);
        Assert.NotNull(g.Plan);
        Assert.Equal(4, g.Plan.Sessions);
        var p = (await app.Get<ProgramService>().GetAsync(programId))!;
        var dates = ProgramSchedule.Upcoming(p, Today, 0, doneToday: false).Select(u => u.Date).ToList();
        Assert.Equal(dates[3], g.Plan.Date);
        Assert.False(g.Plan.AfterProgramEnds);
        // Mon / Wed / Fri: the 4th session is at least 7 days out, so a 6-day deadline is missed.
        Assert.False(g.OnTime);
        Assert.Equal("5 × 5 @ 315 lb", g.Target.Describe());
        Assert.Equal(dates[0], g.Next!.Date);
    }

    [Fact] // GOAL-04
    public async Task A_finished_session_that_meets_the_goal_reaches_it()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var goals = app.Get<GoalService>();
        var workouts = app.Get<WorkoutService>();
        var (_, squat) = await SquatProgram(app);
        var id = await goals.CreateAsync(FiveByFive(squat, 305));

        var first = await DoNextSessionAsync(workouts); // 5 × 5 @ 300
        var g = (await goals.ListAsync()).Single();
        Assert.False(g.Reached);
        Assert.Equal(300, g.Best);
        Assert.Equal(1, g.Plan!.Sessions); // 305 is next
        Assert.Empty(await goals.ReachedInAsync(first));

        var second = await DoNextSessionAsync(workouts); // 5 × 5 @ 305
        g = (await goals.ListAsync()).Single();
        Assert.True(g.Reached);
        Assert.Equal(second, g.ReachedSessionId);
        Assert.Equal(Today, g.ReachedOn);
        Assert.Equal(1, g.Progress);
        Assert.Equal(id, (await goals.ReachedInAsync(second)).Single().Goal.Id);
        var summary = System.Net.WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync($"/workout/{second}/summary"));
        Assert.Contains("Goal reached", summary);
        Assert.Contains("5 × 5 @ 305 lb", summary);

        // A goal set at or below what's already been lifted is reached at once.
        await goals.CreateAsync(FiveByFive(squat, 300));
        Assert.All(await goals.ListAsync(), v => Assert.True(v.Reached));
    }

    [Fact] // GOAL-01, GOAL-02
    public async Task Goals_are_saved_and_prefilled_from_the_program()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var goals = app.Get<GoalService>();
        var (_, squat) = await SquatProgram(app);

        var (program, lifts) = await goals.ProgramExercisesAsync();
        Assert.NotNull(program);
        Assert.Equal(squat, lifts.Single().Id);

        var suggest = await goals.SuggestAsync(squat);
        Assert.Equal(GoalKind.SetsReps, suggest.Kind);
        Assert.Equal(5, suggest.Sets);
        Assert.Equal(5, suggest.Reps);
        Assert.True(suggest.WeightLb > 300);

        // A kind that doesn't fit the exercise falls back to one that does.
        var id = await goals.CreateAsync(new(squat, GoalKind.Time, 405, null, null, 60, new DateOnly(2027, 6, 1)));
        await goals.UpdateAsync(id, new(squat, GoalKind.E1rm, 405, null, null, null, new DateOnly(2027, 6, 1)));
        var g = (await goals.ListAsync()).Single();
        Assert.Equal(GoalKind.E1rm, g.Target.Kind);
        Assert.Equal("e1RM 405 lb", g.Target.Describe());
        Assert.Equal(new DateOnly(2027, 6, 1), g.Goal.TargetDate);

        await goals.DeleteAsync(id);
        Assert.Empty(await goals.ListAsync());
    }

    [Fact] // GOAL-05
    public async Task Program_forecast_runs_each_lift_forward()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var (_, squat) = await SquatProgram(app);
        var f = (await app.Get<GoalService>().ProgramForecastAsync())!;
        var row = f.Rows.Single(r => r.ExerciseId == squat);
        Assert.Equal([ForecastWhen.Next, ForecastWhen.In4Weeks, ForecastWhen.In8Weeks], f.Columns.Select(c => c.When));
        Assert.Equal("5 × 5 @ 300 lb", row.Values[0]);
        // Mon / Wed / Fri: 12 sessions in four weeks, give or take one for today's weekday, at +5 lb each.
        var in4 = decimal.Parse(row.Values[1].Split('@')[1].Replace("lb", ""));
        Assert.InRange(in4, 350, 360);
        Assert.NotEqual(row.Values[1], row.Values[2]);
    }

    [Fact] // GOAL-03, GOAL-06, GOAL-07
    public async Task Goals_page_and_today_show_the_goals()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var (_, squat) = await SquatProgram(app);
        await app.Get<GoalService>().CreateAsync(FiveByFive(squat, 315));
        var client = app.CreateClient();

        var html = System.Net.WebUtility.HtmlDecode(await client.GetStringAsync("/goals"));
        Assert.Contains("5 × 5 @ 315 lb", html);
        Assert.Contains("Program forecast", html);
        Assert.Contains("4th session", html);

        html = System.Net.WebUtility.HtmlDecode(await client.GetStringAsync("/"));
        Assert.Contains("5 × 5 @ 315 lb", html);
        Assert.Contains("href=\"goals\"", html);
    }

    [Fact] // GOAL-08
    public async Task History_shows_the_goals_and_continues_the_chart_along_the_plan()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var goals = app.Get<GoalService>();
        var workouts = app.Get<WorkoutService>();
        var (_, squat) = await SquatProgram(app);
        await DoNextSessionAsync(workouts); // 300
        await DoNextSessionAsync(workouts); // 305
        await goals.CreateAsync(FiveByFive(squat, 315));

        var plan = (await goals.ProjectAsync())[squat];
        Assert.Equal(310, plan[0].Value);
        Assert.Equal(315, plan[1].Value);
        Assert.True(plan[^1].Date <= Today.AddDays(56));
        Assert.Equal(5 * 5 * 310, plan[0].Volume);

        var html = System.Net.WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/history"));
        Assert.Contains("5 × 5 @ 315 lb", html);
        Assert.Contains("Program forecast", html);
        Assert.Contains("lc-forecast", html);
        Assert.Contains("Plan, 8 weeks", html);
    }
}
