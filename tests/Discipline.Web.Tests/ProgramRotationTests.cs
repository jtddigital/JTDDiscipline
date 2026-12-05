using Discipline.Core;
using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Tests;

/// <summary>[PRG-02, PROG-01] Every built-in program activates and runs a full rotation.</summary>
public class ProgramRotationTests
{
    public static TheoryData<string> Keys()
    {
        var data = new TheoryData<string>();
        foreach (var name in typeof(Program).Assembly.GetManifestResourceNames().Where(n => n.Contains(".Seed.programs.")).Order())
            data.Add(name.Split(".Seed.programs.")[1][..^".json".Length]);
        return data;
    }

    [Fact]
    public void There_are_fifteen_built_in_programs() => Assert.Equal(15, Keys().Count);

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task Program_runs_a_full_rotation_and_progresses(string key)
    {
        using var app = new AppFactory();
        _ = app.Server; // start the host: migrate + seed
        var programs = app.Get<ProgramService>();
        var workouts = app.Get<WorkoutService>();
        var id = (await programs.ListAsync()).Single(p => p.Key == key).Id;
        await programs.ActivateAsync(id);
        var days = (await programs.GetAsync(id))!.Days.OrderBy(d => d.Order).ToList();
        Assert.NotEmpty(days);

        for (var round = 0; round < 2; round++)
        {
            foreach (var day in days)
            {
                var next = await workouts.GetNextAsync();
                Assert.NotNull(next);
                Assert.Equal(day.Id, next.Day.Id);
                Assert.NotEmpty(next.Lifts);

                var sessionId = await workouts.StartAsync();
                var session = (await workouts.GetSessionAsync(sessionId))!;
                foreach (var set in session.Exercises.SelectMany(e => e.Sets))
                    await workouts.LogSetAsync(set.Id, set.TargetWeightLb, set.TargetReps, set.TargetSeconds);
                await workouts.FinishAsync(sessionId);
            }
        }
        Assert.Equal(days[0].Id, (await workouts.GetNextAsync())!.Day.Id);

        await using var db = await app.Get<IDbContextFactory<AppDb>>().CreateDbContextAsync();
        var done = await db.SessionExercises.Where(e => e.Session.ProgramId == id).ToListAsync();
        Assert.Equal(days.Count * 2, await db.Sessions.CountAsync(s => s.ProgramId == id && s.Status == SessionStatus.Completed));
        // Every set hit its target, so nothing may be a miss.
        Assert.DoesNotContain(done, e => e.Outcome is Outcome.Retry or Outcome.Deload);
        // Something must have moved forward over two rotations.
        Assert.Contains(done, e => e.Outcome is not (null or Outcome.None or Outcome.Hold));
    }
}
