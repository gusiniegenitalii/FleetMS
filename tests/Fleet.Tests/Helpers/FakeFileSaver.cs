using Fleet.Presentation;

namespace Fleet.Tests.Helpers;

public sealed class FakeFileSaver : IFileSaver
{
    public FileSaveResult Answer { get; set; } = FileSaveResult.Saved;

    public List<(string Name, string Filter, byte[] Content)> Saved { get; } = new();

    public Task<FileSaveResult> Save(string suggestedName, string filter, byte[] content)
    {
        if (Answer == FileSaveResult.Saved)
        {
            Saved.Add((suggestedName, filter, content));
        }

        return Task.FromResult(Answer);
    }
}
