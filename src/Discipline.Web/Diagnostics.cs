using System.Text.Json;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace Discipline.Web;

/// <summary>
/// Connection diagnostics, written to the app log (Settings › Apps › Discipline › Log in Home Assistant) [NF-02].
/// Records when live connections open and drop, how the browser reached the hub, and errors the browser reports.
/// </summary>
public static class Diagnostics
{
    public sealed record ClientReport(string? Kind, string? Detail, string? Page, long? Ms, string? Ua);

    private static int _window, _count;

    /// <summary>At most 60 log lines a minute from browsers, so a broken page can't flood the log.</summary>
    public static bool Allow()
    {
        var minute = Environment.TickCount / 60_000;
        if (Interlocked.Exchange(ref _window, minute) != minute) Interlocked.Exchange(ref _count, 0);
        return Interlocked.Increment(ref _count) <= 60;
    }

    public static void MapDiagnostics(this WebApplication app)
    {
        app.MapPost("/diag/client", async (HttpContext ctx, ILoggerFactory logs) =>
        {
            if (ctx.Request.ContentLength is > 8192) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            ClientReport? r;
            try { r = await JsonSerializer.DeserializeAsync<ClientReport>(ctx.Request.Body, JsonSerializerOptions.Web, ctx.RequestAborted); }
            catch (JsonException) { return Results.BadRequest(); }
            if (r is not null && Allow())
                logs.CreateLogger("Discipline.Browser").LogWarning("Browser {Kind} on {Page} after {Ms} ms: {Detail} | {UserAgent}",
                    Clip(r.Kind, 20), Clip(r.Page, 100), r.Ms, Clip(r.Detail, 1500), Clip(r.Ua, 200));
            return Results.NoContent();
        }).DisableAntiforgery();
    }

    private static string Clip(string? s, int max) =>
        s is null ? "" : (s.Length <= max ? s : s[..max]).ReplaceLineEndings(" ");
}

/// <summary>Logs each live (Blazor) connection opening, dropping and closing.</summary>
public sealed class LoggingCircuitHandler(ILogger<LoggingCircuitHandler> log) : CircuitHandler
{
    private static int _open;

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken ct)
    {
        log.LogInformation("Live connection {Id} opened ({Open} open)", Short(circuit), Interlocked.Increment(ref _open));
        return Task.CompletedTask;
    }

    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken ct)
    {
        log.LogInformation("Live connection {Id} lost; the page will try to rejoin", Short(circuit));
        return Task.CompletedTask;
    }

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken ct)
    {
        log.LogInformation("Live connection {Id} up", Short(circuit));
        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken ct)
    {
        log.LogInformation("Live connection {Id} closed ({Open} open)", Short(circuit), Interlocked.Decrement(ref _open));
        return Task.CompletedTask;
    }

    // Messages from the browser (taps, input, render acknowledgements). Logged at 1, 10, 100, 1000…
    // so the log shows whether a page's taps arrive at all, without a line per tap.
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next)
    {
        var count = 0;
        return async ctx =>
        {
            var n = Interlocked.Increment(ref count);
            if (n is 1 or 10 or 100 or 1000 or 10000)
                log.LogInformation("Live connection {Id}: {Count} message(s) from the browser", Short(ctx.Circuit), n);
            try { await next(ctx); }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Live connection {Id}: handling a browser message failed", Short(ctx.Circuit));
                throw;
            }
        };
    }

    private static string Short(Circuit c) => c.Id.Length > 8 ? c.Id[..8] : c.Id;
}

/// <summary>Logs how browsers reach the Blazor hub: negotiation, WebSocket or fallback transports, and failures.</summary>
public sealed class HubRequestLogging(RequestDelegate next, ILogger<HubRequestLogging> log)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        if (!ctx.Request.Path.StartsWithSegments("/_blazor"))
        {
            await next(ctx);
            return;
        }
        var path = ctx.Request.Path.Value;
        var negotiate = path?.EndsWith("/negotiate", StringComparison.Ordinal) == true;
        // Checked from the headers: the WebSocket feature isn't attached yet at this point in the pipeline.
        var socket = ctx.Request.Headers.Upgrade.ToString().Equals("websocket", StringComparison.OrdinalIgnoreCase);
        var initializers = path?.EndsWith("/initializers", StringComparison.Ordinal) == true;
        if (socket) log.LogInformation("Hub WebSocket opening from {Remote}", ctx.Connection.RemoteIpAddress);
        try
        {
            await next(ctx);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Hub request {Method} {Path} failed", ctx.Request.Method, path);
            throw;
        }
        var status = ctx.Response.StatusCode;
        if (socket) log.LogInformation("Hub WebSocket ended ({Status})", status);
        else if (negotiate || status >= 400)
            log.LogInformation("Hub {Method} {Path}{Query} -> {Status}", ctx.Request.Method, path,
                negotiate ? "" : (ctx.Request.Query.ContainsKey("id") ? "?id=…" : ""), status);
        else if (ctx.Request.Method == "GET" && !initializers && ctx.Request.Query.ContainsKey("id") && Diagnostics.Allow())
            log.LogInformation("Hub long polling in use (WebSockets unavailable?)");
    }
}
