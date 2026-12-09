using System.Net;
using System.Text.RegularExpressions;
using Discipline.Core;
using Discipline.Web.Services;

namespace Discipline.Web.Tests;

/// <summary>[TOD-02, TOD-03, GOAL-09, NUT-02] Today's Totals card and card layout, records on Goals, macro % targets.</summary>
public class TodayLayoutTests
{
    /// <summary>Today's card keys in their phone order (the CSS order each wrapper carries).</summary>
    private static List<string> Order(string html) => Regex.Matches(html, "class=\"tcard\" style=\"order:(\\d+)\" data-card=\"(\\w+)\"")
        .OrderBy(m => int.Parse(m.Groups[1].Value)).Select(m => m.Groups[2].Value).ToList();

    /// <summary>The markup from a card's wrapper to the next card's.</summary>
    private static string Card(string html, string key)
    {
        var at = html.IndexOf($"data-card=\"{key}\"", StringComparison.Ordinal);
        Assert.True(at >= 0, $"no {key} card");
        var next = html.IndexOf("data-card=\"", at + 10, StringComparison.Ordinal);
        return next < 0 ? html[at..] : html[at..next];
    }

    [Fact] // TOD-02, TOD-03, GOAL-09 acceptance
    public async Task Today_cards_follow_settings_and_records_show_on_goals()
    {
        using var app = new AppFactory();
        _ = app.Server;
        await DemoData.GenerateAsync(app.Services);
        var client = app.CreateClient();
        var settings = app.Get<SettingsService>();

        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/"));
        Assert.Equal("hero", Order(html)[0]);
        Assert.Equal(["week", "totals", "food"], Order(html).Skip(1).Take(3));

        // One Totals card holds the period menu, its stats and the lift chart; This week holds only the week.
        var totals = Card(html, "totals");
        foreach (var part in new[] { "data-test=\"period-label\"", "data-test=\"totals-chart\"", "data-test=\"period-burned\"", "Body weight" })
            Assert.Contains(part, totals);
        var week = Card(html, "week");
        Assert.Contains("class=\"week\"", week);
        Assert.DoesNotContain("period-label", week);
        Assert.Single(Regex.Matches(html, "data-test=\"totals-chart\""));
        // Choosing a period changes the Totals card, chart included (the chart follows it).
        await settings.SetAsync(SettingsService.Keys.TodayPeriod, "3m");
        Assert.Contains("data-test=\"period-label\">Last 3 months<", Card(WebUtility.HtmlDecode(await client.GetStringAsync("/")), "totals"));

        // Hide Food today and move Personal records to the top: kept, so a reload shows the same.
        var cards = TodayLayout.Show(settings.TodayCards, "food", false);
        for (var i = 0; i < 5; i++) cards = TodayLayout.Move(cards, "records", -1);
        await settings.SetTodayCardsAsync(cards);
        Assert.Equal("records,week,totals,!food,goals,sessions", settings.Get(SettingsService.Keys.TodayCards));
        html = WebUtility.HtmlDecode(await client.GetStringAsync("/"));
        Assert.Equal(["hero", "records"], Order(html).Take(2));
        Assert.DoesNotContain("data-card=\"food\"", html);
        Assert.DoesNotContain("Calories to add", html);
        Assert.Contains("data-test=\"records-card\"", Card(html, "records"));

        // Settings › Today lists the cards in that order, food switched off.
        var set = WebUtility.HtmlDecode(await client.GetStringAsync("/settings?s=today"));
        Assert.Equal(["records", "week", "totals", "food", "goals", "sessions"],
            Regex.Matches(set, "class=\"opt card-order[^\"]*\" data-card=\"(\\w+)\"").Select(m => m.Groups[1].Value));
        Assert.Contains("class=\"opt card-order off\" data-card=\"food\"", set);
        Assert.Contains("aria-label=\"Move Personal records up\" disabled", set);

        // Goals shows the records card too, linking to the sessions.
        var record = (await app.Get<HistoryService>().GetAsync()).Records[0];
        var goals = WebUtility.HtmlDecode(await client.GetStringAsync("/goals"));
        Assert.Contains("data-test=\"records-card\"", goals);
        Assert.Contains($"href=\"history/{record.SessionId}", goals);
        Assert.Contains(record.Exercise, goals);
    }

    [Fact] // NUT-02: a macro target in grams or as a % of the kcal target
    public async Task Macro_targets_can_be_a_percent_of_calories()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var settings = app.Get<SettingsService>();
        await settings.SetAsync(SettingsService.Keys.FoodKcalTarget, 2400);
        await settings.SetAsync(SettingsService.Keys.MacroGrams(Macro.Protein), 150);
        Assert.Equal(150, settings.FoodProteinTarget);

        await settings.SetMacroUnitAsync(Macro.Protein, pct: true);
        Assert.Equal(25, settings.MacroPct(Macro.Protein)); // 150 g carried across: 600 of 2,400 kcal
        await settings.SetAsync(SettingsService.Keys.MacroPct(Macro.Protein), 30);
        Assert.Equal(180, settings.FoodProteinTarget);
        await settings.SetAsync(SettingsService.Keys.FoodKcalTarget, 3000);
        Assert.Equal(225, settings.FoodProteinTarget); // follows the kcal target

        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/food"));
        Assert.Contains("data-test=\"tgt-protein-g\">= 225 g<", html);
        Assert.Contains("/ 225 g", html);
        Assert.DoesNotContain("<span>kcal</span></div></label>", html); // the Calories box has no cut-off unit

        await settings.SetMacroUnitAsync(Macro.Protein, pct: false);
        Assert.Equal(225, settings.MacroGrams(Macro.Protein)); // back to grams, keeping the target
        Assert.Equal(225, settings.FoodProteinTarget);
    }
}
