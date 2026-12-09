namespace Discipline.Core;

/// <summary>
/// Today's cards after the workout card: their order, which are hidden, and how a wide screen splits them between two
/// columns [TOD-03]. Stored as a comma list of keys in order, a hidden card's key prefixed with "!".
/// </summary>
public static class TodayLayout
{
    public sealed record Card(string Key, bool Shown)
    {
        public string Name => Names.First(n => n.Key == Key).Name;
    }

    public static readonly IReadOnlyList<(string Key, string Name)> Names =
    [
        ("week", "This week"),
        ("totals", "Totals"),
        ("food", "Food today"),
        ("goals", "Goals"),
        ("sessions", "Recent sessions"),
        ("records", "Personal records"),
    ];

    public static IReadOnlyList<Card> Default => Names.Select(n => new Card(n.Key, true)).ToList();

    /// <summary>Reads the stored list; unknown or repeated keys are dropped and cards it lacks are added, shown, at the end.</summary>
    public static IReadOnlyList<Card> Parse(string? value)
    {
        var cards = new List<Card>();
        foreach (var raw in (value ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var hidden = raw.StartsWith('!');
            var key = hidden ? raw[1..].Trim() : raw;
            if (Names.Any(n => n.Key == key) && cards.All(c => c.Key != key)) cards.Add(new(key, !hidden));
        }
        cards.AddRange(Names.Where(n => cards.All(c => c.Key != n.Key)).Select(n => new Card(n.Key, true)));
        return cards;
    }

    public static string Format(IEnumerable<Card> cards) => string.Join(',', cards.Select(c => (c.Shown ? "" : "!") + c.Key));

    /// <summary>Moves a card up (−1) or down (+1); at either end nothing moves.</summary>
    public static IReadOnlyList<Card> Move(IReadOnlyList<Card> cards, string key, int by)
    {
        var list = cards.ToList();
        var i = list.FindIndex(c => c.Key == key);
        var j = i + by;
        if (i < 0 || j < 0 || j >= list.Count) return list;
        (list[i], list[j]) = (list[j], list[i]);
        return list;
    }

    public static IReadOnlyList<Card> Show(IReadOnlyList<Card> cards, string key, bool shown) =>
        cards.Select(c => c.Key == key ? c with { Shown = shown } : c).ToList();

    /// <summary>
    /// Splits cards, in order, between two columns: each goes to the column that is shorter so far (the left on a tie),
    /// so the screen reads in the chosen order. <paramref name="leftStart"/> is the height of what already heads the
    /// left column (the workout card). Heights are rough estimates in any one unit.
    /// </summary>
    public static (List<string> Left, List<string> Right) Columns(IEnumerable<(string Key, int Height)> cards, int leftStart)
    {
        var (left, right) = (new List<string>(), new List<string>());
        var (l, r) = (leftStart, 0);
        foreach (var (key, h) in cards)
        {
            if (l <= r) { left.Add(key); l += h; }
            else { right.Add(key); r += h; }
        }
        return (left, right);
    }
}
