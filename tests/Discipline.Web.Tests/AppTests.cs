using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Tests;

/// <summary>[EX-01, PRG-02, HA-08, HA-09, HIS-03] Seeding, storage and exports.</summary>
public class AppTests : IClassFixture<AppFactory>
{
    private readonly AppFactory _app;
    public AppTests(AppFactory app) { _app = app; _ = app.Server; }

    [Fact]
    public async Task Seeding_is_complete_and_idempotent()
    {
        await Startup.InitializeDatabaseAsync(_app.Services); // second run, as on every restart
        await using var db = await _app.Get<IDbContextFactory<AppDb>>().CreateDbContextAsync();
        Assert.True(await db.Exercises.CountAsync() >= 170);
        Assert.Equal(15, await db.Programs.CountAsync(p => p.IsBuiltIn));
        Assert.Equal(await db.Exercises.CountAsync(), await db.Exercises.Select(e => e.Key).Distinct().CountAsync());
    }

    [Fact]
    public async Task Seed_covers_every_muscle_and_equipment_type()
    {
        await using var db = await _app.Get<IDbContextFactory<AppDb>>().CreateDbContextAsync();
        var ex = await db.Exercises.ToListAsync();
        Assert.All(Enum.GetValues<Discipline.Core.Muscle>(), m => Assert.Contains(ex, e => e.PrimaryMuscle == m || e.Secondary.Contains(m)));
        Assert.All(Enum.GetValues<Discipline.Core.Equipment>(), q => Assert.Contains(ex, e => e.Equipment == q));
        Assert.All(Enum.GetValues<Discipline.Core.TrackingType>(), t => Assert.Contains(ex, e => e.Tracking == t));
    }

    [Fact] // NF-02: browsers can report connection problems to the app log
    public async Task Browser_reports_are_accepted()
    {
        var c = _app.CreateClient();
        var ok = await c.PostAsync("/diag/client", new StringContent("""{"kind":"timeout","detail":"test","page":"/","ms":15000,"ua":"test"}""",
            System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(System.Net.HttpStatusCode.NoContent, ok.StatusCode);
        var bad = await c.PostAsync("/diag/client", new StringContent("not json", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public void Database_lives_in_the_data_directory() =>
        Assert.True(File.Exists(Path.Combine(_app.DataDir, "discipline.db")));

    [Fact]
    public async Task Backup_hook_checkpoints_the_wal()
    {
        var res = await _app.CreateClient().GetStringAsync("/internal/backup-prepare");
        Assert.Equal("ok", res);
        var wal = new FileInfo(Path.Combine(_app.DataDir, "discipline.db-wal"));
        Assert.True(!wal.Exists || wal.Length == 0);
    }

    [Fact]
    public async Task Exports_download()
    {
        var workouts = _app.Get<WorkoutService>();
        var id = await workouts.StartQuickAsync();
        var squat = (await _app.Get<ProgramService>().ExercisesAsync()).First(e => e.Name == "Back Squat");
        await workouts.AddExerciseAsync(id, squat.Id);
        var set = (await workouts.GetSessionAsync(id))!.Exercises.Single().Sets.First();
        await workouts.LogSetAsync(set.Id, 135, 5, null);
        await workouts.FinishAsync(id);

        var c = _app.CreateClient();
        var csv = await c.GetStringAsync("/export/sets.csv");
        Assert.StartsWith("date,time,workout,exercise,set", csv.TrimStart('﻿'));
        Assert.Contains("Back Squat", csv);

        var db = await c.GetAsync("/export/discipline.db");
        db.EnsureSuccessStatusCode();
        var bytes = await db.Content.ReadAsByteArrayAsync();
        Assert.Equal("SQLite format 3\0", System.Text.Encoding.ASCII.GetString(bytes, 0, 16));
    }
}
