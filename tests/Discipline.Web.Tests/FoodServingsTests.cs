using System.Net;
using Discipline.Core;
using Discipline.Web.Services;

namespace Discipline.Web.Tests;

/// <summary>[NUT-05, NUT-08, NUT-09, IMP-03, IMP-05] Servings, earlier days, Food in the tab bar, servings in CSV.</summary>
public class FoodServingsTests
{
    [Fact] // NUT-08 acceptance
    public async Task Servings_are_adjusted_after_adding()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var food = app.Get<FoodService>();
        var today = app.Get<HistoryService>().Today;

        var oats = await food.AddAsync(new("Oats", 150, 5));
        var item = (await food.DayAsync(today)).Single();
        Assert.Equal((1m, 150, 5m), (item.Servings, item.Kcal, item.ProteinG));

        // + twice on the list: 2 servings
        await food.SetServingsAsync(oats, Nutrition.StepServings(1, 1)!.Value);
        await food.SetServingsAsync(oats, Nutrition.StepServings(1.5m, 1)!.Value);
        var day = (await food.DaysAsync(today, today))[0];
        Assert.Equal((300, 10m), (day.Kcal, day.ProteinG));
        Assert.Equal((300, 1), await food.TotalAsync(Periods.Of("7d", today)));

        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/food"));
        Assert.Contains($"data-test=\"servings-{oats}\" title=\"Servings\">2<", html);
        Assert.Contains($"data-test=\"kcal-{oats}\">300<", html);
        Assert.Contains("2 × 150 · P 10", html);
        Assert.Contains("aria-label=\"One half serving more of Oats\"", html);

        // 1.5 in the editor
        await food.UpdateAsync(oats, new("Oats", 150, 5, Date: today, Servings: 1.5m));
        item = (await food.DayAsync(today)).Single();
        Assert.Equal((1.5m, 225, 7.5m, 150), (item.Servings, item.Kcal, item.ProteinG, item.ServingKcal));

        await Assert.ThrowsAsync<ArgumentException>(() => food.SetServingsAsync(oats, 0));
        await Assert.ThrowsAsync<ArgumentException>(() => food.AddAsync(new("Too many", 100, Servings: 51)));

        // Repeating a recent food repeats its servings (Today's chips and the Food screen's).
        await food.RepeatAsync(oats);
        Assert.All(await food.DayAsync(today), f => Assert.Equal(225, f.Kcal));
        Assert.Contains("Add Oats again, 225 kcal, 1.5 servings", WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/food")));
    }

    [Fact] // NUT-09 acceptance
    public async Task Earlier_days_are_added_to_and_edited()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var food = app.Get<FoodService>();
        var today = app.Get<HistoryService>().Today;
        var (d1, d2) = (today.AddDays(-11), today.AddDays(-10));
        var client = app.CreateClient();

        var html = WebUtility.HtmlDecode(await client.GetStringAsync($"/food?d={d1:yyyy-MM-dd}"));
        Assert.Contains($"data-test=\"add-label\">Add food · {d1.ToString(d1.Year == today.Year ? "ddd, MMM d" : "MMM d, yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-US"))}<", html);
        Assert.Contains("aria-haspopup=\"dialog\"", html); // the day opens a date picker

        var snack = await food.AddAsync(new("Snack", 400, Date: d1));
        var bowl = await food.AddAsync(new("Bowl", 600, Date: d1));
        Assert.Equal(1000, (await food.DaysAsync(d1, d1))[0].Kcal);
        Assert.Equal(new TimeOnly(12, 0), TimeOnly.FromDateTime((await food.DayAsync(d1)).First().Local));

        // Servings, and an exact time, on that day
        await food.UpdateAsync(bowl, new("Bowl", 600, Date: d1, Servings: 0.5m, Time: new TimeOnly(19, 30)));
        var days = await food.DaysAsync(d1, d2);
        Assert.Equal(700, days[0].Kcal);
        Assert.Equal(new TimeOnly(19, 30), TimeOnly.FromDateTime((await food.DayAsync(d1)).Single(f => f.Id == bowl).Local));
        Assert.Contains($"data-test=\"food-bar-{d1:yyyy-MM-dd}\" data-net=\"700\"",
            WebUtility.HtmlDecode(await client.GetStringAsync($"/food?d={d1:yyyy-MM-dd}")));

        // Moving the snack to the next day moves its kcal, keeping its time
        await food.UpdateAsync(snack, new("Snack", 400, Date: d2));
        days = await food.DaysAsync(d1, d2);
        Assert.Equal([300, 400], days.Select(d => d.Kcal));
        Assert.Equal(new TimeOnly(12, 0), TimeOnly.FromDateTime((await food.DayAsync(d2)).Single().Local));

        // Repeating a recent food from that day adds it there
        await food.RepeatAsync(bowl, d2);
        Assert.Equal(700, (await food.DaysAsync(d2, d2))[0].Kcal);
    }

    [Fact] // NUT-05: Food in the phone tab bar
    public async Task Tab_bar_has_food()
    {
        using var app = new AppFactory();
        var html = await app.CreateClient().GetStringAsync("/");
        var bar = html[html.IndexOf("class=\"tabbar\"", StringComparison.Ordinal)..];
        bar = bar[..bar.IndexOf("</nav>", StringComparison.Ordinal)];
        Assert.Contains("href=\"food\"", bar);
        Assert.Equal(8, System.Text.RegularExpressions.Regex.Matches(bar, "<a ").Count);
    }

    [Fact] // IMP-03, IMP-05: servings in the food export, and it imports back
    public async Task Food_export_has_servings_and_imports_back()
    {
        using var source = new AppFactory();
        _ = source.Server;
        var food = source.Get<FoodService>();
        await food.AddAsync(new("Oats", 167, 5, 27, 3, Servings: 1.5m));
        await food.AddAsync(new("Tea", 5));
        var csv = await source.CreateClient().GetStringAsync("/export/food.csv");
        var lines = csv.TrimStart('﻿').Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal("date,time,name,kcal,protein_g,carbs_g,fat_g,servings", lines[0]);
        Assert.EndsWith(",Oats,251,7.5,40.5,4.5,1.5", lines[1]); // totals, then the servings

        using var app = new AppFactory();
        _ = app.Server;
        var import = app.Get<ImportService>();
        var r = await import.RunAsync(ImportKind.Food, csv, import.Options(false, false), save: true);
        Assert.Equal((2, 0), (r.Add, r.Errors.Count));
        var oats = (await app.Get<FoodService>().ListAsync(DateOnly.MinValue, app.Get<HistoryService>().Today)).Single(f => f.Name == "Oats");
        Assert.Equal((1.5m, 167, 251, 5m), (oats.Servings, oats.ServingKcal, oats.Kcal, oats.ServingProteinG));
        Assert.Equal(0, (await import.RunAsync(ImportKind.Food, csv, import.Options(false, false), save: true)).Add); // matched on totals
    }
}
