using System.Net;
using System.Text;
using Discipline.Core;
using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Discipline.Web.Tests;

/// <summary>[CAR-01..04, BW-01, BW-02, TRD-01, TOD-01] Runs in a program, body weight, the HA sensor and the Today period.</summary>
public class CardioBodyTests
{
    private static async Task<(AppFactory App, int LiftId)> RunProgramAsync(Action<DayExercise> edit)
    {
        var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var id = await programs.CreateAsync();
        var day = (await programs.GetAsync(id))!.Days.Single();
        var run = (await programs.ExercisesAsync()).Single(e => e.Key == "run");
        var liftId = await programs.AddLiftAsync(day.Id, run.Id);
        await programs.UpdateLiftAsync(liftId, edit);
        await programs.ActivateAsync(id);
        return (app, liftId);
    }

    private static string Scheme(NextWorkout next) => next.Lifts.Single(l => l.Lift.Exercise.Key == "run").Scheme;

    [Fact] // CAR-01, CAR-02 acceptance
    public async Task A_run_in_a_program_logs_distance_and_time_and_adds_distance()
    {
        var (app, liftId) = await RunProgramAsync(l => { l.DistanceMi = 2; l.DistanceIncrementMi = 0.25m; l.MaxDistanceMi = 3; });
        using var _ = app;
        var workouts = app.Get<WorkoutService>();
        var lift = (await app.Get<ProgramService>().ListAsync()).SelectMany(p => p.Days).SelectMany(d => d.Exercises).Single(e => e.Id == liftId);
        Assert.Equal(1, lift.Sets);
        Assert.Equal("2 mi", Scheme((await workouts.GetNextAsync())!));

        var sessionId = await workouts.StartAsync();
        var set = (await workouts.GetSessionAsync(sessionId))!.Exercises.Single().Sets.Single();
        Assert.Equal(2m, set.TargetDistanceMi);
        await workouts.LogSetAsync(set.Id, null, null, 18 * 60 + 20, 2m);
        await workouts.FinishAsync(sessionId);
        var done = (await workouts.GetSessionAsync(sessionId))!.Exercises.Single().Sets.Single();
        Assert.Equal("2 mi in 18:20", WorkoutService.Run(done));
        Assert.Equal("2.25 mi", Scheme((await workouts.GetNextAsync())!));

        // The summary shows the pace and an estimate from the default 180 lb.
        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync($"/workout/{sessionId}/summary"));
        Assert.Contains("2 mi in 18:20 · 9:10 /mi", html);
        Assert.Contains($">{Cardio.Calories("Run", 2, 1100, CalorieSettings.Default)}<small>kcal", html);

        // Short of the distance: the same target next time.
        sessionId = await workouts.StartAsync();
        set = (await workouts.GetSessionAsync(sessionId))!.Exercises.Single().Sets.Single();
        await workouts.LogSetAsync(set.Id, null, null, 1200, 1.5m);
        await workouts.FinishAsync(sessionId);
        Assert.Equal("2.25 mi", Scheme((await workouts.GetNextAsync())!));

