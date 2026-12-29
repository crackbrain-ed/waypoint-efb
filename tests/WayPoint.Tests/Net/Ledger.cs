namespace WayPoint.Tests.Net;

/// <summary>Never: a press on a control that nothing of wayPoint's may press. Read: a look at a page, once for each page and once more when it can be read no more or again.</summary>
internal enum Act { Open, Go, Read, Front, Close, Browser, Ask, Press, Never, Start, Stop, Notify, Card, Update }

/// <param name="Who">The core's name, or <see cref="Ledger.Pilot"/>.</param>
/// <param name="On">The part of the state table that was touched.</param>
/// <param name="What">The control, the program or the address.</param>
internal sealed record Entry(DateTimeOffset At, string Who, string? Flight, Act Act, string On, string What)
{
    /// <summary>The core whose page the pilot pressed on.</summary>
    public string? Pressed { get; init; }
    public override string ToString() => $"{At:HH:mm:ss} {Who} {Act} {On}: {What}{(Flight is null ? "" : $" ({Flight})")}";
}

/// <summary>Everything that was done to the world, in one order over all its stand-ins and over every core that ran on it.</summary>
internal sealed class Ledger(TimeProvider clock)
{
    public const string Pilot = "pilot";
    /// <summary>What a look at a page found.</summary>
    public const string Page = "page", NoPage = "no page";

    private readonly object _gate = new();
    private readonly List<Entry> _all = [];

    /// <summary>The flight an act belongs to, by who does it.</summary>
    public Func<string, string?> Flight { get; set; } = _ => null;
    /// <summary>Told before the stand-in answers, so what the core had written down by then can be looked at.</summary>
    public Action<Entry> Heard { get; set; } = _ => { };

    public IReadOnlyList<Entry> All { get { lock (_gate) return [.. InOrder(_all, e => e.Act is Act.Start or Act.Stop ? (e.At, e.Who) : null, e => e.What)]; } }

    /// <summary>A core starts and closes its programs all at once, each on its own. The PC decides which one is first, so they stand by their names.</summary>
    /// <param name="together">The same for those that were at once; null for one that has its place.</param>
    public static IEnumerable<T> InOrder<T>(IEnumerable<T> all, Func<T, object?> together, Func<T, string> name)
    {
        List<T> now = [];
        object? of = null;
        foreach (var one in all)
        {
            var mine = together(one);
            if (now.Count > 0 && !(mine is not null && mine.Equals(of)))
            {
                foreach (var e in now.OrderBy(name, StringComparer.Ordinal)) yield return e;
                now.Clear();
            }
            of = mine;
            now.Add(one);
        }
        foreach (var e in now.OrderBy(name, StringComparer.Ordinal)) yield return e;
    }

    public void Add(string who, Act act, string on, string what, string? pressed = null)
    {
        var entry = new Entry(clock.GetUtcNow(), who, Flight(who), act, on, what) { Pressed = pressed };
        lock (_gate) _all.Add(entry);
        Heard(entry);
    }
}
