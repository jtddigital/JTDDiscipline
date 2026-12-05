using Discipline.Core;

namespace Discipline.Core.Tests;

public class LoadingTests
{
    private readonly LoadingProfile _l = LoadingProfile.Default;

    [Theory] // PROG-05 acceptance: 237.3 → 235
    [InlineData(237.3, 235)]
    [InlineData(237.5, 235)] // exact tie rounds down
    [InlineData(238, 240)]
    [InlineData(20, 45)]     // never below the bar
    public void Barbell_rounds_to_5lb_steps_from_bar(decimal raw, decimal expected) =>
        Assert.Equal(expected, _l.Round(raw, Equipment.Barbell));

    [Theory]
    [InlineData(36, Equipment.Dumbbell, 35)]
    [InlineData(1, Equipment.Dumbbell, 5)]
    [InlineData(93, Equipment.Machine, 95)]
    [InlineData(3.7, Equipment.Bodyweight, 2.5)]
    [InlineData(0, Equipment.Bodyweight, 0)]
    public void Other_equipment_rounds_to_its_step(decimal raw, Equipment e, decimal expected) =>
        Assert.Equal(expected, _l.Round(raw, e));

    [Fact] // LOG-06 acceptance
    public void Plates_per_side_for_235()
    {
        Assert.Equal([45m, 45m, 5m], _l.PlatesPerSide(235)!);
        Assert.Empty(_l.PlatesPerSide(45)!);
        Assert.Null(_l.PlatesPerSide(46));
    }

    [Fact]
    public void Custom_profile_with_micro_plates()
    {
        var l = _l with { PlatesLb = [45, 25, 10, 5, 2.5m, 1.25m] };
        Assert.Equal(232.5m, l.Round(232.4m, Equipment.Barbell));
    }

    [Fact] // HIS-04
    public void Epley_e1rm()
    {
        Assert.Equal(274.2m, Strength.EstimatedOneRepMax(235, 5));
        Assert.Equal(300m, Strength.EstimatedOneRepMax(300, 1));
        Assert.Equal(0m, Strength.EstimatedOneRepMax(300, 0));
    }

    [Theory]
    [InlineData(30, "30 s")]
    [InlineData(90, "90 s")]
    [InlineData(180, "3 min")]
    [InlineData(150, "2:30")]
    public void Seconds_format(int s, string text) => Assert.Equal(text, Format.Seconds(s));
}

public class ThemeTests
{
    [Fact] // TH-03: every preset gets ≥ 4.5:1 ink
    public void All_presets_have_readable_ink()
    {
        foreach (var p in Theme.Presets)
            Assert.True(Theme.Contrast(p.Hex, Theme.InkFor(p.Hex)) >= 4.5, p.Name);
    }

    [Theory] // TH-03 acceptance colors
    [InlineData("#FFFFFF", Theme.DarkInk)]
    [InlineData("#000000", Theme.LightInk)]
    [InlineData("#808080", Theme.DarkInk)]
    public void Picks_better_ink(string accent, string ink) => Assert.Equal(ink, Theme.InkFor(accent));

    [Theory]
    [InlineData("#000000")]
    [InlineData("#FFFFFF")]
    [InlineData("#808080")]
    [InlineData("#123456")]
    [InlineData("#FF0000")]
    public void Custom_colors_still_reach_AA(string accent) =>
        Assert.True(Theme.Contrast(accent, Theme.InkFor(accent)) >= 4.5);

    [Theory]
    [InlineData("ff7a3d", "#FF7A3D")]
    [InlineData(" #c8ff3d ", "#C8FF3D")]
    [InlineData("red", null)]
    [InlineData("#12345", null)]
    [InlineData("", null)]
    public void Normalizes_hex(string input, string? expected) => Assert.Equal(expected, Theme.Normalize(input));
}
