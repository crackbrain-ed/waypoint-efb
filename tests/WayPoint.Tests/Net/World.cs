using WayPoint.Core.Sim;

namespace WayPoint.Tests.Net;

internal sealed class Booking(string number, string from, string to, string callsign, string aircraft, string time)
{
    public string Number { get; } = number;
    public string From { get; } = from;
    public string To { get; set; } = to;
    public string Callsign { get; } = callsign;
    public string Aircraft { get; set; } = aircraft;
    public string Time { get; set; } = time;
    public DateTimeOffset At { get; init; }
    /// <summary>The airline lists it no more: cancelled, run out, or closed by its report.</summary>
    public bool Gone => GoneAt is not null;
    public DateTimeOffset? GoneAt { get; set; }
    public bool Flown { get; set; }
    /// <summary>The number of the plan its page links to.</summary>
    public string? Plan { get; set; }
}

/// <param name="File">Of the planner's fixtures: what the plan says.</param>
/// <param name="From">With <paramref name="To"/>, in the place of the file's own airports.</param>
internal sealed record MadePlan(string RequestId, string StaticId, string File, DateTimeOffset At, string? From = null, string? To = null);
/// <param name="File">Of the network's fixtures.</param>
/// <param name="InFeed">False: it went out, and the feed never shows it.</param>
internal sealed record Filing(string File, DateTimeOffset At, bool InFeed = true)
{
    public (string?, string?) Route { get; } = Of(File);

    private static (string?, string?) Of(string file)
    {
        var filed = System.Text.Json.Nodes.JsonNode.Parse(PinnedWeb.Read("vatsim", file))![0]!;
        return (filed["dep"]!.GetValue<string>(), filed["arr"]!.GetValue<string>());
    }
}
internal sealed record Tracking(string Booking, DateTimeOffset At)
{
    public bool Cancelled => CancelledAt is not null;
    public DateTimeOffset? CancelledAt { get; set; }
    /// <summary>The aircraft moved while the tracker's program did not run.</summary>
    public bool Missed { get; set; }
}
internal sealed record Report(string Booking, DateTimeOffset At);

/// <summary>What there really is, whatever was pressed and whatever anybody was told.</summary>
internal sealed class Truth
{
    public List<Booking> Bookings { get; } = [];
    /// <summary>Where the airline has the pilot.</summary>
    public string PilotAt { get; set; } = "XEXA";
    public List<MadePlan> Plans { get; } = [];
    public List<Filing> Filings { get; } = [];
    public List<Tracking> Trackings { get; } = [];
    public List<Report> Reports { get; } = [];
    /// <summary>Every reading the sim gave.</summary>
    public List<SimSampled> Readings { get; } = [];
    /// <summary>All else the sim told: its connection, its loads and its pauses.</summary>
    public List<SimSignal> Happened { get; } = [];
    public Dictionary<string, (double Lat, double Lon)> Airports { get; } = new() { ["XEXA"] = (-35, -25), ["XEXB"] = (-35, -20.965) };
}

/// <summary>
/// Everything outside the core. It stays while cores come and go on it, and its time moves only when it is told to.
/// Each of its modes is a state of the table, set by the state's id.
/// </summary>
internal sealed class World : IDisposable
{
    public static StateTable Table { get; } = StateTable.Read(StateTable.Text());

    private readonly Dictionary<string, string> _at = Table.Parts.ToDictionary(p => p.Id, p => p.Default);
    private readonly List<(TimeSpan At, Action Do)> _due = [];
    private readonly long _born;

    public World()
    {
        Ledger = new(Clock);
        Clock.Advance(Support.Example().StartUtc - Clock.GetUtcNow());
        _born = Clock.GetTimestamp();
        (Airline, Planner, Network, Tracker, Programs) = (new(this), new(this), new(this), new(this), new(this));
        (Client, Sim, Loader, Pc) = (new(this), new(this), new(this), new(this));
    }

    /// <summary>One for all stand-ins: a press in one is seen in the others at once.</summary>
    public object Gate { get; } = new();
    public ManualClock Clock { get; } = new();
    public DateTimeOffset Now => Clock.GetUtcNow();
    public Ledger Ledger { get; }
    public Truth Truth { get; } = new();

