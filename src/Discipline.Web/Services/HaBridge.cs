using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Channels;

namespace Discipline.Web.Services;

/// <summary>
/// Publishes sensors and fires events into Home Assistant through the Supervisor proxy
/// (<c>homeassistant_api: true</c>) [INT-01..03, HA-12]. Inactive outside HA or when switched off.
/// Failures are logged and never affect the app.
/// </summary>
public sealed class HaBridge : BackgroundService
{
    public const string HttpClientName = "supervisor";

    private readonly IHttpClientFactory _http;
    private readonly AppEvents _events;
    private readonly SettingsService _settings;
    private readonly WorkoutService _workouts;
    private readonly HistoryService _history;
    private readonly TimeProvider _clock;
    private readonly ILogger<HaBridge> _log;
    private readonly Channel<AppEvent> _queue = Channel.CreateBounded<AppEvent>(new BoundedChannelOptions(256)
        { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private CancellationTokenSource? _restTimer;

    public HaBridge(IHttpClientFactory http, AppEvents events, SettingsService settings, WorkoutService workouts,
        HistoryService history, TimeProvider clock, ILogger<HaBridge> log)
    {
        (_http, _events, _settings, _workouts, _history, _clock, _log) = (http, events, settings, workouts, history, clock, log);
    }

    public static string? Token => Environment.GetEnvironmentVariable("SUPERVISOR_TOKEN");
    public static bool Available => !string.IsNullOrEmpty(Token);
    public bool Active => Available && _settings.HaEnabled;

    /// <summary>Last publish outcome, shown in Settings.</summary>
    public string Status { get; private set; } = Available ? "Waiting" : "Not running under Home Assistant";
    public DateTime? LastPublishUtc { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!Available)
        {
            _log.LogInformation("SUPERVISOR_TOKEN not set: Home Assistant integration disabled");
            return;
        }
        _events.Raised += Enqueue;
        try
        {
            await PublishStatesAsync(ct);
            using var refresh = new PeriodicTimer(TimeSpan.FromMinutes(10), _clock);
            var tick = refresh.WaitForNextTickAsync(ct).AsTask();
            while (!ct.IsCancellationRequested)
            {
                var read = _queue.Reader.WaitToReadAsync(ct).AsTask();
                if (await Task.WhenAny(tick, read) == tick)
                {
                    await tick;
                    await PublishStatesAsync(ct);
                    tick = refresh.WaitForNextTickAsync(ct).AsTask();
                    continue;
                }
                if (!await read) break;
                var publish = false;
                while (_queue.Reader.TryRead(out var e)) publish |= await HandleAsync(e, ct);
                if (publish) await PublishStatesAsync(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            _events.Raised -= Enqueue;
        }
    }

    private void Enqueue(AppEvent e) => _queue.Writer.TryWrite(e);

    /// <summary>Fires HA events; returns true when sensor states should be republished.</summary>
    private async Task<bool> HandleAsync(AppEvent e, CancellationToken ct)
    {
        switch (e.Kind)
        {
            case AppEventKind.WorkoutStarted:
                await FireAsync("discipline_workout_started", new { session_id = e.SessionId, name = e.Data as string }, ct);
                return true;
            case AppEventKind.SetLogged:
                await FireAsync("discipline_set_logged", e.Data is null ? new { session_id = e.SessionId } : Merge(e.SessionId, e.Data), ct);
                return false;
            case AppEventKind.RestChanged:
                ScheduleRestFinished(e.SessionId, e.Data as DateTime?);
                return true;
            case AppEventKind.WorkoutFinished:
                ScheduleRestFinished(null, null);
                var snap = await _history.GetAsync();
                var summary = snap.Sessions.FirstOrDefault(s => s.Id == e.SessionId);
                await FireAsync("discipline_workout_finished", new
                {
                    session_id = e.SessionId,
                    name = summary?.Name ?? e.Data as string,
                    duration_min = summary is null ? 0 : (int)Math.Round(summary.Duration.TotalMinutes),
                    volume_lb = summary?.Volume ?? 0,
                    sets = summary?.SetsDone ?? 0,
                    prs = summary?.Prs ?? 0,
                }, ct);
                foreach (var pr in snap.Records.Where(r => r.SessionId == e.SessionId))
                    await FireAsync("discipline_pr", new { exercise = pr.Exercise, value = pr.Display, detail = pr.Detail, session_id = pr.SessionId }, ct);
                return true;
            case AppEventKind.WorkoutDiscarded:
                ScheduleRestFinished(null, null);
                return true;
            case AppEventKind.SettingsChanged:
            case AppEventKind.ProgramsChanged:
            case AppEventKind.SessionChanged:
                return true;
            default:
                return false;
        }
    }

    private static Dictionary<string, object?> Merge(int? sessionId, object data)
    {
        var d = new Dictionary<string, object?> { ["session_id"] = sessionId };
        foreach (var p in data.GetType().GetProperties())
            d[ToSnake(p.Name)] = p.GetValue(data);
        return d;
    }

    private static string ToSnake(string s) =>
        string.Concat(s.Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));

    private void ScheduleRestFinished(int? sessionId, DateTime? endsUtc)
    {
        _restTimer?.Cancel();
        _restTimer = null;
        if (endsUtc is not { } ends || sessionId is null) return;
        var cts = _restTimer = new CancellationTokenSource();
        var delay = ends - _clock.GetUtcNow().UtcDateTime;
        _ = Task.Run(async () =>
        {
            try
            {
                if (delay > TimeSpan.Zero) await Task.Delay(delay, _clock, cts.Token);
                await FireAsync("discipline_rest_finished", new { session_id = sessionId }, cts.Token);
                await PublishStatesAsync(cts.Token);
            }
            catch (OperationCanceledException) { }
        });
    }

    public async Task PublishStatesAsync(CancellationToken ct = default)
    {
        if (!Active) return;
        try
        {
            var active = await _workouts.GetActiveAsync();
            var next = await _workouts.GetNextAsync();
            var snap = await _history.GetAsync();
            var last = snap.Sessions.FirstOrDefault();
            var restEnd = active?.RestEndsAt is { } r && r > _clock.GetUtcNow().UtcDateTime ? r : (DateTime?)null;

            await SetStateAsync("binary_sensor.discipline_workout_active", active is null ? "off" : "on", new
            {
                friendly_name = "Discipline workout active",
                icon = "mdi:dumbbell",
                device_class = "running",
                workout = active?.Name,
                started = active is null ? null : Iso(active.StartedAt),
            }, ct);
            await SetStateAsync("sensor.discipline_next_workout", next?.Day.Name ?? "none", new
            {
                friendly_name = "Discipline next workout",
                icon = "mdi:calendar-check",
                program = next?.Program.Name,
                week = next?.Week,
                exercises = next?.Lifts.Select(l => $"{l.Exercise.Name}: {l.Scheme}").ToArray() ?? [],
            }, ct);
            await SetStateAsync("sensor.discipline_last_workout", last is null ? "unknown" : Iso(last.StartedUtc), new
            {
                friendly_name = "Discipline last workout",
                icon = "mdi:history",
                device_class = "timestamp",
                workout = last?.Name,
                duration_min = last is null ? 0 : (int)Math.Round(last.Duration.TotalMinutes),
                volume_lb = last?.Volume ?? 0,
            }, ct);
            await SetStateAsync("sensor.discipline_streak", snap.StreakWeeks(_history.Today).ToString(), new
            {
                friendly_name = "Discipline streak",
                icon = "mdi:fire",
                unit_of_measurement = "wk",
                state_class = "measurement",
            }, ct);
            await SetStateAsync("sensor.discipline_rest_end", restEnd is null ? "unknown" : Iso(restEnd.Value), new
            {
                friendly_name = "Discipline rest ends",
                icon = "mdi:timer-outline",
                device_class = "timestamp",
            }, ct);
            Status = "Connected";
            LastPublishUtc = _clock.GetUtcNow().UtcDateTime;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Status = "Error: " + ex.Message;
            _log.LogWarning(ex, "Publishing states to Home Assistant failed");
        }
    }

    private static string Iso(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("O");

    private HttpClient Client()
    {
        var c = _http.CreateClient(HttpClientName);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        return c;
    }

    private async Task SetStateAsync(string entity, string state, object attributes, CancellationToken ct)
    {
        using var res = await Client().PostAsJsonAsync($"core/api/states/{entity}", new { state, attributes }, ct);
        res.EnsureSuccessStatusCode();
    }

    private async Task FireAsync(string type, object data, CancellationToken ct)
    {
        if (!Active) return;
        try
        {
            using var res = await Client().PostAsJsonAsync($"core/api/events/{type}", data, ct);
            res.EnsureSuccessStatusCode();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Status = "Error: " + ex.Message;
            _log.LogWarning(ex, "Firing {Event} failed", type);
        }
    }
}
