using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

/// <summary>A food entry in local time, for the screens [NUT-01]: per serving, and in total for its servings [NUT-08].</summary>
public sealed record FoodItem(int Id, DateTime Local, string Name, int ServingKcal, decimal? ServingProteinG, decimal? ServingCarbsG, decimal? ServingFatG, decimal Servings = 1)
{
    public DateOnly Date => DateOnly.FromDateTime(Local);
    public bool HasMacros => ServingProteinG is not null || ServingCarbsG is not null || ServingFatG is not null;
    public int Kcal => Nutrition.Kcal(ServingKcal, Servings);
    public decimal? ProteinG => Nutrition.Grams(ServingProteinG, Servings);
    public decimal? CarbsG => Nutrition.Grams(ServingCarbsG, Servings);
    public decimal? FatG => Nutrition.Grams(ServingFatG, Servings);
}

/// <summary>
/// What the user typed [NUT-01, NUT-08]: kcal and macros per serving (kcal may be left out when macros are given), the
/// servings, and the day and optionally the time [NUT-09].
/// </summary>
public sealed record FoodInput(string? Name, int? Kcal, decimal? ProteinG = null, decimal? CarbsG = null, decimal? FatG = null, DateOnly? Date = null,
    decimal Servings = 1, TimeOnly? Time = null, int? SavedFoodId = null, int? RecipeId = null, bool Remember = false);

/// <summary>A day's food [NUT-02].</summary>
public sealed record FoodDay(DateOnly Date, int Kcal, decimal ProteinG, decimal CarbsG, decimal FatG, int Entries);

/// <summary>The food log [NUT-01..04].</summary>
public sealed class FoodService(IDbContextFactory<AppDb> dbf, AppEvents events, HistoryService history)
{
    public const int MaxKcal = 20000;

