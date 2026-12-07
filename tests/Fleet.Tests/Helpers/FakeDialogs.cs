using Fleet.Presentation;

namespace Fleet.Tests.Helpers;

public sealed class FakeDialogs : IDialogs
{
    public bool Answer { get; set; } = true;

    public List<string> Asked { get; } = new();

    public Task<bool> Confirm(string title, string message, string confirmText)
    {
        Asked.Add(message);
        return Task.FromResult(Answer);
    }
}
