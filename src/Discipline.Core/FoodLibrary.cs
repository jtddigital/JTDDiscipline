using System.Globalization;

namespace Discipline.Core;

/// <summary>Labels on foods and recipes [NUT-13]: stored comma-separated, shown as badges.</summary>
public static class FoodLabels
{
    public const int MaxLength = 24, MaxCount = 8;

    /// <summary>Trims, drops empties and repeats (case ignored, the first spelling kept), at most 8 of 24 characters each.</summary>
    public static IReadOnlyList<string> Clean(IEnumerable<string?> labels) => labels
        .Select(l => (l ?? "").Replace(",", " ").Trim())
        .Select(l => l.Length > MaxLength ? l[..MaxLength].TrimEnd() : l)
        .Where(l => l.Length > 0)
        .DistinctBy(l => l.ToLowerInvariant())
        .Take(MaxCount)
        .ToList();

    public static IReadOnlyList<string> Parse(string? stored) => Clean((stored ?? "").Split(','));

    public static string Format(IEnumerable<string?> labels) => string.Join(',', Clean(labels));

    /// <summary>A hue for a label's badge, the same every time [NUT-13].</summary>
    public static int Hue(string label)
    {
        var h = 0;
        foreach (var c in label.ToLowerInvariant()) h = unchecked(h * 31 + c);
        return (int)((uint)h % 360);
    }
}

/// <summary>One food in a recipe: its kcal and macros per serving, and the servings used.</summary>
public sealed record RecipePart(int Kcal, decimal? ProteinG, decimal? CarbsG, decimal? FatG, decimal Servings);

/// <summary>Kcal and macros, for a whole recipe or a serving of it.</summary>
public sealed record Nutrients(int Kcal, decimal? ProteinG, decimal? CarbsG, decimal? FatG);

/// <summary>A recipe's totals [NUT-12]: the sum of its foods, and that over the servings it makes.</summary>
public static class RecipeMath
{
    public const decimal MinYield = 0.1m, MaxYield = 100m;

    public static Nutrients Whole(IEnumerable<RecipePart> parts)
    {
        var list = parts.ToList();
        decimal? Sum(Func<RecipePart, decimal?> g) => list.Any(p => g(p) is not null)
            ? Math.Round(list.Sum(p => (g(p) ?? 0) * p.Servings), 1, MidpointRounding.AwayFromZero) : null;
        return new((int)Math.Round(list.Sum(p => p.Kcal * p.Servings), MidpointRounding.AwayFromZero),
            Sum(p => p.ProteinG), Sum(p => p.CarbsG), Sum(p => p.FatG));
    }

    public static Nutrients PerServing(IEnumerable<RecipePart> parts, decimal yield)
    {
        var y = yield > 0 ? yield : 1;
        var list = parts.ToList();
        decimal? Each(Func<RecipePart, decimal?> g) => list.Any(p => g(p) is not null)
            ? Math.Round(list.Sum(p => (g(p) ?? 0) * p.Servings) / y, 1, MidpointRounding.AwayFromZero) : null;
        return new((int)Math.Round(list.Sum(p => p.Kcal * p.Servings) / y, MidpointRounding.AwayFromZero),
            Each(p => p.ProteinG), Each(p => p.CarbsG), Each(p => p.FatG));
    }

    /// <summary>"Overnight oats" → "Overnight oats (copy)", then "(copy 2)" and on, a name not yet taken [NUT-12].</summary>
    public static string CopyName(string name, IEnumerable<string> taken)
    {
        var used = taken.Select(t => t.ToLowerInvariant()).ToHashSet();
        var root = name.Length > 70 ? name[..70] : name;
        for (var i = 1; ; i++)
        {
            var candidate = i == 1 ? $"{root} (copy)" : $"{root} (copy {i})";
            if (!used.Contains(candidate.ToLowerInvariant())) return candidate;
        }
    }
}

public enum FoodKind { Food, Recipe }

