using System.Reflection;

namespace Discipline.Web;

public static class AppInfo
{
    /// <summary>Informational version without the source-revision suffix; set from config.yaml at image build.</summary>
    public static string Version { get; } =
        (typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev")
        .Split('+')[0];
}
