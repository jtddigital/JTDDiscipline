using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

/// <summary>A food entry in local time, for the screens [NUT-01].</summary>
public sealed record FoodItem(int Id, DateTime Local, string Name, int Kcal, decimal? ProteinG, decimal? CarbsG, decimal? FatG)
{
    public DateOnly Date => DateOnly.FromDateTime(Local);
    public bool HasMacros => ProteinG is not null || CarbsG is not null || FatG is not null;
}

/// <summary>What the user typed; kcal may be left out when macros are given [NUT-01].</summary>
public sealed record FoodInput(string? Name, int? Kcal, decimal? ProteinG = null, decimal? CarbsG = null, decimal? FatG = null, DateOnly? Date = null);

/// <summary>A day's food [NUT-02].</summary>
public sealed record FoodDay(DateOnly Date, int Kcal, decimal ProteinG, decimal CarbsG, decimal FatG, int Entries);

/// <summary>The food log [NUT-01..04].</summary>
public sealed class FoodService(IDbContextFactory<AppDb> dbf, AppEvents events, HistoryService history)
{
    public const int MaxKcal = 20000;

    private DateTime StartUtc(DateOnly d) => TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(TimeOnly.MinValue), history.Zone);

    private FoodItem ToItem(FoodEntry f) => new(f.Id, history.ToLocal(f.AtUtc), f.Name, f.Kcal, f.ProteinG, f.CarbsG, f.FatG);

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
        var rows = await q.Select(f => new { f.AtUtc, f.Kcal }).ToListAsync();
        return (rows.Sum(r => r.Kcal), rows.Select(r => DateOnly.FromDateTime(history.ToLocal(r.AtUtc))).Distinct().Count());
    }

    /// <summary>The latest entry of each named food, newest first, for one-tap repeats [NUT-03].</summary>
    public async Task<IReadOnlyList<FoodItem>> RecentAsync(int take = 6)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var rows = await db.Foods.AsNoTracking().Where(f => f.Name != "").OrderByDescending(f => f.AtUtc).Take(200).ToListAsync();
        return rows.DistinctBy(f => f.Name.ToLowerInvariant()).Take(take).Select(ToItem).ToList();
    }

    public async Task<int> AddAsync(FoodInput input)
    {
        var row = new FoodEntry();
        Apply(row, input, isNew: true);
        await using var db = await dbf.CreateDbContextAsync();
        db.Foods.Add(row);
        await db.SaveChangesAsync();
        Changed();
        return row.Id;
    }

    /// <summary>Logs a past entry again, now [NUT-03].</summary>
    public async Task<int> RepeatAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var f = await db.Foods.AsNoTracking().FirstAsync(x => x.Id == id);
        return await AddAsync(new(f.Name, f.Kcal, f.ProteinG, f.CarbsG, f.FatG));
    }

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
        if (input.Date is { } date)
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
