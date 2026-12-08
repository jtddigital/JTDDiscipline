using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Discipline.Web.Services;

/// <summary>A day of a sensor's long-term statistics, in the sensor's unit.</summary>
public sealed record DailyStat(DateTime StartUtc, decimal Mean, decimal Min, decimal Max);

/// <summary>Home Assistant's long-term statistics, which outlive the recorder's state history [BW-03].</summary>
public interface IHaStatistics
{
    /// <param name="inPounds">Ask Home Assistant to convert a mass sensor's statistics to lb.</param>
    Task<IReadOnlyList<DailyStat>> DailyAsync(string entityId, DateTime fromUtc, bool inPounds, CancellationToken ct = default);
}

/// <summary>
/// Reads <c>recorder/statistics_during_period</c> over the Core WebSocket API through the Supervisor proxy. Statistics
/// are only offered over the WebSocket API, not REST.
/// </summary>
public sealed class HaStatistics(IConfiguration config) : IHaStatistics
{
    private string? Token => HaBridge.Token ?? config["Discipline:SupervisorToken"];

    private Uri Endpoint
    {
        get
        {
            var b = new UriBuilder(config["Discipline:SupervisorUrl"] ?? "http://supervisor/");
            b.Scheme = b.Scheme == "https" ? "wss" : "ws";
            b.Path = b.Path.TrimEnd('/') + "/core/websocket";
            return b.Uri;
        }
    }

    public async Task<IReadOnlyList<DailyStat>> DailyAsync(string entityId, DateTime fromUtc, bool inPounds, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(Token)) throw new InvalidOperationException("Not running under Home Assistant");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var ws = new ClientWebSocket();
        await ws.ConnectAsync(Endpoint, timeout.Token);

        var hello = await ReceiveAsync(ws, timeout.Token);
        if (hello["type"]?.GetValue<string>() != "auth_required") throw new InvalidOperationException("Unexpected reply from Home Assistant");
        await SendAsync(ws, new JsonObject { ["type"] = "auth", ["access_token"] = Token }, timeout.Token);
        var auth = await ReceiveAsync(ws, timeout.Token);
        if (auth["type"]?.GetValue<string>() != "auth_ok") throw new InvalidOperationException("Home Assistant refused the token");

        var request = new JsonObject
        {
            ["id"] = 1,
            ["type"] = "recorder/statistics_during_period",
            ["start_time"] = fromUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            ["end_time"] = DateTime.UtcNow.AddMinutes(5).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            ["statistic_ids"] = new JsonArray(entityId),
            ["period"] = "day",
            ["types"] = new JsonArray("mean", "min", "max"),
        };
        if (inPounds) request["units"] = new JsonObject { ["mass"] = "lb" };
        await SendAsync(ws, request, timeout.Token);
        JsonNode reply;
        do reply = await ReceiveAsync(ws, timeout.Token);
        while (reply["id"]?.GetValue<int>() != 1);
        try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); } catch (WebSocketException) { }

        if (reply["success"]?.GetValue<bool>() != true)
            throw new InvalidOperationException(reply["error"]?["message"]?.GetValue<string>() ?? "Statistics request failed");
        return Parse(reply["result"]?[entityId]);
    }

    /// <summary>Rows with a mean; <c>start</c> is epoch milliseconds in current Home Assistant, an ISO time in older ones.</summary>
    public static IReadOnlyList<DailyStat> Parse(JsonNode? rows)
    {
        var list = new List<DailyStat>();
        if (rows is not JsonArray arr) return list;
        foreach (var r in arr)
        {
            if (r?["mean"] is not JsonValue meanV || !meanV.TryGetValue<decimal>(out var mean)) continue;
            var start = r["start"] switch
            {
                JsonValue v when v.TryGetValue<double>(out var ms) => DateTimeOffset.FromUnixTimeMilliseconds((long)ms).UtcDateTime,
                JsonValue v when v.TryGetValue<string>(out var iso) && DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) => t.UtcDateTime,
                _ => (DateTime?)null,
            };
            if (start is null) continue;
            decimal Or(string key) => r[key] is JsonValue x && x.TryGetValue<decimal>(out var d) ? d : mean;
            list.Add(new(DateTime.SpecifyKind(start.Value, DateTimeKind.Utc), mean, Or("min"), Or("max")));
        }
        return list;
    }

    private static async Task SendAsync(ClientWebSocket ws, JsonNode msg, CancellationToken ct) =>
        await ws.SendAsync(Encoding.UTF8.GetBytes(msg.ToJsonString()), WebSocketMessageType.Text, true, ct);

    private static async Task<JsonNode> ReceiveAsync(ClientWebSocket ws, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[16 * 1024];
        WebSocketReceiveResult r;
        do
        {
            r = await ws.ReceiveAsync(buffer, ct);
            if (r.MessageType == WebSocketMessageType.Close) throw new InvalidOperationException("Home Assistant closed the connection");
            ms.Write(buffer, 0, r.Count);
            if (ms.Length > 16 * 1024 * 1024) throw new InvalidOperationException("Reply too large");
        } while (!r.EndOfMessage);
        return JsonNode.Parse(ms.ToArray()) ?? throw new InvalidOperationException("Empty reply");
    }
}
