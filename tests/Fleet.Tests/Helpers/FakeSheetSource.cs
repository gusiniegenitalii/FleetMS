using Fleet.Core;
using Fleet.Sheets;

namespace Fleet.Tests.Helpers;

// A source with the cells set by the test. Failure makes the next reads throw; Gate holds a read until the test lets it go.
public sealed class FakeSheetSource : ISheetSource
{
    public IReadOnlyList<IReadOnlyList<object?>> Values { get; set; } = Array.Empty<IReadOnlyList<object?>>();

    public ErrorCode? Failure { get; set; }

    public Func<Task>? Gate { get; set; }

    public int Reads { get; private set; }

    public async Task<IReadOnlyList<IReadOnlyList<object?>>> ReadAll(SheetSettings sheet, CancellationToken cancellation)
    {
        Reads++;
        if (Gate is not null)
        {
            await Gate();
        }

        if (Failure is { } code)
        {
            throw new SheetException(code);
        }

        return Values;
    }
}
