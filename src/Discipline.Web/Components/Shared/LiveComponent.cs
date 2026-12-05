using Discipline.Web.Services;
using Microsoft.AspNetCore.Components;

namespace Discipline.Web.Components.Shared;

/// <summary>
/// Base for pages that refresh when data changes anywhere (laptop and phone stay in sync).
/// Override <see cref="OnAppEventAsync"/>; it runs on the renderer's sync context.
/// </summary>
public abstract class LiveComponent : ComponentBase, IDisposable
{
    [Inject] protected AppEvents Events { get; set; } = null!;
    [Inject] private ILoggerFactory Logs { get; set; } = null!;

    protected override void OnInitialized() => Events.Raised += Handle;

    private void Handle(AppEvent e) => _ = InvokeAsync(async () =>
    {
        try
        {
            await OnAppEventAsync(e);
            StateHasChanged();
        }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            Logs.CreateLogger(GetType()).LogWarning(ex, "{Screen} failed to refresh after {Kind}", GetType().Name, e.Kind);
        }
    });

    protected virtual Task OnAppEventAsync(AppEvent e) => Task.CompletedTask;

    public virtual void Dispose()
    {
        Events.Raised -= Handle;
        GC.SuppressFinalize(this);
    }
}
