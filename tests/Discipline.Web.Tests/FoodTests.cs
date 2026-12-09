using System.Net;
using System.Text;
using Discipline.Core;
using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Discipline.Web.Tests;

/// <summary>[NUT-01..05, CAR-06, BW-03] Food, calories burned, and importing a scale's past readings.</summary>
public class FoodTests
{
    [Fact] // NUT-01, NUT-02 acceptance
    public async Task Food_is_logged_with_macros_and_totalled_by_day()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var food = app.Get<FoodService>();
        var today = app.Get<HistoryService>().Today;

        var bowl = await food.AddAsync(new("Chicken bowl", null, 40, 50, 15));
        await food.AddAsync(new("Protein shake", 160, 30, 4, 2));
        await food.AddAsync(new("", 800));
        await food.AddAsync(new("Pizza", 900, Date: today.AddDays(-1)));
        await Assert.ThrowsAsync<ArgumentException>(() => food.AddAsync(new("Nothing", null)));
        await Assert.ThrowsAsync<ArgumentException>(() => food.AddAsync(new("Too much", 50000)));

        var items = await food.DayAsync(today);
        Assert.Equal(3, items.Count);
        Assert.Equal(495, items.Single(f => f.Id == bowl).Kcal);
        var days = await food.DaysAsync(today.AddDays(-1), today);
        Assert.Equal([900, 1455], days.Select(d => d.Kcal));
        Assert.Equal(70, days[1].ProteinG);

        await food.UpdateAsync(bowl, new("Chicken bowl", 520, 40, 50, 15, today));
        Assert.Equal(1480, (await food.DaysAsync(today, today))[0].Kcal);
        Assert.Equal((2380, 2), await food.TotalAsync(Periods.Of("7d", today)));

        // Recent foods: named ones, newest first, once each.
        await food.RepeatAsync(bowl);
        Assert.Equal(["Chicken bowl", "Protein shake", "Pizza"], (await food.RecentAsync()).Select(f => f.Name));

        await food.DeleteAsync(bowl);
        Assert.Single(await food.DayAsync(today), f => f.Name == "Chicken bowl"); // the repeat stays

