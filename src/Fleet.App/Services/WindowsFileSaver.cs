using Fleet.Presentation;
using Microsoft.Win32;

namespace Fleet.App.Services;

public sealed class WindowsFileSaver : IFileSaver
{
    public async Task<FileSaveResult> Save(string suggestedName, string filter, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var dialog = new SaveFileDialog { FileName = suggestedName, Filter = filter, OverwritePrompt = true };
        if (dialog.ShowDialog() != true)
        {
            return FileSaveResult.Cancelled;
        }

        try
        {
            await File.WriteAllBytesAsync(dialog.FileName, content);
            return FileSaveResult.Saved;
        }
        catch (IOException)
        {
            return FileSaveResult.Failed;
        }
        catch (UnauthorizedAccessException)
        {
            return FileSaveResult.Failed;
        }
    }
}
