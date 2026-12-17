using System.Net;
using System.Text.RegularExpressions;
using Discipline.Core;
using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Tests;

/// <summary>[NUT-11, NUT-12, NUT-13, NUT-14] My foods, recipes, labels and the Food screen's table.</summary>
public class FoodLibraryTests
{
    [Fact] // NUT-11 acceptance
    public async Task Typed_foods_are_saved_and_edits_leave_the_log_alone()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var (food, lib) = (app.Get<FoodService>(), app.Get<FoodLibraryService>());
        var today = app.Get<HistoryService>().Today;

        await food.AddAsync(new("Greek yogurt", 150, 15, Date: today.AddDays(-1), Remember: true));
        await food.AddAsync(new("greek yogurt ", 150, 15, Remember: true)); // the same food, linked
        await food.AddAsync(new("Gum", 5, Remember: false));                // not kept
        var rows = await lib.RowsAsync(FoodKind.Food);
        var yogurt = Assert.Single(rows);
        Assert.Equal(("Greek yogurt", 150, 15m, 2), (yogurt.Name, yogurt.Kcal, yogurt.ProteinG, yogurt.Uses));

        await lib.SaveFoodAsync(new(yogurt.Id, "Greek yogurt", "1 cup", 160, 16, null, null, ["Snack", "High protein"]));
        Assert.Equal(150, (await food.DayAsync(today.AddDays(-1))).Single().Kcal); // the log keeps its values
        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/food/library"));
        Assert.Contains("Greek yogurt", html);
        Assert.Contains("1 cup", html);
        Assert.Matches("class=\"lbadge\" style=\"--h:\\d+\">High protein<", html);

