using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Discipline.Core;

/// <summary>What a CSV file holds [IMP-01].</summary>
public enum ImportKind { Weight, Food, Workouts }

/// <summary>How to read values the file doesn't spell out [IMP-01].</summary>
/// <param name="Kg">Weights with no unit are kg (otherwise lb).</param>
/// <param name="DayFirst">Dates like 3/4/2026 are 3 April (otherwise March 4).</param>
/// <param name="Zone">Times with an offset (2026-12-08T07:00Z) are converted to this zone.</param>
public sealed record CsvOptions(bool Kg = false, bool DayFirst = false, TimeZoneInfo? Zone = null);

public sealed record CsvError(int Line, string Message);

public sealed record WeightRow(int Line, DateOnly Date, TimeOnly? Time, decimal Lb);

/// <summary>A food row; kcal and macros are totals for its servings [IMP-03, NUT-08].</summary>
public sealed record FoodRow(int Line, DateOnly Date, TimeOnly? Time, string Name, int Kcal, decimal? ProteinG, decimal? CarbsG, decimal? FatG, decimal Servings = 1);

/// <summary>One set of a workouts file [IMP-04].</summary>
public sealed record SetRow(int Line, DateOnly Date, TimeOnly? Time, string Workout, string Exercise, int? SetNo, SetKind Kind,
    decimal? Lb, int? Reps, int? Seconds, decimal? Miles, bool Done,
    decimal? TargetLb = null, int? TargetReps = null, int? TargetSeconds = null, decimal? TargetMiles = null, int? DurationMin = null);

/// <summary>A file read into rows, with the rows it couldn't read and the columns it used.</summary>
public sealed record CsvParsed<T>(IReadOnlyList<T> Rows, IReadOnlyList<CsvError> Errors, IReadOnlyList<string> Columns, int DataRows);

/// <summary>Reads CSV text: quoted values, comma, semicolon or tab separated, a byte-order mark ignored.</summary>
public static class CsvTable
{
    public const int MaxRows = 100_000;

    /// <summary>The records with the line each starts on; blank lines are skipped.</summary>
    public static (char Delimiter, List<(int Line, string[] Cells)> Records) Read(string text)
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var delimiter = Detect(text);
        var records = new List<(int, string[])>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var line = 1;
        var start = 1;
        var quoted = false;
        var any = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else
                {
                    if (c == '\n') line++;
                    cell.Append(c);
                }
                continue;
            }
            if (c == '"' && cell.ToString().Trim().Length == 0) { cell.Clear(); quoted = true; any = true; }
            else if (c == delimiter) { cells.Add(cell.ToString()); cell.Clear(); any = true; }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                End();
                line++;
                start = line;
            }
            else { cell.Append(c); if (!char.IsWhiteSpace(c)) any = true; }
        }
        End();
        return (delimiter, records);

        void End()
        {
            cells.Add(cell.ToString());
            cell.Clear();
            if (any && records.Count <= MaxRows) records.Add((start, cells.Select(x => x.Trim()).ToArray()));
            cells = [];
            any = false;
        }
    }

    /// <summary>The separator used most in the first line, outside quotes.</summary>
    private static char Detect(string text)
    {
        var counts = new Dictionary<char, int> { [','] = 0, [';'] = 0, ['\t'] = 0 };
        var quoted = false;
        foreach (var c in text)
        {
            if (c == '"') quoted = !quoted;
            else if (!quoted && c is '\n' or '\r') break;
            else if (!quoted && counts.ContainsKey(c)) counts[c]++;
        }
        return counts.MaxBy(kv => kv.Value) is { Value: > 0 } best ? best.Key : ',';
    }

    /// <summary>A header name reduced to letters and digits, lower case: "Weight (kg)" is "weightkg".</summary>
    public static string Key(string header) =>
        new(header.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}

