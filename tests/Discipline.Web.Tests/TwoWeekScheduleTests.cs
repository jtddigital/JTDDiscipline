using Discipline.Web.Data;
using Discipline.Web.Services;

namespace Discipline.Web.Tests;

/// <summary>[WD-09] A schedule over a 2-week cycle, in Fixed days and Rotation.</summary>
public class TwoWeekScheduleTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);

    private static WorkoutProgram Program(ScheduleMode mode) => new()
    {
        Id = 1,
        ScheduleMode = mode,
        Schedule = "x,-,x,-,x,-,-",
        FixedDays = "11,-,12,-,11,-,-",
        Days = [new() { Id = 11, Name = "Workout A", Short = "A", Order = 0 }, new() { Id = 12, Name = "Workout B", Short = "B", Order = 1 }],
    };

    private static string Plan(WorkoutProgram p, DateOnly from, int count) =>
        string.Join(" ", ProgramSchedule.Upcoming(p, from, 0, false).Take(count).Select(x => $"{x.Date:ddd}{(x.Date >= from.AddDays(7) ? "²" : "")}:{x.Day.Short}"));

    [Fact] // WD-09 acceptance: Fixed, A·B·A then B·A·B
    public void Fixed_days_alternate_over_two_weeks()
    {
        var p = Program(ScheduleMode.Fixed);
        ProgramSchedule.SetWeeks(p, 2, Monday);
        Assert.Equal("11,-,12,-,11,-,-,11,-,12,-,11,-,-", p.FixedDays); // Week 2 starts as a copy
        ProgramSchedule.Assign(p, 7, 12);
        ProgramSchedule.Assign(p, 9, 11);
        ProgramSchedule.Assign(p, 11, 12);
        Assert.Equal("A,-,B,-,A,-,-,B,-,A,-,B,-,-", p.Schedule);
        Assert.Equal(3, p.DaysPerWeek);

        Assert.Equal("Mon:A Wed:B Fri:A Mon²:B Wed²:A Fri²:B Mon²:A", Plan(p, Monday, 7));
        Assert.Equal("Workout A", ProgramSchedule.NextFixed(p, Monday, false)!.Value.Day.Name);
        Assert.Equal("Workout B", ProgramSchedule.NextFixed(p, Monday.AddDays(7), false)!.Value.Day.Name);
        Assert.Equal("Workout B", ProgramSchedule.NextFixed(p, Monday.AddDays(14 + 1), false)!.Value.Day.Name); // Wed, week 1 again
        Assert.Equal("A,-,B,-,A,-,-", ProgramSchedule.WeekLabels(p, Monday.AddDays(3)));
        Assert.Equal("B,-,A,-,B,-,-", ProgramSchedule.WeekLabels(p, Monday.AddDays(-2))); // the Saturday before: Week 2

        // Saying this week is Week 2 swaps them.
        ProgramSchedule.SetCurrentWeek(p, 1, Monday.AddDays(2));
        Assert.Equal(1, ProgramSchedule.WeekOf(p, Monday));
        Assert.Equal("Workout B", ProgramSchedule.NextFixed(p, Monday, false)!.Value.Day.Name);

        // Back to 1 week keeps Week 1.
        ProgramSchedule.SetWeeks(p, 1, Monday);
        Assert.Equal("11,-,12,-,11,-,-", p.FixedDays);
        Assert.Null(p.ScheduleAnchor);
        Assert.Equal(7, ProgramSchedule.Training(p).Length);
    }

    [Fact] // WD-09 acceptance: Rotation, M/W/F then Tu/Th
    public void Rotation_training_days_differ_between_the_weeks()
    {
        var p = Program(ScheduleMode.Rotation);
        ProgramSchedule.SetWeeks(p, 2, Monday);
        foreach (var slot in new[] { 7, 9, 11, 8, 10 }) ProgramSchedule.Toggle(p, slot);
        Assert.Equal([true, false, true, false, true, false, false, false, true, false, true, false, false, false], ProgramSchedule.Training(p));
        Assert.Equal(3, p.DaysPerWeek);
        Assert.Equal(2, ProgramSchedule.TrainingThisWeek(p, Monday.AddDays(8)));

        // Workouts keep their order across the days of both weeks.
        Assert.Equal("Mon:A Wed:B Fri:A Tue²:B Thu²:A Mon²:B", Plan(p, Monday, 6));

        // Switching to Fixed days lays the rotation onto both weeks.
        ProgramSchedule.SetMode(p, ScheduleMode.Fixed);
        Assert.Equal("11,-,12,-,11,-,-,-,12,-,11,-,-,-", p.FixedDays);
    }

    [Fact] // WD-09: through the app
    public async Task Today_follows_the_week_of_the_cycle()
    {
        using var app = new AppFactory();
        _ = app.Server;
        var programs = app.Get<ProgramService>();
        var workouts = app.Get<WorkoutService>();
        var id = await programs.CreateAsync();
        await programs.AddDayAsync(id);
        var days = (await programs.GetAsync(id))!.Days.OrderBy(d => d.Order).ToList();
        await programs.SetScheduleModeAsync(id, ScheduleMode.Fixed);
        await programs.SetScheduleWeeksAsync(id, 2);
        var today = app.Get<HistoryService>().Today;
        var w = ProgramSchedule.Weekday(today);
        for (var slot = 0; slot < 14; slot++) await programs.SetFixedDayAsync(id, slot, null);
        await programs.SetFixedDayAsync(id, w, days[0].Id);
        await programs.SetFixedDayAsync(id, 7 + w, days[1].Id);
        await programs.ActivateAsync(id);

        var next = (await workouts.GetNextAsync())!;
        Assert.Equal(days[0].Id, next.Day.Id);
        Assert.Equal(today, next.On);

        await programs.SetCurrentWeekAsync(id, 1);
        Assert.Equal(days[1].Id, (await workouts.GetNextAsync())!.Day.Id);

        // Once today's is done, the next is the same weekday a week on, from the other week.
        var sessionId = await workouts.StartAsync();
        await workouts.FinishAsync(sessionId);
        next = (await workouts.GetNextAsync())!;
        Assert.Equal(days[0].Id, next.Day.Id);
        Assert.Equal(today.AddDays(7), next.On);

        var html = System.Net.WebUtility.HtmlDecode(await app.CreateClient().GetStringAsync($"/programs/{id}"));
        Assert.Contains("2 weeks", html);
        Assert.Contains("Make this week Week 1", html);
        Assert.Contains($"aria-label=\"Week 2 {today.DayOfWeek} workout\"", html);

        // A copy keeps the cycle and where it stands.
        var copy = (await programs.GetAsync(await programs.CopyAsync(id)))!;
        Assert.Equal(2, copy.ScheduleWeeks);
        Assert.Equal(1, ProgramSchedule.WeekOf(copy, today));
        var copyDays = copy.Days.OrderBy(d => d.Order).ToList();
        Assert.Equal(copyDays[1].Id, ProgramSchedule.Fixed(copy)[7 + w]?.Id);
    }
}
