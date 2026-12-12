namespace Discipline.Core.Tests;

/// <summary>[TOD-03] Today's card order, hidden cards and the two columns.</summary>
public class TodayLayoutTests
{
    private static string Keys(IEnumerable<TodayLayout.Card> cards) => TodayLayout.Format(cards);

    [Fact]
    public void Parse_keeps_known_cards_once_and_adds_missing_ones_shown()
    {
        Assert.Equal("week,totals,food,goals,sessions,records", Keys(TodayLayout.Parse(null)));
        Assert.Equal("records,!food,week,totals,goals,sessions", Keys(TodayLayout.Parse("records, !food ,bogus,records,week")));
        Assert.Equal("Personal records", TodayLayout.Parse("records")[0].Name);
    }

    [Fact]
    public void Cards_move_and_hide()
    {
        var cards = TodayLayout.Default;
        Assert.Equal("totals,week,food,goals,sessions,records", Keys(TodayLayout.Move(cards, "totals", -1)));
        Assert.Equal(Keys(cards), Keys(TodayLayout.Move(cards, "week", -1))); // already first
        Assert.Equal(Keys(cards), Keys(TodayLayout.Move(cards, "records", 1))); // already last
        Assert.Equal("week,totals,!food,goals,sessions,records", Keys(TodayLayout.Show(cards, "food", false)));
    }

    [Fact]
    public void Columns_fill_in_order_each_card_to_the_shorter_column()
    {
        var (left, right) = TodayLayout.Columns([("week", 150), ("totals", 600), ("food", 300), ("sessions", 250)], leftStart: 500);
        Assert.Equal(["food"], left);                       // 500 → 800
        Assert.Equal(["week", "totals", "sessions"], right); // 150 → 750 → 1000
        var (l2, r2) = TodayLayout.Columns([("a", 100), ("b", 100), ("c", 100)], 0); // a tie goes left
        Assert.Equal(["a", "c"], l2);
        Assert.Equal(["b"], r2);
    }
}

/// <summary>[NUT-02] Macro targets as a % of the kcal target.</summary>
public class MacroTargetTests
{
    [Fact]
    public void Percent_of_calories_becomes_grams()
    {
        Assert.Equal(180, Nutrition.GramsFromPct(Macro.Protein, 30, 2400)); // 720 kcal / 4
        Assert.Equal(240, Nutrition.GramsFromPct(Macro.Carbs, 40, 2400));
        Assert.Equal(80, Nutrition.GramsFromPct(Macro.Fat, 30, 2400));     // 720 kcal / 9
        Assert.Equal(0, Nutrition.GramsFromPct(Macro.Protein, 30, 0));     // no kcal target, no target
        Assert.Equal(30, Nutrition.PctFromGrams(Macro.Protein, 180, 2400));
        Assert.Equal(0, Nutrition.PctFromGrams(Macro.Fat, 80, 0));
    }
}

/// <summary>[NUT-08] Servings: per-serving kcal and macros counted times the servings, stepped by half a serving.</summary>
public class ServingTests
{
    [Fact]
    public void Totals_count_the_servings()
    {
        Assert.Equal(225, Nutrition.Kcal(150, 1.5m));
        Assert.Equal(251, Nutrition.Kcal(167, 1.5m)); // 250.5 rounds up
        Assert.Equal(7.5m, Nutrition.Grams(5, 1.5m));
        Assert.Null(Nutrition.Grams(null, 2));
        Assert.Equal("1.5", Nutrition.ServingsText(1.50m));
        Assert.Equal("2", Nutrition.ServingsText(2.0m));
    }

    [Fact]
    public void Servings_step_by_half_onto_the_half_grid()
    {
        Assert.Equal(1.5m, Nutrition.StepServings(1, 1));
        Assert.Equal(0.5m, Nutrition.StepServings(1, -1));
        Assert.Null(Nutrition.StepServings(0.5m, -1));        // half a serving is the least by tapping
        Assert.Equal(1.5m, Nutrition.StepServings(1.25m, 1)); // an odd amount from the editor snaps to the grid
        Assert.Equal(1m, Nutrition.StepServings(1.25m, -1));
        Assert.Null(Nutrition.StepServings(50, 1));
    }
}
