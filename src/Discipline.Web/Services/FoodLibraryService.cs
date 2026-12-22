using Discipline.Core;
using Discipline.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Discipline.Web.Services;

/// <summary>A saved food as typed [NUT-11]: kcal may be left out when macros are given.</summary>
public sealed record SavedFoodDraft(int? Id, string? Name, string? Serving, int? Kcal, decimal? ProteinG, decimal? CarbsG, decimal? FatG,
    IReadOnlyList<string> Labels);

/// <summary>A recipe as edited [NUT-12]: its foods with their servings, and the servings it makes.</summary>
public sealed record RecipeDraft(int? Id, string? Name, IReadOnlyList<string> Labels, decimal Yield, IReadOnlyList<RecipeDraftItem> Items);

public sealed record RecipeDraftItem(int FoodId, decimal Servings);

/// <summary>A food in a recipe, per serving, with the servings the recipe uses.</summary>
public sealed record RecipeItemView(int FoodId, string Name, string Serving, decimal Servings, int Kcal, decimal? ProteinG, decimal? CarbsG, decimal? FatG)
{
    public RecipePart Part => new(Kcal, ProteinG, CarbsG, FatG, Servings);
}

public sealed record RecipeView(int Id, string Name, IReadOnlyList<string> Labels, decimal Yield, IReadOnlyList<RecipeItemView> Items)
{
    public Nutrients Whole => RecipeMath.Whole(Items.Select(i => i.Part));
    public Nutrients PerServing => RecipeMath.PerServing(Items.Select(i => i.Part), Yield);
}

/// <summary>My foods and recipes [NUT-11, NUT-12, NUT-13, NUT-14].</summary>
public sealed class FoodLibraryService(IDbContextFactory<AppDb> dbf, AppEvents events, FoodService food)
{
    public const string BackfillKey = "food.libraryBackfilled";

