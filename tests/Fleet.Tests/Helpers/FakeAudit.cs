using Fleet.Presentation;

namespace Fleet.Tests.Helpers;

public sealed class FakeAudit : IAuditLog
{
    public List<(string Event, long? UserId)> Events { get; } = new();

    public void Record(string eventName, long? userId) => Events.Add((eventName, userId));
}
