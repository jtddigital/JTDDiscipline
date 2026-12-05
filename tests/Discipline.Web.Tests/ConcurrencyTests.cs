using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Tests;

/// <summary>
/// [NF-02, INT-03] Planning runs concurrently from pages on several devices and from the HA bridge.
/// It used to create progression rows on first sight, and two planners racing hit a UNIQUE constraint
/// that ended the user's session.
/// </summary>
public class ConcurrencyTests
{
    [Fact]
    public async Task Planning_is_read_only_and_safe_to_run_concurrently()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var workouts = app.Get<WorkoutService>();
        var id = (await programs.ListAsync()).First(p => p.Key == "upper-lower").Id;
        await programs.ActivateAsync(id);

        var plans = await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => Task.Run(() => workouts.GetNextAsync())));
        Assert.All(plans, Assert.NotNull);

        await using var db = await app.Get<IDbContextFactory<AppDb>>().CreateDbContextAsync();
        Assert.Equal(0, await db.LiftTracks.CountAsync(t => t.ProgramId == id));
    }

    [Fact]
    public async Task Concurrent_finishes_create_each_track_once()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var workouts = app.Get<WorkoutService>();
        var id = (await programs.ListAsync()).First(p => p.Key == "upper-lower").Id;
        await programs.ActivateAsync(id);

        var sessionId = await workouts.StartAsync();
        var session = (await workouts.GetSessionAsync(sessionId))!;
        foreach (var set in session.Exercises.SelectMany(e => e.Sets))
            await workouts.LogSetAsync(set.Id, set.TargetWeightLb, set.TargetReps, set.TargetSeconds);

        // Two devices tap Finish at once while the bridge plans.
        await Task.WhenAll(Task.Run(() => workouts.FinishAsync(sessionId)), Task.Run(() => workouts.FinishAsync(sessionId)),
            Task.Run(() => workouts.GetNextAsync()));

        await using var db = await app.Get<IDbContextFactory<AppDb>>().CreateDbContextAsync();
        var tracks = await db.LiftTracks.Where(t => t.ProgramId == id).ToListAsync();
        Assert.Equal(session.Exercises.Count, tracks.Count);
        Assert.Equal(1, await db.Sessions.CountAsync(s => s.Status == SessionStatus.Completed));
    }
}
