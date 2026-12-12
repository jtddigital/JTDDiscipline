using System.Globalization;
using Discipline.Core;
using System.Text;
using Discipline.Web.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

/// <summary>CSV exports of sets, body weight and food, and a consistent copy of the database [HIS-05, IMP-05].</summary>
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
                s.SessionExercise.Session.FinishedAt,
                Workout = s.SessionExercise.Session.Name,
                Exercise = s.SessionExercise.Exercise.Name,
                s.SessionExercise.Exercise.Tracking,
                s.Index,
                s.Kind,
                s.TargetWeightLb, s.TargetReps, s.TargetSeconds,
                s.ActualWeightLb, s.ActualReps, s.ActualSeconds,
                s.TargetDistanceMi, s.ActualDistanceMi,
                s.CompletedAt,
                s.SessionExercise.Skipped,
            })
            .ToListAsync(ct);

        // UTF-8 BOM so Excel detects the encoding.
        await using var w = new StreamWriter(output, new UTF8Encoding(true), leaveOpen: true);
        await w.WriteLineAsync("date,time,workout,exercise,set,kind,target_lb,target_reps,target_seconds,lb,reps,seconds,done,target_mi,mi,duration_min");
        foreach (var r in rows)
        {
            var local = history.ToLocal(r.StartedAt);
            await w.WriteLineAsync(string.Join(',',
                local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                local.ToString("HH:mm", CultureInfo.InvariantCulture),
                Csv(r.Workout), Csv(r.Exercise), r.Index + 1, r.Kind,
                N(r.TargetWeightLb), N(r.TargetReps), N(r.TargetSeconds),
                N(r.ActualWeightLb), N(r.ActualReps), N(r.ActualSeconds),
                r.CompletedAt is null || r.Skipped ? "no" : "yes",
                N(r.TargetDistanceMi), N(r.ActualDistanceMi),
                r.FinishedAt is { } f ? N((int)Math.Round((f - r.StartedAt).TotalMinutes)) : ""));
        }
    }

    /// <summary>Body weight readings, deleted ones left out [IMP-05].</summary>
    public async Task WriteWeightCsvAsync(Stream output, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var rows = await db.BodyWeights.AsNoTracking().Where(b => !b.Hidden).OrderBy(b => b.AtUtc).ToListAsync(ct);
        await using var w = new StreamWriter(output, new UTF8Encoding(true), leaveOpen: true);
        await w.WriteLineAsync("date,time,lb,source");
        foreach (var r in rows)
        {
            var local = history.ToLocal(r.AtUtc);
            await w.WriteLineAsync(string.Join(',', Day(local), Time(local), N(r.WeightLb), r.Source == BodyWeight.Sensor ? "sensor" : "manual"));
        }
    }

    /// <summary>Food entries [IMP-05]: total kcal and macros for each entry's servings, and the servings [NUT-08].</summary>
    public async Task WriteFoodCsvAsync(Stream output, CancellationToken ct)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        var rows = await db.Foods.AsNoTracking().OrderBy(f => f.AtUtc).ToListAsync(ct);
        await using var w = new StreamWriter(output, new UTF8Encoding(true), leaveOpen: true);
        await w.WriteLineAsync("date,time,name,kcal,protein_g,carbs_g,fat_g,servings");
        foreach (var r in rows)
        {
            var local = history.ToLocal(r.AtUtc);
            await w.WriteLineAsync(string.Join(',', Day(local), Time(local), Csv(r.Name), N(Nutrition.Kcal(r.Kcal, r.Servings)),
                N(Nutrition.Grams(r.ProteinG, r.Servings)), N(Nutrition.Grams(r.CarbsG, r.Servings)), N(Nutrition.Grams(r.FatG, r.Servings)), N(r.Servings)));
        }
    }

    private static string Day(DateTime local) => local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Time(DateTime local) => local.ToString("HH:mm", CultureInfo.InvariantCulture);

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
