using Discipline.Core;
using Discipline.Web.Data;
using Discipline.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Tests;

/// <summary>[EQ-01, EQ-02, EQ-05, EQ-06] Equipment inventory, filter and calculator.</summary>
public class EquipmentTests : IClassFixture<AppFactory>
{
    private readonly AppFactory _app;
    public EquipmentTests(AppFactory app) { _app = app; _ = app.Server; }

    private SettingsService Settings => _app.Get<SettingsService>();

    private async Task<SettingsService> RestartedSettings()
    {
        var fresh = new SettingsService(_app.Get<IDbContextFactory<AppDb>>(), _app.Get<AppEvents>());
        await fresh.LoadAsync();
        return fresh;
    }

    [Fact] // EQ-01 acceptance: every item survives a restart
    public async Task Inventory_survives_a_restart()
    {
        var inv = Inventory.Default with
        {
            Barbell = false,
            BarLb = 35,
            EzBarLb = 20,
            Plates = new Dictionary<decimal, int> { [45] = 4, [10] = 2, [1.25m] = 2 },
            Dumbbells = new DumbbellSet { Fixed = false, HandleLb = 4.5m, Handles = 2, HandlePlates = new Dictionary<decimal, int> { [5] = 8 } },
            Kettlebells = [18, 35],
            Cable = false,
            Gear = Gear.Bench | Gear.PullUpBar | Gear.EzBar,
            MachineStepLb = 7.5m,
        };
        await Settings.SetInventoryAsync(inv);
        var back = (await RestartedSettings()).Inventory;

        Assert.False(back.Barbell);
        Assert.Equal(35m, back.BarLb);
        Assert.Equal(20m, back.EzBarLb);
        Assert.Equal(inv.Plates.OrderBy(p => p.Key), back.Plates.OrderBy(p => p.Key));
        Assert.Equal(4.5m, back.Dumbbells.HandleLb);
        Assert.False(back.Dumbbells.Fixed);
        Assert.Equal(8, back.Dumbbells.HandlePlates[5]);
        Assert.Equal([18m, 35m], back.Kettlebells);
        Assert.False(back.Cable);
        Assert.Equal(Gear.Bench | Gear.PullUpBar | Gear.EzBar, back.Gear);
        Assert.Equal(7.5m, back.MachineStepLb);
        await Settings.SetAsync(SettingsService.Keys.Equipment, null);
    }

    [Fact] // 1.0 settings carry over until the inventory is first saved
    public async Task Legacy_plate_settings_carry_over()
    {
        await Settings.SetAsync(SettingsService.Keys.Equipment, null);
        await Settings.SetAsync(SettingsService.Keys.BarWeight, 35m);
        await Settings.SetAsync(SettingsService.Keys.Plates, "45,25,2.5");
        try
        {
            var inv = (await RestartedSettings()).Inventory;
            Assert.Equal(35m, inv.BarLb);
            Assert.Equal([2.5m, 25m, 45m], inv.Plates.Keys.Order());
            Assert.Equal(8, inv.Plates[45]);
        }
        finally
        {
            await Settings.SetAsync(SettingsService.Keys.BarWeight, null);
            await Settings.SetAsync(SettingsService.Keys.Plates, null);
        }
    }

    [Fact] // EQ-05 acceptance, through the app's settings
    public async Task Targets_round_to_loads_you_can_make()
    {
        await Settings.SetInventoryAsync(Inventory.Default with { Plates = new Dictionary<decimal, int> { [45] = 2, [25] = 2 } });
        try { Assert.Equal(185m, Settings.Loading.Round(190, Equipment.Barbell)); }
        finally { await Settings.SetAsync(SettingsService.Keys.Equipment, null); }
    }

    [Fact] // EQ-06 acceptance
    public async Task My_equipment_filter_uses_accessories_and_bars()
    {
        await using var db = await _app.Get<IDbContextFactory<AppDb>>().CreateDbContextAsync();
        var ex = await db.Exercises.ToDictionaryAsync(e => e.Name);
        bool Can(Inventory inv, string name) => inv.CanDo(ex[name].Equipment, ex[name].Needs);

        var noBar = Inventory.Default with { Gear = Inventory.Default.Gear & ~Gear.PullUpBar };
        Assert.False(Can(noBar, "Pull-up"));
        Assert.True(Can(Inventory.Default, "Pull-up"));

        var noBarbell = Inventory.Default with { Barbell = false };
        Assert.False(Can(noBarbell, "Back Squat"));
        Assert.True(Can(noBarbell, "EZ-Bar Curl")); // needs the EZ bar, not a straight bar
        Assert.True(Can(noBarbell, "Push-up"));      // bodyweight, no accessory: always

        var nothing = Inventory.Default with
        {
            Barbell = false, Plates = new Dictionary<decimal, int>(), Dumbbells = new DumbbellSet { Fixed = false },
            Machines = false, Cable = false, Bands = false, Landmine = false, Gear = Gear.None,
        };
        var doable = ex.Values.Where(e => nothing.CanDo(e.Equipment, e.Needs)).ToList();
        Assert.NotEmpty(doable);
        Assert.All(doable, e => Assert.Contains(e.Equipment, new[] { Equipment.Bodyweight, Equipment.Other }));
        Assert.DoesNotContain(doable, e => e.Name is "Bench Dip" or "Dip" or "Plate Pinch" or "Jump Rope");
    }

    [Fact] // EQ-02, EQ-04: the calculator page renders a breakdown for a linked weight
    public async Task Calculator_page_shows_plates_per_side()
    {
        var html = System.Net.WebUtility.HtmlDecode(await _app.CreateClient().GetStringAsync("/plates?target=230"));
        Assert.Contains("Plate calculator", html);
        Assert.Contains("45 · 45 · 2.5", html);
        var dumbbell = System.Net.WebUtility.HtmlDecode(await _app.CreateClient().GetStringAsync("/plates?mode=dumbbell&target=37"));
        Assert.Contains("No 37 lb dumbbell", dumbbell);
    }
}
