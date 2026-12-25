using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

/// <summary>Key/value settings with an in-memory cache, loaded once at startup.</summary>
public sealed class SettingsService(IDbContextFactory<AppDb> dbf, AppEvents events)
{
    private readonly ConcurrentDictionary<string, string> _cache = new();

    public static class Keys
    {
        public const string Accent = "theme.accent";
        public const string Glow = "theme.glow";
        public const string ChartAccent = "theme.chartAccent";
        public const string Haptics = "ui.haptics";
        public const string BigNumbers = "ui.bigNumbers";
        public const string BarWeight = "load.bar";
        public const string Plates = "load.plates";
        public const string DumbbellStep = "load.dumbbellStep";
        public const string MachineStep = "load.machineStep";
        public const string CableStep = "load.cableStep";
        public const string KettlebellStep = "load.kettlebellStep";
        public const string Equipment = "equipment";
        public const string AutoRest = "rest.auto";
        public const string HaEnabled = "ha.enabled";
        public const string ActiveProgram = "active.programId";
        public const string ActiveNextDay = "active.nextDay";
        public const string ActiveSince = "active.since";
        public const string CardioBodySource = "cardio.bodySource";
        public const string CardioBodyLb = "cardio.bodyLb";
        public const string CardioNet = "cardio.net";
        public const string CardioTreadmillGrade = "cardio.treadmillGrade";
        public const string CardioOutdoorGrade = "cardio.outdoorGrade";
        public const string CardioAdjust = "cardio.adjust";
        public const string CardioMethod = "cardio.method";
        public const string CardioRunPerMile = "cardio.runPerMile";
        public const string CardioWalkPerMile = "cardio.walkPerMile";
        public const string CardioWalkMaxMph = "cardio.walkMaxMph";
        public const string CardioRunMinMph = "cardio.runMinMph";
        public const string CardioKcalPerLitre = "cardio.kcalPerLitre";
        public const string CardioHikeGrade = "cardio.hikeGrade";
        public const string StrengthMet = "cardio.strengthMet";
        public const string FoodKcalTarget = "food.kcal";
        public const string FoodProteinTarget = "food.protein";
        public const string FoodCarbsTarget = "food.carbs";
        public const string FoodFatTarget = "food.fat";
        /// <summary>Per macro, "pct" when its target is a % of the kcal target, else grams [NUT-02].</summary>
        public static string MacroUnit(Macro m) => $"food.{m.ToString().ToLowerInvariant()}.unit";
        public static string MacroPct(Macro m) => $"food.{m.ToString().ToLowerInvariant()}.pct";
        public static string MacroGrams(Macro m) => m switch { Macro.Protein => FoodProteinTarget, Macro.Carbs => FoodCarbsTarget, _ => FoodFatTarget };
        public const string BodySensor = "body.sensor";
        public const string BodySex = "body.sex";
        public const string BodyHeightIn = "body.heightIn";
        public const string BodyBirthDate = "body.birthDate";
        public const string TodayPeriod = "today.period";
        public const string TodaySince = "today.since";
        public const string TodayCards = "today.cards";
        /// <summary>What a rating does to progression [PROG-10]: progress, hold or miss.</summary>
        public static string FeelEffect(Feel f) => $"feel.effect.{f.ToString().ToLowerInvariant()}";
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        await using var db = await dbf.CreateDbContextAsync(ct);
        foreach (var s in await db.Settings.AsNoTracking().ToListAsync(ct)) _cache[s.Key] = s.Value;
    }

    public string? Get(string key) => _cache.TryGetValue(key, out var v) ? v : null;

