namespace WayPoint.Tests.Net;

/// <summary>Never: a press on a control that nothing of wayPoint's may press.</summary>
internal enum Act { Open, Go, Front, Close, Browser, Ask, Press, Never, Start, Stop, Notify, Card, Update }

/// <param name="Who">The core's name, or <see cref="Ledger.Pilot"/>.</param>
/// <param name="On">The part of the state table that was touched.</param>
/// <param name="What">The control, the program or the address.</param>
internal sealed record Entry(DateTimeOffset At, string Who, string? Flight, Act Act, string On, string What)
{
    public override string ToString() => $"{At:HH:mm:ss} {Who} {Act} {On}: {What}{(Flight is null ? "" : $" ({Flight})")}";
}

/// <summary>Everything that was done to the world, in one order over all its stand-ins and over every core that ran on it.</summary>
internal sealed class Ledger(TimeProvider clock)
{
    public const string Pilot = "pilot";

    private readonly object _gate = new();
    private readonly List<Entry> _all = [];

    /// <summary>The flight an act belongs to, by who does it.</summary>
    public Func<string, string?> Flight { get; set; } = _ => null;
    /// <summary>Told before the stand-in answers, so what the core had written down by then can be looked at.</summary>
    public Action<Entry> Heard { get; set; } = _ => { };

    public IReadOnlyList<Entry> All { get { lock (_gate) return [.. _all]; } }

    public void Add(string who, Act act, string on, string what)
    {
        var entry = new Entry(clock.GetUtcNow(), who, Flight(who), act, on, what);
        lock (_gate) _all.Add(entry);
        Heard(entry);
    }
}
