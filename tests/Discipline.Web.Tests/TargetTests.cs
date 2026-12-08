using Discipline.Core;
using Discipline.Web.Data;
using Discipline.Web.Services;

namespace Discipline.Web.Tests;

/// <summary>[PROG-08, PROG-09] Reps-only progression, and setting where a lift starts or stands.</summary>
public class TargetTests
{
    private static async Task<int> FinishNextAsync(WorkoutService workouts)
    {
        var sessionId = await workouts.StartAsync();
        var session = (await workouts.GetSessionAsync(sessionId))!;
        foreach (var set in session.Exercises.SelectMany(e => e.Sets))
            await workouts.LogSetAsync(set.Id, set.TargetWeightLb, set.TargetReps, set.TargetSeconds);
        await workouts.FinishAsync(sessionId);
        return sessionId;
    }

    private static string Scheme(NextWorkout next, string exerciseKey) =>
        next.Lifts.Single(l => l.Lift.Exercise.Key == exerciseKey).Scheme;

    [Fact] // PROG-09 acceptance
    public async Task A_built_in_lift_can_be_set_to_start_at_your_weight()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var workouts = app.Get<WorkoutService>();
        var p = (await programs.ListAsync()).Single(x => x.Key == "beginner-5x5");
        await programs.ActivateAsync(p.Id);
        var squat = p.Days[0].Exercises.Single(e => e.Exercise.Key == "back-squat");
        Assert.Equal(45, squat.StartWeightLb);

        await workouts.SetTargetAsync(squat.Id, 135, null, null);
        Assert.Equal("5 × 5 @ 135 lb", Scheme((await workouts.GetNextAsync())!, "back-squat"));
        Assert.True((await programs.GetAsync(p.Id))!.IsBuiltIn); // the program itself is untouched
        Assert.Equal(45, (await programs.GetAsync(p.Id))!.Days[0].Exercises.Single(e => e.Id == squat.Id).StartWeightLb);

        // Progression carries on from there, and day B's squat shares it.
        await FinishNextAsync(workouts);
        Assert.Equal("5 × 5 @ 140 lb", Scheme((await workouts.GetNextAsync())!, "back-squat"));

        var html = System.Net.WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync($"/programs/{p.Id}"));
        Assert.Contains("Set Back Squat: 5 × 5 @ 140 lb", html);

        // A copy to edit starts each lift where it stands.
        var copy = (await programs.GetAsync(await programs.CopyAsync(p.Id)))!;
        Assert.All(copy.Days.SelectMany(d => d.Exercises).Where(e => e.Exercise.Key == "back-squat"), e => Assert.Equal(140, e.StartWeightLb));
    }

    [Fact] // PROG-09
    public async Task Changing_the_start_in_the_builder_moves_a_lift_already_trained()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var workouts = app.Get<WorkoutService>();
        var id = await programs.CreateAsync();
        var day = (await programs.GetAsync(id))!.Days.Single();
        var squat = (await programs.ExercisesAsync()).Single(e => e.Key == "back-squat");
        var liftId = await programs.AddLiftAsync(day.Id, squat.Id);
        await programs.UpdateLiftAsync(liftId, l => { l.StartWeightLb = 100; l.Rule = RuleType.Linear; l.IncrementLb = 5; l.AutoWarmup = false; });
        await programs.ActivateAsync(id);
        await FinishNextAsync(workouts); // 100 → 105

        await programs.UpdateLiftAsync(liftId, l => l.StartWeightLb = 185);
        Assert.Contains("@ 185 lb", Scheme((await workouts.GetNextAsync())!, "back-squat"));

        // Editing something else leaves where it stands alone.
        await FinishNextAsync(workouts); // 185 → 190
        await programs.UpdateLiftAsync(liftId, l => l.RestSeconds = 120);
        Assert.Contains("@ 190 lb", Scheme((await workouts.GetNextAsync())!, "back-squat"));
    }

    [Fact] // PROG-08 acceptance
    public async Task Linear_add_reps_keeps_the_weight_and_stops_at_the_cap()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var workouts = app.Get<WorkoutService>();
        var id = await programs.CreateAsync();
        var day = (await programs.GetAsync(id))!.Days.Single();
        var curl = (await programs.ExercisesAsync()).Single(e => e.Key == "dumbbell-curl");
        var liftId = await programs.AddLiftAsync(day.Id, curl.Id);
        await programs.UpdateLiftAsync(liftId, l =>
        {
            l.Rule = RuleType.LinearReps; l.Sets = 3; l.RepsMin = 10; l.RepsMax = 10; l.StartWeightLb = 25; l.RepIncrement = 1; l.MaxReps = 11;
        });
        await programs.ActivateAsync(id);
        Assert.Equal("3 × 10 @ 25 lb", Scheme((await workouts.GetNextAsync())!, "dumbbell-curl"));
        await FinishNextAsync(workouts);
        Assert.Equal("3 × 11 @ 25 lb", Scheme((await workouts.GetNextAsync())!, "dumbbell-curl"));
        await FinishNextAsync(workouts);
        Assert.Equal("3 × 11 @ 25 lb", Scheme((await workouts.GetNextAsync())!, "dumbbell-curl"));

        var lift = (await programs.GetAsync(id))!.Days.Single().Exercises.Single();
        Assert.Equal("+1 rep at the same weight when every set is hit, up to 11", Discipline.Web.Components.Shared.Ui.RuleSummary(lift));
        Assert.Equal("Linear: add reps", Discipline.Web.Components.Shared.Ui.RuleText(RuleType.LinearReps, TrackingType.WeightReps));
        Assert.Equal("Linear: add time", Discipline.Web.Components.Shared.Ui.RuleText(RuleType.Time, TrackingType.Time));
    }
}
