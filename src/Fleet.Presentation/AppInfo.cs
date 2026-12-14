using System.Reflection;

namespace Fleet.Presentation;

public static class AppInfo
{
    // The product version from the assembly, without the build metadata that follows a '+'.
    public static string Version { get; } = Read();

    private static string Read()
    {
        var text = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(AppInfo).Assembly.GetName().Version?.ToString();
        var version = text?.Split('+')[0];
        return string.IsNullOrWhiteSpace(version) ? "0.0.0" : version;
    }
}