        var dup = await Assert.ThrowsAsync<ArgumentException>(() => lib.SaveFoodAsync(new(null, "GREEK YOGURT", null, 100, null, null, null, [])));
        Assert.Equal("You already have a food called GREEK YOGURT.", dup.Message);
        await Assert.ThrowsAsync<ArgumentException>(() => lib.SaveFoodAsync(new(null, " ", null, 100, null, null, null, [])));
        // kcal from the macros, as on the Food screen
        var bowl = await lib.SaveFoodAsync(new(null, "Bowl", null, null, 40, 50, 15, []));
        Assert.Equal(495, (await lib.GetFoodAsync(bowl))!.Kcal);
    }

    [Fact] // NUT-12 acceptance
    public async Task Recipes_sum_their_foods_log_like_a_food_and_duplicate()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var (food, lib) = (app.Get<FoodService>(), app.Get<FoodLibraryService>());
        var today = app.Get<HistoryService>().Today;
        var oats = await lib.SaveFoodAsync(new(null, "Oats", "1 cup", 300, 10, 54, 6, ["Breakfast"]));
        var milk = await lib.SaveFoodAsync(new(null, "Milk", "1 cup", 100, 8, 12, null, []));
        var id = await lib.SaveRecipeAsync(new(null, "Overnight oats", ["Breakfast"], 2, [new(oats, 1), new(milk, 2)]));

        var r = (await lib.GetRecipeAsync(id))!;
        Assert.Equal((250, 13m, 500), (r.PerServing.Kcal, r.PerServing.ProteinG, r.Whole.Kcal));
        Assert.Contains("data-test=\"recipe-each-kcal\"><b>250<", WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync($"/food/recipes/{id}")));

        await lib.LogAsync(FoodKind.Recipe, id, today);
        var logged = Assert.Single(await food.DayAsync(today));
        Assert.Equal(("Overnight oats", 250, 13m), (logged.Name, logged.Kcal, logged.ProteinG));

        // Later changes to a food carry into the recipe, not into what was logged.
        await lib.SaveFoodAsync(new(milk, "Milk", "1 cup", 120, 8, 12, null, []));
        Assert.Equal(270, (await lib.GetRecipeAsync(id))!.PerServing.Kcal);
        Assert.Equal(250, (await food.DayAsync(today)).Single().Kcal);

        var copy = (await lib.GetRecipeAsync(await lib.DuplicateRecipeAsync(id)))!;
        Assert.Equal(("Overnight oats (copy)", 2m), (copy.Name, copy.Yield));
        Assert.Equal(["Breakfast"], copy.Labels);
        Assert.Equal([("Oats", 1m), ("Milk", 2m)], copy.Items.Select(i => (i.Name, i.Servings)));
        Assert.Equal("Overnight oats (copy 2)", (await lib.GetRecipeAsync(await lib.DuplicateRecipeAsync(id)))!.Name);

        // A food a recipe uses can't be deleted; deleting a recipe leaves the log.
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => lib.DeleteFoodAsync(oats));
        Assert.StartsWith("Recipes use this food: Overnight oats, ", refused.Message);
        Assert.Contains("Overnight oats (copy 2)", refused.Message);
        await Assert.ThrowsAsync<ArgumentException>(() => lib.SaveRecipeAsync(new(null, "Empty", [], 1, [])));
        await Assert.ThrowsAsync<ArgumentException>(() => lib.SaveRecipeAsync(new(null, "overnight OATS", [], 1, [new(oats, 1)])));
        await lib.DeleteRecipeAsync(id);
        Assert.Equal(250, (await food.DayAsync(today)).Single().Kcal);
        Assert.Equal(2, (await lib.RowsAsync(FoodKind.Recipe)).Count);
    }

    [Fact] // NUT-14 acceptance: the Food screen's table, by last used
    public async Task Food_screen_lists_foods_and_recipes_by_last_used()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var (food, lib) = (app.Get<FoodService>(), app.Get<FoodLibraryService>());
        var today = app.Get<HistoryService>().Today;
        var oats = await lib.SaveFoodAsync(new(null, "Oats", null, 300, 10, null, null, ["Breakfast"]));
        var soup = await lib.SaveFoodAsync(new(null, "Soup", null, 200, null, null, null, ["Lunch"]));
        var bowl = await lib.SaveRecipeAsync(new(null, "Oat bowl", ["Breakfast"], 1, [new(oats, 1)]));
        await lib.LogAsync(FoodKind.Food, soup, today.AddDays(-2));
        await lib.LogAsync(FoodKind.Recipe, bowl, today.AddDays(-1));

        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/food"));
        Assert.Contains("data-test=\"food-table\"", html);
        Assert.DoesNotContain("aria-label=\"Recent foods\"", html);
        Assert.Equal(["r" + bowl, "f" + soup, "f" + oats], Regex.Matches(html, "<tr data-row=\"(\\w+)\"").Select(m => m.Groups[1].Value));
        Assert.Contains("aria-label=\"Add a serving of Oat bowl\"", html);
        Assert.Contains("aria-sort=\"descending\"", html);
        Assert.Contains("data-test=\"food-table-count\">3 of 3<", html);

        // + logs a serving on the day shown
        await lib.LogAsync(FoodKind.Recipe, bowl, today.AddDays(-5));
        Assert.Equal(300, (await food.DaysAsync(today.AddDays(-5), today.AddDays(-5)))[0].Kcal);
    }

    [Fact] // NUT-11: food logged before My foods is added to it once, linked
    public async Task The_food_log_fills_my_foods_once()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var food = app.Get<FoodService>();
        await food.AddAsync(new("Toast", 180, Date: app.Get<HistoryService>().Today.AddDays(-3)));
        await food.AddAsync(new("toast", 200));
        await food.AddAsync(new("", 90));

        var dbf = app.Get<IDbContextFactory<AppDb>>();
        await using (var db = await dbf.CreateDbContextAsync())
        {
            db.Settings.RemoveRange(db.Settings.Where(s => s.Key == FoodLibraryService.BackfillKey));
            await db.SaveChangesAsync();
            await FoodLibraryService.BackfillAsync(db);
            await FoodLibraryService.BackfillAsync(db); // a second start does nothing
        }
        var toast = Assert.Single(await app.Get<FoodLibraryService>().RowsAsync());
        Assert.Equal(("toast", 200, 2), (toast.Name, toast.Kcal, toast.Uses)); // the latest values, both entries linked
    }
}