/// <summary>A row of a food table [NUT-13, NUT-14]: a saved food or a recipe, per serving.</summary>
public sealed record LibraryRow(FoodKind Kind, int Id, string Name, IReadOnlyList<string> Labels, int Kcal,
    decimal? ProteinG, decimal? CarbsG, decimal? FatG, string Serving, DateTime? LastUsedUtc, int Uses = 0);

public enum FoodSort { LastUsed, Name, Kcal, Protein, Carbs, Fat, Labels }

/// <summary>What a food table shows [NUT-13, NUT-14]: matching name or label text, every label chosen, a kind, an order.</summary>
public sealed record FoodQuery(string? Text = null, IReadOnlyCollection<string>? Labels = null, FoodKind? Kind = null,
    FoodSort Sort = FoodSort.LastUsed, bool? Descending = null)
{
    /// <summary>Last used and the numbers sort high first; name and labels A to Z.</summary>
    public bool IsDescending => Descending ?? Sort is not (FoodSort.Name or FoodSort.Labels);
}

/// <summary>Filters and sorts food tables [NUT-13, NUT-14].</summary>
public static class FoodRows
{
    public static IReadOnlyList<LibraryRow> Apply(IEnumerable<LibraryRow> rows, FoodQuery q)
    {
        var text = q.Text?.Trim();
        var labels = q.Labels?.Select(l => l.ToLowerInvariant()).ToHashSet() ?? [];
        var matched = rows.Where(r =>
            (q.Kind is null || r.Kind == q.Kind)
            && (string.IsNullOrEmpty(text) || r.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                || r.Labels.Any(l => l.Contains(text, StringComparison.OrdinalIgnoreCase)))
            && labels.All(l => r.Labels.Any(x => x.ToLowerInvariant() == l)));

        // Rows without a value (never used, no protein, no label) go last either way; ties by name.
        var desc = q.IsDescending;
        IOrderedEnumerable<LibraryRow> By<T>(Func<LibraryRow, T?> key) where T : struct, IComparable<T>
        {
            var o = matched.OrderBy(r => key(r) is null ? 1 : 0);
            return desc ? o.ThenByDescending(r => key(r)) : o.ThenBy(r => key(r));
        }
        var sorted = q.Sort switch
        {
            FoodSort.LastUsed => By<DateTime>(r => r.LastUsedUtc),
            FoodSort.Kcal => By<int>(r => r.Kcal),
            FoodSort.Protein => By<decimal>(r => r.ProteinG),
            FoodSort.Carbs => By<decimal>(r => r.CarbsG),
            FoodSort.Fat => By<decimal>(r => r.FatG),
            FoodSort.Labels => desc
                ? matched.OrderBy(r => r.Labels.Count == 0 ? 1 : 0).ThenByDescending(r => FirstLabel(r), StringComparer.OrdinalIgnoreCase)
                : matched.OrderBy(r => r.Labels.Count == 0 ? 1 : 0).ThenBy(r => FirstLabel(r), StringComparer.OrdinalIgnoreCase),
            _ => desc ? matched.OrderByDescending(r => r.Name, StringComparer.OrdinalIgnoreCase)
                      : matched.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase),
        };
        return sorted.ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Kind).ToList();
    }

    private static string FirstLabel(LibraryRow r) => r.Labels.OrderBy(l => l, StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? "";

    /// <summary>Every label in use, A to Z.</summary>
    public static IReadOnlyList<string> AllLabels(IEnumerable<LibraryRow> rows) =>
        FoodLabels.Clean(rows.SelectMany(r => r.Labels)).OrderBy(l => l, StringComparer.OrdinalIgnoreCase).ToList();

    public static string SortName(FoodSort s) => s switch
    {
        FoodSort.LastUsed => "Last used", FoodSort.Kcal => "Calories", _ => s.ToString(),
    };

    /// <summary>Grams for a table cell: "12.5", or a dash for none.</summary>
    public static string Grams(decimal? g) => g is { } v ? v.ToString("0.#", CultureInfo.InvariantCulture) : "–";
}
