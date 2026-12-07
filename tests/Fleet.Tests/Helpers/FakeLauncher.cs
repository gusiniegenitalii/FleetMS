using Fleet.Presentation;

namespace Fleet.Tests.Helpers;

public sealed class FakeLauncher : ILauncher
{
    public List<string> Opened { get; } = new();

    public void Open(string url) => Opened.Add(url);
}
