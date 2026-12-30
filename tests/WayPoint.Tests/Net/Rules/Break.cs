using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Lock;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.Tests.Net;

/// <param name="Rule">With its part, "3b".</param>
/// <param name="At">The fixed word of the place: what was pressed, an ask, a program.</param>
internal sealed record Break(string Rule, int Step, string At, string Says)
{
    public override string ToString() => $"BROKEN {Rule} at step {Step}, {At}: {Says}";
}

/// <summary>What the pilot's presses in wayPoint are called in the ledger. The rules know no others.</summary>
internal static class Words
{
    public const string On = "waypoint";
    public const string Dispatch = "Dispatch", FlyAgain = "Fly it again", StopDispatch = "Stop Dispatch", EndFlight = "End this flight", Resume = "Resume";
    public const string NotThere = "It is not there", BookForMe = "Book it for me", FileAgain = "File it again", MakeAgain = "Make it again";
    public const string SendAsItIs = "Send it as it is", NoReport = "No report";
    public const string Disconnect = "Disconnect now", CloseNow = "Close now", FlyOn = "Fly on from here", StartNow = "Start it now", OpenTracker = "Open the tracker";
    public const string KeepOpen = "Keep them open", StopDisconnect = "Stop the disconnect", StayOff = "Stay off", NotThisTime = "Not this time", TakeOver = "Take over here";
    public const string Reset = "Reset", Restore = "Restore";
    public const string Done = "Done", DoneIt = "I've done it", MadeIt = "I've made it", UsePlan = "Use this plan", OpenPlan = "Open the planner", OpenFiling = "Open the filing";
    public const string StartRest = "Start the rest", StartAnyway = "Start anyway", SignIn = "Sign in", SentIt = "It's sent";

    public const string FlyBooking = "Fly this booking", ItsPlan = "Yes, fly it", NotItsPlan = "No, it is not", AnotherFlight = "Another flight", OpenBookings = "Open bookings", LookAgain = "Look again", GoOn = "Go on", InFront = "wayPoint in front again";

    public static FrozenSet<string> All { get; } = typeof(Words).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToFrozenSet();
}

/// <summary>How things stood when a step was over, as one core tells and keeps them.</summary>
/// <param name="Run">Counts the starts of the core.</param>
internal sealed record Moment(int Step, DateTimeOffset At, string Core = "core", int Run = 1)
{
    public Snapshot? State { get; init; }
    /// <summary>Null: the store was not read in this step. In the last one it always is.</summary>
    public Kept? Kept { get; init; }
    /// <summary>The store takes nothing now.</summary>
    public bool StoreFails { get; init; }
    /// <summary>The places a look could not read: "page airline", "call network".</summary>
    public IReadOnlySet<string> Unread { get; init; } = FrozenSet<string>.Empty;
    /// <summary>What a page that asks for the state itself is given, as it is sent.</summary>
    public string? Page { get; init; }
    private IReadOnlyList<string>? _other;
    /// <summary>The fields of the state that such a page is told otherwise.</summary>
    public IReadOnlyList<string> Other { get => _other ??= Page is null || State is null ? [] : Differs(JsonNode.Parse(Page), JsonSerializer.SerializeToNode(State, Snapshot.Json)); init => _other = value; }

    private static IReadOnlyList<string> Differs(JsonNode? a, JsonNode? b)
    {
        static IEnumerable<string> Fields(JsonNode? node) => node is JsonObject all ? all.Select(f => f.Key) : [];
        if (JsonNode.DeepEquals(a, b)) return [];
        return a is JsonObject && b is JsonObject ? [.. Fields(a).Union(Fields(b)).Where(f => !JsonNode.DeepEquals(a[f], b[f]) || Fields(a).Contains(f) != Fields(b).Contains(f)).Order(StringComparer.Ordinal)] : ["all of it"];
    }

    /// <summary>How many asks the locked page says that there are.</summary>
    public int? Lock { get; init; }
    /// <summary>No core ran, or its store alone is looked at: only then is it no fault that no state is there.</summary>
    public bool Down { get; init; }
    /// <summary>Whom the client is really connected as: a callsign, or null.</summary>
    public string? Connected { get; init; }
    /// <summary>Whom the network's feed tells of now, which comes later.</summary>
    public string? Online { get; init; }
    /// <summary>The moment the network's feed tells of; null while it can't be read.</summary>
    public DateTimeOffset? Feed { get; init; }

