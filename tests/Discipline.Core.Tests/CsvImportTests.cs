using Discipline.Core;

namespace Discipline.Core.Tests;

/// <summary>[IMP-01…04] Reading CSV files of body weight, food and workouts.</summary>
public class CsvImportTests
{
    private static readonly CsvOptions Lb = new(Zone: TimeZoneInfo.Utc);

    [Fact] // IMP-01: quoting, separators, line numbers
    public void Csv_is_read_with_quotes_and_any_separator()
    {
        var (d, rows) = CsvTable.Read("﻿name,kcal\r\n\"Rice, white\",200\r\n\r\n\"Say \"\"hi\"\"\nthere\",5\n");
        Assert.Equal(',', d);
        Assert.Equal(3, rows.Count);
        Assert.Equal(["Rice, white", "200"], rows[1].Cells);
        Assert.Equal(2, rows[1].Line);
        Assert.Equal("Say \"hi\"\nthere", rows[2].Cells[0]);
        Assert.Equal(4, rows[2].Line); // after the blank line 3
        Assert.Equal(';', CsvTable.Read("Date;Weight\n2026-01-01;82,5").Delimiter);
        Assert.Equal('\t', CsvTable.Read("Date\tWeight\n").Delimiter);
        Assert.Equal("weightkg", CsvTable.Key(" Weight (kg) "));
    }

    [Fact] // IMP-01, IMP-02 acceptance
    public void Weights_are_read_in_lb_with_the_rows_that_fail()
    {
        var p = CsvImport.Weight("Date,Weight (kg),Note\n2026-12-01,82.5,x\n12/2/2026,82.3\nsoon,80\n2026-12-04,\n2026-12-05,abc\n", Lb);
        Assert.Equal([181.9m, 181.4m], p.Rows.Select(r => r.Lb));
        Assert.Equal(new DateOnly(2026, 12, 2), p.Rows[1].Date);
        Assert.Equal(["Date", "Weight (kg)"], p.Columns);
        Assert.Equal(5, p.DataRows);
        Assert.Equal([(4, "date \"soon\" isn't a date"), (5, "no weight"), (6, "weight \"abc\" isn't a number")],
            p.Errors.Select(e => (e.Line, e.Message)));

        // The unit: in the value, a unit column, or the option.
        Assert.Equal(180m, CsvImport.Weight("date,weight\n2026-01-01,180 lb", new(Kg: true)).Rows[0].Lb);
        Assert.Equal(176.4m, CsvImport.Weight("date,weight\n2026-01-01,80", new(Kg: true)).Rows[0].Lb);
        Assert.Equal(176.4m, CsvImport.Weight("date,weight,unit\n2026-01-01,80,kg", Lb).Rows[0].Lb);
        Assert.Equal(181.5m, CsvImport.Weight("Date;Weight\n2026-01-01;181,5", Lb).Rows[0].Lb);
        Assert.Contains("no weight column", Assert.Single(CsvImport.Weight("date,steps\n2026-01-01,9000", Lb).Errors).Message);
        Assert.Equal("the file is empty", Assert.Single(CsvImport.Weight("", Lb).Errors).Message);
    }

    [Fact] // IMP-01: date formats, time columns, offsets
    public void Dates_are_read_in_the_common_formats()
    {
        (DateOnly, TimeOnly?)? D(string s, CsvOptions? o = null) => CsvImport.ParseDate(s, o ?? Lb);
        var mar4 = new DateOnly(2026, 3, 4);
        Assert.Equal((mar4, null), D("2026-03-04"));
        Assert.Equal((mar4, null), D("3/4/2026"));
        Assert.Equal((new DateOnly(2026, 4, 3), null), D("3/4/2026", new(DayFirst: true)));
        Assert.Equal((new DateOnly(2026, 4, 3), null), D("03.04.2026", new(DayFirst: true)));
        Assert.Equal((mar4, new TimeOnly(18, 30)), D("4 Mar 2026, 18:30"));
        Assert.Equal((mar4, new TimeOnly(18, 30)), D("2026-03-04 18:30:00"));
        Assert.Equal((mar4, new TimeOnly(18, 30)), D("Mar 4, 2026 6:30 PM"));
        var est = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(-5), "t", "t");
        Assert.Equal((new DateOnly(2026, 3, 3), new TimeOnly(21, 0)), D("2026-03-04T02:00:00Z", new(Zone: est)));
        Assert.Null(D("next week"));