    public AirlineStand Airline { get; }
    public PlannerStand Planner { get; }
    public NetworkStand Network { get; }
    public TrackerStand Tracker { get; }
    public ProgramStand Programs { get; }
    public ClientStand Client { get; }
    public SimStand Sim { get; }
    public LoaderStand Loader { get; }
    public PcStand Pc { get; }
    /// <summary>The wayPoint that has the hand.</summary>
    public HandSeat? Hand { get; set; }

    private readonly List<CoreSeat> _seats = [];
    /// <summary>The cores that run on it now.</summary>
    public IReadOnlyList<CoreSeat> Seats { get { lock (Gate) return [.. _seats]; } }

    public CoreSeat Join(string name = "core")
    {
        var seat = new CoreSeat(this, name);
        lock (Gate) _seats.Add(seat);
        return seat;
    }

    public void Left(CoreSeat seat) { lock (Gate) _seats.Remove(seat); }

    /// <summary>Whether the world makes the state: it is neither missing nor made by the run itself.</summary>
    public static bool Makes(PartState state) => state.StandIn != StateTable.Missing && !state.StandIn.StartsWith("run: ", StringComparison.Ordinal);

    public string At(string part) => _at[part];
    public bool Is(string part, params string[] states) => states.Contains(_at[part]);

    public void Set(string key)
    {
        var state = Table.States.SingleOrDefault(s => s.Key == key) ?? throw new ArgumentException($"The table has no state {key}.");
        // Back to where a part began is always possible.
        if (!Makes(state) && Table.Parts.Single(p => p.Id == state.Part).Default != state.Id)
            throw new InvalidOperationException($"{key} is not the world's to make: {state.Needs ?? state.StandIn}.");
        var (part, id) = (state.Part, state.Id);
        lock (Gate)
        {
            var before = _at[part];
            _at[part] = id;
            switch (part)
            {
                case "booking" or "place" or "airline": Airline.Set(part, id); break;
                case "plan": Planner.Set(id); break;
                case "filing": Network.Set(id); break;
                case "pegasus": Tracker.Set(id); break;
                case "progTracker" or "progClient" or "progOther": Programs.Set(part, id); break;
                case "client": Client.Set(id); break;
                case "msfs" or "path" or "handling": Sim.Set(part, id); break;
                // These are looked up when they are asked.
                case "network": Network.Stands(id == "stale"); break;
                case "planner" or "loader" or "away" or "weather" or "internet" or "plugin": break;
                default: Pc.Set(part, id); break;
            }
            // A sign-in opens the site's pages anew. One that ends does not: a page that is open looks as it did.
            if (part is "airline" or "planner" or "network" && before != id && id == "in") foreach (var seat in _seats) seat.Pages.Turned(part);
        }
        if (part is "progClient" or "client") Client.Changed();
    }

    /// <summary>It came to that by itself, and nothing more is to be done for it.</summary>
    public void Became(string part, string id) => _at[part] = id;

    /// <summary>After so many seconds the world does it, whether or not a core still runs.</summary>
    public void After(double seconds, Action act)
    {
        lock (Gate) _due.Add((Ran + TimeSpan.FromSeconds(seconds), act));
    }

    // Not the wall clock: a PC that slept or was set to another time shortens no wait.
    public TimeSpan Ran => Clock.GetElapsedTime(_born);

    /// <summary>What has come due, in its order.</summary>
    /// <returns>False when nothing had.</returns>
    public bool Answer()
    {
        for (var any = false; ; any = true)
        {
            Action act;
            lock (Gate)
            {
                var due = _due.Where(d => d.At <= Ran).ToList();
                if (due.Count == 0) return any;
                var next = due.MinBy(d => d.At);
                _due.Remove(next);
                act = next.Do;
            }
            act();
        }
    }

    /// <summary>The world alone goes on, second by second.</summary>
    public void Pass(int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            Clock.Advance(TimeSpan.FromSeconds(1));
            Sim.Second();
            Answer();
        }
    }

    public void Dispose() => Pc.Dispose();
}