        // The Food screen with a target.
        await app.Get<SettingsService>().SetAsync(SettingsService.Keys.FoodKcalTarget, 2400);
        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/food"));
        Assert.Contains("data-test=\"food-eaten\">1,480<", html);
        Assert.Matches("data-test=\"food-left\">\\s*<b>920</b>", html);
        Assert.Contains("Pizza", WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync($"/food?d={today.AddDays(-1):yyyy-MM-dd}")));
    }

    [Fact] // NUT-03, NUT-04, NUT-05
    public async Task Today_shows_food_and_calories_for_the_period()
    {
        using var app = new AppFactory();
        _ = app.Server;
        await app.Get<FoodService>().AddAsync(new("Oats", 420));
        await app.Get<FoodService>().AddAsync(new("Shake", 160));
        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/"));
        Assert.Contains("data-test=\"today-eaten\">580<", html);
        Assert.Contains("data-test=\"period-eaten\">580<", html);
        Assert.Contains("aria-label=\"Calories to add\"", html);
        Assert.Contains("Add Oats again, 420 kcal", html);
        Assert.Contains("href=\"food\"", html);
    }

    [Fact] // NUT-03 acceptance: 2,400 target, 1,850 eaten, 450 burned
    public async Task Today_shows_net_calories_against_the_target_plus_burned()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var settings = app.Get<SettingsService>();
        await settings.SetAsync(SettingsService.Keys.FoodKcalTarget, 2400);
        await settings.SetAsync(SettingsService.Keys.CardioMethod, "perMile");
        await settings.SetAsync(SettingsService.Keys.StrengthMet, 0m);
        await app.Get<FoodService>().AddAsync(new("Day of food", 1850));

        // A 4.5 mi run at 100 kcal a mile.
        var workouts = app.Get<WorkoutService>();
        var id = await workouts.StartQuickAsync();
        await workouts.AddExerciseAsync(id, (await app.Get<ProgramService>().ExercisesAsync()).First(e => e.Name == "Run").Id);
        var set = (await workouts.GetSessionAsync(id))!.Exercises.Single().Sets.First();
        await workouts.LogSetAsync(set.Id, null, null, 2400, 4.5m);
        await workouts.FinishAsync(id);

        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/"));
        Assert.Contains("data-test=\"today-allowed-kcal\">2,850<", html); // gross / net allowed [NUT-03]
        Assert.Contains("data-test=\"today-net\">1,400<", html);
        Assert.Contains("data-test=\"today-eaten\">1,850<", html);
        Assert.Contains("data-test=\"today-burned\">450<", html);
        Assert.Matches("data-test=\"today-left\">\\s*<b>1,000</b>", html);
        Assert.Contains("<b class=\"t2\">2,850</b> allowed today: your 2,400 target plus 450 burned", html);
        // All that was eaten on the bar: the net part and the part burned off, in their own colors.
        Assert.Contains("1,850 kcal eaten of 2,850 allowed: 1,400 net, 450 burned off", html);
        Assert.Contains("class=\"net\" style=\"width:49.12%\"", html);
        Assert.Contains("class=\"off\" style=\"width:15.79%\"", html);

        // Over what the day allows.
        await app.Get<FoodService>().AddAsync(new("Pizza", 1250));
        html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/"));
        Assert.Matches("data-test=\"today-left\">\\s*<b style=\"color:var\\(--amber\\)\">250</b>", html);
        Assert.Contains("class=\"over\" style=\"width:", html);
        Assert.DoesNotContain("class=\"over\" style=\"width:0%", html);
    }

    /// <summary>A 4.5 mi run at 100 kcal a mile, finished now: 450 kcal burned today.</summary>
    private static async Task RunAsync(AppFactory app)
    {
        await app.Get<SettingsService>().SetAsync(SettingsService.Keys.CardioMethod, "perMile");
        await app.Get<SettingsService>().SetAsync(SettingsService.Keys.StrengthMet, 0m);
        var workouts = app.Get<WorkoutService>();
        var id = await workouts.StartQuickAsync();
        await workouts.AddExerciseAsync(id, (await app.Get<ProgramService>().ExercisesAsync()).First(e => e.Name == "Run").Id);
        var set = (await workouts.GetSessionAsync(id))!.Exercises.Single().Sets.First();
        await workouts.LogSetAsync(set.Id, null, null, 2400, 4.5m);
        await workouts.FinishAsync(id);
    }

    [Fact] // NUT-06 acceptance
    public async Task Food_screen_shows_the_day_net()
    {
        using var app = new AppFactory();
        _ = app.Server;
        await app.Get<SettingsService>().SetAsync(SettingsService.Keys.FoodKcalTarget, 2400);
        await app.Get<FoodService>().AddAsync(new("Day of food", 1850));
        await app.Get<FoodService>().AddAsync(new("Yesterday", 2000, Date: app.Get<HistoryService>().Today.AddDays(-1)));
        await RunAsync(app);

        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/food"));
        Assert.Contains("data-test=\"food-net\">1,400<", html);
        Assert.Contains("data-test=\"food-eaten\">1,850<", html);
        Assert.Contains("data-test=\"food-allowed-kcal\">2,850<", html);
        Assert.Contains("data-test=\"food-burned\">450<", html);
        Assert.Matches("data-test=\"food-left\">\\s*<b>1,000</b>", html);
        Assert.Contains("<b class=\"t2\">2,850</b> allowed today: your 2,400 target plus 450 burned", html);
        // The 7 days: today's bar is 1,400 net under 450 burned off; yesterday's is all net.
        var today = app.Get<HistoryService>().Today;
        Assert.Contains($"data-test=\"food-bar-{today:yyyy-MM-dd}\" data-net=\"1400\" data-off=\"450\"", html);
        Assert.Contains($"data-test=\"food-bar-{today.AddDays(-1):yyyy-MM-dd}\" data-net=\"2000\" data-off=\"0\"", html);
        Assert.Contains("data-test=\"food-avg\">avg net 1,700 kcal", html);

        // Another day says "that day".
        html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync($"/food?d={today.AddDays(-1):yyyy-MM-dd}"));
        Assert.Contains("<b class=\"t2\">2,400</b> allowed that day: your target, nothing burned", html);
    }

    [Fact] // BW-04, NUT-07 acceptance
    public async Task Bmr_is_a_baseline_on_Today_and_Food()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var settings = app.Get<SettingsService>();
        var today = app.Get<HistoryService>().Today;
        await settings.SetAsync(SettingsService.Keys.FoodKcalTarget, 2400);
        await app.Get<FoodService>().AddAsync(new("Day of food", 1850));
        await RunAsync(app);
        var client = app.CreateClient();

        // Without body stats: a way to add them.
        Assert.Null((await app.Get<BodyService>().BmrAsync()).Kcal);
        Assert.Contains("data-test=\"today-bmr-missing\"", await client.GetStringAsync("/"));
        Assert.Contains("Add your sex, height, birth date and body weight to see your BMR.",
            WebUtility.HtmlDecode(await client.GetStringAsync("/settings?s=body")));

        await settings.SetAsync(SettingsService.Keys.BodySex, "male");
        await settings.SetAsync(SettingsService.Keys.BodyHeightIn, 70m);
        await settings.SetAsync(SettingsService.Keys.BodyBirthDate, today.AddYears(-40).ToString("yyyy-MM-dd"));
        await app.Get<BodyService>().AddAsync(180, today);
        var bmr = await app.Get<BodyService>().BmrAsync();
        Assert.Equal((1733, 40), (bmr.Kcal, bmr.Age));
        Assert.Empty(bmr.Missing);

        foreach (var (page, test) in new[] { ("/", "today"), ("/food", "food") })
        {
            var html = WebUtility.HtmlDecode(await client.GetStringAsync(page));
            Assert.Matches($"data-test=\"{test}-bmr\"[^>]*>.*BMR 1,733", html);
            Assert.Contains($"data-test=\"{test}-bmr-tick\" style=\"left:60.81%\"", html); // 1,733 of 2,850
            Assert.Matches($"data-test=\"{test}-left\">\\s*<b>1,000</b>", html); // still from the target
            Assert.DoesNotContain($"{test}-bmr-missing", html);
        }
        Assert.Contains("--bmr:", await client.GetStringAsync("/food"));
        var set = WebUtility.HtmlDecode(await client.GetStringAsync("/settings?s=body"));
        Assert.Matches("BMR <b[^>]*>1,733</b> kcal a day", set);
        Assert.Contains("from 180 lb (your latest weight), 5′ 10″ and 40 years", set);

        await settings.SetAsync(SettingsService.Keys.BodySex, "female");
        Assert.Equal(1567, (await app.Get<BodyService>().BmrAsync()).Kcal);
    }

    [Fact] // NUT-04, CAR-06 acceptance: 400 run + 300 strength burned
    public void Burned_counts_runs_walks_and_strength()
    {
        var c = new CalorieSettings { BodyLb = 180, Method = CalorieMethod.PerMile, RunKcalPerMile = 100 };
        var day = new DateTime(2026, 12, 7, 18, 0, 0);
        SessionSummary S(int minutes, int sets, params RunLog[] runs) =>
            new(1, "S", null, day, day, TimeSpan.FromMinutes(minutes), 0, sets, sets, 0, 1, runs);
        var run = S(36, 1, new RunLog("Run", 4, 36 * 60));                 // 400, no strength
        var lift = S(44, 12);                                              // 44 min at MET 5 ≈ 299
        var both = S(60, 7, new RunLog("Run", 2, 20 * 60));                // 200 + 40 min ≈ 272
        Assert.Equal((400, 0), (run.RunCalories(c), run.StrengthCalories(c)));
        Assert.Equal(299, lift.StrengthCalories(c));
        Assert.Equal(472, both.Calories(c));
        var stats = PeriodStats.Of(new DateOnly(2026, 12, 7), [run, lift], c);
        Assert.Equal(699, stats.Calories);
        Assert.Equal(0, S(60, 12).StrengthCalories(c with { StrengthMet = 0 }));
    }

    // ---- Importing a scale's past readings [BW-03] -----------------------------------------------------------------

    private sealed class FakeStats : IHaStatistics
    {
        public Func<IReadOnlyList<DailyStat>> Rows = () => [];

        public bool? InPounds;

        public Task<IReadOnlyList<DailyStat>> DailyAsync(string entityId, DateTime fromUtc, bool inPounds, CancellationToken ct = default)
        {
            InPounds = inPounds;
            return Task.FromResult(Rows());
        }
    }

    private static readonly DateTime Now = DateTime.UtcNow.AddMinutes(-5);

    private static HttpResponseMessage Ha(HttpRequestMessage req)
    {
        var now = Now;
        var json = req.RequestUri!.AbsolutePath switch
        {
            "/core/api/states/sensor.scale_weight" => "{\"entity_id\":\"sensor.scale_weight\",\"state\":\"82.5\",\"last_changed\":\"" + now.ToString("yyyy-MM-ddTHH:mm:ss") + "+00:00\",\"attributes\":{\"unit_of_measurement\":\"kg\"}}",
            var p when p.StartsWith("/core/api/history/period/", StringComparison.Ordinal) =>
                HaHistory.Answer(req.RequestUri, ("83.0", now.AddDays(-3)), ("82.8", now.AddDays(-2)), ("82.5", now)),
            _ => null,
        };
        return json is null ? new(HttpStatusCode.NotFound) : new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private sealed class Handler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(Ha(request));
    }

    /// <summary>
    /// 30 days of daily statistics: a weigh-in every third day (the value moves, so min and max differ), the value held
    /// in between.
    /// </summary>
    private static IReadOnlyList<DailyStat> Month(DateOnly today, decimal perKg = 1)
    {
        var rows = new List<DailyStat>();
        decimal? last = null;
        for (var i = 0; i < 30; i++)
        {
            var start = TimeZoneInfo.ConvertTimeToUtc(today.AddDays(-30 + i).ToDateTime(TimeOnly.MinValue), TimeZoneInfo.Local);
            if (i % 3 == 0)
            {
                var v = 84.0m - i * 0.05m;
                rows.Add(new(start, (v + (last ?? v)) / 2 * perKg, Math.Min(v, last ?? v) * perKg, Math.Max(v, last ?? v) * perKg));
                last = v;
            }
            else rows.Add(new(start, last!.Value * perKg, last.Value * perKg, last.Value * perKg));
        }
        return rows;
    }

    [Fact] // BW-03 acceptance
    public async Task Past_readings_come_from_history_and_long_term_statistics()
    {
        var stats = new FakeStats();
        using var app = new AppFactory
        {
            Configure = b =>
            {
                b.UseSetting("Discipline:SupervisorToken", "test-token");
                b.ConfigureTestServices(s =>
                {
                    s.AddHttpClient(HaBridge.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new Handler());
                    s.AddSingleton<IHaStatistics>(stats);
                });
            },
        };
        _ = app.Server;
        var today = app.Get<HistoryService>().Today;
        // Home Assistant converts the kg statistics to lb when asked.
        stats.Rows = () => Month(today, stats.InPounds == true ? 2.20462262m : 1);
        var sensor = app.Get<BodySensor>();
        var body = app.Get<BodyService>();
        Assert.Equal("Choose a sensor first", await sensor.ImportHistoryAsync(today.AddDays(-60)));
        await app.Get<SettingsService>().SetAsync(SettingsService.Keys.BodySensor, "sensor.scale_weight");

        // Choosing the sensor reads it with its recorded history (3 readings) [BW-02]; the import then adds the
        // statistics: 10 weigh-in days, one of them (3 days ago) already recorded.
        await sensor.SyncAsync();
        Assert.Equal(3, (await body.ListAsync()).Count);
        var from = today.AddDays(-60);
        var since = from.ToString(from.Year == today.Year ? "MMM d" : "MMM d, yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        Assert.Equal($"Imported 9 readings (9 from daily averages). Since {since}, Home Assistant had 3 recorded readings and 30 days of long-term statistics",
            await sensor.ImportHistoryAsync(from));
        Assert.True(stats.InPounds);
        var all = await body.ListAsync();
        Assert.Equal(12, all.Count);
        Assert.Equal(185.2m, all[0].Lb); // 84 kg on the first day
        Assert.Equal(184.9m, all[1].Lb); // 83.85 kg, the new value, not the day's mix of old and new
        Assert.Equal(12, all.Select(e => e.Date).Distinct().Count());

        Assert.StartsWith("Nothing new to import. ", await sensor.ImportHistoryAsync(today.AddDays(-60)));
        await body.DeleteAsync(all[0].Id);
        Assert.StartsWith("Nothing new to import. ", await sensor.ImportHistoryAsync(today.AddDays(-60)));
        Assert.Equal(11, (await body.ListAsync()).Count);

        // A sensor without long-term statistics: Settings says why only recent readings came in.
        stats.Rows = () => [];
        Assert.Contains("3 recorded readings and no long-term statistics for this sensor (it needs state_class: measurement)",
            await sensor.ImportHistoryAsync(today.AddDays(-60)));

        // Without statistics the recorded readings still come in, and Settings says why.
        stats.Rows = () => throw new InvalidOperationException("Unknown command");
        var line = await sensor.ImportHistoryAsync(today.AddDays(-60));
        Assert.Contains("long-term statistics unavailable: Unknown command", line);
        Assert.True(sensor.LastOk);
    }

    [Fact] // BW-03: statistics rows as Home Assistant sends them
    public void Statistics_rows_parse_both_time_formats()
    {
        var rows = HaStatistics.Parse(System.Text.Json.Nodes.JsonNode.Parse("""
            [{"start": 1733011200000.0, "end": 1733097600000.0, "mean": 82.4, "min": 82.1, "max": 82.6},
             {"start": "2024-12-02T00:00:00+00:00", "mean": 82.2},
             {"start": 1733184000000, "mean": null}]
            """));
        Assert.Equal(2, rows.Count);
        Assert.Equal(new DateTime(2024, 12, 1, 0, 0, 0, DateTimeKind.Utc), rows[0].StartUtc);
        Assert.Equal((82.4m, 82.1m, 82.6m), (rows[0].Mean, rows[0].Min, rows[0].Max));
        Assert.Equal((82.2m, 82.2m), (rows[1].Min, rows[1].Max));
    }
}