/// <summary>Reads weight, food and workout files into rows [IMP-01…04].</summary>
public static partial class CsvImport
{
    // Header names, as CsvTable.Key gives them. The first name is the one shown when a column is missing.
    private static readonly string[] DateNames = ["date", "day", "datetime", "timestamp", "starttime", "start", "startdate", "datetimeutc", "date/time"];
    private static readonly string[] TimeNames = ["time", "clocktime"];
    private static readonly string[] LbNames = ["lb", "lbs", "weight", "weightlb", "weightlbs", "bodyweight", "bodyweightlb", "bodyweightlbs", "pounds", "weightpounds", "mass"];
    private static readonly string[] KgNames = ["kg", "kgs", "weightkg", "weightkgs", "bodyweightkg", "kilograms", "weightkilograms", "masskg"];
    private static readonly string[] UnitNames = ["unit", "units", "weightunit"];
    private static readonly string[] NameNames = ["name", "food", "foodname", "item", "description", "meal"];
    private static readonly string[] ServingNames = ["servings", "serving", "numberofservings", "qty", "quantity", "portions"];
    private static readonly string[] KcalNames = ["kcal", "calories", "calorieskcal", "energy", "energykcal", "cal", "cals"];
    private static readonly string[] ProteinNames = ["protein", "proteing", "proteingrams"];
    private static readonly string[] CarbNames = ["carbs", "carbsg", "carbohydrates", "carbohydratesg", "carb", "carbohydrate", "carbohydrateg", "totalcarbs", "totalcarbsg"];
    private static readonly string[] FatNames = ["fat", "fatg", "totalfat", "totalfatg", "fats"];
    private static readonly string[] WorkoutNames = ["workout", "workoutname", "title", "session", "routine", "routinename"];
    private static readonly string[] ExerciseNames = ["exercise", "exercisename", "exercisetitle", "movement", "lift"];
    private static readonly string[] SetNames = ["set", "setorder", "setindex", "setnumber", "setno"];
    private static readonly string[] KindNames = ["kind", "settype", "type"];
    private static readonly string[] RepsNames = ["reps", "repetitions", "rep"];
    private static readonly string[] SecondsNames = ["seconds", "durationseconds", "secs", "durationsec", "sec"];
    private static readonly string[] MilesNames = ["mi", "miles", "distance", "distancemi", "distancemiles"];
    private static readonly string[] KmNames = ["km", "distancekm", "kilometers", "kilometres"];
    private static readonly string[] DoneNames = ["done", "completed", "complete"];
    private static readonly string[] DurationNames = ["durationmin", "duration", "durationminutes", "minutes", "workoutduration"];

    public static CsvParsed<WeightRow> Weight(string text, CsvOptions o)
    {
        var t = Open(text);
        var errors = new List<CsvError>();
        var date = t.Find(DateNames);
        var lb = t.Find(LbNames);
        var kg = t.Find(KgNames);
        var unit = t.Find(UnitNames);
        if (t.Missing(errors, ("date", date), ("weight", lb ?? kg)) is { } missing) return missing.As<WeightRow>();
        var time = t.Find(TimeNames);
        var rows = new List<WeightRow>();
        foreach (var (line, cells) in t.Rows)
        {
            try
            {
                var (d, tm) = When(cells, date!.Value, time, o);
                var lbValue = lb is { } l && !string.IsNullOrEmpty(cells.At(l))
                    ? Mass(cells.At(l), unit is { } u ? cells.At(u) : null, o.Kg, t.Delimiter)
                    : Mass(cells.At(kg!.Value), "kg", true, t.Delimiter);
                if (lbValue is null) throw new FormatException("no weight");
                if (lbValue is <= 0 or > 1500) throw new FormatException($"{lbValue} lb isn't a body weight");
                rows.Add(new(line, d, tm, lbValue.Value));
            }
            catch (FormatException ex) { errors.Add(new(line, ex.Message)); }
        }
        return new(rows, errors, t.Used, t.Rows.Count);
    }