    public async Task SetAsync(string key, string? value)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var row = await db.Settings.FindAsync(key);
        if (value is null)
        {
            if (row is not null) db.Settings.Remove(row);
            _cache.TryRemove(key, out _);
        }
        else
        {
            if (row is null) db.Settings.Add(new AppSetting { Key = key, Value = value });
            else row.Value = value;
            _cache[key] = value;
        }
        await db.SaveChangesAsync();
        events.Raise(new AppEvent(AppEventKind.SettingsChanged));
    }

    public Task SetAsync(string key, bool value) => SetAsync(key, value ? "true" : "false");
    public Task SetAsync(string key, decimal value) => SetAsync(key, value.ToString(CultureInfo.InvariantCulture));
    public Task SetAsync(string key, int value) => SetAsync(key, value.ToString(CultureInfo.InvariantCulture));

    private bool Bool(string key, bool fallback) => Get(key) is { } v ? v == "true" : fallback;
    private decimal Dec(string key, decimal fallback) =>
        decimal.TryParse(Get(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : fallback;

    // Appearance [TH-*]
    public string Accent => Theme.Normalize(Get(Keys.Accent)) ?? Theme.DefaultAccent;
    public string AccentInk => Theme.InkFor(Accent);
    public bool Glow => Bool(Keys.Glow, true);
    public bool ChartAccent => Bool(Keys.ChartAccent, true);
    public bool Haptics => Bool(Keys.Haptics, true);
    public bool BigNumbers => Bool(Keys.BigNumbers, false);
    public bool AutoRest => Bool(Keys.AutoRest, true);
    public bool HaEnabled => Bool(Keys.HaEnabled, true);

    /// <summary>Inline style for the root element so the accent is right on the first frame [TH-04].</summary>
    public string ThemeStyle => $"--accent:{Accent};--accent-ink:{AccentInk}";

    // Equipment and loading [PROG-05, EQ-01, EQ-05]
    private static readonly JsonSerializerOptions InventoryJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
    private (string? Raw, Inventory Value) _inventory = (null, Inventory.Default);

    /// <summary>Equipment owned. Falls back to the 1.0 loading keys until the inventory is first saved.</summary>
    public Inventory Inventory
    {
        get
        {
            var raw = Get(Keys.Equipment);
            var cached = _inventory;
            if (raw is not null && raw == cached.Raw) return cached.Value;
            Inventory value;
            try { value = raw is null ? Legacy() : JsonSerializer.Deserialize<Inventory>(raw, InventoryJson) ?? Inventory.Default; }
            catch (JsonException) { value = Inventory.Default; }
            _inventory = (raw, value);
            return value;
        }
    }

    public Task SetInventoryAsync(Inventory inventory) =>
        SetAsync(Keys.Equipment, JsonSerializer.Serialize(inventory, InventoryJson));

    public static string SerializeInventory(Inventory inventory) => JsonSerializer.Serialize(inventory, InventoryJson);

    public LoadingProfile Loading => Inventory.ToLoading();

    private Inventory Legacy()
    {
        var pairs = (Get(Keys.Plates) ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => decimal.TryParse(p, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 0)
            .Where(p => p > 0).Distinct().ToList();
        var step = Dec(Keys.DumbbellStep, 5);
        return Inventory.Default with
        {
            BarLb = Dec(Keys.BarWeight, 45),
            Plates = pairs.Count == 0 ? LoadingProfile.DefaultPlates
                : pairs.ToDictionary(p => p, p => LoadingProfile.DefaultPlates.GetValueOrDefault(p, 4)),
            Dumbbells = new DumbbellSet { MinLb = step, StepLb = step, MaxLb = Math.Max(step, 100) },
            MachineStepLb = Dec(Keys.MachineStep, 5),
            CableStepLb = Dec(Keys.CableStep, 5),
            KettlebellStepLb = Dec(Keys.KettlebellStep, 5),
        };
    }

    // Cardio calories [CAR-04]
    /// <summary>True: the calorie estimate uses the latest logged body weight (falling back to the fixed one).</summary>
    public bool CardioUsesLog => Get(Keys.CardioBodySource) != "fixed";
    public decimal CardioBodyLb => Dec(Keys.CardioBodyLb, 180);
    public bool CardioNet => Bool(Keys.CardioNet, false);
    public decimal CardioTreadmillGrade => Dec(Keys.CardioTreadmillGrade, 0);
    public decimal CardioOutdoorGrade => Dec(Keys.CardioOutdoorGrade, 0);
    public decimal CardioAdjust => Dec(Keys.CardioAdjust, 0);
    // [CAR-05, CAR-06]
    public CalorieMethod CardioMethod => Get(Keys.CardioMethod) == "perMile" ? CalorieMethod.PerMile : CalorieMethod.Acsm;
    public decimal CardioRunPerMile => Dec(Keys.CardioRunPerMile, 100);
    public decimal CardioWalkPerMile => Dec(Keys.CardioWalkPerMile, 80);
    public decimal CardioWalkMaxMph => Dec(Keys.CardioWalkMaxMph, 3.7m);
    public decimal CardioRunMinMph => Dec(Keys.CardioRunMinMph, 5m);
    public decimal CardioKcalPerLitre => Dec(Keys.CardioKcalPerLitre, 5m);
    public decimal CardioHikeGrade => Dec(Keys.CardioHikeGrade, 0);
    public decimal StrengthMet => Dec(Keys.StrengthMet, 5m);

    // Food targets, 0 for none [NUT-02]
    public int FoodKcalTarget => (int)Dec(Keys.FoodKcalTarget, 0);
    public int FoodProteinTarget => MacroTarget(Macro.Protein);
    public int FoodCarbsTarget => MacroTarget(Macro.Carbs);
    public int FoodFatTarget => MacroTarget(Macro.Fat);
    public bool MacroInPct(Macro m) => Get(Keys.MacroUnit(m)) == "pct";
    public int MacroPct(Macro m) => (int)Dec(Keys.MacroPct(m), 0);
    public int MacroGrams(Macro m) => (int)Dec(Keys.MacroGrams(m), 0);
    /// <summary>A macro's target in grams a day: as set, or worked out from its % of the kcal target; 0 for none.</summary>
    public int MacroTarget(Macro m) => MacroInPct(m) ? Nutrition.GramsFromPct(m, MacroPct(m), FoodKcalTarget) : MacroGrams(m);

    /// <summary>Switches a macro target between grams and a % of calories, carrying the current target across.</summary>
    public async Task SetMacroUnitAsync(Macro m, bool pct)
    {
        if (pct == MacroInPct(m)) return;
        var grams = MacroTarget(m);
        if (pct && FoodKcalTarget > 0 && grams > 0) await SetAsync(Keys.MacroPct(m), Nutrition.PctFromGrams(m, grams, FoodKcalTarget));
        if (!pct && grams > 0) await SetAsync(Keys.MacroGrams(m), grams);
        await SetAsync(Keys.MacroUnit(m), pct ? "pct" : "g");
    }

    /// <summary>The Home Assistant entity body weight is read from, or null [BW-02].</summary>
    public string? BodySensor => string.IsNullOrWhiteSpace(Get(Keys.BodySensor)) ? null : Get(Keys.BodySensor)!.Trim();

    /// <summary>What a rating of how it felt does to progression, as set or by default [PROG-10].</summary>
    public FeelEffect FeelEffect(Feel f) => Enum.TryParse<FeelEffect>(Get(Keys.FeelEffect(f)), true, out var e) ? e : Feels.DefaultEffect(f);

    // Today's stats period [TOD-01]
    public string TodayPeriod => Get(Keys.TodayPeriod) ?? "week";
    /// <summary>Today's cards in order, with which are hidden [TOD-03].</summary>
    public IReadOnlyList<TodayLayout.Card> TodayCards => TodayLayout.Parse(Get(Keys.TodayCards));
    public Task SetTodayCardsAsync(IEnumerable<TodayLayout.Card> cards) => SetAsync(Keys.TodayCards, TodayLayout.Format(cards));
    /// <summary>Body stats for the BMR [BW-04].</summary>
    public Sex? BodySex => Get(Keys.BodySex) switch { "male" => Sex.Male, "female" => Sex.Female, _ => null };
    public decimal? BodyHeightIn => Dec(Keys.BodyHeightIn, 0) is > 0 and var h ? h : null;
    public DateOnly? BodyBirthDate => DateOnly.TryParseExact(Get(Keys.BodyBirthDate), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    public DateOnly? TodaySince => DateOnly.TryParseExact(Get(Keys.TodaySince), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    // Active program
    public int? ActiveProgramId => int.TryParse(Get(Keys.ActiveProgram), out var i) ? i : null;
    public int ActiveNextDay => int.TryParse(Get(Keys.ActiveNextDay), out var i) ? i : 0;
    public DateTime? ActiveSince => DateTime.TryParse(Get(Keys.ActiveSince), CultureInfo.InvariantCulture,
        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : null;
}
