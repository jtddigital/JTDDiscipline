using Discipline.Core;
using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web;

/// <summary>
/// Development only: fills an empty database with ~10 weeks of a program, logged through the real
/// services on a simulated clock, for screenshots and manual testing. Run with <c>--demo</c>.
/// </summary>
public static class DemoData
{
    private sealed class Clock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => System.LocalTimeZone;
    }

    public static async Task GenerateAsync(IServiceProvider services, string programKey = "upper-lower", int weeks = 10)
    {
        var dbf = services.GetRequiredService<IDbContextFactory<AppDb>>();
        await using (var db = await dbf.CreateDbContextAsync())
        {
            if (await db.Sessions.AnyAsync()) return;
        }

        var settings = services.GetRequiredService<SettingsService>();
        var events = services.GetRequiredService<AppEvents>();
        var zone = TimeProvider.System.LocalTimeZone;
        var todayLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
        var start = HistorySnapshot.WeekStart(todayLocal).AddDays(-7 * weeks);
        var clock = new Clock(At(start, 17, zone));
        var programs = new ProgramService(dbf, settings, events, clock);
        var workouts = new WorkoutService(dbf, settings, events, clock);
        var rng = new Random(42);

        int programId;
        await using (var db = await dbf.CreateDbContextAsync())
            programId = await db.Programs.Where(p => p.Key == programKey).Select(p => p.Id).FirstAsync();
        await programs.ActivateAsync(programId);
        var program = (await programs.GetAsync(programId))!;
        var schedule = Ui(program.Schedule);

        int runId;
        await using (var db = await dbf.CreateDbContextAsync())
            runId = await db.Exercises.Where(e => e.Key == "run").Select(e => e.Id).FirstAsync();
        var miles = 2.0m;
        for (var day = start; day < todayLocal; day = day.AddDays(1))
        {
            var dow = ((int)day.DayOfWeek + 6) % 7;
            if (dow == 5 && rng.NextDouble() > .15)
            {
                // A Saturday run, a little longer most weeks [CAR-01].
                clock.Now = At(day, 9, zone).AddMinutes(rng.Next(0, 40));
                var runSession = await workouts.StartQuickAsync();
                await workouts.AddExerciseAsync(runSession, runId);
                var run = (await workouts.GetSessionAsync(runSession))!.Exercises.Single().Sets.Single();
                var pace = 560 - (int)((day.DayNumber - start.DayNumber) * 0.6) + rng.Next(-15, 15);
                clock.Now = clock.Now.AddSeconds((int)(miles * pace));
                await workouts.LogSetAsync(run.Id, null, null, (int)(miles * pace), miles);
                await workouts.FinishAsync(runSession);
                miles = Math.Min(6, miles + 0.25m);
            }
            if (!schedule[dow] || rng.NextDouble() < .06) continue; // the odd missed day
            clock.Now = At(day, 17 + rng.Next(0, 3), zone).AddMinutes(rng.Next(0, 50));
            var id = await workouts.StartAsync();
            var session = (await workouts.GetSessionAsync(id))!;
            foreach (var ex in session.Exercises.OrderBy(e => e.Order))
            {
                foreach (var set in ex.Sets.OrderBy(s => s.Index))
                {
                    clock.Now = clock.Now.AddSeconds(set.Kind == SetKind.Warmup ? 70 : ex.RestSeconds + 40 + rng.Next(0, 40));
                    var miss = set.Kind != SetKind.Warmup && rng.NextDouble() < .05;
                    var reps = set.TargetReps is { } r ? (set.Kind == SetKind.Amrap ? r + rng.Next(0, 4) : miss ? Math.Max(1, r - 1 - rng.Next(0, 2)) : r) : (int?)null;
                    var secs = set.TargetSeconds is { } s ? (miss ? s - 5 : s + rng.Next(0, 6)) : (int?)null;
                    await workouts.LogSetAsync(set.Id, set.TargetWeightLb, reps, secs);
                }
            }
            clock.Now = clock.Now.AddMinutes(2);
            await workouts.FinishAsync(id);
        }
        // Body weight most mornings, drifting down [BW-01].
        await using (var db = await dbf.CreateDbContextAsync())
        {
            var lb = 186.0;
            for (var day = start; day <= todayLocal; day = day.AddDays(1))
            {
                lb -= 0.07;
                if (rng.NextDouble() < .25) continue;
                db.BodyWeights.Add(new BodyWeight
                {
                    AtUtc = At(day, 7, zone).AddMinutes(rng.Next(0, 60)).UtcDateTime,
                    WeightLb = Math.Round((decimal)(lb + rng.NextDouble() * 1.6 - 0.8), 1),
                    Source = rng.NextDouble() < .7 ? BodyWeight.Sensor : BodyWeight.Manual,
                });
            }
            // Food over the last three weeks, with today's breakfast [NUT-01].
            (string Name, int Kcal, decimal P, decimal C, decimal F, int Hour)[] meals =
            [
                ("Oats and berries", 420, 18, 66, 9, 7), ("Protein shake", 160, 30, 4, 2, 10),
                ("Chicken rice bowl", 650, 48, 72, 16, 13), ("Greek yogurt", 150, 20, 8, 4, 16),
                ("Salmon and potatoes", 720, 45, 55, 32, 19), ("Dark chocolate", 210, 3, 15, 15, 21),
            ];
            for (var day = todayLocal.AddDays(-20); day <= todayLocal; day = day.AddDays(1))
                foreach (var m in meals)
                {
                    if (day == todayLocal && m.Hour > 10) break;
                    if (rng.NextDouble() < .12) continue;
                    db.Foods.Add(new FoodEntry
                    {
                        AtUtc = At(day, m.Hour, zone).AddMinutes(rng.Next(0, 40)).UtcDateTime,
                        Name = m.Name, Kcal = m.Kcal, ProteinG = m.P, CarbsG = m.C, FatG = m.F,
                    });
                }
            await db.SaveChangesAsync();

            // My foods from that log, with labels, and a recipe [NUT-11, NUT-12, NUT-13]
            db.Settings.RemoveRange(db.Settings.Where(x => x.Key == FoodLibraryService.BackfillKey));
            await db.SaveChangesAsync();
            await FoodLibraryService.BackfillAsync(db);
            var labels = new Dictionary<string, string>
            {
                ["Oats and berries"] = "Breakfast", ["Protein shake"] = "High protein,Snack", ["Chicken rice bowl"] = "Lunch,High protein",
                ["Greek yogurt"] = "Snack,High protein", ["Salmon and potatoes"] = "Dinner", ["Dark chocolate"] = "Snack,Treat",
            };
            foreach (var f in db.SavedFoods) f.Labels = labels.GetValueOrDefault(f.Name, "");
            var oats = new SavedFood { Name = "Rolled oats", Serving = "1/2 cup", Kcal = 150, ProteinG = 5, CarbsG = 27, FatG = 3, Labels = "Breakfast" };
            var milk = new SavedFood { Name = "Milk", Serving = "1 cup", Kcal = 100, ProteinG = 8, CarbsG = 12, FatG = 2.5m };
            var berries = new SavedFood { Name = "Blueberries", Serving = "1/2 cup", Kcal = 42, ProteinG = 0.5m, CarbsG = 11, FatG = 0.2m, Labels = "Fruit" };
            db.SavedFoods.AddRange(oats, milk, berries);
            await db.SaveChangesAsync();
            db.Recipes.Add(new Recipe
            {
                Name = "Overnight oats", Labels = "Breakfast", Yield = 2,
                Items = [new() { SavedFoodId = oats.Id, Servings = 2, Order = 0 }, new() { SavedFoodId = milk.Id, Servings = 2, Order = 1 },
                         new() { SavedFoodId = berries.Id, Servings = 1, Order = 2 }],
            });
            await db.SaveChangesAsync();
        }
        await settings.SetAsync(SettingsService.Keys.FoodKcalTarget, 2400);
        await settings.SetAsync(SettingsService.Keys.FoodProteinTarget, 180);
        await settings.SetAsync(SettingsService.Keys.ActiveSince, At(start, 0, zone).UtcDateTime.ToString("O"));
    }

    private static DateTimeOffset At(DateOnly day, int hour, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(new TimeOnly(hour, 0));
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    private static bool[] Ui(string schedule)
    {
        var parts = schedule.Split(',', StringSplitOptions.TrimEntries);
        return Enumerable.Range(0, 7).Select(i => i < parts.Length && parts[i] != "-" && parts[i] != "").ToArray();
    }
}
