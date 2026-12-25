using System.Net;
using Discipline.Core;
using Discipline.Web.Services;

namespace Discipline.Web.Tests;

/// <summary>[LOG-10, PROG-10] Rating how an exercise felt in a workout, and its effect on the next target.</summary>
public class FeelTests
{
    /// <summary>Starts the next program day and logs every set as planned; returns the session.</summary>
    private static async Task<int> LogNextAsync(WorkoutService workouts)
    {
        var id = await workouts.StartAsync();
        foreach (var set in (await workouts.GetSessionAsync(id))!.Exercises.SelectMany(e => e.Sets))
            await workouts.LogSetAsync(set.Id, set.TargetWeightLb, set.TargetReps, set.TargetSeconds);
        return id;
    }

    [Fact] // LOG-10, PROG-10 acceptance
    public async Task Pain_holds_the_squat_and_shows_in_the_summary_and_history()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var (programs, workouts, settings) = (app.Get<ProgramService>(), app.Get<WorkoutService>(), app.Get<SettingsService>());
        var p = (await programs.ListAsync()).Single(x => x.Key == "beginner-5x5");
        await programs.ActivateAsync(p.Id);
        var squatLift = p.Days[0].Exercises.Single(e => e.Exercise.Key == "back-squat");
        await workouts.SetTargetAsync(squatLift.Id, 235, null, null);

        var id = await LogNextAsync(workouts);
        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/workout"));
        Assert.Matches("aria-label=\"How [^\"]+ felt\"", html); // the exercise shown, with sets logged
        Assert.Contains(">Bad form<", html);

        var squat = (await workouts.GetSessionAsync(id))!.Exercises.Single(e => e.Exercise.Key == "back-squat");
        await workouts.SetFeelAsync(squat.Id, Feel.Pain);
        var others = (await workouts.GetSessionAsync(id))!.Exercises.Where(e => e.Id != squat.Id).ToList();
        await workouts.SetFeelAsync(others[0].Id, Feel.Great);
        await workouts.FinishAsync(id);

        var done = (await workouts.GetSessionAsync(id))!;
        var sq = done.Exercises.Single(e => e.Id == squat.Id);
        Assert.Equal((Feel.Pain, Outcome.Retry, "Pain: miss 1 of 3. Same target"), (sq.Feel, sq.Outcome, sq.OutcomeReason));
        Assert.Equal(Outcome.Increase, done.Exercises.Single(e => e.Id == others[0].Id).Outcome);
        Assert.Contains("5 × 5 @ 235 lb", (await workouts.GetNextAsync())!.Lifts.Where(l => l.Lift.Exercise.Key == "back-squat").Select(l => l.Scheme));

        var client = app.CreateClient();
        foreach (var page in new[] { $"/workout/{id}/summary", $"/history/{id}" })
        {
            var h = WebUtility.HtmlDecode(await client.GetStringAsync(page));
            Assert.Matches("class=\"tag feel-tag warn\"[^>]*>Pain<", h);
            Assert.Matches("class=\"tag feel-tag \"[^>]*>Great<", h);
        }
        // Finished: the rating can't change any more
        await workouts.SetFeelAsync(squat.Id, Feel.Good);
        Assert.Equal(Feel.Pain, (await workouts.GetSessionAsync(id))!.Exercises.Single(e => e.Id == squat.Id).Feel);

        // Set to progress in Settings, Pain no longer holds
        await settings.SetAsync(SettingsService.Keys.FeelEffect(Feel.Pain), "progress");
        Assert.Equal(FeelEffect.Progress, settings.FeelEffect(Feel.Pain));
        var set = WebUtility.HtmlDecode(await client.GetStringAsync("/settings?s=progress"));
        Assert.Contains("data-test=\"feel-effects\"", set);
        Assert.Contains("aria-label=\"When it felt Pain\"", set);
    }

    [Fact] // LOG-10: a quick workout takes ratings too, and changing or clearing one works
    public async Task Ratings_change_and_clear_until_finished()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var workouts = app.Get<WorkoutService>();
        var id = await workouts.StartQuickAsync();
        await workouts.AddExerciseAsync(id, (await app.Get<ProgramService>().ExercisesAsync()).First(e => e.Name == "Back Squat").Id);
        var se = (await workouts.GetSessionAsync(id))!.Exercises.Single();
        await workouts.LogSetAsync(se.Sets.First().Id, 135, 5, null);
        await workouts.SetFeelAsync(se.Id, Feel.Grind);
        await workouts.SetFeelAsync(se.Id, Feel.Okay);
        Assert.Equal(Feel.Okay, (await workouts.GetSessionAsync(id))!.Exercises.Single().Feel);
        await workouts.SetFeelAsync(se.Id, null);
        Assert.Null((await workouts.GetSessionAsync(id))!.Exercises.Single().Feel);
    }
}
