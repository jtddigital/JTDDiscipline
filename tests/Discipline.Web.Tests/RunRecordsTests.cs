using System.Net;
using Discipline.Web.Services;

namespace Discipline.Web.Tests;

/// <summary>[HIS-06] Running records: fastest mile, 5K, 10K, half marathon and marathon.</summary>
public class RunRecordsTests
{
    /// <summary>A quick session with one completed set of <paramref name="exercise"/>; returns the session.</summary>
    private static async Task<int> LogAsync(AppFactory app, string exercise, decimal miles, int seconds)
    {
        var workouts = app.Get<WorkoutService>();
        var id = await workouts.StartQuickAsync();
        await workouts.AddExerciseAsync(id, (await app.Get<ProgramService>().ExercisesAsync()).First(e => e.Name == exercise).Id);
        var set = (await workouts.GetSessionAsync(id))!.Exercises.Single().Sets.First();
        await workouts.LogSetAsync(set.Id, null, null, seconds, miles);
        await workouts.FinishAsync(id);
        return id;
    }

    [Fact] // HIS-06 acceptance
    public async Task Runs_set_records_at_each_distance_they_cover()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var history = app.Get<HistoryService>();

        var first = await LogAsync(app, "Run", 3.2m, 1536); // 8:00 /mi
        var snap = await history.GetAsync();
        Assert.Equal(["5k", "mile"], snap.RunBests.Keys.Order());
        Assert.Equal((480, 1491), (snap.RunBests["mile"].Seconds, snap.RunBests["5k"].Seconds));
        Assert.Equal(2, snap.Sessions.Single(s => s.Id == first).Prs); // a first run at a distance is a record
        var fiveK = snap.Records.Single(r => r.Run?.Key == "5k");
        Assert.Equal(("Fastest 5K", "24:51", "8:00 /mi · in a 3.2 mi run"), (fiveK.Exercise, fiveK.Display, fiveK.Detail));

        var second = await LogAsync(app, "Treadmill Run", 1m, 450); // 7:30 beats the mile only
        await LogAsync(app, "Walk", 5m, 4500);                      // walks don't count
        await LogAsync(app, "Run", 1m, 60);                         // a typo
        snap = await history.GetAsync();
        Assert.Equal((450, 1491), (snap.RunBests["mile"].Seconds, snap.RunBests["5k"].Seconds));
        Assert.Equal(("Fastest mile", "7:30", "7:30 /mi", second), (snap.Records[0].Exercise, snap.Records[0].Display, snap.Records[0].Detail, snap.Records[0].SessionId));
        Assert.Equal(1, snap.Sessions.Single(s => s.Id == second).Prs);
        Assert.Equal(3, snap.Records.Count(r => r.Run is not null));

        // History and Goals list every distance; the session shows its record.
        var client = app.CreateClient();
        foreach (var page in new[] { "/history", "/goals" })
        {
            var html = WebUtility.HtmlDecode(await client.GetStringAsync(page));
            Assert.Contains("data-test=\"run-records\"", html);
            Assert.Matches("data-test=\"run-record-mile\"[\\s\\S]*?7:30 /mi[\\s\\S]*?>7:30<", html);
            Assert.Matches("data-test=\"run-record-5k\"[\\s\\S]*?>24:51<", html);
            foreach (var d in new[] { "10k", "half", "marathon" })
                Assert.Matches($"data-test=\"run-record-{d}\"[\\s\\S]*?Not run yet", html);
        }
        Assert.Contains("1 PR", WebUtility.HtmlDecode(await client.GetStringAsync("/history")));
    }

    [Fact] // HIS-06: no runs, no card
    public async Task No_runs_no_running_records()
    {
        using var app = new AppFactory();
        _ = app.Server;
        await LogAsync(app, "Walk", 3.2m, 3000);
        Assert.Empty((await app.Get<HistoryService>().GetAsync()).RunBests);
        Assert.DoesNotContain("run-records", await app.CreateClient().GetStringAsync("/history"));
    }
}
