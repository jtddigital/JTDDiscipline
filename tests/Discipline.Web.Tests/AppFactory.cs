using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Discipline.Web.Tests;

/// <summary>Runs the real app against a throwaway data directory.</summary>
public sealed class AppFactory : WebApplicationFactory<Program>
{
    /// <summary>Extra settings or fakes for one test.</summary>
    public Action<IWebHostBuilder>? Configure { get; init; }

    public string DataDir { get; } = Path.Combine(Path.GetTempPath(), "discipline-tests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Discipline:DataDir", DataDir);
        builder.UseSetting("Discipline:RestrictToIngress", "false");
        Configure?.Invoke(builder);
    }

    public T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(DataDir, recursive: true); } catch (IOException) { }
    }
}