    private DateTime StartUtc(DateOnly d) => TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(TimeOnly.MinValue), history.Zone);

    private FoodItem ToItem(FoodEntry f) => new(f.Id, history.ToLocal(f.AtUtc), f.Name, f.Kcal, f.ProteinG, f.CarbsG, f.FatG, f.Servings);

    /// <summary>Entries from <paramref name="from"/> through <paramref name="to"/>, oldest first.</summary>
    public async Task<IReadOnlyList<FoodItem>> ListAsync(DateOnly from, DateOnly to)
    {
        var (a, b) = (StartUtc(from), StartUtc(to.AddDays(1)));
        await using var db = await dbf.CreateDbContextAsync();
        var rows = await db.Foods.AsNoTracking().Where(f => f.AtUtc >= a && f.AtUtc < b).OrderBy(f => f.AtUtc).ToListAsync();
        return rows.Select(ToItem).ToList();
    }

    public Task<IReadOnlyList<FoodItem>> DayAsync(DateOnly day) => ListAsync(day, day);

    /// <summary>Totals for each day from <paramref name="from"/> through <paramref name="to"/>, days with nothing included [NUT-02].</summary>
    public async Task<IReadOnlyList<FoodDay>> DaysAsync(DateOnly from, DateOnly to)
    {
        var byDay = (await ListAsync(from, to)).GroupBy(f => f.Date).ToDictionary(g => g.Key, g => g.ToList());
        var result = new List<FoodDay>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var list = byDay.GetValueOrDefault(d) ?? [];
            result.Add(new(d, list.Sum(f => f.Kcal), list.Sum(f => f.ProteinG ?? 0), list.Sum(f => f.CarbsG ?? 0), list.Sum(f => f.FatG ?? 0), list.Count));
        }
        return result;
    }

    /// <summary>kcal eaten over a period, and the number of days with entries [NUT-04].</summary>
    public async Task<(int Kcal, int Days)> TotalAsync(Period p)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var q = db.Foods.AsNoTracking().Where(f => f.AtUtc < StartUtc(p.To.AddDays(1)));
        if (p.From is { } from) { var a = StartUtc(from); q = q.Where(f => f.AtUtc >= a); }
        var rows = await q.Select(f => new { f.AtUtc, f.Kcal, f.Servings }).ToListAsync();
        return (rows.Sum(r => Nutrition.Kcal(r.Kcal, r.Servings)), rows.Select(r => DateOnly.FromDateTime(history.ToLocal(r.AtUtc))).Distinct().Count());
    }

    /// <summary>The latest entry of each named food, newest first, for one-tap repeats [NUT-03].</summary>
    public async Task<IReadOnlyList<FoodItem>> RecentAsync(int take = 6)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var rows = await db.Foods.AsNoTracking().Where(f => f.Name != "").OrderByDescending(f => f.AtUtc).Take(200).ToListAsync();
        return rows.DistinctBy(f => f.Name.ToLowerInvariant()).Take(take).Select(ToItem).ToList();
    }

    /// <summary>
    /// Logs food. It links to the saved food or recipe it came from; a named food typed in with <see cref="FoodInput.Remember"/>
    /// links to the saved food of that name, or is saved to My foods [NUT-11].
    /// </summary>
    public async Task<int> AddAsync(FoodInput input)
    {
        var row = new FoodEntry { SavedFoodId = input.SavedFoodId, RecipeId = input.RecipeId };
        Apply(row, input, isNew: true);
        await using var db = await dbf.CreateDbContextAsync();
        if (row.SavedFoodId is null && row.RecipeId is null && input.Remember && row.Name.Length > 0)
        {
            var lower = row.Name.ToLower();
            var saved = await db.SavedFoods.FirstOrDefaultAsync(f => f.Name.ToLower() == lower);
            if (saved is null)
            {
                saved = new SavedFood { Name = row.Name, Kcal = row.Kcal, ProteinG = row.ProteinG, CarbsG = row.CarbsG, FatG = row.FatG };
                db.SavedFoods.Add(saved);
                await db.SaveChangesAsync();
            }
            row.SavedFoodId = saved.Id;
        }
        db.Foods.Add(row);
        await db.SaveChangesAsync();
        Changed();
        return row.Id;
    }

    /// <summary>Logs a past entry again, with its servings, now or on <paramref name="day"/> [NUT-03, NUT-08].</summary>
    public async Task<int> RepeatAsync(int id, DateOnly? day = null)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var f = await db.Foods.AsNoTracking().FirstAsync(x => x.Id == id);
        return await AddAsync(new(f.Name, f.Kcal, f.ProteinG, f.CarbsG, f.FatG, day, f.Servings, SavedFoodId: f.SavedFoodId, RecipeId: f.RecipeId));
    }

    /// <summary>Changes an entry's servings, its kcal and macros per serving unchanged [NUT-08].</summary>
    public async Task SetServingsAsync(int id, decimal servings)
    {
        await using var db = await dbf.CreateDbContextAsync();
        if (await db.Foods.FindAsync(id) is not { } row) return;
        row.Servings = CheckServings(servings);
        await db.SaveChangesAsync();
        Changed();
    }

    private static decimal CheckServings(decimal s) => s is >= Nutrition.MinServings and <= Nutrition.MaxServings
        ? Math.Round(s, 2, MidpointRounding.AwayFromZero)
        : throw new ArgumentException($"Enter servings between {Nutrition.ServingsText(Nutrition.MinServings)} and {Nutrition.ServingsText(Nutrition.MaxServings)}.");

    public async Task UpdateAsync(int id, FoodInput input)
    {
        await using var db = await dbf.CreateDbContextAsync();
        if (await db.Foods.FindAsync(id) is not { } row) return;
        Apply(row, input, isNew: false);
        await db.SaveChangesAsync();
        Changed();
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        if (await db.Foods.FindAsync(id) is not { } row) return;
        db.Foods.Remove(row);
        await db.SaveChangesAsync();
        Changed();
    }

    /// <summary>
    /// Copies every entry of <paramref name="from"/> onto <paramref name="to"/>: name, kcal, macros and servings, at the
    /// same time of day [NUT-10]. Returns the new entries' ids, for Undo.
    /// </summary>
    public async Task<IReadOnlyList<int>> CopyDayAsync(DateOnly from, DateOnly to)
    {
        var (a, b) = (StartUtc(from), StartUtc(from.AddDays(1)));
        await using var db = await dbf.CreateDbContextAsync();
        var source = await db.Foods.AsNoTracking().Where(f => f.AtUtc >= a && f.AtUtc < b).OrderBy(f => f.AtUtc).ToListAsync();
        DateTime At(DateTime utc)
        {
            var local = to.ToDateTime(TimeOnly.FromDateTime(history.ToLocal(utc)));
            if (history.Zone.IsInvalidTime(local)) local = local.AddHours(1); // a time skipped when clocks go forward
            return TimeZoneInfo.ConvertTimeToUtc(local, history.Zone);
        }
        var copies = source.Select(f => new FoodEntry
        {
            AtUtc = At(f.AtUtc),
            Name = f.Name, Kcal = f.Kcal, ProteinG = f.ProteinG, CarbsG = f.CarbsG, FatG = f.FatG, Servings = f.Servings,
            SavedFoodId = f.SavedFoodId, RecipeId = f.RecipeId,
        }).ToList();
        if (copies.Count == 0) return [];
        db.Foods.AddRange(copies);
        await db.SaveChangesAsync();
        Changed();
        return copies.Select(c => c.Id).ToList();
    }

    /// <summary>Deletes several entries at once, such as a copy being undone [NUT-10].</summary>
    public async Task DeleteManyAsync(IReadOnlyCollection<int> ids)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var rows = await db.Foods.Where(f => ids.Contains(f.Id)).ToListAsync();
        if (rows.Count == 0) return;
        db.Foods.RemoveRange(rows);
        await db.SaveChangesAsync();
        Changed();
    }

    /// <summary>Validates and copies the input; kcal comes from the macros when left out (4/4/9) [NUT-01].</summary>
    private void Apply(FoodEntry row, FoodInput input, bool isNew)
    {
        static decimal? Grams(decimal? g) => g is { } v ? v < 0 || v > 2000 ? throw new ArgumentException("Enter grams between 0 and 2000.") : Math.Round(v, 1) : null;
        var (p, c, f) = (Grams(input.ProteinG), Grams(input.CarbsG), Grams(input.FatG));
        var kcal = input.Kcal ?? Nutrition.KcalFromMacros(p, c, f);
        if (kcal is not (> 0 and <= MaxKcal)) throw new ArgumentException("Enter the kcal, or the macros to work them out.");
        row.Name = (input.Name ?? "").Trim() is var n && n.Length > 80 ? n[..80] : n;
        row.Kcal = kcal.Value;
        (row.ProteinG, row.CarbsG, row.FatG) = (p, c, f);
        row.Servings = CheckServings(input.Servings);
        if (input.Time is { } at)
        {
            // An exact time, on the given day or the entry's own [NUT-09].
            var day = input.Date ?? (isNew ? history.Today : DateOnly.FromDateTime(history.ToLocal(row.AtUtc)));
            row.AtUtc = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(at), history.Zone);
        }
        else if (input.Date is { } date)
        {
            // Today means now; another day keeps its time, or noon for a new entry.
            var time = isNew ? new TimeOnly(12, 0) : TimeOnly.FromDateTime(history.ToLocal(row.AtUtc));
            if (date == history.Today) { if (isNew || DateOnly.FromDateTime(history.ToLocal(row.AtUtc)) != date) row.AtUtc = DateTime.UtcNow; }
            else row.AtUtc = TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time), history.Zone);
        }
        else if (isNew) row.AtUtc = DateTime.UtcNow;
    }

    private void Changed() => events.Raise(new(AppEventKind.FoodChanged));
}
