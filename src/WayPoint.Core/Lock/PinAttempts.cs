namespace WayPoint.Core.Lock;

/// <summary>
/// The wrong-PIN limit for phones and tablets: counted per client address, so a phone guessing never locks the PC out.
/// The 5th failure from one address starts a minute's wait, which doubles with each further failure up to an hour.
/// Twenty failures in all, with no success between, make every device wait five minutes. In memory only.
/// </summary>
public sealed class PinAttempts(TimeProvider clock)
{
    public const int FreeTries = 5;
    public const int FirstWait = 60;
    public const int Cap = 3600;
    public const int Backstop = 20;
    public const int BackstopWait = 300;
    private static readonly TimeSpan Forget = TimeSpan.FromHours(24);

    private sealed class Entry { public int Failures; public long WaitUntil; public long Last; }

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _from = [];
    private int _total;
    private long _backstopUntil;

    /// <summary>0 when free; otherwise rounded up.</summary>
    public int WaitSeconds(string from)
    {
        lock (_gate)
        {
            var now = clock.GetTimestamp();
            var wait = Remaining(_backstopUntil, now);
            if (_from.TryGetValue(from, out var entry)) wait = Math.Max(wait, Remaining(entry.WaitUntil, now));
            return wait;
        }
    }

    /// <summary>Counts a wrong PIN and returns the wait it starts.</summary>
    public int Failed(string from)
    {
        lock (_gate)
        {
            var now = clock.GetTimestamp();
            Prune(now);
            if (!_from.TryGetValue(from, out var entry)) _from[from] = entry = new Entry();
            entry.Failures++;
            entry.Last = now;
            var wait = entry.Failures < FreeTries ? 0 : Math.Min((long)FirstWait << Math.Min(entry.Failures - FreeTries, 20), Cap);
            entry.WaitUntil = wait == 0 ? 0 : now + wait * clock.TimestampFrequency;
            if (++_total >= Backstop) _backstopUntil = now + BackstopWait * clock.TimestampFrequency;
            return (int)wait;
        }
    }

    /// <summary>Frees that address. The backstop is freed by <see cref="ResetAll"/>.</summary>
    public void Succeeded(string from)
    {
        lock (_gate) _from.Remove(from);
    }

    public void ResetAll()
    {
        lock (_gate)
        {
            _from.Clear();
            _total = 0;
            _backstopUntil = 0;
        }
    }

    private int Remaining(long until, long now) =>
        until <= now ? 0 : (int)Math.Ceiling(clock.GetElapsedTime(now, until).TotalSeconds);

    // Callers hold _gate.
    private void Prune(long now)
    {
        foreach (var gone in _from.Where(e => clock.GetElapsedTime(e.Value.Last, now) > Forget).Select(e => e.Key).ToList())
            _from.Remove(gone);
    }
}