    public static CsvParsed<FoodRow> Food(string text, CsvOptions o)
    {
        var t = Open(text);
        var errors = new List<CsvError>();
        var date = t.Find(DateNames);
        var kcal = t.Find(KcalNames);
        var p = t.Find(ProteinNames);
        var c = t.Find(CarbNames);
        var f = t.Find(FatNames);
        if (t.Missing(errors, ("date", date), ("calories", kcal ?? p ?? c ?? f)) is { } missing) return missing.As<FoodRow>();
        var time = t.Find(TimeNames);
        var name = t.Find(NameNames);
        var servings = t.Find(ServingNames);
        var rows = new List<FoodRow>();
        foreach (var (line, cells) in t.Rows)
        {
            try
            {
                var (d, tm) = When(cells, date!.Value, time, o);
                decimal? Grams(int? col, string what)
                {
                    var g = col is { } i ? Number(cells.At(i), t.Delimiter, what) : null;
                    return g is < 0 or > 2000 ? throw new FormatException($"{what} {g} g is out of range") : g is { } v ? Math.Round(v, 1) : null;
                }
                var (pg, cg, fg) = (Grams(p, "protein"), Grams(c, "carbs"), Grams(f, "fat"));
                var k = kcal is { } kc ? Number(cells.At(kc), t.Delimiter, "kcal") : null;
                var total = k is { } kv ? (int)Math.Round(kv, MidpointRounding.AwayFromZero) : Nutrition.KcalFromMacros(pg, cg, fg);
                if (total is not (> 0 and <= 20000)) throw new FormatException(total is null ? "no calories or macros" : $"{total} kcal is out of range");
                var n = name is { } ni ? cells.At(ni) : "";
                var sv = servings is { } si ? Number(cells.At(si), t.Delimiter, "servings") : null;
                if (sv is { } x && x is < Nutrition.MinServings or > Nutrition.MaxServings) throw new FormatException($"{x} servings is out of range");
                rows.Add(new(line, d, tm, n.Length > 120 ? n[..120] : n, total.Value, pg, cg, fg, sv is { } sx ? Math.Round(sx, 2) : 1));
            }
            catch (FormatException ex) { errors.Add(new(line, ex.Message)); }
        }
        return new(rows, errors, t.Used, t.Rows.Count);
    }

