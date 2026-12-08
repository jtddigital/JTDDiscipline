using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Discipline.Core;

namespace Discipline.Web.Services;

/// <summary>A Home Assistant sensor that reports a weight, offered in Settings [BW-02].</summary>
public sealed record WeightSensorOption(string EntityId, string Name, string State, string Unit);

/// <summary>
/// Reads body weight from a Home Assistant sensor through the Supervisor proxy [BW-02]: every 15 minutes, on demand,
/// and the recorder's history when the sensor is first chosen. Failures are shown in Settings and never affect the app.
/// </summary>
public sealed class BodySensor(IHttpClientFactory http, SettingsService settings, BodyService body, AppEvents events,
    IConfiguration config, ILogger<BodySensor> log) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(15);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _imported;

    /// <summary>The token; tests and development can set <c>Discipline:SupervisorToken</c>.</summary>
    private string? Token => HaBridge.Token ?? config["Discipline:SupervisorToken"];
    public bool Available => !string.IsNullOrEmpty(Token);

    /// <summary>Last outcome, shown in Settings.</summary>
    public string Status { get; private set; } = "Not synced yet";
    public DateTime? LastSyncUtc { get; private set; }
    public bool LastOk { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (!Available) return;
        events.Raised += OnEvent;
        try
        {
            using var timer = new PeriodicTimer(Every);
            do
            {
                if (settings.BodySensor is not null) await SyncAsync(ct);
            } while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally { events.Raised -= OnEvent; }
    }

    /// <summary>A newly chosen sensor is read (with its history) straight away.</summary>
    private void OnEvent(AppEvent e)
    {
        if (e.Kind == AppEventKind.SettingsChanged && settings.BodySensor is { } id && id != _imported)
            _ = Task.Run(() => SyncAsync());
    }

    /// <summary>Reads the sensor now; imports its history the first time a sensor is read. Returns new readings.</summary>
    public async Task<int> SyncAsync(CancellationToken ct = default)
    {
        if (settings.BodySensor is not { } entity) { Status = "No sensor chosen"; return 0; }
        if (!Available) { Status = "Not running under Home Assistant"; LastOk = false; return 0; }
        await _gate.WaitAsync(ct);
        try
        {
            var client = Client();
            using var doc = await GetJsonAsync(client, $"core/api/states/{entity}", ct);
            var root = doc.RootElement;
            var unit = Unit(root);
            var readings = new List<(DateTime, decimal)>();
            if (Reading(root, unit) is { } now) readings.Add(now);
            else if (WeightTrends.ToLb(1, unit) is null) throw new InvalidOperationException($"{entity} reports \"{unit}\", not a weight");

            if (_imported != entity)
            {
                // The recorder keeps 10 days by default; ask for a year in case it keeps more.
                var start = DateTime.UtcNow.AddDays(-365).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                using var hist = await GetJsonAsync(client,
                    $"core/api/history/period/{start}?filter_entity_id={Uri.EscapeDataString(entity)}&minimal_response", ct);
                foreach (var series in hist.RootElement.EnumerateArray())
                foreach (var row in series.EnumerateArray())
                    if (Reading(row, unit) is { } r) readings.Add(r);
            }

            var added = await body.ImportAsync(readings);
            _imported = entity;
            LastOk = true;
            LastSyncUtc = DateTime.UtcNow;
            var latest = readings.Count > 0 ? readings.MaxBy(r => r.Item1).Item2 : (decimal?)null;
            Status = latest is { } lb
                ? $"Read {Format.Lb(lb)} lb{(added > 0 ? $", {added} new reading{(added == 1 ? "" : "s")}" : ", nothing new")}"
                : $"{entity} has no reading yet";
            return added;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            LastOk = false;
            LastSyncUtc = DateTime.UtcNow;
            Status = "Error: " + ex.Message;
            log.LogWarning(ex, "Reading body weight from {Entity} failed", entity);
            return 0;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Sensors that report a weight: device class weight, or a unit of kg or lb [BW-02].</summary>
    public async Task<IReadOnlyList<WeightSensorOption>> CandidatesAsync(CancellationToken ct = default)
    {
        if (!Available) return [];
        try
        {
            using var doc = await GetJsonAsync(Client(), "core/api/states", ct);
            var list = new List<WeightSensorOption>();
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                var id = e.GetProperty("entity_id").GetString() ?? "";
                if (!id.StartsWith("sensor.", StringComparison.Ordinal) || id.StartsWith("sensor.discipline_", StringComparison.Ordinal)) continue;
                var unit = Unit(e);
                var attrs = e.TryGetProperty("attributes", out var a) ? a : default;
                var weightClass = attrs.ValueKind == JsonValueKind.Object && attrs.TryGetProperty("device_class", out var dc) && dc.GetString() == "weight";
                if (!weightClass && unit.ToLowerInvariant() is not ("kg" or "lb" or "lbs")) continue;
                var name = attrs.ValueKind == JsonValueKind.Object && attrs.TryGetProperty("friendly_name", out var fn) ? fn.GetString() ?? id : id;
                list.Add(new(id, name, e.TryGetProperty("state", out var st) ? st.GetString() ?? "" : "", unit));
            }
            return list.OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Listing Home Assistant sensors failed");
            return [];
        }
    }

    private HttpClient Client()
    {
        var c = http.CreateClient(HaBridge.HttpClientName);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        return c;
    }

    private static async Task<JsonDocument> GetJsonAsync(HttpClient c, string url, CancellationToken ct)
    {
        using var res = await c.GetAsync(url, ct);
        if (res.StatusCode == System.Net.HttpStatusCode.NotFound) throw new InvalidOperationException("Home Assistant has no such entity");
        res.EnsureSuccessStatusCode();
        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    private static string Unit(JsonElement state) =>
        state.TryGetProperty("attributes", out var a) && a.ValueKind == JsonValueKind.Object
        && a.TryGetProperty("unit_of_measurement", out var u) ? u.GetString() ?? "" : "";

    /// <summary>A state row as (time, lb); null for unknown, unavailable or non-numeric states.</summary>
    private static (DateTime, decimal)? Reading(JsonElement row, string unit)
    {
        if (!row.TryGetProperty("state", out var st)
            || !decimal.TryParse(st.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) || v <= 0) return null;
        if (WeightTrends.ToLb(v, unit) is not { } lb) return null;
        var when = row.TryGetProperty("last_changed", out var lc) && lc.TryGetDateTime(out var t) ? t.ToUniversalTime() : DateTime.UtcNow;
        return (DateTime.SpecifyKind(when, DateTimeKind.Utc), lb);
    }
}
