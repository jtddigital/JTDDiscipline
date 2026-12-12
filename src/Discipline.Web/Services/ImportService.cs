using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

/// <summary>What an import found, or did [IMP-01].</summary>
/// <param name="Add">Items to add (readings, foods or sessions), or added once saved.</param>
/// <param name="Skipped">Items already stored.</param>
/// <param name="Sets">For workouts, the sets in the sessions to add.</param>
/// <param name="NewExercises">For workouts, exercises not in the library, created as custom exercises.</param>
/// <param name="Replaced">For workouts, how many of <paramref name="Add"/> replace a stored workout [IMP-06].</param>
public sealed record ImportReport(ImportKind Kind, int Rows, int Add, int Skipped, IReadOnlyList<CsvError> Errors,
    IReadOnlyList<string> Columns, int Sets = 0, IReadOnlyList<string>? NewExercises = null, bool Saved = false, int Replaced = 0)
{
    public string Noun(int n) => (Kind, n == 1) switch
    {
        (ImportKind.Weight, true) => "reading",
        (ImportKind.Weight, false) => "readings",
        (ImportKind.Food, true) => "food entry",
        (ImportKind.Food, false) => "food entries",
        (_, true) => "workout",
        _ => "workouts",
    };
}

/// <summary>
/// Imports CSV files of body weight, food and workouts [IMP-01…04]. Each import is read twice: once to preview, and
/// again to save, so nothing is held between the two.
/// </summary>
public sealed class ImportService(IDbContextFactory<AppDb> dbf, AppEvents events, HistoryService history, ILogger<ImportService> log)
{
    public const long MaxBytes = 10 * 1024 * 1024;

    public CsvOptions Options(bool kg, bool dayFirst) => new(kg, dayFirst, history.Zone);

    /// <param name="replace">For workouts: replace stored workouts the file also has, instead of skipping them [IMP-06].</param>
    public Task<ImportReport> RunAsync(ImportKind kind, string text, CsvOptions o, bool save, bool replace = false) => kind switch
    {
        ImportKind.Weight => WeightAsync(text, o, save),
        ImportKind.Food => FoodAsync(text, o, save),
        _ => WorkoutsAsync(text, o, save, replace),
    };