        var p = CsvImport.Weight("date,time,lb\n2026-03-04,07:15,180\n2026-03-05,,181\n2026-03-06,7pm-ish,181", Lb);
        Assert.Equal([new TimeOnly(7, 15), null], p.Rows.Select(r => r.Time));
        Assert.Equal("time \"7pm-ish\" isn't a time", Assert.Single(p.Errors).Message);
    }

    [Fact] // IMP-03
    public void Food_reads_names_kcal_and_macros()
    {
        var p = CsvImport.Food("Date,Meal,Calories,Fat (g),Carbohydrates (g),Protein (g)\n" +
                               "2026-12-01,Breakfast,\"1,200\",40,150,60\n2026-12-01,Lunch,,15,50,40\n2026-12-02,Snack,,,,\n", Lb);
        Assert.Equal(["Breakfast", "Lunch"], p.Rows.Select(r => r.Name));
        Assert.Equal([1200, 495], p.Rows.Select(r => r.Kcal));
        Assert.Equal((60m, 150m, 40m), (p.Rows[0].ProteinG, p.Rows[0].CarbsG, p.Rows[0].FatG));
        Assert.Equal((4, "no calories or macros"), (p.Errors[0].Line, p.Errors[0].Message));
        // The food column wins over the meal.
        Assert.Equal("Oats", CsvImport.Food("date,meal,food,kcal\n2026-12-01,Breakfast,Oats,300", Lb).Rows[0].Name);
    }

    [Fact] // IMP-03, NUT-08: an optional servings column
    public void Food_reads_servings()
    {
        var p = CsvImport.Food("date,name,kcal,protein_g,servings\n2026-12-01,Oats,300,10,2\n2026-12-01,Tea,5,,\n2026-12-02,Lots,100,,99\n", Lb);
        Assert.Equal([2m, 1m], p.Rows.Select(r => r.Servings));
        Assert.Equal((300, 10m), (p.Rows[0].Kcal, p.Rows[0].ProteinG)); // totals, as the file has them
        Assert.Equal((4, "99 servings is out of range"), (p.Errors[0].Line, p.Errors[0].Message));
    }

    [Fact] // IMP-04: Discipline's own export
    public void Workouts_read_the_sets_export()
    {
        var p = CsvImport.Workouts(
            "date,time,workout,exercise,set,kind,target_lb,target_reps,target_seconds,lb,reps,seconds,done,target_mi,mi,duration_min\n" +
            "2026-12-01,18:05,Lower A,Back Squat,1,Warmup,95,5,,95,5,,yes,,,52\n" +
            "2026-12-01,18:05,Lower A,Back Squat,2,Working,225,5,,225,4,,yes,,,52\n" +
            "2026-12-01,18:05,Lower A,Run,1,Working,,,,,,1500,no,2,1.9,52\n", Lb);
        Assert.Empty(p.Errors);
        Assert.Equal(3, p.Rows.Count);
        var r = p.Rows[1];
        Assert.Equal((new DateOnly(2026, 12, 1), new TimeOnly(18, 5), "Lower A", "Back Squat", 2, SetKind.Working), (r.Date, r.Time, r.Workout, r.Exercise, r.SetNo, r.Kind));
        Assert.Equal((225m, 4, 225m, 5, 52), (r.Lb, r.Reps, r.TargetLb, r.TargetReps, r.DurationMin));
        Assert.Equal(SetKind.Warmup, p.Rows[0].Kind);
        Assert.Equal((1.9m, 1500, false, 2m), (p.Rows[2].Miles, p.Rows[2].Seconds, p.Rows[2].Done, p.Rows[2].TargetMiles));
    }

    [Fact] // IMP-04: files from other apps
    public void Workouts_read_other_apps_files()
    {
        // Semicolons, a decimal comma, kg by the option, a duration in hours and minutes.
        var a = CsvImport.Workouts("Date;Workout Name;Duration;Exercise Name;Set Order;Weight;Reps;Distance;Seconds;Notes\n" +
                                   "2024-01-05 18:30:00;Push;1h 5m;Bench Press (Barbell);1;82,5;5;0;0;\n" +
                                   "2024-01-05 18:30:00;Push;1h 5m;Bench Press (Barbell);Rest Timer;0;0;0;90;\n", new(Kg: true));
        var s = Assert.Single(a.Rows);
        Assert.Equal((181.9m, 5, 65, "Push", new TimeOnly(18, 30)), (s.Lb, s.Reps, s.DurationMin, s.Workout, s.Time));
        Assert.Equal((null, null), (s.Seconds, s.Miles)); // the zeros in unused columns are blanks
        Assert.Equal("set \"Rest Timer\" isn't a number", Assert.Single(a.Errors).Message);

        var b = CsvImport.Workouts("title,start_time,end_time,exercise_title,set_index,set_type,weight_lbs,reps,distance_miles,duration_seconds\n" +
                                   "Legs,\"5 Jan 2024, 18:30\",\"5 Jan 2024, 19:30\",Squat,0,warmup,135,5,,\n" +
                                   "Legs,\"5 Jan 2024, 18:30\",\"5 Jan 2024, 19:30\",Treadmill,0,normal,,,1.5,900\n", Lb);
        Assert.Empty(b.Errors);
        Assert.Equal((SetKind.Warmup, 135m, 0), (b.Rows[0].Kind, b.Rows[0].Lb, b.Rows[0].SetNo));
        Assert.Equal((1.5m, 900), (b.Rows[1].Miles, b.Rows[1].Seconds));

        var bad = CsvImport.Workouts("date,exercise,reps\n2026-01-01,,5\n2026-01-01,Squat,\n2026-01-01,Squat,-3", Lb);
        Assert.Equal(["no exercise", "no lb, reps, seconds or miles", "reps -3 is out of range"], bad.Errors.Select(e => e.Message));
        Assert.Contains("no exercise column", Assert.Single(CsvImport.Workouts("date,reps\n2026-01-01,5", Lb).Errors).Message);
    }

    [Theory] // IMP-04: session durations
    [InlineData("45", 45)]
    [InlineData("1:05", 65)]
    [InlineData("1:05:30", 66)]
    [InlineData("1h 5m", 65)]
    [InlineData("45m", 45)]
    [InlineData("90min", 90)]
    [InlineData("", null)]
    public void Durations_are_minutes(string s, int? minutes) => Assert.Equal(minutes, CsvImport.Minutes(s));
}
