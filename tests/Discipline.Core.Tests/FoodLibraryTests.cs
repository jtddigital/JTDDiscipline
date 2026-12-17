namespace Discipline.Core.Tests;

/// <summary>[NUT-12, NUT-13, NUT-14] Labels, recipe totals, and how food tables filter and sort.</summary>
public class FoodLibraryTests
{
    [Fact]
    public void Labels_are_trimmed_deduplicated_and_capped()
    {
        Assert.Equal(["Breakfast", "High protein"], FoodLabels.Clean([" Breakfast ", "breakfast", "", "High protein"]));
        Assert.Equal(["a b"], FoodLabels.Clean(["a,b"]));                    // commas would split the stored list
        Assert.Equal(24, FoodLabels.Clean([new string('x', 40)])[0].Length);
        Assert.Equal(8, FoodLabels.Clean(Enumerable.Range(1, 12).Select(i => $"L{i}")).Count);
        Assert.Equal("Breakfast,Lunch", FoodLabels.Format(FoodLabels.Parse("Breakfast, Lunch,,breakfast")));
        Assert.Equal(FoodLabels.Hue("Lunch"), FoodLabels.Hue("lunch"));
    }

    [Fact] // NUT-12 acceptance
    public void A_recipe_sums_its_foods_over_the_servings_it_makes()
    {
        RecipePart[] oats = [new(300, 10, 54, 6, 1), new(100, 8, 12, null, 2)]; // Oats, and 2 servings of Milk
        Assert.Equal(new Nutrients(500, 26, 78, 6), RecipeMath.Whole(oats));
        Assert.Equal(new Nutrients(250, 13, 39, 3), RecipeMath.PerServing(oats, 2));
        Assert.Equal(new Nutrients(200, null, null, null), RecipeMath.PerServing([new(200, null, null, null, 1)], 1));
        Assert.Equal("Overnight oats (copy)", RecipeMath.CopyName("Overnight oats", ["Overnight oats"]));
        Assert.Equal("Overnight oats (copy 2)", RecipeMath.CopyName("Overnight oats", ["Overnight oats", "overnight oats (copy)"]));
    }

    private static readonly DateTime T0 = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly LibraryRow[] Rows =
    [
        new(FoodKind.Food, 1, "Oats", ["Breakfast"], 300, 10, 54, 6, "1 cup", T0.AddDays(-3)),
        new(FoodKind.Food, 2, "Greek yogurt", ["Breakfast", "High protein"], 150, 15, 8, 4, "", T0),
        new(FoodKind.Food, 3, "Chocolate", ["Treat"], 210, null, 15, 15, "", null),
        new(FoodKind.Recipe, 1, "Overnight oats", ["Breakfast"], 250, 13, 39, 3, "", T0.AddDays(-1)),
        new(FoodKind.Food, 4, "Water", [], 0, null, null, null, "", null),
    ];

    private static string[] Names(FoodQuery q) => FoodRows.Apply(Rows, q).Select(r => r.Name).ToArray();

    [Fact] // NUT-13 acceptance: every label chosen, name or label text, kind
    public void Tables_filter_by_labels_text_and_kind()
    {
        Assert.Equal(["Greek yogurt", "Oats", "Overnight oats"], Names(new(Labels: ["breakfast"], Sort: FoodSort.Name)));
        Assert.Equal(["Greek yogurt"], Names(new(Labels: ["Breakfast", "High protein"])));
        Assert.Equal(["Oats", "Overnight oats"], Names(new(Text: "oats", Sort: FoodSort.Name)));
        Assert.Equal(["Chocolate"], Names(new(Text: "trea")));                // a label's text matches too
        Assert.Equal(["Overnight oats"], Names(new(Kind: FoodKind.Recipe)));
        Assert.Equal(["Breakfast", "High protein", "Treat"], FoodRows.AllLabels(Rows));
    }

    [Fact] // NUT-13, NUT-14: last used by default, newest first; empty values last either way
    public void Tables_sort_by_last_used_numbers_names_and_labels()
    {
        Assert.Equal(["Greek yogurt", "Overnight oats", "Oats", "Chocolate", "Water"], Names(new()));
        Assert.Equal(["Greek yogurt", "Overnight oats", "Oats", "Chocolate", "Water"], Names(new(Sort: FoodSort.Protein)));
        Assert.Equal(["Oats", "Overnight oats", "Greek yogurt", "Chocolate", "Water"], Names(new(Sort: FoodSort.Protein, Descending: false)));
        Assert.Equal(["Oats", "Overnight oats", "Chocolate", "Greek yogurt", "Water"], Names(new(Sort: FoodSort.Kcal)));
        Assert.Equal(["Chocolate", "Greek yogurt", "Oats", "Overnight oats", "Water"], Names(new(Sort: FoodSort.Name)));
        Assert.Equal(["Greek yogurt", "Oats", "Overnight oats", "Chocolate", "Water"], Names(new(Sort: FoodSort.Labels)));
    }
}
