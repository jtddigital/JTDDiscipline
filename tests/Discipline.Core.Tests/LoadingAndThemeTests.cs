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
        var l = _l with { PlateCounts = Counts((45, 8), (25, 4), (10, 4), (5, 4), (2.5m, 4), (1.25m, 4)) };
        Assert.Equal(232.5m, l.Round(232.4m, Equipment.Barbell));
        Assert.Equal(2.5m, l.StepFor(Equipment.Barbell));
    }

    private static Dictionary<decimal, int> Counts(params (decimal Size, int Count)[] plates) =>
        plates.ToDictionary(p => p.Size, p => p.Count);

    private static readonly Dictionary<decimal, int> OnePairEach = Counts((45, 2), (35, 2), (25, 2), (10, 2), (5, 2), (2.5m, 2));

    [Fact] // EQ-02 acceptance
    public void Barbell_calculator_uses_plates_owned()
    {
        var l = _l with { PlateCounts = OnePairEach };
        var exact = l.Barbell(230);
        Assert.True(exact.Exact);
        Assert.Equal([45m, 35m, 10m, 2.5m], exact.PerSide!);

        var near = l.Barbell(232);
        Assert.False(near.Exact);
        Assert.Equal(230m, near.BelowLb);
        Assert.Equal(235m, near.AboveLb);
        Assert.Equal(45m + 2 * 122.5m, near.MaxLb);
    }

    [Fact]
    public void Barbell_calculator_prefers_fewest_plates_and_respects_counts()
    {
        // 90 per side: 45+45 beats 45+25+10+10, but only when two 45s per side are owned.
        Assert.Equal([45m, 45m], _l.Barbell(225).PerSide!);
        var l = _l with { PlateCounts = Counts((45, 2), (25, 2), (10, 4)) };
        Assert.Equal([45m, 25m, 10m, 10m], l.Barbell(225).PerSide!);
        Assert.Null(l.PlatesPerSide(235));
        Assert.Equal([45m, 45m], _l.Barbell(195, barLb: 15).PerSide!); // a different bar
        Assert.Null(_l.Barbell(30).PerSide); // below the bar
        Assert.Equal(45m, _l.Barbell(30).AboveLb);
    }

    [Fact] // EQ-03 acceptance
    public void Dumbbell_calculator_fixed_set_and_handles()
    {
        var fixedSet = _l.Dumbbell(37);
        Assert.False(fixedSet.Exact);
        Assert.Equal(35m, fixedSet.BelowLb);
        Assert.Equal(40m, fixedSet.AboveLb);
        Assert.True(_l.Dumbbell(40).IsFixed);

        var l = _l with { Dumbbells = new DumbbellSet { Fixed = false, HandleLb = 5, HandlePlates = Counts((10, 4), (2.5m, 4)) } };
        var handle = l.Dumbbell(30);
        Assert.True(handle.Exact);
        Assert.Equal([10m, 2.5m], handle.HandlePerSide!);
        Assert.Equal([5m, 10m, 25m, 30m], l.Dumbbells.Weights());
        Assert.Equal(25m, l.Round(27, Equipment.Dumbbell));
        Assert.Equal(30m, l.Round(29, Equipment.Dumbbell));
    }

    [Fact] // EQ-05 acceptance
    public void Rounding_uses_plates_owned()
    {
        var l = _l with { PlateCounts = Counts((45, 2), (25, 2)) };
        Assert.Equal(185m, l.Round(190, Equipment.Barbell));
        Assert.Equal(135m, l.Round(150, Equipment.Barbell)); // 135 and 185 are the neighbours
        Assert.Equal([45m, 25m], l.PlatesPerSide(185)!);
    }

    [Fact]
    public void Kettlebells_and_landmine_use_what_is_owned()
    {
        var l = _l with { KettlebellsLb = [18, 26, 35, 53], PlateCounts = Counts((25, 1), (10, 2)) };
        Assert.Equal(26m, l.Round(30, Equipment.Kettlebell));
        Assert.Equal(53m, l.Round(80, Equipment.Kettlebell));
        Assert.Equal(8m, l.StepFor(Equipment.Kettlebell));
        Assert.Equal(35m, l.Round(37, Equipment.Landmine)); // 25 + 10 on one sleeve
        Assert.Equal(45m, l.Round(99, Equipment.Landmine));
        Assert.Equal(40m, _l.Round(42, Equipment.Kettlebell)); // none listed: the step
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