    public static Moment Of(World world, int step, string core, int run, Snapshot? state, string? page, Kept? kept, bool down = false) => new(step, world.Now, core, run)
    {
        State = state, Page = page, Lock = state is null ? null : OpenAsks.Count(state), Kept = kept, Down = down, StoreFails = world.Is("store", "fails"), Unread = UnreadIn(world).ToHashSet(),
        Connected = world.Client.Connected, Online = world.Client.Online(world.Network.Stamp)?.Callsign, Feed = world.Is("internet", "off") || world.Is("network", "down", "limited") ? null : world.Network.Stamp,
    };

    private static IEnumerable<string> UnreadIn(World world)
    {
        var off = world.Is("internet", "off");
        foreach (var site in new[] { "airline", "planner", "network" })
        {
            if (off || !world.Is(site, "in", "stale", "other")) yield return $"page {site}";
            // Who is signed in to a site's pages says nothing of the service beside them.
            if (off || world.Is(site, "down", "limited", "stale")) yield return $"call {site}";
        }
        if (world.Is("pegasus", "cantRead", "unknown", "notSignedIn", "notice")) yield return "window pegasus";
    }
}

/// <param name="Stages">Every stage the flight really had, and no other.</param>
/// <param name="Parked">The airport it really parked at.</param>
internal sealed record PathTruth(IReadOnlyList<string> Stages, string Parked)
{
    /// <param name="fixture">"returned-flight", of "returned-flight.head.json".</param>
    public static PathTruth Read(string fixture)
    {
        using var head = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", fixture + ".head.json")));
        var truth = head.RootElement.GetProperty("truth");
        return new([.. truth.GetProperty("stages").EnumerateArray().Select(s => s.GetString()!)], truth.GetProperty("parked").GetProperty("airport").GetString()!);
    }
}

/// <summary>One evening as it was seen from outside. The PC's clock was not set back in it: its times tell the order.</summary>
/// <param name="Moments">One for each step and core, in their order.</param>
internal sealed class Evening(Truth truth, IReadOnlyList<Entry> ledger, IReadOnlyList<Moment> moments)
{
    private readonly Dictionary<Entry, int> _place = new(ledger.Select((e, i) => KeyValuePair.Create(e, i)), ReferenceEqualityComparer.Instance);

    public Truth Truth => truth;
    public IReadOnlyList<Entry> Ledger => ledger;
    public IReadOnlyList<Moment> Moments => moments;
    /// <summary>The presses that no store had written down when they were made.</summary>
    public IReadOnlyList<Entry> Unwritten { get; init; } = [];
    /// <summary>What a person read from the record of each path, and from when on it was flown; null for one without a head file.</summary>
    public IReadOnlyList<(DateTimeOffset From, PathTruth? Head)> Paths { get; init; } = [];
    public PathTruth? Head(DateTimeOffset at) => Paths.LastOrDefault(p => p.From <= at).Head;

    public IEnumerable<Entry> Cores => ledger.Where(e => e.Who != Net.Ledger.Pilot);
    public IEnumerable<Entry> Before(Entry e) => ledger.Take(_place[e]);
    public IEnumerable<Entry> Between(Entry? a, Entry b) => a is null ? Before(b) : ledger.Skip(_place[a] + 1).Take(_place[b] - _place[a] - 1);

    /// <summary>The newest reading of the sim at a moment.</summary>
    public WayPoint.Core.Sim.SimSampled? Reading(DateTimeOffset at)
    {
        var (from, to) = (0, truth.Readings.Count);
        while (from < to)
        {
            var middle = (from + to) / 2;
            if (truth.Readings[middle].At <= at) from = middle + 1; else to = middle;
        }
        return from > 0 ? truth.Readings[from - 1] : null;
    }

    public int Step(DateTimeOffset at) => moments.FirstOrDefault(m => m.At >= at)?.Step ?? moments.LastOrDefault()?.Step ?? 0;
    public Break Broken(Entry e, string rule, string says) => new(rule, Step(e.At), e.Act is Act.Start or Act.Stop ? e.What : $"{e.On} {e.What}", says);

    public static bool Says(Entry e, params string[] words) => e is { Who: Net.Ledger.Pilot, Act: Act.Press, On: Words.On } && words.Contains(e.What);

    /// <summary>The press that began the flight an act belongs to; null where the pilot dispatched nothing. A later Dispatch began another one.</summary>
    public Entry? Dispatched(Entry e)
    {
        if (FlightOf(e) is not { } flight) return Before(e).LastOrDefault(Begins);
        var act = ledger.FirstOrDefault(a => a.Flight == flight && !Begins(a));
        // One that was only seen in the sim began with the Dispatch that took it.
        var told = moments.FirstOrDefault(m => m.State?.Flight is { Start: not null } its && its.Id == flight);
        var first = act is not null && !(told?.At < act.At) ? Before(act).LastOrDefault(Begins) : ledger.LastOrDefault(w => w.At <= told?.At && Begins(w));
        return Before(e).LastOrDefault(w => Says(w, Words.FlyAgain) && w.Flight == flight) ?? first;
    }

