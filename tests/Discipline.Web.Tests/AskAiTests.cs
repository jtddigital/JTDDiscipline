using System.Net;
using Discipline.Core;
using Discipline.Web.Services;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Discipline.Web.Tests;

/// <summary>[NUT-15, NUT-16, HA-18] Ask AI: the key from the app options, and recipe drafts made into recipes.</summary>
public class AskAiTests
{
    [Fact] // HA-18, NUT-15: no key, Ask AI says where to add one; with a key, the box is there and the key isn't
    public async Task The_key_comes_from_the_app_options_and_never_shows()
    {
        using (var app = new AppFactory())
        {
            Assert.False(app.Get<IFoodAi>().Configured);
            var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/food/library"));
            Assert.Contains("data-test=\"ai-off\"", html);
            Assert.Contains("Configuration", html);
            var ex = await Assert.ThrowsAsync<FoodAiException>(() => app.Get<IFoodAi>().AskAsync("rib eye", []));
            Assert.StartsWith("Add an Anthropic API key", ex.Message);
        }
        const string key = "sk-ant-test-0123456789";
        using (var app = new AppFactory { Configure = b => b.UseSetting(ClaudeFoodAi.KeyOption, key) })
        {
            Assert.True(app.Get<IFoodAi>().Configured);
            var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/food/library"));
            Assert.Contains("aria-label=\"Ask AI about a food or recipe\"", html);
            Assert.DoesNotContain(key, html);
            Assert.DoesNotContain(key, await app.CreateClient().GetStringAsync("/settings?s=data"));
        }
    }

    [Fact] // HA-18: the options file Home Assistant writes
    public async Task The_options_file_is_read()
    {
        var dir = Path.Combine(Path.GetTempPath(), "discipline-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "options.json"), """{"anthropic_api_key":"sk-ant-file","anthropic_model":"claude-sonnet-5-6"}""");
        using var app = new AppFactory { Configure = b => b.UseSetting("Discipline:DataDir", dir) };
        Assert.True(app.Get<IFoodAi>().Configured);
        Assert.Equal("claude-sonnet-5-6", app.Get<IConfiguration>()[ClaudeFoodAi.ModelOption]);
    }

    [Fact] // NUT-16 acceptance
    public async Task A_recipe_draft_adds_the_foods_my_foods_lacks()
    {
        using var app = new AppFactory { Configure = b => b.ConfigureTestServices(s => s.AddSingleton<IFoodAi, DemoFoodAi>()) };
        _ = app.Server;
        var lib = app.Get<FoodLibraryService>();
        var milk = await lib.SaveFoodAsync(new(null, "Milk", "1 cup", 100, 8, 12, 2.5m, []));

        var draft = await app.Get<IFoodAi>().AskAsync("https://example.com/berry-overnight-oats", await lib.RowsAsync());
        Assert.Equal(FoodKind.Recipe, draft.Kind);
        var matches = AiMatch.Resolve(draft.Ingredients, (await lib.RowsAsync(FoodKind.Food)).Select(f => (f.Id, f.Name)));
        Assert.Equal([null, milk, null, null], matches); // "2% milk" is Claude's match for Milk

        var id = await lib.CreateRecipeFromDraftAsync(draft.Food.Name, draft.Labels, draft.Yield,
            draft.Ingredients.Select((it, i) => (it, matches[i])).ToList());
        var r = (await lib.GetRecipeAsync(id))!;
        Assert.Equal(("Berry overnight oats", 2m), (r.Name, r.Yield));
        Assert.Equal(["Old-fashioned oats", "Milk", "Blueberries", "Honey"], r.Items.Select(i => i.Name));
        var foods = await lib.RowsAsync(FoodKind.Food);
        Assert.Equal(4, foods.Count); // Milk, plus the 3 new ones
        Assert.Equal(["Breakfast"], r.Labels);
        // New foods get their own labels; Milk, already saved, keeps its own (none) [NUT-16]
        Assert.Equal(["Breakfast", "Grain"], foods.Single(f => f.Name == "Old-fashioned oats").Labels);
        Assert.Equal(["Fruit"], foods.Single(f => f.Name == "Blueberries").Labels);
        Assert.Equal(["Sweetener"], foods.Single(f => f.Name == "Honey").Labels);
        Assert.Empty(foods.Single(f => f.Name == "Milk").Labels);

        // Again: the foods are there now, and the name gets a number
        var again = await lib.CreateRecipeFromDraftAsync(draft.Food.Name, [], 2, draft.Ingredients.Select(it => (it, (int?)null)).ToList());
        Assert.Equal("Berry overnight oats 2", (await lib.GetRecipeAsync(again))!.Name);
        Assert.Equal(5, (await lib.RowsAsync(FoodKind.Food)).Count); // only "2% milk" is new
    }
}
