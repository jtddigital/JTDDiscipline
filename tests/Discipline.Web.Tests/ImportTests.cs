using System.Net;
using Discipline.Core;
using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Tests;

/// <summary>[IMP-01…05] Importing CSV files of body weight, food and workouts, and exporting them.</summary>
public class ImportTests
{
    private static CsvOptions Lb(AppFactory app) => app.Get<ImportService>().Options(kg: false, dayFirst: false);

    [Fact] // IMP-01, IMP-02 acceptance
    public async Task Weights_preview_then_import_once()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var import = app.Get<ImportService>();
        var body = app.Get<BodyService>();
        var today = app.Get<HistoryService>().Today;
        string D(int daysAgo) => today.AddDays(-daysAgo).ToString("yyyy-MM-dd");
        var csv = $"date,weight (kg)\n{D(3)},82.5\n{D(2)},82.3\nyesterday,82\n";

        var preview = await import.RunAsync(ImportKind.Weight, csv, Lb(app), save: false);
        Assert.Equal((3, 2, 0, false), (preview.Rows, preview.Add, preview.Skipped, preview.Saved));
        Assert.Equal((4, "date \"yesterday\" isn't a date"), (preview.Errors[0].Line, preview.Errors[0].Message));
        Assert.Empty(await body.ListAsync()); // a preview saves nothing

        var done = await import.RunAsync(ImportKind.Weight, csv, Lb(app), save: true);
        Assert.Equal((2, true), (done.Add, done.Saved));
        Assert.Equal([181.9m, 181.4m], (await body.ListAsync()).Select(e => e.Lb));
        Assert.All(await body.ListAsync(), e => Assert.False(e.FromSensor));

