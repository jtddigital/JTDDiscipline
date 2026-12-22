namespace Discipline.Core.Tests;

/// <summary>[NUT-15, NUT-16] Reading Claude's JSON into a draft, and matching recipe foods to My foods.</summary>
public class AiDraftTests
{
    [Fact] // NUT-15
    public void A_food_is_read_and_kept_in_range()
    {
        var d = AiDraftJson.Parse("""
            {"kind":"food","note":" USDA data for a 10 oz rib eye. ","name":"Rib eye steak","serving":"1 steak (10 oz, cooked)",
             "kcal":830.4,"protein_g":68.04,"carbs_g":null,"fat_g":-3,"labels":["Dinner","high protein","Dinner","Steak","Extra"],
             "recipe_servings":null,"ingredients":[],"source_url":"javascript:alert(1)"}
            """);
        Assert.Equal(FoodKind.Food, d.Kind);
        Assert.Equal("USDA data for a 10 oz rib eye.", d.Note);
        Assert.Equal(new AiFood("Rib eye steak", "1 steak (10 oz, cooked)", 830, 68m, null, 0m), d.Food);
        Assert.Equal(["Dinner", "high protein", "Steak"], d.Labels); // repeats dropped, three at most
        Assert.Null(d.SourceUrl);                                       // only http(s) links
        Assert.Empty(d.Ingredients);
    }

    [Fact] // NUT-16
    public void A_recipe_is_read_with_its_foods()
    {
        var d = AiDraftJson.Parse("""
            {"kind":"recipe","note":"Makes 2 jars.","name":"Overnight oats","serving":"","kcal":0,"protein_g":null,"carbs_g":null,"fat_g":null,
             "labels":["Breakfast"],"recipe_servings":2,"source_url":"https://example.com/oats",
             "ingredients":[
               {"name":"Oats","serving":"1/2 cup","servings":2,"kcal":150,"protein_g":5,"carbs_g":27,"fat_g":3,"labels":["Grain","grain","Breakfast","Fiber"],"existing_food_id":null},
               {"name":"Milk","serving":"1 cup","servings":99,"kcal":100,"protein_g":8,"carbs_g":12,"fat_g":2.5,"labels":[],"existing_food_id":7},
               {"name":"","serving":"","servings":1,"kcal":10,"protein_g":null,"carbs_g":null,"fat_g":null,"existing_food_id":null}]}
            """);
        Assert.Equal((FoodKind.Recipe, 2m, "https://example.com/oats"), (d.Kind, d.Yield, d.SourceUrl));
        Assert.Equal(2, d.Ingredients.Count);                         // a nameless one is dropped
        Assert.Equal((50m, 7), (d.Ingredients[1].Servings, d.Ingredients[1].ExistingFoodId)); // capped at 50
        Assert.Equal(["Grain", "Breakfast"], d.Ingredients[0].LabelList); // its own labels, two at most [NUT-16]
        Assert.Empty(d.Ingredients[1].LabelList);
        // A "recipe" with no foods is a food
        Assert.Equal(FoodKind.Food, AiDraftJson.Parse("""{"kind":"recipe","note":"","name":"Soup","serving":"1 bowl","kcal":200,"protein_g":null,"carbs_g":null,"fat_g":null,"labels":[],"recipe_servings":4,"ingredients":[],"source_url":null}""").Kind);
    }

    [Fact] // NUT-16 acceptance: Claude's match if real, else the same name, else new
    public void Recipe_foods_match_my_foods()
    {
        AiIngredient I(string name, int? id) => new(new(name, "", 100, null, null, null), 1, id);
        var mine = new[] { (7, "Milk"), (8, "Rolled oats") };
        Assert.Equal([7, 8, null, null],
            AiMatch.Resolve([I("2% milk", 7), I("rolled oats ", null), I("Blueberries", null), I("Honey", 99)], mine));
    }
}
