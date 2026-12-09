using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

/// <summary>A body weight reading in local time, for the screens.</summary>
public sealed record BodyEntry(int Id, DateTime Local, decimal Lb, string Source)
{
    public DateOnly Date => DateOnly.FromDateTime(Local);
    public bool FromSensor => Source == BodyWeight.Sensor;
}

/// <summary>The BMR and what it was worked out from; <see cref="Kcal"/> is null while something is missing [BW-04].</summary>
public sealed record BmrInfo(int? Kcal, decimal? Lb, decimal? HeightIn, int? Age, Sex? Sex)
{
    public IReadOnlyList<string> Missing =>
        new[] { (Sex is null, "sex"), (HeightIn is null, "height"), (Age is null, "birth date"), (Lb is null, "body weight") }
            .Where(m => m.Item1).Select(m => m.Item2).ToList();
}

/// <summary>Body weight: manual entries and sensor readings, and the calorie settings that use it [BW-01, CAR-04].</summary>
public sealed class BodyService(IDbContextFactory<AppDb> dbf, AppEvents events, SettingsService settings, HistoryService history)
{
    private decimal? _latest;
    private bool _loaded;

    public async Task<IReadOnlyList<BodyEntry>> ListAsync(DateOnly? from = null)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var q = db.BodyWeights.AsNoTracking().Where(b => !b.Hidden);
        if (from is { } f)
        {
            // A week of lead-in so the 7-day average is right on the first day.
            var utc = TimeZoneInfo.ConvertTimeToUtc(f.AddDays(-7).ToDateTime(TimeOnly.MinValue), history.Zone);
            q = q.Where(b => b.AtUtc >= utc);
        }
        var rows = await q.OrderBy(b => b.AtUtc).ToListAsync();
        return rows.Select(b => new BodyEntry(b.Id, history.ToLocal(b.AtUtc), b.WeightLb, b.Source)).ToList();
    }

    /// <summary>The most recent reading, cached.</summary>
    public async Task<decimal?> LatestAsync()
    {
        if (_loaded) return _latest;
        await using var db = await dbf.CreateDbContextAsync();
        _latest = await db.BodyWeights.Where(b => !b.Hidden).OrderByDescending(b => b.AtUtc).Select(b => (decimal?)b.WeightLb).FirstOrDefaultAsync();
        _loaded = true;
        return _latest;
    }

    /// <summary>Logs a weight by hand for a day: now when it is today, otherwise noon that day [BW-01].</summary>
    public async Task<int> AddAsync(decimal lb, DateOnly date)
    {
        if (lb is <= 0 or > 1500) throw new ArgumentOutOfRangeException(nameof(lb), "Enter a weight in lb.");
        var now = DateTime.UtcNow;
        var at = date == history.Today ? now
            : TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(new TimeOnly(12, 0)), history.Zone);
        await using var db = await dbf.CreateDbContextAsync();
        var row = new BodyWeight { AtUtc = at, WeightLb = Math.Round(lb, 1), Source = BodyWeight.Manual };
        db.BodyWeights.Add(row);
        await db.SaveChangesAsync();
        Changed();
        return row.Id;
    }

    public async Task DeleteAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        if (await db.BodyWeights.FindAsync(id) is not { } row) return;
        if (row.Source == BodyWeight.Sensor) row.Hidden = true; // or the next sync would bring it back
        else db.BodyWeights.Remove(row);
        await db.SaveChangesAsync();
        Changed();
    }

    /// <summary>Stores sensor readings not already stored (same time); returns how many were new [BW-02].</summary>
    public async Task<int> ImportAsync(IEnumerable<(DateTime Utc, decimal Lb)> readings)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var list = readings.Where(r => r.Lb > 0).DistinctBy(r => r.Utc).ToList();
        if (list.Count == 0) return 0;
        var from = list.Min(r => r.Utc).AddSeconds(-1);
        var known = (await db.BodyWeights.Where(b => b.Source == BodyWeight.Sensor && b.AtUtc >= from)
            .Select(b => b.AtUtc).ToListAsync()).Select(t => t.Ticks / TimeSpan.TicksPerSecond).ToHashSet();
        var added = 0;
        foreach (var (utc, lb) in list)
        {
            if (!known.Add(utc.Ticks / TimeSpan.TicksPerSecond)) continue;
            db.BodyWeights.Add(new BodyWeight { AtUtc = utc, WeightLb = lb, Source = BodyWeight.Sensor });
            added++;
        }
        if (added == 0) return 0;
        await db.SaveChangesAsync();
        Changed();
        return added;
    }

    /// <summary>Local days that have a reading since <paramref name="from"/>, deleted sensor readings included [BW-03].</summary>
    public async Task<HashSet<DateOnly>> DaysWithReadingsAsync(DateOnly from)
    {
        var utc = TimeZoneInfo.ConvertTimeToUtc(from.AddDays(-1).ToDateTime(TimeOnly.MinValue), history.Zone);
        await using var db = await dbf.CreateDbContextAsync();
        var times = await db.BodyWeights.AsNoTracking().Where(b => b.AtUtc >= utc).Select(b => b.AtUtc).ToListAsync();
        return times.Select(t => DateOnly.FromDateTime(history.ToLocal(t))).ToHashSet();
    }

    /// <summary>The calorie parameters, with the body weight resolved [CAR-04].</summary>
    public async Task<CalorieSettings> CaloriesAsync()
    {
        var logged = settings.CardioUsesLog ? await LatestAsync() : null;
        return new CalorieSettings
        {
            BodyLb = logged ?? settings.CardioBodyLb,
            Net = settings.CardioNet,
            TreadmillGradePct = settings.CardioTreadmillGrade,
            OutdoorGradePct = settings.CardioOutdoorGrade,
            AdjustPct = settings.CardioAdjust,
            Method = settings.CardioMethod,
            RunKcalPerMile = settings.CardioRunPerMile,
            WalkKcalPerMile = settings.CardioWalkPerMile,
            WalkMaxMph = settings.CardioWalkMaxMph,
            RunMinMph = settings.CardioRunMinMph,
            KcalPerLitre = settings.CardioKcalPerLitre,
            HikeGradePct = settings.CardioHikeGrade,
            StrengthMet = settings.StrengthMet,
        };
    }

    /// <summary>
    /// The BMR by Mifflin-St Jeor from the body stats and the current weight: the latest reading, or the fixed weight
    /// when Settings › Calories uses one [BW-04].
    /// </summary>
    public async Task<BmrInfo> BmrAsync()
    {
        var lb = settings.CardioUsesLog ? await LatestAsync() : settings.CardioBodyLb;
        var height = settings.BodyHeightIn;
        int? age = settings.BodyBirthDate is { } born ? Bmr.Age(born, history.Today) : null;
        if (age is < 1 or > 120) age = null;
        var sex = settings.BodySex;
        int? kcal = lb is { } w && height is { } h && age is { } a && sex is { } x ? Bmr.MifflinStJeor(w, h, a, x) : null;
        return new(kcal, lb, height, age, sex);
    }

    /// <summary>The weight trend over a period [TRD-01].</summary>
    public async Task<(WeightTrend? Trend, IReadOnlyList<BodyEntry> Entries)> TrendAsync(Period period)
    {
        var entries = await ListAsync(period.From);
        var trend = WeightTrends.Compute(entries.Select(e => (e.Date, e.Lb)), period);
        return (trend, entries.Where(e => period.Contains(e.Date)).ToList());
    }

    private void Changed()
    {
        _loaded = false;
        events.Raise(new(AppEventKind.BodyWeightChanged));
    }
}
