using Fleet.Presentation;

namespace Fleet.Tests.Helpers;

public sealed class FakeClock(Instant start) : IClock
{
    public Instant Now { get; private set; } = start;

    public void Advance(TimeSpan span) => Now += span;

    public void Set(Instant value) => Now = value;
}
