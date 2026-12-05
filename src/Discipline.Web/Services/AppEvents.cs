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
}

public sealed record AppEvent(AppEventKind Kind, int? SessionId = null, object? Data = null);

/// <summary>
/// In-process broadcast so every open screen (laptop and phone) refreshes when
/// something changes, and so the HA bridge can react [INT-01, INT-02].
/// </summary>
public sealed class AppEvents
{
    public event Action<AppEvent>? Raised;

    public void Raise(AppEvent e)
    {
        var handlers = Raised;
        if (handlers is null) return;
        foreach (var h in handlers.GetInvocationList().Cast<Action<AppEvent>>())
        {
            try { h(e); }
            catch { /* a broken subscriber (e.g. disposed circuit) must not break the publisher */ }
        }
    }
}