    public static CsvParsed<SetRow> Workouts(string text, CsvOptions o)
    {
        var t = Open(text);
        var errors = new List<CsvError>();
        var date = t.Find(DateNames);
        var exercise = t.Find(ExerciseNames);
        if (t.Missing(errors, ("date", date), ("exercise", exercise)) is { } missing) return missing.As<SetRow>();
        var time = t.Find(TimeNames);
        var workout = t.Find(WorkoutNames);
        var set = t.Find(SetNames);
        var kind = t.Find(KindNames);
        var lb = t.Find(LbNames);
        var kg = t.Find(KgNames);
        var reps = t.Find(RepsNames);
        var seconds = t.Find(SecondsNames);
        var miles = t.Find(MilesNames);
        var km = t.Find(KmNames);
        var done = t.Find(DoneNames);
        var duration = t.Find(DurationNames);
        var targetLb = t.Find(["targetlb", "targetweight", "targetweightlb"]);
        var targetReps = t.Find(["targetreps"]);
        var targetSeconds = t.Find(["targetseconds"]);
        var targetMiles = t.Find(["targetmi", "targetmiles", "targetdistance"]);
        var rows = new List<SetRow>();
        foreach (var (line, cells) in t.Rows)
        {
            try
            {
                var (d, tm) = When(cells, date!.Value, time, o);
                var ex = cells.At(exercise!.Value);
                if (ex.Length == 0) throw new FormatException("no exercise");
                if (ex.Length > 80) ex = ex[..80];
                var w = workout is { } wi && cells.At(wi) is { Length: > 0 } wn ? (wn.Length > 80 ? wn[..80] : wn) : "Imported workout";
                int? setNo = set is { } si && cells.At(si) is { Length: > 0 } sv
                    ? int.TryParse(sv, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n is >= 0 and < 1000 ? n
                        : throw new FormatException($"set \"{sv}\" isn't a number")
                    : null;
                var load = lb is { } li && cells.At(li).Length > 0 ? Mass(cells.At(li), null, o.Kg, t.Delimiter)
                    : kg is { } ki ? Mass(cells.At(ki), "kg", true, t.Delimiter) : null;
                if (load is < 0 or > 5000) throw new FormatException($"{load} lb is out of range");
                var r = Whole(reps, "reps", 10000);
                var s = Whole(seconds, "seconds", 24 * 3600);
                var mi = miles is { } mc ? Number(cells.At(mc), t.Delimiter, "miles")
                    : km is { } kc && Number(cells.At(kc), t.Delimiter, "km") is { } kmv ? Math.Round(kmv / 1.609344m, 2) : null;
                if (mi is < 0 or > 1000) throw new FormatException($"{mi} mi is out of range");
                // Other apps write 0 in the columns a set doesn't use.
                (load, r, s, mi) = (load == 0 ? null : load, r == 0 ? null : r, s == 0 ? null : s, mi == 0 ? null : mi);
                var isDone = done is not { } di || cells.At(di).ToLowerInvariant() is not ("no" or "n" or "false" or "0" or "skipped");
                var tLb = targetLb is { } tl ? Mass(cells.At(tl), null, o.Kg, t.Delimiter) : null;
                var tReps = Whole(targetReps, "target reps", 10000);
                var tSecs = Whole(targetSeconds, "target seconds", 24 * 3600);
                var tMi = targetMiles is { } tmi ? Number(cells.At(tmi), t.Delimiter, "target miles") : null;
                // A set not done can have only its target.
                if (load is null && r is null && s is null && mi is null && (isDone || tLb is null && tReps is null && tSecs is null && tMi is null))
                    throw new FormatException("no lb, reps, seconds or miles");
                var dur = duration is { } du ? Minutes(cells.At(du)) : null;
                rows.Add(new(line, d, tm, w, ex, setNo, Kind(kind is { } k ? cells.At(k) : ""), load is { } lv ? Math.Round(lv, 2) : null, r, s,
                    mi is { } mv ? Math.Round(mv, 2) : null, isDone, tLb, tReps, tSecs, tMi, dur));
            }
            catch (FormatException ex) { errors.Add(new(line, ex.Message)); }

            int? Whole(int? col, string what, int max)
            {
                if (col is not { } i || Number(cells.At(i), t.Delimiter, what) is not { } v) return null;
                return v < 0 || v > max ? throw new FormatException($"{what} {v} is out of range") : (int)Math.Round(v, MidpointRounding.AwayFromZero);
            }
        }
        return new(rows, errors, t.Used, t.Rows.Count);
    }

    // ---- Values ----------------------------------------------------------------------------------------------------

    private static SetKind Kind(string s) => CsvTable.Key(s) switch
    {
        "warmup" or "w" or "warm" => SetKind.Warmup,
        "amrap" => SetKind.Amrap,
        _ => SetKind.Working,
    };

    private static readonly string[] IsoFormats =
    [
        "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd H:mm", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss",
        "yyyy-MM-ddTHH:mm:ss.FFFFFFF", "yyyy-MM-dd HH:mm:ss.FFFFFFF", "yyyy/MM/dd", "yyyy/MM/dd HH:mm", "yyyy/MM/dd HH:mm:ss",
        "d MMM yyyy", "d MMM yyyy, HH:mm", "d MMM yyyy HH:mm", "d MMMM yyyy", "d MMMM yyyy, HH:mm", "MMM d, yyyy", "MMMM d, yyyy",
        "MMM d, yyyy h:mm tt", "MMM d, yyyy, h:mm tt", "MMM d yyyy", "ddd, MMM d, yyyy",
    ];

    private static readonly string[] MonthFirst =
        ["M/d/yyyy", "M/d/yy", "M/d/yyyy H:mm", "M/d/yyyy H:mm:ss", "M/d/yyyy h:mm tt", "M/d/yyyy h:mm:ss tt", "M/d/yy H:mm", "M/d/yy h:mm tt", "M-d-yyyy", "M.d.yyyy"];

    private static readonly string[] DayFirst =
        ["d/M/yyyy", "d/M/yy", "d/M/yyyy H:mm", "d/M/yyyy H:mm:ss", "d/M/yy H:mm", "d.M.yyyy", "d.M.yyyy H:mm", "d.M.yyyy H:mm:ss", "d.M.yy", "d-M-yyyy"];

    /// <summary>The local date and time of a row: a date column, with a time in it or in a time column.</summary>
    private static (DateOnly, TimeOnly?) When(string[] cells, int dateCol, int? timeCol, CsvOptions o)
    {
        var raw = cells.At(dateCol);
        if (raw.Length == 0) throw new FormatException("no date");
        var (d, t) = ParseDate(raw, o) ?? throw new FormatException($"date \"{raw}\" isn't a date");
        if (timeCol is { } tc && cells.At(tc) is { Length: > 0 } tr && t is null)
        {
            if (!TimeOnly.TryParse(tr, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                throw new FormatException($"time \"{tr}\" isn't a time");
            t = parsed;
        }
        if (d.Year < 1990 || d > DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2))) throw new FormatException($"date {d:yyyy-MM-dd} is out of range");
        return (d, t);
    }

    /// <summary>A date with its time when it has one; times with an offset are converted to the options' zone.</summary>
    public static (DateOnly Date, TimeOnly? Time)? ParseDate(string s, CsvOptions o)
    {
        s = s.Trim();
        var inv = CultureInfo.InvariantCulture;
        if (OffsetRx().IsMatch(s) && DateTimeOffset.TryParse(s, inv, DateTimeStyles.None, out var off))
        {
            var local = TimeZoneInfo.ConvertTime(off, o.Zone ?? TimeZoneInfo.Local).DateTime;
            return (DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local));
        }
        string[] formats = [.. IsoFormats, .. o.DayFirst ? DayFirst : MonthFirst];
        if (!DateTime.TryParseExact(s, formats, inv, DateTimeStyles.AllowWhiteSpaces, out var dt)) return null;
        var hasTime = s.Contains(':');
        return (DateOnly.FromDateTime(dt), hasTime ? TimeOnly.FromDateTime(dt) : null);
    }