    /// <summary>Whether a word of the pilot's speaks of the flight of an act.</summary>
    public bool Meant(Entry word, Entry e) => word.Flight is null || word.Flight == FlightOf(e);

    /// <summary>When the pilot dispatched the next flight; null where none followed.</summary>
    public DateTimeOffset? Next(Entry e)
    {
        if (Dispatched(e) is not { } begun) return null;
        // "Fly this booking" answers the question of the Dispatch before it, unless that one was stopped.
        var asks = Says(begun, Words.Dispatch);
        foreach (var w in ledger.Skip(_place[begun] + 1))
        {
            if (Says(w, Words.StopDispatch, Words.EndFlight)) asks = false;
            else if (Begins(w) && !(asks && Says(w, Words.FlyBooking, Words.ItsPlan))) return w.At;
        }
        return null;
    }

    /// <summary>The press that began what was under way at a moment.</summary>
    public Entry? Dispatched(DateTimeOffset at) => ledger.LastOrDefault(e => e.At <= at && Begins(e));
    private static bool Begins(Entry e) => Says(e, Words.Dispatch, Words.FlyAgain, Words.FlyBooking, Words.ItsPlan);

    /// <summary>What a core told last before one of its acts.</summary>
    public Moment? Told(Entry e) => moments.LastOrDefault(m => m.Core == e.Who && m.At < e.At);
    public Moment? During(DateTimeOffset at, string core) => moments.FirstOrDefault(m => m.Core == core && m.At >= at) ?? moments.LastOrDefault(m => m.Core == core);

    public string? FlightOf(Entry e) => e.Flight ?? moments.LastOrDefault(m => m.Core == e.Who && m.At <= e.At && m.State?.Flight is not null)?.State!.Flight!.Id;
    public StoredFlight? Stored(string? id) => moments.LastOrDefault(m => m.Kept?.Of(id) is not null)?.Kept!.Of(id)!.Flight;

    /// <summary>The booking the tracker was to record for the flight of an act, whatever became of it.</summary>
    public string? BookingOf(Entry e) => truth.Trackings.LastOrDefault(t => t.At <= e.At && !(t.At > Next(e)))?.Booking;

    /// <summary>The recording the tracker had under way.</summary>
    /// <param name="until">Another flight's begin from then on.</param>
    public Tracking? Tracked(DateTimeOffset at, DateTimeOffset? until = null) => truth.Trackings.LastOrDefault(t => t.At < at && !(t.At > until) && !(t.CancelledAt < at) && !truth.Reports.Any(r => r.Booking == t.Booking && r.At >= t.At && r.At < at));
    public bool OpenAt(Booking b, DateTimeOffset at) => b.At < at && !(b.GoneAt < at);

    /// <param name="over">Its last step was played: what still waits then has no end.</param>
    public Break[] Breaks(bool over)
    {
        if (ledger.FirstOrDefault(e => e is { Who: Net.Ledger.Pilot, Act: Act.Press, On: Words.On } && !Words.All.Contains(e.What)) is { } unknown)
            throw new InvalidOperationException($"No rule knows the pilot's press \"{unknown.What}\".");
        if (Falls(moments.Select(m => m.At)) || Falls(ledger.Select(e => e.At)) || Falls(truth.Readings.Select(r => r.At)))
            throw new InvalidOperationException("The clock was set back, so the times no longer tell what came first.");
        return [.. Rule1.Breaks(this), .. Rule2.Breaks(this), .. Rule3.Breaks(this), .. Rule4.Breaks(this), .. Rule5.Breaks(this, over), .. Rule6.Breaks(this),
            .. Rule7.Breaks(this), .. Rule8.Breaks(this), .. Rule9.Breaks(this), .. Rule10.Breaks(this), .. Rule11.Breaks(this)];
    }

    /// <summary>Every moment that told a state, with the one its core told before.</summary>
    public IEnumerable<(Moment? Before, Moment Now)> Told()
    {
        foreach (var core in moments.GroupBy(m => m.Core))
        {
            Moment? before = null;
            foreach (var m in core.Where(m => m.State is not null))
            {
                yield return (before, m);
                before = m;
            }
        }
    }

    private static bool Falls(IEnumerable<DateTimeOffset> times)
    {
        var all = times.ToList();
        return all.Zip(all.Skip(1)).Any(p => p.First > p.Second);
    }
}
