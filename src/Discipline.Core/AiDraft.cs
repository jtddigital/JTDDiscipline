using System.Text.Json;

namespace Discipline.Core;

/// <summary>A food as Claude drafted it [NUT-15]: per serving.</summary>
public sealed record AiFood(string Name, string Serving, int Kcal, decimal? ProteinG, decimal? CarbsG, decimal? FatG);

/// <summary>A recipe's food as drafted [NUT-16]: the servings used, the saved food Claude matched, if any, and its labels.</summary>
public sealed record AiIngredient(AiFood Food, decimal Servings, int? ExistingFoodId, IReadOnlyList<string>? Labels = null)
{
    public IReadOnlyList<string> LabelList => Labels ?? [];
}

/// <summary>
/// What Ask AI returns [NUT-15, NUT-16]: a food (<see cref="Food"/>) or a recipe (<see cref="Ingredients"/> and
/// <see cref="Yield"/>), with labels, a short note for the user and the page it read.
/// </summary>
public sealed record AiDraft(FoodKind Kind, string Note, AiFood Food, IReadOnlyList<string> Labels, decimal Yield,
    IReadOnlyList<AiIngredient> Ingredients, string? SourceUrl);

/// <summary>Reads Claude's JSON into a draft, every number kept within the app's limits [NUT-15].</summary>
public static class AiDraftJson
{
    /// <summary>The JSON Schema the reply must follow (structured outputs).</summary>
    public const string Schema = """
    {
      "type": "object",
      "additionalProperties": false,
      "required": ["kind", "note", "name", "serving", "kcal", "protein_g", "carbs_g", "fat_g", "labels", "recipe_servings", "ingredients", "source_url"],
      "properties": {
        "kind": { "type": "string", "enum": ["food", "recipe"] },
        "note": { "type": "string", "description": "One or two short sentences for the user: where the numbers came from and what was assumed." },
        "name": { "type": "string" },
        "serving": { "type": "string", "description": "Food: what one serving is, such as \"1 steak (10 oz, cooked)\". Recipe: empty." },
        "kcal": { "type": "number", "description": "Food: kcal per serving. Recipe: 0." },
        "protein_g": { "type": ["number", "null"] },
        "carbs_g": { "type": ["number", "null"] },
        "fat_g": { "type": ["number", "null"] },
        "labels": { "type": "array", "items": { "type": "string" } },
        "recipe_servings": { "type": ["number", "null"], "description": "Recipe: how many servings it makes. Food: null." },
        "ingredients": {
          "type": "array",
          "description": "Recipe: each food in it. Food: empty.",
          "items": {
            "type": "object",
            "additionalProperties": false,
            "required": ["name", "serving", "servings", "kcal", "protein_g", "carbs_g", "fat_g", "labels", "existing_food_id"],
            "properties": {
              "name": { "type": "string" },
              "serving": { "type": "string", "description": "What one serving of this food is, such as \"1 cup\"." },
              "servings": { "type": "number", "description": "How many of those servings the whole recipe uses." },
              "kcal": { "type": "number", "description": "kcal per one serving of this food." },
              "protein_g": { "type": ["number", "null"] },
              "carbs_g": { "type": ["number", "null"] },
              "fat_g": { "type": ["number", "null"] },
              "labels": { "type": "array", "items": { "type": "string" }, "description": "Up to two labels for this food on its own, such as Grain, Fruit, Dairy or High protein." },
              "existing_food_id": { "type": ["integer", "null"], "description": "The id of the same food in the user's list, if it is there." }
            }
          }
        },
        "source_url": { "type": ["string", "null"], "description": "The page the numbers or recipe came from, if one." }
      }
    }
    """;

    public static AiDraft Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var kind = Str(r, "kind") == "recipe" ? FoodKind.Recipe : FoodKind.Food;
        var food = ReadFood(r);
        var items = new List<AiIngredient>();
        if (r.TryGetProperty("ingredients", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var i in list.EnumerateArray())
            {
                var f = ReadFood(i);
                if (f.Name.Length == 0) continue;
                var servings = Clamp(Num(i, "servings") ?? 1, Nutrition.MinServings, Nutrition.MaxServings, 2);
                var id = i.TryGetProperty("existing_food_id", out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n) ? n : (int?)null;
                items.Add(new(f, servings, id, Labels(i, 2)));
            }
        if (kind == FoodKind.Recipe && items.Count == 0) kind = FoodKind.Food; // nothing to group
        var labels = Labels(r, 3);
        var yield = Clamp(Num(r, "recipe_servings") ?? 1, RecipeMath.MinYield, RecipeMath.MaxYield, 2);
        var url = Str(r, "source_url") is { Length: > 0 } u && Uri.TryCreate(u, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? u : null;
        var note = Str(r, "note");
        return new(kind, note.Length > 600 ? note[..600] : note, food, labels, kind == FoodKind.Recipe ? yield : 1, kind == FoodKind.Recipe ? items : [], url);
    }

    private static IReadOnlyList<string> Labels(JsonElement e, int max) => e.TryGetProperty("labels", out var ls) && ls.ValueKind == JsonValueKind.Array
        ? FoodLabels.Clean(ls.EnumerateArray().Select(l => l.ValueKind == JsonValueKind.String ? l.GetString() : null)).Take(max).ToList() : [];

    private static AiFood ReadFood(JsonElement e)
    {
        var name = Str(e, "name");
        var serving = Str(e, "serving");
        return new(name.Length > 80 ? name[..80].TrimEnd() : name, serving.Length > 40 ? serving[..40].TrimEnd() : serving,
            (int)Clamp(Num(e, "kcal") ?? 0, 0, 20000, 0), Grams(e, "protein_g"), Grams(e, "carbs_g"), Grams(e, "fat_g"));
    }

    private static decimal? Grams(JsonElement e, string key) => Num(e, key) is { } g ? Clamp(g, 0, 2000, 1) : null;

    private static decimal Clamp(decimal v, decimal min, decimal max, int places) =>
        Math.Round(Math.Clamp(v, min, max), places, MidpointRounding.AwayFromZero);

    private static decimal? Num(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;

    private static string Str(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";
}

/// <summary>Which saved food each drafted recipe food is [NUT-16]: Claude's match if it's in My foods, else the same name, else new.</summary>
public static class AiMatch
{
    public static IReadOnlyList<int?> Resolve(IReadOnlyList<AiIngredient> items, IEnumerable<(int Id, string Name)> saved)
    {
        var list = saved.ToList();
        var ids = list.Select(s => s.Id).ToHashSet();
        var byName = list.GroupBy(s => s.Name.Trim().ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First().Id);
        return items.Select(i =>
            i.ExistingFoodId is { } id && ids.Contains(id) ? id
            : byName.TryGetValue(i.Food.Name.Trim().ToLowerInvariant(), out var same) ? same
            : (int?)null).ToList();
    }
}
