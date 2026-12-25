namespace Discipline.Core;

/// <summary>The ratings of how an exercise felt [LOG-10], and what each does to progression by default [PROG-10].</summary>
public static class Feels
{
    public static readonly IReadOnlyList<Feel> All = Enum.GetValues<Feel>();

    public static string Label(Feel f) => f switch
    {
        Feel.BadForm => "Bad form",
        _ => f.ToString(),
    };

    public static string Detail(Feel f) => f switch
    {
        Feel.Easy => "Lots left in the tank",
        Feel.Great => "Strong and smooth",
        Feel.Good => "Solid",
        Feel.Okay => "About average",
        Feel.Grind => "Barely got the last reps",
        Feel.Off => "Weak or tired today",
        Feel.BadForm => "Form broke down",
        Feel.Pain => "Pain or discomfort",
        _ => "",
    };

    /// <summary>Off holds; bad form and pain count as misses; the rest progress.</summary>
    public static FeelEffect DefaultEffect(Feel f) => f switch
    {
        Feel.Off => FeelEffect.Hold,
        Feel.BadForm or Feel.Pain => FeelEffect.Miss,
        _ => FeelEffect.Progress,
    };

    /// <summary>The ratings that call for care, shown apart from the rest.</summary>
    public static bool IsWarning(Feel f) => f is Feel.Off or Feel.BadForm or Feel.Pain;

    public static string EffectLabel(FeelEffect e) => e switch
    {
        FeelEffect.Hold => "Hold",
        FeelEffect.Miss => "Count as a miss",
        _ => "Progress",
    };
}
