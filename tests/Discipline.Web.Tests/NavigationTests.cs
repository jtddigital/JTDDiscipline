using Discipline.Core;
using Discipline.Web.Components.Shared;
using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Tests;

/// <summary>[GEN-11, WD-08] Back returns to where you came from.</summary>
public class NavigationTests
{
    [Theory]
    [InlineData("programs/5/edit?day=1", "programs/5/edit?day=1")]
    [InlineData("history", "history")]
    [InlineData("https://example.com", null)]
    [InlineData("//example.com/x", null)]
    [InlineData("/programs", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("\\\\host\\share", null)]
    public void Back_only_goes_to_pages_inside_the_app(string path, string? expected) =>
        Assert.Equal(expected, Ui.SafePath(path));

    [Fact]
    public async Task Back_button_returns_to_the_page_that_opened_it()
    {
        using var app = new AppFactory();
        var client = app.CreateClient();
        var squat = (await app.Get<ProgramService>().ExercisesAsync()).Single(e => e.Key == "back-squat");

        var html = System.Net.WebUtility.HtmlDecode(await client.GetStringAsync(
            $"/exercises/{squat.Id}?back={Uri.EscapeDataString("programs/3")}&backLabel=Upper%20%2F%20Lower"));
        Assert.Contains("href=\"programs/3\"", html);
        Assert.Contains("Back to Upper / Lower", html);

        // Opened directly, or with a way back that leaves the app: its parent list.
        html = System.Net.WebUtility.HtmlDecode(await client.GetStringAsync($"/exercises/{squat.Id}?back=https%3A%2F%2Fexample.com"));
        Assert.Contains("href=\"exercises\"", html);
        Assert.DoesNotContain("example.com\"", html);
    }

    [Fact]
    public async Task Links_carry_the_way_back()
    {
        using var app = new AppFactory();
        var programs = app.Get<ProgramService>();
        var p = (await programs.ListAsync()).First(x => x.Key == "upper-lower");
        var html = System.Net.WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync($"/programs/{p.Id}"));
        var lift = p.Days[0].Exercises.OrderBy(e => e.Order).First();
        Assert.Contains($"href=\"exercises/{lift.ExerciseId}?back=programs%2F{p.Id}&backLabel=", html);
    }

    [Fact] // WD-08
    public async Task A_custom_exercise_made_from_the_builder_is_added_to_that_workout()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var id = await programs.CreateAsync();
        await programs.AddDayAsync(id);
        var second = (await programs.GetAsync(id))!.Days.OrderBy(d => d.Order).ToList()[1];
        var exId = await programs.SaveExerciseAsync(new Exercise
        {
            Name = "Landmine Press", PrimaryMuscle = Muscle.Shoulders, Equipment = Equipment.Barbell,
            Tracking = TrackingType.WeightReps, DefaultIncrement = 5, IsCustom = true,
        });

        var builder = $"/programs/{id}/edit?day=1";
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var html = System.Net.WebUtility.HtmlDecode(await client.GetStringAsync(builder));
        Assert.Contains($"exercises/new?back={Uri.EscapeDataString($"programs/{id}/edit?day=1")}", html);

        // The exercise page's Create returns here with added=…: it lands on the same workout, added once.
        for (var i = 0; i < 2; i++)
            using (await client.GetAsync($"{builder}&added={exId}")) { }
        await using var db = await app.Get<IDbContextFactory<AppDb>>().CreateDbContextAsync();
        Assert.Equal(1, await db.DayExercises.CountAsync(x => x.WorkoutDayId == second.Id && x.ExerciseId == exId));
        Assert.Equal(0, await db.DayExercises.CountAsync(x => x.WorkoutDayId != second.Id && x.ExerciseId == exId));
    }
}
