using System.Net;
using Discipline.Web.Services;

namespace Discipline.Web.Tests;

/// <summary>[LOG-09] Setting the workout clock, by hand or to the run time, and a finished session's duration.</summary>
public class WorkoutClockTests
{
    [Fact] // LOG-09 acceptance
    public async Task The_clock_is_set_to_the_run_and_a_finished_duration_by_hand()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var workouts = app.Get<WorkoutService>();
        var id = await workouts.StartQuickAsync();
        await workouts.AddExerciseAsync(id, (await app.Get<ProgramService>().ExercisesAsync()).First(e => e.Name == "Run").Id);
        var set = (await workouts.GetSessionAsync(id))!.Exercises.Single().Sets.First();
        await workouts.LogSetAsync(set.Id, null, null, 1710, 3.1m); // 28:30, logged moments after starting

        var client = app.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/workout"));
        Assert.Matches("data-test=\"clock-offer\"[\\s\\S]*?<b>28:30</b>[\\s\\S]*?Set the clock to 28:30", html);
        Assert.Contains("aria-label=\"Workout time: set it\"", html);

        await workouts.SetDurationAsync(id, 1710);
        var s = (await workouts.GetSessionAsync(id))!;
        Assert.InRange(s.Duration.TotalSeconds, 1709, 1715);      // reads 28:30 and counts on
        Assert.DoesNotContain("data-test=\"clock-offer\"", await client.GetStringAsync("/workout"));

        await workouts.FinishAsync(id);
        s = (await workouts.GetSessionAsync(id))!;
        Assert.InRange(s.Duration.TotalSeconds, 1709, 1720);
        var summary = (await app.Get<HistoryService>().GetAsync()).Sessions.Single();
        Assert.Equal(0, summary.StrengthCalories(await app.Get<BodyService>().CaloriesAsync())); // all of it was the run

        // A finished session: the end moves, the start stays.
        var started = s.StartedAt;
        await workouts.SetDurationAsync(id, 45 * 60);
        s = (await workouts.GetSessionAsync(id))!;
        Assert.Equal((started, TimeSpan.FromMinutes(45)), (s.StartedAt, s.Duration));
        Assert.Contains("data-test=\"duration\">45 min<", await client.GetStringAsync($"/history/{id}"));
        Assert.Contains("aria-label=\"Set the duration\"", await client.GetStringAsync($"/history/{id}"));
        Assert.Equal(TimeSpan.FromMinutes(45), (await app.Get<HistoryService>().GetAsync()).Sessions.Single().Duration);

        await Assert.ThrowsAsync<ArgumentException>(() => workouts.SetDurationAsync(id, 0));
        await Assert.ThrowsAsync<ArgumentException>(() => workouts.SetDurationAsync(id, 25 * 3600));
    }
}