    private DateTime Utc(DateOnly d, TimeOnly? t) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(d.ToDateTime(t ?? new TimeOnly(12, 0)), DateTimeKind.Unspecified), history.Zone);

    private DateOnly LocalDay(DateTime utc) => DateOnly.FromDateTime(history.ToLocal(utc));

    // ---- Weight [IMP-02] -------------------------------------------------------------------------------------------

    private async Task<ImportReport> WeightAsync(string text, CsvOptions o, bool save)
    {
        var parsed = CsvImport.Weight(text, o);
        await using var db = await dbf.CreateDbContextAsync();
        var rows = parsed.Rows.DistinctBy(r => (r.Date, r.Time, r.Lb)).ToList();
        var taken = new HashSet<DateOnly>();
        if (rows.Count > 0)
        {
            var from = Utc(rows.Min(r => r.Date).AddDays(-1), TimeOnly.MinValue);
            taken = (await db.BodyWeights.AsNoTracking().Where(b => b.AtUtc >= from).Select(b => b.AtUtc).ToListAsync())
                .Select(LocalDay).ToHashSet();
        }
        var add = rows.Where(r => !taken.Contains(r.Date)).ToList();
        if (save && add.Count > 0)
        {
            db.BodyWeights.AddRange(add.Select(r => new BodyWeight { AtUtc = Utc(r.Date, r.Time), WeightLb = Math.Round(r.Lb, 1), Source = BodyWeight.Manual }));
            await db.SaveChangesAsync();
            log.LogInformation("Imported {Count} body weight readings from CSV", add.Count);
            events.Raise(new(AppEventKind.BodyWeightChanged));
        }
        return new(ImportKind.Weight, parsed.DataRows, add.Count, rows.Count - add.Count, parsed.Errors, parsed.Columns, Saved: save);
    }

    // ---- Food [IMP-03] ---------------------------------------------------------------------------------------------

    private async Task<ImportReport> FoodAsync(string text, CsvOptions o, bool save)
    {
        var parsed = CsvImport.Food(text, o);
        await using var db = await dbf.CreateDbContextAsync();
        static decimal? PerServing(decimal? g, decimal servings) => g is { } v ? Math.Round(v / servings, 1, MidpointRounding.AwayFromZero) : null;
        static string Key(DateOnly d, string name, int kcal, decimal? p, decimal? c, decimal? f) =>
            $"{d:yyyyMMdd}|{name.Trim().ToLowerInvariant()}|{kcal}|{p:0.#}|{c:0.#}|{f:0.#}";
        var stored = new Dictionary<string, int>();
        if (parsed.Rows.Count > 0)
        {
            var from = Utc(parsed.Rows.Min(r => r.Date).AddDays(-1), TimeOnly.MinValue);
            foreach (var e in await db.Foods.AsNoTracking().Where(f => f.AtUtc >= from).ToListAsync())
            {
                var k = Key(LocalDay(e.AtUtc), e.Name, Nutrition.Kcal(e.Kcal, e.Servings), Nutrition.Grams(e.ProteinG, e.Servings),
                    Nutrition.Grams(e.CarbsG, e.Servings), Nutrition.Grams(e.FatG, e.Servings));
                stored[k] = stored.GetValueOrDefault(k) + 1;
            }
        }
        var add = new List<FoodRow>();
        foreach (var r in parsed.Rows)
        {
            var k = Key(r.Date, r.Name, r.Kcal, r.ProteinG, r.CarbsG, r.FatG);
            if (stored.GetValueOrDefault(k) > 0) stored[k]--;
            else add.Add(r);
        }
        if (save && add.Count > 0)
        {
            db.Foods.AddRange(add.Select(r => new FoodEntry
            {
                // The file has totals; stored per serving [NUT-08]
                AtUtc = Utc(r.Date, r.Time), Name = r.Name.Trim(), Servings = r.Servings,
                Kcal = (int)Math.Round(r.Kcal / r.Servings, MidpointRounding.AwayFromZero),
                ProteinG = PerServing(r.ProteinG, r.Servings), CarbsG = PerServing(r.CarbsG, r.Servings), FatG = PerServing(r.FatG, r.Servings),
            }));
            await db.SaveChangesAsync();
            log.LogInformation("Imported {Count} food entries from CSV", add.Count);
            events.Raise(new(AppEventKind.FoodChanged));
        }
        return new(ImportKind.Food, parsed.DataRows, add.Count, parsed.Rows.Count - add.Count, parsed.Errors, parsed.Columns, Saved: save);
    }

    // ---- Workouts [IMP-04] -----------------------------------------------------------------------------------------

    private async Task<ImportReport> WorkoutsAsync(string text, CsvOptions o, bool save, bool replace)
    {
        var parsed = CsvImport.Workouts(text, o);
        await using var db = await dbf.CreateDbContextAsync();

        // Sessions by start time and workout; a date alone starts at noon.
        var sessions = parsed.Rows
            .GroupBy(r => (Start: Utc(r.Date, r.Time is { } t ? new TimeOnly(t.Hour, t.Minute) : null), Name: r.Workout))
            .OrderBy(g => g.Key.Start)
            .ToList();
        // Stored workouts by start minute and name: skipped, or replaced when asked [IMP-04, IMP-06].
        static (long, string) Key(DateTime start, string name) => (Minute(start), name.Trim().ToLowerInvariant());
        var stored = new Dictionary<(long, string), List<Session>>();
        if (sessions.Count > 0)
        {
            var from = sessions[0].Key.Start.AddMinutes(-1);
            foreach (var s in await db.Sessions.Include(s => s.Exercises)
                         .Where(s => s.Status == SessionStatus.Completed && s.StartedAt >= from).ToListAsync())
            {
                var k = Key(s.StartedAt, s.Name);
                if (stored.TryGetValue(k, out var list)) list.Add(s);
                else stored[k] = [s];
            }
        }
        var seen = new HashSet<(long, string)>();
        var add = sessions.Where(g => seen.Add(Key(g.Key.Start, g.Key.Name)) && (replace || !stored.ContainsKey(Key(g.Key.Start, g.Key.Name)))).ToList();
        var replacing = add.Select(g => stored.GetValueOrDefault(Key(g.Key.Start, g.Key.Name))).Where(l => l is not null).ToList();

        // Exercises by name; new ones are created as custom exercises, tracked by what their sets record.
        var library = (await db.Exercises.ToListAsync())
            .GroupBy(e => e.Name.Trim().ToLowerInvariant())
            .ToDictionary(g => g.Key, g => g.OrderBy(e => e.IsHidden).ThenBy(e => e.IsCustom).First());
        var newNames = add.SelectMany(g => g).Select(r => r.Exercise.Trim())
            .DistinctBy(n => n.ToLowerInvariant()).Where(n => !library.ContainsKey(n.ToLowerInvariant())).ToList();
        var setCount = add.Sum(g => g.Count());

        if (save && add.Count > 0)
        {
            foreach (var name in newNames)
            {
                var rows = add.SelectMany(g => g).Where(r => r.Exercise.Trim().Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                var tracking = TrackingOf(rows);
                var e = new Exercise
                {
                    Key = $"custom-{Guid.NewGuid():N}", IsCustom = true, Name = name, Tracking = tracking,
                    PrimaryMuscle = tracking == TrackingType.Distance ? Muscle.Cardio : Muscle.FullBody,
                    Equipment = tracking == TrackingType.Distance || rows.All(r => (r.Lb ?? 0) == 0) ? Equipment.Bodyweight : Equipment.Other,
                    DefaultIncrement = 5, Notes = "Added by a CSV import",
                };
                db.Exercises.Add(e);
                library[name.ToLowerInvariant()] = e;
            }
            foreach (var g in add)
            {
                var start = g.Key.Start;
                var rows = g.ToList();
                var minutes = rows.Max(r => r.DurationMin) ?? Estimate(rows);
                var session = new Session
                {
                    Name = g.Key.Name, StartedAt = start, FinishedAt = start.AddMinutes(Math.Max(1, minutes)), Status = SessionStatus.Completed,
                };
                // A replaced workout goes, and its place in a program stays; progression is left as it is [IMP-06].
                if (stored.GetValueOrDefault(Key(start, g.Key.Name)) is { } old)
                {
                    var keep = old[0];
                    (session.ProgramId, session.WorkoutDayId, session.Notes) = (keep.ProgramId, keep.WorkoutDayId, keep.Notes);
                    db.Sessions.RemoveRange(old);
                }
                var order = 0;
                foreach (var ex in rows.GroupBy(r => r.Exercise.Trim().ToLowerInvariant()))
                {
                    var sets = ex.Select((r, i) => (Row: r, i)).OrderBy(x => x.Row.SetNo ?? int.MaxValue).ThenBy(x => x.i).Select(x => x.Row).ToList();
                    var se = new SessionExercise { Exercise = library[ex.Key], Order = order++, Rule = RuleType.None, Skipped = sets.All(s => !s.Done) };
                    var index = 0;
                    foreach (var r in sets)
                    {
                        se.Sets.Add(new SessionSet
                        {
                            Index = index++, Kind = r.Kind,
                            TargetWeightLb = r.TargetLb ?? r.Lb, TargetReps = r.TargetReps ?? r.Reps, TargetSeconds = r.TargetSeconds ?? r.Seconds,
                            TargetDistanceMi = r.TargetMiles ?? r.Miles,
                            ActualWeightLb = r.Lb, ActualReps = r.Reps, ActualSeconds = r.Seconds, ActualDistanceMi = r.Miles,
                            CompletedAt = r.Done ? session.FinishedAt : null,
                        });
                    }
                    session.Exercises.Add(se);
                }
                db.Sessions.Add(session);
            }
            await db.SaveChangesAsync();
            log.LogInformation("Imported {Sessions} workouts ({Sets} sets, {New} new exercises, {Replaced} replaced) from CSV",
                add.Count, setCount, newNames.Count, replacing.Count);
            // SessionChanged refreshes history and the screens; it fires no Home Assistant event.
            if (newNames.Count > 0) events.Raise(new(AppEventKind.ProgramsChanged));
            events.Raise(new(AppEventKind.SessionChanged));
        }
        return new(ImportKind.Workouts, parsed.DataRows, add.Count, sessions.Count - add.Count, parsed.Errors, parsed.Columns,
            setCount, newNames, save, replacing.Count);
    }

    private static long Minute(DateTime utc) => utc.Ticks / TimeSpan.TicksPerMinute;

    /// <summary>Timed sets plus 2 minutes a set, when the file has no duration.</summary>
    private static int Estimate(List<SetRow> rows) => (int)Math.Round(rows.Sum(r => (r.Seconds ?? 0) / 60.0 + 2));

    private static TrackingType TrackingOf(List<SetRow> rows)
    {
        if (rows.Any(r => r.Miles > 0)) return TrackingType.Distance;
        var load = rows.Any(r => r.Lb > 0);
        var reps = rows.Any(r => r.Reps > 0);
        var secs = rows.Any(r => r.Seconds > 0);
        return (load, reps, secs) switch
        {
            (true, false, true) => TrackingType.WeightTime,
            (_, true, _) => load ? TrackingType.WeightReps : TrackingType.Reps,
            (false, false, true) => TrackingType.Time,
            _ => TrackingType.WeightReps,
        };
    }
}