        var again = await import.RunAsync(ImportKind.Weight, csv, Lb(app), save: true);
        Assert.Equal((0, 2), (again.Add, again.Skipped));
        Assert.Equal(2, (await body.ListAsync()).Count);
    }

    [Fact] // IMP-03 acceptance
    public async Task Food_imports_once_per_entry()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var import = app.Get<ImportService>();
        var food = app.Get<FoodService>();
        var today = app.Get<HistoryService>().Today;
        var day = today.AddDays(-1);
        await food.AddAsync(new("Shake", 160, Date: day));
        var csv = $"date,name,kcal,protein,carbs,fat\n{day:yyyy-MM-dd},Shake,160,,,\n{day:yyyy-MM-dd},Shake,160,,,\n{today:yyyy-MM-dd},Bowl,,40,50,15\n";

        var r = await import.RunAsync(ImportKind.Food, csv, Lb(app), save: true);
        Assert.Equal((2, 1), (r.Add, r.Skipped)); // one shake was already logged; the second is new
        Assert.Equal([320, 495], (await food.DaysAsync(day, today)).Select(d => d.Kcal));
        Assert.Equal(0, (await import.RunAsync(ImportKind.Food, csv, Lb(app), save: true)).Add);
    }

    [Fact] // IMP-04 acceptance, IMP-05: the sets export imports back into an empty install
    public async Task Workouts_export_and_import_back()
    {
        using var source = new AppFactory();
        _ = source.Server;
        var workouts = source.Get<WorkoutService>();
        var library = await source.Get<ProgramService>().ExercisesAsync();
        var id = await workouts.StartQuickAsync();
        await workouts.AddExerciseAsync(id, library.First(e => e.Name == "Back Squat").Id);
        await workouts.AddExerciseAsync(id, library.First(e => e.Name == "Run").Id);
        var session = (await workouts.GetSessionAsync(id))!;
        var squat = session.Exercises.OrderBy(e => e.Order).First().Sets.OrderBy(s => s.Index).ToList();
        await workouts.LogSetAsync(squat[0].Id, 135, 5, null);
        await workouts.LogSetAsync(squat[1].Id, 185, 5, null);
        var run = session.Exercises.OrderBy(e => e.Order).Last().Sets.First();
        await workouts.LogSetAsync(run.Id, null, null, 1500, 2.5m);
        await workouts.FinishAsync(id);
        var before = (await source.Get<HistoryService>().GetAsync()).Sessions.Single();

        var csv = await source.CreateClient().GetStringAsync("/export/sets.csv");
        Assert.Contains(",target_mi,mi,duration_min", csv.Split('\n')[0]);

        using var app = new AppFactory();
        _ = app.Server;
        var import = app.Get<ImportService>();
        var tracks = await LiftTracksAsync(app);
        var preview = await import.RunAsync(ImportKind.Workouts, csv, Lb(app), save: false);
        Assert.True(preview.Errors.Count == 0, string.Join("; ", preview.Errors) + "\n" + csv);
        Assert.Equal((1, before.SetsPlanned), (preview.Add, preview.Sets));
        Assert.Empty(preview.NewExercises!);

        await import.RunAsync(ImportKind.Workouts, csv, Lb(app), save: true);
        var after = (await app.Get<HistoryService>().GetAsync()).Sessions.Single();
        Assert.Equal((before.Name, before.Volume, before.SetsDone, before.Miles), (after.Name, after.Volume, after.SetsDone, after.Miles));
        Assert.Equal(before.StartedLocal.ToString("yyyy-MM-dd HH:mm"), after.StartedLocal.ToString("yyyy-MM-dd HH:mm"));
        Assert.Equal(Math.Max(1, Math.Round(before.Duration.TotalMinutes)), after.Duration.TotalMinutes);
        Assert.Equal(tracks, await LiftTracksAsync(app)); // no program moved on

        var again = await import.RunAsync(ImportKind.Workouts, csv, Lb(app), save: true);
        Assert.Equal((0, 1), (again.Add, again.Skipped));
        Assert.Single((await app.Get<HistoryService>().GetAsync()).Sessions);
    }

    [Fact] // IMP-04: exercises not in the library
    public async Task Unknown_exercises_become_custom_ones()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var day = app.Get<HistoryService>().Today.AddDays(-3).ToString("yyyy-MM-dd");
        var csv = "date,workout,exercise,weight,reps,seconds\n" +
                  $"{day},Legs,Zercher Squat Deluxe,135,5,\n{day},Legs,Zercher Squat Deluxe,155,5,\n" +
                  $"{day},Legs,back squat,225,5,\n{day},Legs,Wall Sit Hold,,,60\n";
        var r = await app.Get<ImportService>().RunAsync(ImportKind.Workouts, csv, Lb(app), save: true);
        Assert.Equal(["Zercher Squat Deluxe", "Wall Sit Hold"], r.NewExercises);
        var library = await app.Get<ProgramService>().ExercisesAsync();
        var zercher = library.Single(e => e.Name == "Zercher Squat Deluxe");
        Assert.True(zercher.IsCustom);
        Assert.Equal(TrackingType.WeightReps, zercher.Tracking);
        Assert.Equal(TrackingType.Time, library.Single(e => e.Name == "Wall Sit Hold").Tracking);
        var s = (await app.Get<HistoryService>().GetAsync()).Sessions.Single();
        Assert.Equal(("Legs", 3, 135 * 5 + 155 * 5 + 225 * 5), (s.Name, s.Exercises, (int)s.Volume));
        Assert.Equal(9, (int)s.Duration.TotalMinutes); // 4 sets at 2 minutes, plus the minute held
    }

    [Fact] // IMP-05: weight and food exports import back
    public async Task Weight_and_food_exports_import_back()
    {
        using var source = new AppFactory();
        _ = source.Server;
        var today = source.Get<HistoryService>().Today;
        await source.Get<BodyService>().AddAsync(182.4m, today.AddDays(-1));
        await source.Get<BodyService>().AddAsync(181.8m, today);
        await source.Get<FoodService>().AddAsync(new("Pasta, \"fresh\"", null, 20, 90, 10, today));
        var client = source.CreateClient();
        var weight = await client.GetStringAsync("/export/weight.csv");
        var food = await client.GetStringAsync("/export/food.csv");
        Assert.StartsWith("date,time,lb,source", weight.TrimStart('﻿'));

        using var app = new AppFactory();
        _ = app.Server;
        var import = app.Get<ImportService>();
        var w = await import.RunAsync(ImportKind.Weight, weight, Lb(app), save: true);
        var f = await import.RunAsync(ImportKind.Food, food, Lb(app), save: true);
        Assert.Equal((2, 0, 1, 0), (w.Add, w.Errors.Count, f.Add, f.Errors.Count));
        Assert.Equal([182.4m, 181.8m], (await app.Get<BodyService>().ListAsync()).Select(e => e.Lb));
        var pasta = Assert.Single(await app.Get<FoodService>().DayAsync(today));
        Assert.Equal(("Pasta, \"fresh\"", 530, 20m), (pasta.Name, pasta.Kcal, pasta.ProteinG));
    }

    [Fact] // IMP-01: the Settings section
    public async Task Settings_offers_import_and_exports()
    {
        using var app = new AppFactory();
        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/settings?s=data"));
        Assert.Contains("Import from CSV", html);
        Assert.Contains("aria-label=\"CSV file to import\"", html);
        Assert.Contains("href=\"export/weight.csv\"", html);
        Assert.Contains("href=\"export/food.csv\"", html);
        Assert.Contains("Import & export", html);
    }

    private static async Task<List<string>> LiftTracksAsync(AppFactory app)
    {
        await using var db = await app.Get<IDbContextFactory<AppDb>>().CreateDbContextAsync();
        return await db.LiftTracks.OrderBy(t => t.Id).Select(t => $"{t.ExerciseId}:{t.WeightLb}:{t.Reps}:{t.DistanceMi}").ToListAsync();
    }
}
