namespace Discipline.Web.Services;

public enum AppEventKind
{
    SettingsChanged,
    ProgramsChanged,
    WorkoutStarted,
    SetLogged,
    SessionChanged,
    RestChanged,
    WorkoutFinished,
    WorkoutDiscarded,
    PersonalRecord,
    GoalsChanged,
    BodyWeightChanged,
    FoodChanged,
}

public sealed record AppEvent(AppEventKind Kind, int? SessionId = null, object? Data = null);

/// <summary>
/// In-process broadcast so every open screen (laptop and phone) refreshes when
/// something changes, and so the HA bridge can react [INT-01, INT-02].
/// </summary>
public sealed class AppEvents(ILogger<AppEvents> log)
{
    public event Action<AppEvent>? Raised;

    public void Raise(AppEvent e)
    {
        // Each change is a line in the app log, so a tap that reached the app is visible there [NF-02].
        if (e.Kind != AppEventKind.SetLogged)
            log.LogInformation("Change: {Kind}{Session}", e.Kind, e.SessionId is { } id ? $" (session {id})" : "");
        var handlers = Raised;
        if (handlers is null) return;
        foreach (var h in handlers.GetInvocationList().Cast<Action<AppEvent>>())
        {
            // A broken subscriber (e.g. a disposed circuit) must not break the publisher.
            try { h(e); }
            catch (Exception ex) { log.LogWarning(ex, "A screen failed to handle {Kind}", e.Kind); }
        }
    }
}
