using Discipline.Web.Data;
using Discipline.Web.Services;

namespace Discipline.Web.Tests;

/// <summary>[WD-07] Rotation or Fixed days: how a program's workouts fall on the week.</summary>
public class ScheduleTests
{
    private static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.Local));

    /// <summary>A custom program with workouts A, B and C.</summary>
    private static async Task<(int Id, List<WorkoutDay> Days)> ThreeDayProgram(AppFactory app)
    {
        var programs = app.Get<ProgramService>();
        var id = await programs.CreateAsync();
        await programs.AddDayAsync(id);
        await programs.AddDayAsync(id);
        return (id, (await programs.GetAsync(id))!.Days.OrderBy(d => d.Order).ToList());
    }

    private static async Task FinishNextAsync(WorkoutService workouts)
    {
        var sessionId = await workouts.StartAsync((await workouts.GetNextAsync())!.Day.Id);
        await workouts.FinishAsync(sessionId);
    }

    [Fact]
    public async Task Rotation_training_days_are_toggled_and_labelled_in_order()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var (id, _) = await ThreeDayProgram(app);
        await programs.ToggleTrainingDayAsync(id, 1); // add Tuesday to Mon / Wed / Fri

        var p = (await programs.GetAsync(id))!;
        Assert.Equal(ScheduleMode.Rotation, p.ScheduleMode);
        Assert.Equal([true, true, true, false, true, false, false], ProgramSchedule.Training(p));
        Assert.Equal("A,B,C,-,A,-,-", p.Schedule);
        Assert.Equal(4, p.DaysPerWeek);
    }

    [Fact]
    public async Task Fixed_days_put_each_workout_on_its_weekday()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var workouts = app.Get<WorkoutService>();
        var (id, days) = await ThreeDayProgram(app);
        var (a, b, c) = (days[0], days[1], days[2]);
        await programs.SetScheduleModeAsync(id, ScheduleMode.Fixed);
        var today = ProgramSchedule.Weekday(Today);
        for (var w = 0; w < 7; w++) await programs.SetFixedDayAsync(id, w, null);
        await programs.SetFixedDayAsync(id, today, c.Id);
        await programs.SetFixedDayAsync(id, (today + 2) % 7, a.Id);
        await programs.ActivateAsync(id);

        // Today's workout is the one set for today, not the first in the rotation.
        var next = (await workouts.GetNextAsync())!;
        Assert.Equal(c.Id, next.Day.Id);
        Assert.Equal(Today, next.On);

        // Once it is done, Today looks ahead to the next weekday with a workout.
        await FinishNextAsync(workouts);
        next = (await workouts.GetNextAsync())!;
        Assert.Equal(a.Id, next.Day.Id);
        Assert.Equal(Today.AddDays(2), next.On);

        var p = (await programs.GetAsync(id))!;
        Assert.Equal(2, p.DaysPerWeek);
        Assert.Equal("C", p.Schedule.Split(',')[today]);
        Assert.DoesNotContain(b.Short, p.Schedule.Split(','));
    }

    [Fact]
    public async Task Switching_to_fixed_lays_the_rotation_onto_the_training_days()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var (id, days) = await ThreeDayProgram(app); // new programs train Mon / Wed / Fri

        await programs.SetScheduleModeAsync(id, ScheduleMode.Fixed);
        var p = (await programs.GetAsync(id))!;
        Assert.Equal([days[0].Id, null, days[1].Id, null, days[2].Id, null, null], ProgramSchedule.Fixed(p).Select(d => d?.Id));

        // And back: the training days carry over.
        await programs.SetFixedDayAsync(id, 6, days[0].Id);
        await programs.SetScheduleModeAsync(id, ScheduleMode.Rotation);
        p = (await programs.GetAsync(id))!;
        Assert.Equal([true, false, true, false, true, false, true], ProgramSchedule.Training(p));
    }

    [Fact]
    public async Task Copies_keep_the_fixed_days_and_deleting_a_workout_frees_its_days()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var (id, days) = await ThreeDayProgram(app);
        await programs.SetScheduleModeAsync(id, ScheduleMode.Fixed);

        var copyId = await programs.CopyAsync(id);
        var copy = (await programs.GetAsync(copyId))!;
        Assert.Equal(ScheduleMode.Fixed, copy.ScheduleMode);
        var copyDays = copy.Days.OrderBy(d => d.Order).ToList();
        Assert.Equal([copyDays[0].Id, null, copyDays[1].Id, null, copyDays[2].Id, null, null], ProgramSchedule.Fixed(copy).Select(d => d?.Id));

        await programs.RemoveDayAsync(days[1].Id);
        var p = (await programs.GetAsync(id))!;
        Assert.Equal([days[0].Id, null, null, null, days[2].Id, null, null], ProgramSchedule.Fixed(p).Select(d => d?.Id));
        Assert.Equal(2, p.DaysPerWeek);
    }

    [Fact]
    public async Task Built_in_programs_take_a_schedule_and_the_page_shows_it()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var builtIn = (await programs.ListAsync()).First(p => p.IsBuiltIn && p.Days.Count > 1);
        await programs.SetScheduleModeAsync(builtIn.Id, ScheduleMode.Fixed);
        await programs.SetFixedDayAsync(builtIn.Id, 6, builtIn.Days[1].Id);

        var p = (await programs.GetAsync(builtIn.Id))!;
        Assert.Equal(builtIn.Days[1].Id, ProgramSchedule.Fixed(p)[6]?.Id);

        var html = System.Net.WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync($"/programs/{builtIn.Id}"));
        Assert.Contains("Fixed days", html);
        Assert.Contains("Sunday workout", html);
    }
}