    [GeneratedRegex(@"\d[T ]\d{1,2}:\d{2}(:\d{2}(\.\d+)?)?\s*(Z|[+-]\d{2}:?\d{2})$")]
    private static partial Regex OffsetRx();

    [GeneratedRegex(@"^([-+]?[\d.,']+)\s*([a-zA-Z]*)$")]
    private static partial Regex NumberRx();

    /// <summary>A number, with an optional unit after it; with ';' or tab separators a comma is the decimal point.</summary>
    private static (decimal Value, string Unit)? Value(string s, char delimiter, string what)
    {
        s = s.Trim();
        if (s.Length == 0 || s == "-") return null;
        var m = NumberRx().Match(s);
        if (!m.Success) throw new FormatException($"{what} \"{s}\" isn't a number");
        var n = m.Groups[1].Value.Replace("'", "");
        if (delimiter != ',' && n.Contains(',') && !n.Contains('.')) n = n.Replace(',', '.');
        if (!decimal.TryParse(n, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)) throw new FormatException($"{what} \"{s}\" isn't a number");
        return (v, m.Groups[2].Value.ToLowerInvariant());
    }

    private static decimal? Number(string s, char delimiter, string what) => Value(s, delimiter, what)?.Value;

    /// <summary>A mass in lb: the unit after the number, else the unit column, else kg or lb by the options.</summary>
    private static decimal? Mass(string s, string? unit, bool kgDefault, char delimiter)
    {
        if (Value(s, delimiter, "weight") is not { } v) return null;
        var u = v.Unit.Length > 0 ? v.Unit : (unit ?? "").Trim().ToLowerInvariant();
        if (u.Length == 0) u = kgDefault ? "kg" : "lb";
        return u switch
        {
            "kg" or "kgs" or "kilograms" => Math.Round(v.Value * 2.20462262m, 1),
            "lb" or "lbs" or "pounds" or "pound" => Math.Round(v.Value, 2),
            "st" => Math.Round(v.Value * 14m, 1),
            _ => throw new FormatException($"unit \"{u}\" isn't kg or lb"),
        };
    }

