using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Discipline.Core;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Data;

/// <summary>
/// Loads exercises and built-in programs from embedded JSON [EX-01, PRG-01..04].
/// Idempotent: runs on every start, inserting what's missing.
/// </summary>
public static class Seeder
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public sealed record ExerciseSeed(string Key, string Name, Muscle Primary, List<Muscle> Secondary,
        Equipment Equipment, TrackingType Tracking, decimal Increment, bool Unilateral, string? Notes, List<Gear>? Needs = null);

    public sealed record ProgramSeed(string Key, string Name, string Description, string Category, string Level,
        int DaysPerWeek, int? Weeks, int Minutes, string Schedule, string Progression, int Order, List<DaySeed> Days);

    public sealed record DaySeed(string Name, string Short, List<LiftSeed> Exercises);

    public sealed record LiftSeed(string Ex, int Sets = 3, string? Reps = null, int? Seconds = null, decimal? Weight = null,
        decimal? Tm = null, int? Rest = null, string? Rule = null, decimal? Inc = null, int? MaxSeconds = null,
        int? Tier = null, string? Track = null, bool Warmup = false, decimal? Miles = null, decimal? MaxMiles = null);

    public static IReadOnlyList<ExerciseSeed> LoadExercises() =>
        JsonSerializer.Deserialize<List<ExerciseSeed>>(Read("exercises.json"), Json)!;

    public static IReadOnlyList<(ProgramSeed Seed, string Hash)> LoadPrograms()
    {
        var asm = typeof(Seeder).Assembly;
        return asm.GetManifestResourceNames()
            .Where(n => n.Contains(".Seed.programs.") && n.EndsWith(".json"))
            .Select(n =>
            {
                var text = ReadResource(asm, n);
                return (JsonSerializer.Deserialize<ProgramSeed>(text, Json)!, Hash(text));
            })
            .OrderBy(p => p.Item1.Order)
            .ToList();
    }

    public static async Task SeedAsync(AppDb db, CancellationToken ct = default)
    {
        // Exercises: insert new, refresh built-in fields, never touch custom ones or the hidden flag.
        var existing = await db.Exercises.ToDictionaryAsync(e => e.Key, ct);
        foreach (var s in LoadExercises())
        {
            if (!existing.TryGetValue(s.Key, out var e))
            {
                e = new Exercise { Key = s.Key };
                db.Exercises.Add(e);
                existing[s.Key] = e;
            }
            if (e.IsCustom) continue;
            e.Name = s.Name;
            e.PrimaryMuscle = s.Primary;
            e.SecondaryMuscles = string.Join(',', s.Secondary);
            e.Equipment = s.Equipment;
            e.Tracking = s.Tracking;
            e.DefaultIncrement = s.Increment;
            e.Unilateral = s.Unilateral;
            e.Needs = (s.Needs ?? []).Aggregate(Gear.None, (all, g) => all | g);
            e.Notes = s.Notes ?? e.Notes;
        }
        await db.SaveChangesAsync(ct);

        // Programs: insert missing; refresh a built-in only while it has never been used.
        var hashes = await db.Settings.Where(x => x.Key.StartsWith("seed.program.")).ToDictionaryAsync(x => x.Key, x => x.Value, ct);
        foreach (var (seed, hash) in LoadPrograms())
        {
            var hashKey = $"seed.program.{seed.Key}";
            var program = await db.Programs.Include(p => p.Days).FirstOrDefaultAsync(p => p.Key == seed.Key, ct);
            if (program is not null)
            {
                if (hashes.GetValueOrDefault(hashKey) == hash) continue;
                var used = await db.LiftTracks.AnyAsync(t => t.ProgramId == program.Id, ct)
                           || await db.Sessions.AnyAsync(s => s.ProgramId == program.Id, ct);
                if (used) continue;
                db.Programs.Remove(program);
                await db.SaveChangesAsync(ct);
            }
            db.Programs.Add(Build(seed, existing));
            Upsert(db, hashKey, hash, hashes);
            await db.SaveChangesAsync(ct);
        }
    }

    private static void Upsert(AppDb db, string key, string value, Dictionary<string, string> known)
    {
        if (known.ContainsKey(key))
            db.Settings.Update(new AppSetting { Key = key, Value = value });
        else
            db.Settings.Add(new AppSetting { Key = key, Value = value });
        known[key] = value;
    }

    public static WorkoutProgram Build(ProgramSeed s, IReadOnlyDictionary<string, Exercise> exercises) => new()
    {
        Key = s.Key,
        Name = s.Name,
        Description = s.Description,
        Category = s.Category,
        Level = s.Level,
        DaysPerWeek = s.DaysPerWeek,
        Weeks = s.Weeks,
        Minutes = s.Minutes,
        Schedule = s.Schedule,
        ProgressionSummary = s.Progression,
        IsBuiltIn = true,
        Order = s.Order,
        Days = s.Days.Select((d, i) => new WorkoutDay
        {
            Name = d.Name,
            Short = d.Short,
            Order = i,
            Exercises = d.Exercises.Select((l, j) => Lift(l, j, exercises[l.Ex])).ToList(),
        }).ToList(),
    };

    /// <summary>Applies the defaults documented in PROPOSAL §3.3.</summary>
    public static DayExercise Lift(LiftSeed l, int order, Exercise ex)
    {
        var (min, max) = ParseReps(l.Reps);
        var rule = l.Rule?.ToLowerInvariant() switch
        {
            "linear" => RuleType.Linear,
            "double" => RuleType.DoubleProgression,
            "time" => RuleType.Time,
            "wave" => RuleType.Wave,
            "tiered" => RuleType.Tiered,
            "none" => RuleType.None,
            null when ex.Tracking == TrackingType.Time || l.Seconds is not null => RuleType.Time,
            null when max > min => RuleType.DoubleProgression,
            null => RuleType.Linear,
            var other => throw new InvalidDataException($"Unknown rule '{other}' for {l.Ex}"),
        };
        var smallInc = ex.DefaultIncrement <= 2;
        var lift = new DayExercise
        {
            Exercise = ex,
            ExerciseId = ex.Id,
            Order = order,
            Sets = l.Sets,
            RepsMin = min,
            RepsMax = max,
            Seconds = l.Seconds ?? 30,
            StartWeightLb = l.Weight ?? DefaultWeight(ex),
            TrainingMaxLb = l.Tm,
            RestSeconds = l.Rest ?? 90,
            Rule = rule,
            IncrementLb = rule == RuleType.Time ? 0 : l.Inc ?? (smallInc ? 5 : ex.DefaultIncrement),
            RepIncrement = smallInc ? (int)ex.DefaultIncrement : 1,
            SecondsIncrement = rule == RuleType.Time ? (int)(l.Inc ?? 5) : 5,
            MaxSeconds = l.MaxSeconds,
            Tier = l.Tier ?? 1,
            Track = l.Track ?? "",
            AutoWarmup = l.Warmup,
        };
        if (rule == RuleType.Tiered && lift.Tier == 3 && l.Reps is null) (lift.RepsMin, lift.RepsMax) = (15, 15);
        if (ex.Tracking == TrackingType.Distance)
        {
            // Runs: one run of a distance (+¼ mi a session), or a time with "rule": "time" (+1 min a session) [CAR-02].
            var byTime = rule == RuleType.Time || (l.Seconds is not null && l.Miles is null);
            lift.Rule = l.Rule is null ? (byTime ? RuleType.Time : RuleType.Linear) : rule;
            lift.DistanceMi = byTime ? 0 : l.Miles ?? 1m;
            lift.Seconds = l.Seconds ?? 20 * 60;
            lift.IncrementLb = 0;
            lift.DistanceIncrementMi = !byTime && l.Inc is { } mi ? mi : 0.25m;
            lift.SecondsIncrement = byTime && l.Inc is { } sec ? (int)sec : 60;
            lift.MaxDistanceMi = l.MaxMiles;
            lift.RestSeconds = l.Rest ?? 120;
            lift.StartWeightLb = 0;
        }
        return lift;
    }

    public static decimal DefaultWeight(Exercise ex) => ex.Tracking switch
    {
        TrackingType.Reps or TrackingType.Time or TrackingType.Distance => 0,
        _ => ex.Equipment switch
        {
            Equipment.Barbell => 45,
            Equipment.Dumbbell or Equipment.Kettlebell => 20,
            Equipment.Machine or Equipment.Cable => 40,
            Equipment.Landmine => 25,
            _ => 10,
        },
    };

    public static (int Min, int Max) ParseReps(string? reps)
    {
        if (string.IsNullOrWhiteSpace(reps)) return (5, 5);
        var parts = reps.Split('-', StringSplitOptions.TrimEntries);
        var min = int.Parse(parts[0]);
        var max = parts.Length > 1 ? int.Parse(parts[1]) : min;
        return (min, Math.Max(min, max));
    }

    private static string Read(string file) =>
        ReadResource(typeof(Seeder).Assembly,
            typeof(Seeder).Assembly.GetManifestResourceNames().Single(n => n.EndsWith(".Seed." + file)));

    private static string ReadResource(Assembly asm, string name)
    {
        using var stream = asm.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}
