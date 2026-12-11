namespace Fleet.Core;

// Five failures for one login within 15 minutes block that login for 15 minutes.
// The state lives in the process and the time is passed in, so tests control the clock.
public sealed class LoginThrottle
{
    public const int MaxFailures = 5;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    public static readonly TimeSpan BlockDuration = TimeSpan.FromMinutes(15);

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public bool IsBlocked(string loginKey, Instant now)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(loginKey, out var entry) || entry.BlockedUntil is not { } until)
            {
                return false;
            }

            if (now < until)
            {
                return true;
            }

            _entries.Remove(loginKey);
            return false;
        }
    }

    public void RecordFailure(string loginKey, Instant now)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(loginKey, out var entry))
            {
                entry = new Entry();
                _entries[loginKey] = entry;
            }

            if (entry.BlockedUntil is { } until)
            {
                if (now < until)
                {
                    return;
                }

                entry.BlockedUntil = null;
                entry.Failures.Clear();
            }

            entry.Failures.RemoveAll(at => now - at >= Window);
            entry.Failures.Add(now);
            if (entry.Failures.Count >= MaxFailures)
            {
                entry.BlockedUntil = now + BlockDuration;
            }
        }
    }

    public void RecordSuccess(string loginKey)
    {
        lock (_gate)
        {
            _entries.Remove(loginKey);
        }
    }

    private sealed class Entry
    {
        public List<Instant> Failures { get; } = new();

        public Instant? BlockedUntil { get; set; }
    }
}