        // Setting where it stands from the program screen.
        await workouts.SetTargetAsync(liftId, null, null, null, 2.75m);
        Assert.Equal("2.75 mi", Scheme((await workouts.GetNextAsync())!));
    }

    [Fact] // CAR-02: time target
    public async Task A_run_can_progress_by_time()
    {
        var (app, _) = await RunProgramAsync(l => { l.Rule = RuleType.Time; l.Seconds = 1200; l.SecondsIncrement = 60; });
        using var a = app;
        var workouts = app.Get<WorkoutService>();
        Assert.Equal("20 min", Scheme((await workouts.GetNextAsync())!));
        var sessionId = await workouts.StartAsync();
        var set = (await workouts.GetSessionAsync(sessionId))!.Exercises.Single().Sets.Single();
        Assert.Null(set.TargetDistanceMi);
        await workouts.LogSetAsync(set.Id, null, null, 1200, 2.4m);
        await workouts.FinishAsync(sessionId);
        Assert.Equal("21 min", Scheme((await workouts.GetNextAsync())!));
    }

    [Fact] // CAR-04 acceptance: logged weight, or a fixed one
    public async Task Calories_use_the_logged_weight_or_the_fixed_one()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var body = app.Get<BodyService>();
        var settings = app.Get<SettingsService>();
        Assert.Equal(180, (await body.CaloriesAsync()).BodyLb); // nothing logged yet
        await body.AddAsync(200, app.Get<HistoryService>().Today);
        Assert.Equal(200, (await body.CaloriesAsync()).BodyLb);

        await settings.SetAsync(SettingsService.Keys.CardioBodySource, "fixed");
        await settings.SetAsync(SettingsService.Keys.CardioBodyLb, 170m);
        await settings.SetAsync(SettingsService.Keys.CardioNet, true);
        await settings.SetAsync(SettingsService.Keys.CardioAdjust, -5m);
        var c = await body.CaloriesAsync();
        Assert.Equal((170m, true, -5m), (c.BodyLb, c.Net, c.AdjustPct));

        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/settings?s=cardio"));
        Assert.Contains($"a 3 mi run in 30:00 on the flat ≈ <b class=\"t2\">{Cardio.Calories(Gait.Run, 3, 1800, 0, c)} kcal</b>", html);
    }

    [Fact] // BW-01, TRD-01 acceptance
    public async Task Body_weight_is_logged_by_hand_and_trended()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var body = app.Get<BodyService>();
        var today = app.Get<HistoryService>().Today;
        for (var i = 0; i < 28; i++) await body.AddAsync(184m - i / 7m, today.AddDays(-27 + i));
        var id = await body.AddAsync(250, today.AddDays(-1)); // a typo
        await body.DeleteAsync(id);

        var (trend, entries) = await body.TrendAsync(Periods.Of("4w", today));
        Assert.Equal(28, entries.Count);
        Assert.Equal(-1m, trend!.PerWeek);
        Assert.Equal(180.1m, await body.LatestAsync());

        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/body?p=4w"));
        Assert.Contains(">180.1</b>", html);
        Assert.Contains("−1 lb", html);
        Assert.DoesNotContain("250", html);
    }

    [Fact] // TOD-01 acceptance
    public async Task Today_totals_follow_the_chosen_period()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var settings = app.Get<SettingsService>();
        var today = app.Get<HistoryService>().Today;
        var client = app.CreateClient();
        Assert.Contains("data-test=\"period-label\">This week<", await client.GetStringAsync("/"));

        var since = today.AddDays(-20);
        await settings.SetAsync(SettingsService.Keys.TodayPeriod, "since");
        await settings.SetAsync(SettingsService.Keys.TodaySince, since.ToString("yyyy-MM-dd"));
        var label = Periods.Label(Periods.Of("since", today, since));
        Assert.StartsWith("Since ", label);
        Assert.Contains($"data-test=\"period-label\">{label}<", await client.GetStringAsync("/"));
    }

    // ---- The Home Assistant sensor [BW-02] -------------------------------------------------------------------------

    private sealed class FakeHa
    {
        public string Unit = "kg";
        public string State = "82.5";
        public bool Down;
        public int HistoryCalls;
        public readonly DateTime Now = DateTime.UtcNow.AddMinutes(-5);

        public HttpResponseMessage Answer(HttpRequestMessage req)
        {
            if (Down) return new(HttpStatusCode.BadGateway);
            if (req.Headers.Authorization?.Parameter != "test-token") return new(HttpStatusCode.Unauthorized);
            var path = req.RequestUri!.AbsolutePath;
            string Row(string state, DateTime at) => $$"""{"state":"{{state}}","last_changed":"{{at:yyyy-MM-ddTHH:mm:ss}}+00:00"}""";
            var attrs = $$"""{"unit_of_measurement":"{{Unit}}","device_class":"weight","friendly_name":"Bathroom scale"}""";
            var json = path switch
            {
                "/core/api/states/sensor.scale_weight" =>
                    $$"""{"entity_id":"sensor.scale_weight","state":"{{State}}","last_changed":"{{Now:yyyy-MM-ddTHH:mm:ss}}+00:00","attributes":""" + attrs + "}",
                "/core/api/states" =>
                    $$"""[{"entity_id":"sensor.scale_weight","state":"{{State}}","attributes":""" + attrs + "},"
                    + """{"entity_id":"sensor.kitchen_temp","state":"21","attributes":{"unit_of_measurement":"°C"}},"""
                    + """{"entity_id":"sensor.discipline_streak","state":"3","attributes":{"unit_of_measurement":"lb"}}]""",
                _ when path.StartsWith("/core/api/history/period/", StringComparison.Ordinal) => Hist(),
                _ => null,
            };
            return json is null ? new(HttpStatusCode.NotFound)
                : new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

            string Hist()
            {
                HistoryCalls++;
                return "[[" + string.Join(",", Row("83.0", Now.AddDays(-3)), Row("unavailable", Now.AddDays(-2)),
                    Row("82.8", Now.AddDays(-2)), Row(State, Now)) + "]]";
            }
        }
    }

    private sealed class Handler(FakeHa ha) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(ha.Answer(request));
    }

    private static AppFactory WithSensor(FakeHa ha) => new()
    {
        Configure = b =>
        {
            b.UseSetting("Discipline:SupervisorToken", "test-token");
            b.ConfigureTestServices(s => s.AddHttpClient(HaBridge.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new Handler(ha)));
        },
    };

    [Fact] // BW-02 acceptance
    public async Task A_scale_in_Home_Assistant_is_read_with_its_history()
    {
        var ha = new FakeHa();
        using var app = WithSensor(ha);
        _ = app.Server;
        var sensor = app.Get<BodySensor>();
        var body = app.Get<BodyService>();
        Assert.True(sensor.Available);

        // Settings offers sensors that report a weight, not the app's own.
        var options = await sensor.CandidatesAsync();
        Assert.Equal("sensor.scale_weight", Assert.Single(options).EntityId);
        Assert.Equal("Bathroom scale", options[0].Name);

        await app.Get<SettingsService>().SetAsync(SettingsService.Keys.BodySensor, "sensor.scale_weight");
        await sensor.SyncAsync();
        var entries = await body.ListAsync();
        Assert.Equal([183m, 182.5m, 181.9m], entries.Select(e => e.Lb)); // kg → lb, "unavailable" skipped
        Assert.All(entries, e => Assert.True(e.FromSensor));
        Assert.True(sensor.LastOk);
        Assert.Equal(1, ha.HistoryCalls);

        // The next read adds only what is new, and doesn't ask for the history again.
        Assert.Equal(0, await sensor.SyncAsync());
        Assert.Equal(1, ha.HistoryCalls);
        Assert.Equal("Read 181.9 lb, nothing new", sensor.Status);

        // A reading removed in the app stays removed.
        await body.DeleteAsync(entries[0].Id);
        await sensor.SyncAsync();
        Assert.Equal(2, (await body.ListAsync()).Count);

        // A manual entry sits alongside; the newest reading feeds the calories.
        await body.AddAsync(180, app.Get<HistoryService>().Today);
        Assert.Equal(180m, (await body.CaloriesAsync()).BodyLb);

        // Home Assistant being down shows in Settings and changes nothing else.
        ha.Down = true;
        Assert.Equal(0, await sensor.SyncAsync());
        Assert.False(sensor.LastOk);
        Assert.StartsWith("Error: ", sensor.Status);
        Assert.Equal(3, (await body.ListAsync()).Count);
        var html = WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync("/settings?s=body"));
        Assert.Contains("sensor.scale_weight", html);
        Assert.Contains("Error: ", html);
    }

    [Fact] // BW-02
    public async Task A_sensor_that_is_not_a_weight_is_refused()
    {
        var ha = new FakeHa { Unit = "%", State = "18.2" };
        using var app = WithSensor(ha);
        _ = app.Server;
        await app.Get<SettingsService>().SetAsync(SettingsService.Keys.BodySensor, "sensor.scale_weight");
        var sensor = app.Get<BodySensor>();
        Assert.Equal(0, await sensor.SyncAsync());
        Assert.False(sensor.LastOk);
        Assert.Contains("not a weight", sensor.Status);
        Assert.Empty(await app.Get<BodyService>().ListAsync());

        await app.Get<SettingsService>().SetAsync(SettingsService.Keys.BodySensor, "sensor.missing");
        await sensor.SyncAsync();
        Assert.Contains("no such entity", sensor.Status);
    }

    [Fact] // BW-02: outside Home Assistant there is nothing to read
    public async Task Without_a_token_the_sensor_is_not_offered()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var sensor = app.Get<BodySensor>();
        Assert.False(sensor.Available);
        Assert.Empty(await sensor.CandidatesAsync());
        await app.Get<SettingsService>().SetAsync(SettingsService.Keys.BodySensor, "sensor.scale_weight");
        await sensor.SyncAsync();
        Assert.Equal("Not running under Home Assistant", sensor.Status);
    }
}
