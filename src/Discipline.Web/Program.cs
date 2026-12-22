using Discipline.Web;
using Discipline.Web.Components;
using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
// One line per entry with the time, so the app log in Home Assistant reads as a timeline [NF-02].
builder.Logging.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; });

// Storage: /data inside Home Assistant, ./App_Data when run locally [HA-08].
var dataDir = builder.Configuration["Discipline:DataDir"]
              ?? Environment.GetEnvironmentVariable("DISCIPLINE_DATA_DIR")
              ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(dataDir);
// App options from the Configuration tab, such as the Anthropic API key [HA-08, HA-18]
builder.Configuration.AddJsonFile(Path.Combine(dataDir, "options.json"), optional: true, reloadOnChange: true);
var dbPath = Path.Combine(dataDir, "discipline.db");

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler, LoggingCircuitHandler>();
builder.Services.AddDbContextFactory<AppDb>(o => o.UseSqlite($"Data Source={dbPath}"));
builder.Services.AddDataProtection()
    .SetApplicationName("Discipline")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AppEvents>();
builder.Services.AddSingleton<SettingsService>();
builder.Services.AddSingleton<WorkoutService>();
builder.Services.AddSingleton<HistoryService>();
builder.Services.AddSingleton<ProgramService>();
builder.Services.AddSingleton<GoalService>();
builder.Services.AddSingleton<BodyService>();
builder.Services.AddSingleton<FoodService>();
builder.Services.AddSingleton<FoodLibraryService>();
// Ask AI with Claude [NUT-15]; a canned stand-in only for local demos with no key
if (builder.Environment.IsDevelopment() && args.Contains("--demo") && string.IsNullOrEmpty(builder.Configuration[ClaudeFoodAi.KeyOption]))
    builder.Services.AddSingleton<IFoodAi, DemoFoodAi>();
else
    builder.Services.AddSingleton<IFoodAi, ClaudeFoodAi>();
builder.Services.AddSingleton<ExportService>();
builder.Services.AddSingleton<ImportService>();
builder.Services.AddHttpClient(HaBridge.HttpClientName, c =>
{
    c.BaseAddress = new Uri(builder.Configuration["Discipline:SupervisorUrl"] ?? "http://supervisor/");
    c.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddSingleton<HaBridge>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<HaBridge>());
builder.Services.AddSingleton<IHaStatistics, HaStatistics>();
builder.Services.AddSingleton<BodySensor>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<BodySensor>());

var app = builder.Build();
app.Logger.LogInformation("Discipline {Version} starting; data in {DataDir}; ingress only: {Restrict}; Home Assistant integration: {Ha}",
    AppInfo.Version, dataDir, app.Configuration.GetValue("Discipline:RestrictToIngress", false), HaBridge.Available);

await Startup.InitializeDatabaseAsync(app.Services);
if (app.Environment.IsDevelopment() && args.Contains("--demo")) await DemoData.GenerateAsync(app.Services);

app.UseExceptionHandler("/Error", createScopeForErrors: true);
// Plain HTTP only: TLS is terminated by Home Assistant [HA-07]. No HSTS, no HTTPS redirect.
app.UseMiddleware<IngressMiddleware>(app.Configuration.GetValue("Discipline:RestrictToIngress", false));
app.UseMiddleware<HubRequestLogging>();
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapGet("/healthz", () => Results.Text("ok"));
app.MapGet("/internal/backup-prepare", async (IDbContextFactory<AppDb> dbf) =>
{
    // Called by backup_pre so the hot backup gets a consistent single-file database [HA-09].
    await using var db = await dbf.CreateDbContextAsync();
    await db.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE);");
    return Results.Text("ok");
});
foreach (var (name, write) in new (string, Func<ExportService, Stream, CancellationToken, Task>)[]
{
    ("sets", (e, s, ct) => e.WriteSetsCsvAsync(s, ct)),
    ("weight", (e, s, ct) => e.WriteWeightCsvAsync(s, ct)),
    ("food", (e, s, ct) => e.WriteFoodCsvAsync(s, ct)),
})
{
    app.MapGet($"/export/{name}.csv", async (ExportService export, HttpContext ctx) =>
    {
        ctx.Response.ContentType = "text/csv; charset=utf-8";
        ctx.Response.Headers.ContentDisposition = $"attachment; filename=\"discipline-{name}-{DateTime.Now:yyyyMMdd}.csv\"";
        await write(export, ctx.Response.Body, ctx.RequestAborted);
    });
}
app.MapGet("/export/discipline.db", async (ExportService export, HttpContext ctx) =>
{
    var copy = await export.SnapshotDatabaseAsync(dbPath);
    ctx.Response.RegisterForDispose(new TempFile(copy));
    return Results.File(copy, "application/vnd.sqlite3", $"discipline-{DateTime.Now:yyyyMMdd}.db");
});

app.MapDiagnostics();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();

public partial class Program;