    [GeneratedRegex(@"^(?:(\d+)\s*h)?\s*(?:(\d+)\s*m(?:in)?)?\s*(?:(\d+)\s*s)?$")]
    private static partial Regex HmsRx();

    /// <summary>A duration in minutes: 45, "1:05" (h:mm), "1:05:00", "1h 5m" or "45m".</summary>
    public static int? Minutes(string s)
    {
        s = s.Trim().ToLowerInvariant();
        if (s.Length == 0) return null;
        int Check(double min) => min is >= 0 and <= 24 * 60 ? (int)Math.Round(min) : throw new FormatException($"duration \"{s}\" is out of range");
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var plain)) return Check(plain);
        var parts = s.Split(':');
        if (parts.Length is 2 or 3 && parts.All(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            var n = parts.Select(int.Parse).ToArray();
            return Check(n[0] * 60 + n[1] + (n.Length == 3 ? n[2] / 60.0 : 0));
        }
        var m = HmsRx().Match(s);
        if (m.Success && s.Length > 0)
            return Check(Group(1) * 60 + Group(2) + Group(3) / 60.0);
        throw new FormatException($"duration \"{s}\" isn't a duration");
        double Group(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
    }

    // ---- The table -------------------------------------------------------------------------------------------------

    private static string At(this string[] cells, int i) => i < cells.Length ? cells[i] : "";

    private static Table Open(string text)
    {
        var (delimiter, records) = CsvTable.Read(text);
        return records.Count == 0 ? new([], [], delimiter) : new(records[0].Cells, records.Skip(1).ToList(), delimiter);
    }

    private sealed class Table(string[] header, List<(int Line, string[] Cells)> rows, char delimiter)
    {
        private readonly string[] _keys = header.Select(CsvTable.Key).ToArray();
        public readonly List<(int Line, string[] Cells)> Rows = rows;
        public readonly char Delimiter = delimiter;
        public readonly List<string> Used = [];

        /// <summary>The first column with one of the names, in the order given.</summary>
        public int? Find(string[] names)
        {
            foreach (var n in names.Select(CsvTable.Key))
            {
                var i = Array.IndexOf(_keys, n);
                if (i >= 0)
                {
                    if (!Used.Contains(header[i])) Used.Add(header[i]);
                    return i;
                }
            }
            return null;
        }

        public MissingColumns? Missing(List<CsvError> errors, params (string Name, int? Col)[] required)
        {
            if (header.Length == 0) return new([new(1, "the file is empty")], Used);
            var absent = required.Where(r => r.Col is null).Select(r => r.Name).ToList();
            if (absent.Count == 0) return null;
            var found = string.Join(", ", header.Where(h => h.Length > 0).Take(12));
            return new([new(1, $"no {string.Join(" and ", absent)} column (the header has: {found})")], Used);
        }
    }

    private sealed record MissingColumns(List<CsvError> Errors, List<string> Used)
    {
        public CsvParsed<T> As<T>() => new([], Errors, Used, 0);
    }
}
