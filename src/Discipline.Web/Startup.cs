using System.Net;
using System.Text.RegularExpressions;
using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web;

public static class Startup
{
    /// <summary>Migrates, enables WAL, seeds and loads settings. Safe to run on every start [HA-08, NF-04, EX-01].</summary>
    public static async Task InitializeDatabaseAsync(IServiceProvider services)
    {
        var dbf = services.GetRequiredService<IDbContextFactory<AppDb>>();
        await using (var db = await dbf.CreateDbContextAsync())
        {
            await db.Database.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
            await Seeder.SeedAsync(db);
            await FoodLibraryService.BackfillAsync(db); // My foods from the food log, once [NUT-11]
        }
        await services.GetRequiredService<SettingsService>().LoadAsync();
    }
}

/// <summary>
/// Home Assistant ingress support [HA-05, HA-06].
/// The Supervisor strips <c>/api/hassio_ingress/&lt;token&gt;</c> and sends it in <c>X-Ingress-Path</c>;
/// we adopt it as PathBase so links, the base href and the Blazor hub resolve under it.
/// With <c>restrictToIngress</c>, only the Supervisor's ingress proxy (172.30.32.2) and loopback
/// (watchdog, backup hook) may connect.
/// </summary>
public sealed partial class IngressMiddleware(RequestDelegate next, bool restrictToIngress, ILogger<IngressMiddleware> log)
{
    private static int _rejected;

    public static readonly IPAddress IngressProxy = IPAddress.Parse("172.30.32.2");

    [GeneratedRegex(@"^/api/hassio_ingress/[A-Za-z0-9_\-]+$")]
    private static partial Regex IngressPath();

    public Task InvokeAsync(HttpContext ctx)
    {
        var remote = ctx.Connection.RemoteIpAddress;
        var loopback = remote is null || IPAddress.IsLoopback(remote);
        if (restrictToIngress)
        {
            var fromProxy = remote is not null && remote.MapToIPv4().Equals(IngressProxy);
            var internalPath = ctx.Request.Path.StartsWithSegments("/internal") || ctx.Request.Path.StartsWithSegments("/healthz");
            if (!fromProxy && !(loopback && internalPath))
            {
                // A few lines are enough to spot a proxy coming from an unexpected address.
                if (Interlocked.Increment(ref _rejected) <= 20)
                    log.LogWarning("Refused {Method} {Path} from {Remote}: only Home Assistant ingress ({Proxy}) may connect",
                        ctx.Request.Method, ctx.Request.Path, remote, IngressProxy);
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }
        }
        else if (ctx.Request.Path.StartsWithSegments("/internal") && !loopback)
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        var prefix = ctx.Request.Headers["X-Ingress-Path"].FirstOrDefault();
        if (!string.IsNullOrEmpty(prefix) && IngressPath().IsMatch(prefix))
            ctx.Request.PathBase = new PathString(prefix) + ctx.Request.PathBase;

        return next(ctx);
    }
}

/// <summary>Deletes a temp file when the response is done.</summary>
public sealed class TempFile(string path) : IDisposable
{
    public void Dispose()
    {
        try { File.Delete(path); } catch (IOException) { }
    }
}
