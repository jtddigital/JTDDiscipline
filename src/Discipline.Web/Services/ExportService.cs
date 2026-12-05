using System.Globalization;
using System.Text;
using Discipline.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

/// <summary>CSV export (one row per set) and a consistent copy of the database [HIS-05].</summary>
public sealed class ExportService(IDbContextFactory<AppDb> dbf, HistoryService history)
{
    public async Task WriteSetsCsvAsync(Stream output, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var rows = await db.SessionSets.AsNoTracking()
            .Where(s => s.SessionExercise.Session.Status == SessionStatus.Completed)
            .OrderBy(s => s.SessionExercise.Session.StartedAt).ThenBy(s => s.SessionExercise.Order).ThenBy(s => s.Index)
            .Select(s => new
            {
                s.SessionExercise.Session.StartedAt,
                Workout = s.SessionExercise.Session.Name,
                Exercise = s.SessionExercise.Exercise.Name,
                s.SessionExercise.Exercise.Tracking,
                s.Index,
                s.Kind,
                s.TargetWeightLb, s.TargetReps, s.TargetSeconds,
                s.ActualWeightLb, s.ActualReps, s.ActualSeconds,
                s.CompletedAt,
                s.SessionExercise.Skipped,
            })
            .ToListAsync(ct);

        // UTF-8 BOM so Excel detects the encoding.
        await using var w = new StreamWriter(output, new UTF8Encoding(true), leaveOpen: true);
        await w.WriteLineAsync("date,time,workout,exercise,set,kind,target_lb,target_reps,target_seconds,lb,reps,seconds,done");
        foreach (var r in rows)
        {
            var local = history.ToLocal(r.StartedAt);
            await w.WriteLineAsync(string.Join(',',
                local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                local.ToString("HH:mm", CultureInfo.InvariantCulture),
                Csv(r.Workout), Csv(r.Exercise), r.Index + 1, r.Kind,
                N(r.TargetWeightLb), N(r.TargetReps), N(r.TargetSeconds),
                N(r.ActualWeightLb), N(r.ActualReps), N(r.ActualSeconds),
                r.CompletedAt is null || r.Skipped ? "no" : "yes"));
        }
    }

    private static string N(decimal? d) => d?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
    private static string N(int? i) => i?.ToString(CultureInfo.InvariantCulture) ?? "";

    private static string Csv(string s)
    {
        if (s.Length > 0 && "=+-@".Contains(s[0])) s = "'" + s; // no formula injection in Excel
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }

    /// <summary>Uses SQLite's online backup to copy the live database to a temp file.</summary>
    public async Task<string> SnapshotDatabaseAsync(string dbPath)
    {
        var target = Path.Combine(Path.GetTempPath(), $"discipline-{Guid.NewGuid():N}.db");
        await using var src = new SqliteConnection($"Data Source={dbPath};Mode=ReadOnly");
        await using var dst = new SqliteConnection($"Data Source={target};Pooling=False");
        await src.OpenAsync();
        await dst.OpenAsync();
        src.BackupDatabase(dst);
        return target;
    }
}
