using System.Net;
using Discipline.Web.Services;

namespace Discipline.Web.Tests;

/// <summary>[NUT-10] Copying the day before onto the day shown, with Undo.</summary>
public class CopyDayTests
{
    [Fact] // NUT-10 acceptance
    public async Task Yesterday_is_copied_onto_today_and_undone()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var food = app.Get<FoodService>();
        var today = app.Get<HistoryService>().Today;
        var yesterday = today.AddDays(-1);

        // Yesterday: 3 entries, 1,850 kcal; today has its own snack.
        await food.AddAsync(new("Oats", 300, 10, 50, 6, yesterday, Time: new TimeOnly(7, 30)));
        await food.AddAsync(new("Chicken bowl", 650, Date: yesterday, Servings: 1, Time: new TimeOnly(12, 15)));
        await food.AddAsync(new("Pasta", 450, 20, Date: yesterday, Servings: 2, Time: new TimeOnly(19, 0)));
        await food.AddAsync(new("Snack", 200, Date: today));

        var client = app.CreateClient();
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/food"));
        Assert.Matches("data-test=\"copy-day\"[\\s\\S]*?Copy yesterday[\\s\\S]*?3 entries · 1,850 kcal", html);

        var ids = await food.CopyDayAsync(yesterday, today);
        Assert.Equal(3, ids.Count);
        var day = await food.DayAsync(today);
        Assert.Equal(4, day.Count);
        Assert.Equal(2050, (await food.DaysAsync(today, today))[0].Kcal);
        var pasta = day.Single(f => f.Name == "Pasta");
        Assert.Equal((2m, 450, 20m, new TimeOnly(19, 0)), (pasta.Servings, pasta.ServingKcal, pasta.ServingProteinG, TimeOnly.FromDateTime(pasta.Local)));
        Assert.Equal(1850, (await food.DaysAsync(yesterday, yesterday))[0].Kcal); // yesterday is unchanged

        await food.DeleteManyAsync(ids);
        Assert.Equal("Snack", Assert.Single(await food.DayAsync(today)).Name);
    }

    [Fact] // NUT-10: on an earlier day, the day before it; nothing to copy, no button
    public async Task An_earlier_day_copies_the_day_before_it()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var food = app.Get<FoodService>();
        var today = app.Get<HistoryService>().Today;
        var (d1, d2) = (today.AddDays(-12), today.AddDays(-11));
        await food.AddAsync(new("Eggs", 210, Date: d1));

        var client = app.CreateClient();
        Assert.Matches($"data-test=\"copy-day\"[\\s\\S]*?Copy {d1.ToString(d1.Year == today.Year ? "ddd, MMM d" : "MMM d, yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-US"))}<",
            WebUtility.HtmlDecode(await client.GetStringAsync($"/food?d={d2:yyyy-MM-dd}")));
        Assert.DoesNotContain("data-test=\"copy-day\"", await client.GetStringAsync($"/food?d={d1:yyyy-MM-dd}"));

        Assert.Single(await food.CopyDayAsync(d1, d2));
        Assert.Equal(210, (await food.DaysAsync(d2, d2))[0].Kcal);
        Assert.Empty(await food.CopyDayAsync(today.AddDays(-30), today)); // an empty day copies nothing
    }
}
