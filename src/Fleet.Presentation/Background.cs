using Serilog;

namespace Fleet.Presentation;

// A tick of a timer runs here, so that an exception ends in the log and never reaches the application.
public static class Background
{
    public static async Task Run(string job, Func<Task> work, ILogger? log = null)
    {
        ArgumentNullException.ThrowIfNull(work);
        try
        {
            await work();
        }
        catch (Exception e) when (e is not (OutOfMemoryException or AccessViolationException))
        {
            // Only the type is written: a message may carry user data or connection details.
            (log ?? Log.Logger).Error("background.failed {Job} {ExceptionType}", job, e.GetType().Name);
        }
    }
}
