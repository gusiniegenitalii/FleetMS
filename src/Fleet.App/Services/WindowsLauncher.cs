using System.Diagnostics;
using Fleet.Presentation;

namespace Fleet.App.Services;

public sealed class WindowsLauncher : ILauncher
{
    public void Open(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