    /// <summary>Foods and recipes as table rows, per serving, with when each was last logged [NUT-13, NUT-14].</summary>
    public async Task<IReadOnlyList<LibraryRow>> RowsAsync(FoodKind? kind = null)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var rows = new List<LibraryRow>();
        if (kind is null or FoodKind.Food)
        {
            var used = await db.Foods.AsNoTracking().Where(f => f.SavedFoodId != null)
                .GroupBy(f => f.SavedFoodId!.Value).Select(g => new { g.Key, Last = g.Max(f => f.AtUtc), Count = g.Count() })
                .ToDictionaryAsync(x => x.Key);
            foreach (var f in await db.SavedFoods.AsNoTracking().ToListAsync())
            {
                var u = used.GetValueOrDefault(f.Id);
                rows.Add(new(FoodKind.Food, f.Id, f.Name, FoodLabels.Parse(f.Labels), f.Kcal, f.ProteinG, f.CarbsG, f.FatG, f.Serving,
                    u is null ? null : DateTime.SpecifyKind(u.Last, DateTimeKind.Utc), u?.Count ?? 0));
            }
        }
        if (kind is null or FoodKind.Recipe)
        {
            var used = await db.Foods.AsNoTracking().Where(f => f.RecipeId != null)
                .GroupBy(f => f.RecipeId!.Value).Select(g => new { g.Key, Last = g.Max(f => f.AtUtc), Count = g.Count() })
                .ToDictionaryAsync(x => x.Key);
            foreach (var r in await RecipesAsync(db))
            {
                var u = used.GetValueOrDefault(r.Id);
                var each = r.PerServing;
                rows.Add(new(FoodKind.Recipe, r.Id, r.Name, r.Labels, each.Kcal, each.ProteinG, each.CarbsG, each.FatG,
                    r.Yield == 1 ? "" : $"1 of {Nutrition.ServingsText(r.Yield)}", u is null ? null : DateTime.SpecifyKind(u.Last, DateTimeKind.Utc), u?.Count ?? 0));
            }
        }
        return rows;
    }

    // ---- Foods [NUT-11]

    public async Task<SavedFood?> GetFoodAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        return await db.SavedFoods.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);
    }

    public async Task<int> SaveFoodAsync(SavedFoodDraft d)
    {
        var name = CleanName(d.Name, "food");
        static decimal? Grams(decimal? g) => g is { } v ? v is < 0 or > 2000 ? throw new ArgumentException("Enter grams between 0 and 2000.") : Math.Round(v, 1) : null;
        var (p, c, f) = (Grams(d.ProteinG), Grams(d.CarbsG), Grams(d.FatG));
        var kcal = d.Kcal ?? Nutrition.KcalFromMacros(p, c, f);
        if (kcal is not (> 0 and <= FoodService.MaxKcal)) throw new ArgumentException("Enter the kcal, or the macros to work them out.");

        await using var db = await dbf.CreateDbContextAsync();
        var lower = name.ToLower();
        if (await db.SavedFoods.AnyAsync(x => x.Id != d.Id && x.Name.ToLower() == lower))
            throw new ArgumentException($"You already have a food called {name}.");
        var row = d.Id is { } id ? await db.SavedFoods.FindAsync(id) ?? throw new ArgumentException("That food was deleted.") : new SavedFood();
        row.Name = name;
        row.Serving = (d.Serving ?? "").Trim() is var sv && sv.Length > 40 ? sv[..40] : sv;
        (row.Kcal, row.ProteinG, row.CarbsG, row.FatG) = (kcal.Value, p, c, f);
        row.Labels = FoodLabels.Format(d.Labels);
        if (row.Id == 0) db.SavedFoods.Add(row);
        await db.SaveChangesAsync();
        Changed();
        return row.Id;
    }

    /// <summary>Deletes a saved food; refused while a recipe uses it. Food already logged keeps its values [NUT-11].</summary>
    public async Task DeleteFoodAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var users = await db.RecipeItems.Where(i => i.SavedFoodId == id).Select(i => i.Recipe!.Name).Distinct().OrderBy(n => n).ToListAsync();
        if (users.Count > 0)
            throw new ArgumentException($"{(users.Count == 1 ? "A recipe uses" : "Recipes use")} this food: {string.Join(", ", users)}. Take it out of {(users.Count == 1 ? "that recipe" : "them")} first.");
        if (await db.SavedFoods.FindAsync(id) is not { } row) return;
        db.SavedFoods.Remove(row);
        await db.SaveChangesAsync();
        Changed();
    }

    // ---- Recipes [NUT-12]

    public async Task<RecipeView?> GetRecipeAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        return (await RecipesAsync(db, id)).SingleOrDefault();
    }

    public async Task<int> SaveRecipeAsync(RecipeDraft d)
    {
        var name = CleanName(d.Name, "recipe");
        if (d.Yield is < RecipeMath.MinYield or > RecipeMath.MaxYield) throw new ArgumentException("A recipe makes between 0.1 and 100 servings.");
        if (d.Items.Count == 0) throw new ArgumentException("Add at least one food to the recipe.");
        if (d.Items.Any(i => i.Servings is < Nutrition.MinServings or > Nutrition.MaxServings))
            throw new ArgumentException("Each food's servings are between 0.1 and 50.");

        await using var db = await dbf.CreateDbContextAsync();
        var lower = name.ToLower();
        if (await db.Recipes.AnyAsync(x => x.Id != d.Id && x.Name.ToLower() == lower))
            throw new ArgumentException($"You already have a recipe called {name}.");
        var ids = d.Items.Select(i => i.FoodId).Distinct().ToList();
        if (await db.SavedFoods.CountAsync(f => ids.Contains(f.Id)) != ids.Count) throw new ArgumentException("A food in the recipe was deleted.");

        var row = d.Id is { } id
            ? await db.Recipes.Include(r => r.Items).FirstOrDefaultAsync(r => r.Id == id) ?? throw new ArgumentException("That recipe was deleted.")
            : new Recipe();
        row.Name = name;
        row.Labels = FoodLabels.Format(d.Labels);
        row.Yield = Math.Round(d.Yield, 2);
        db.RecipeItems.RemoveRange(row.Items);
        row.Items = d.Items.Select((i, n) => new RecipeItem { SavedFoodId = i.FoodId, Servings = Math.Round(i.Servings, 2), Order = n }).ToList();
        if (row.Id == 0) db.Recipes.Add(row);
        await db.SaveChangesAsync();
        Changed();
        return row.Id;
    }

    /// <summary>A copy named "… (copy)", with the same foods, servings and labels [NUT-12].</summary>
    public async Task<int> DuplicateRecipeAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        var r = await db.Recipes.AsNoTracking().Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new ArgumentException("That recipe was deleted.");
        var copy = new Recipe
        {
            Name = RecipeMath.CopyName(r.Name, await db.Recipes.Select(x => x.Name).ToListAsync()),
            Labels = r.Labels, Yield = r.Yield,
            Items = r.Items.OrderBy(i => i.Order).Select(i => new RecipeItem { SavedFoodId = i.SavedFoodId, Servings = i.Servings, Order = i.Order }).ToList(),
        };
        db.Recipes.Add(copy);
        await db.SaveChangesAsync();
        Changed();
        return copy.Id;
    }

    public async Task DeleteRecipeAsync(int id)
    {
        await using var db = await dbf.CreateDbContextAsync();
        if (await db.Recipes.FindAsync(id) is not { } row) return;
        db.Recipes.Remove(row);
        await db.SaveChangesAsync();
        Changed();
    }

    /// <summary>
    /// Creates a recipe from an Ask AI draft [NUT-16]: each food uses the saved food chosen for it, or is added to My foods
    /// with its labels (or linked to one of the same name, whose labels stay as they are). A name already taken gets a number. Returns the recipe's id.
    /// </summary>
    public async Task<int> CreateRecipeFromDraftAsync(string? name, IReadOnlyList<string> labels, decimal yield,
        IReadOnlyList<(AiIngredient Item, int? UseFoodId)> items)
    {
        if (items.Count == 0) throw new ArgumentException("The recipe has no foods.");
        var ids = new List<RecipeDraftItem>();
        foreach (var (item, use) in items)
        {
            var id = use;
            if (id is null)
            {
                await using var db = await dbf.CreateDbContextAsync();
                var lower = item.Food.Name.Trim().ToLower();
                id = await db.SavedFoods.Where(f => f.Name.ToLower() == lower).Select(f => (int?)f.Id).FirstOrDefaultAsync();
                id ??= await SaveFoodAsync(new(null, item.Food.Name, item.Food.Serving, Math.Max(1, item.Food.Kcal),
                    item.Food.ProteinG, item.Food.CarbsG, item.Food.FatG, item.LabelList)); // with its own labels [NUT-16]
            }
            ids.Add(new(id.Value, item.Servings));
        }
        // The same food twice adds up
        var merged = ids.GroupBy(i => i.FoodId).Select(g => new RecipeDraftItem(g.Key, Math.Min(Nutrition.MaxServings, g.Sum(i => i.Servings)))).ToList();
        string unique;
        await using (var db = await dbf.CreateDbContextAsync())
        {
            var taken = (await db.Recipes.Select(r => r.Name).ToListAsync()).Select(n => n.ToLowerInvariant()).ToHashSet();
            var root = (name ?? "").Trim() is { Length: > 0 } n0 ? (n0.Length > 74 ? n0[..74] : n0) : "Recipe";
            unique = root;
            for (var i = 2; taken.Contains(unique.ToLowerInvariant()); i++) unique = $"{root} {i}";
        }
        return await SaveRecipeAsync(new(null, unique, labels, Math.Clamp(yield, RecipeMath.MinYield, RecipeMath.MaxYield), merged));
    }

    /// <summary>Logs servings of a saved food or recipe on a day, with its values now [NUT-12, NUT-14].</summary>
    public async Task<int> LogAsync(FoodKind kind, int id, DateOnly day, decimal servings = 1)
    {
        if (kind == FoodKind.Food)
        {
            var f = await GetFoodAsync(id) ?? throw new ArgumentException("That food was deleted.");
            return await food.AddAsync(new(f.Name, f.Kcal, f.ProteinG, f.CarbsG, f.FatG, day, servings, SavedFoodId: f.Id));
        }
        var r = await GetRecipeAsync(id) ?? throw new ArgumentException("That recipe was deleted.");
        var each = r.PerServing;
        return await food.AddAsync(new(r.Name, each.Kcal, each.ProteinG, each.CarbsG, each.FatG, day, servings, RecipeId: r.Id));
    }

    /// <summary>Once, on the first start with My foods: each name in the food log, with its latest values, linked to its entries [NUT-11].</summary>
    public static async Task BackfillAsync(AppDb db)
    {
        if (await db.Settings.AnyAsync(s => s.Key == BackfillKey)) return;
        var named = await db.Foods.Where(f => f.Name != "" && f.SavedFoodId == null).OrderBy(f => f.AtUtc).ToListAsync();
        var saved = (await db.SavedFoods.ToListAsync()).ToDictionary(f => f.Name.ToLowerInvariant());
        var groups = named.GroupBy(f => f.Name.Trim().ToLowerInvariant()).ToList();
        foreach (var g in groups.Where(g => !saved.ContainsKey(g.Key)))
        {
            var last = g.Last();
            var name = last.Name.Trim();
            saved[g.Key] = db.SavedFoods.Add(new SavedFood
            {
                Name = name.Length > 80 ? name[..80] : name, Kcal = last.Kcal, ProteinG = last.ProteinG, CarbsG = last.CarbsG, FatG = last.FatG,
            }).Entity;
        }
        await db.SaveChangesAsync(); // ids for the new foods
        foreach (var g in groups)
            foreach (var e in g) e.SavedFoodId = saved[g.Key].Id;
        db.Settings.Add(new AppSetting { Key = BackfillKey, Value = "true" });
        await db.SaveChangesAsync();
    }

    private static async Task<List<RecipeView>> RecipesAsync(AppDb db, int? id = null)
    {
        var q = db.Recipes.AsNoTracking().Include(r => r.Items).ThenInclude(i => i.Food).AsQueryable();
        if (id is { } one) q = q.Where(r => r.Id == one);
        return (await q.ToListAsync()).Select(r => new RecipeView(r.Id, r.Name, FoodLabels.Parse(r.Labels), r.Yield,
            r.Items.OrderBy(i => i.Order).Select(i => new RecipeItemView(i.SavedFoodId, i.Food!.Name, i.Food.Serving, i.Servings,
                i.Food.Kcal, i.Food.ProteinG, i.Food.CarbsG, i.Food.FatG)).ToList())).ToList();
    }

    private static string CleanName(string? name, string what)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0) throw new ArgumentException($"Give the {what} a name.");
        return n.Length > 80 ? n[..80] : n;
    }

    private void Changed() => events.Raise(new(AppEventKind.FoodChanged));
}
