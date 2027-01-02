using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Closing;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Core.Tracking;
using WayPoint.Plugins;
using WayPoint.Tests.Plugins;

namespace WayPoint.Tests.Net;

/// <summary>An evening made by hand, second by second, for the rules alone.</summary>
internal sealed class Tale
{
    private const string Number = "900001";
    private readonly List<Entry> _ledger = [];
    private readonly List<Moment> _moments = [];
    private int _t;
    private bool _closes;

    public Truth Truth { get; } = new() { Airports = { ["XEXB"] = (-35, -24.7) } };
    public string? Flight { get; set; } = "flight-1";
    public DateTimeOffset Now => Support.At(_t);
    public List<Entry> Unwritten { get; } = [];
    public FlightView? Shown { get; set; }
    public ClosingView? Closing { get; set; }
    public Kept? Kept { get; set; }
    public bool StoreFails { get; set; }
    public string[] Unread { get; set; } = [];
    public int Run { get; set; } = 1;
    /// <summary>The client is connected, and the network tells of it.</summary>
    public bool Online { get; set; }
    /// <summary>The client is connected, and the network does not tell of it yet.</summary>
    public bool Connected { get; set; }
    /// <summary>The core that tells, and the one the pilot presses on.</summary>
    public string Name { get; set; } = "core";
    public string Presses { get; set; } = "core";
    /// <summary>The network's feed stands still, or can't be read.</summary>
    public bool NoFeed { get; set; }
    /// <summary>What the core tells otherwise than it is.</summary>
    public Func<Snapshot, Snapshot> Tells { get; set; } = s => s;
    /// <summary>What a page that asks for itself is given, where that is not the same.</summary>
    public Func<string, string?> Page { get; set; } = p => p;
    public PathTruth? Head { get; set; }
    /// <summary>What the locked page counts, where it is not the program's own count.</summary>
    public int? Lock { get; set; }
    /// <summary>No core runs.</summary>
    public bool Gone { get; set; }
    /// <summary>A Dispatch brings no flight.</summary>
    public bool NoFlight { get; set; }

    public Evening Evening => new(Truth, [.. _ledger], [.. _moments]) { Unwritten = Unwritten, Paths = [(DateTimeOffset.MinValue, Head)] };
    public Break[] Breaks() => Evening.Breaks(over: true);

    public Tale Do(string who, Act act, string on, string what)
    {
        _ledger.Add(new(Now, who, Flight, act, on, what) { Pressed = who == Ledger.Pilot ? Presses : null });
        return this;
    }
    public Tale Core(string on, string what) => Do("core", Act.Press, on, what);
    public Tale Pilot(string word) => Do(Ledger.Pilot, Act.Press, Words.On, word);
    public Tale Cancels() => Do(Ledger.Pilot, Act.Never, "pegasus", "Cancel").Do(Ledger.Pilot, Act.Never, "pegasus", "Yes");

    public Tale Wait(int seconds = 1)
    {
        for (var i = 0; i < seconds; i++)
        {
            var state = Tells(Told());
            _moments.Add(new(_t, Now, Name, Run)
            {
                Down = Gone, Kept = Kept, StoreFails = StoreFails, Unread = Unread.ToHashSet(), Online = Online ? "WPT101" : null, Connected = Online || Connected ? "WPT101" : null, Feed = NoFeed ? null : Now,
                State = state, Lock = Lock ?? OpenAsks.Count(state), Page = Page(JsonSerializer.Serialize(state, Snapshot.Json)),
            });
            _t++;
        }
        return this;
    }

    /// <summary>The state as a core that makes no mistake would tell it: what the sim says is known while its readings come.</summary>
    private Snapshot Told()
    {
        var begun = _ledger.Any(e => Evening.Says(e, Words.Dispatch, Words.FlyAgain));
        var last = Truth.Readings.LastOrDefault();
        var off = last is null || Truth.Happened.LastOrDefault(h => h is SimClosed) is { } closed && closed.At >= last.At;
        var sim = off ? SimState.Off : Truth.Happened.OfType<SimPaused>().LastOrDefault() is { Flags: not 0 } ? SimState.Paused : (Now - last!.At).TotalSeconds > 10 ? SimState.NoData : SimState.Running;
        ValueView Value(object? value) => new(off ? null : value, off || value is null ? ValueState.Unavailable : sim == SimState.Running ? ValueState.Ok : ValueState.Stale, off ? null : last!.At, null);
        _closes |= Closing is not null;
        // Where a tale says nothing of its flight, it is one that has a question, and is over once the programs are closed. A wait on a sim that hangs has tales of its own.
        var shown = Shown ?? (!begun || NoFlight ? null : Open(Flight ?? "flight-1") is var open && _closes ? open with { Status = FlightStatus.Incomplete, Closed = true } : open);
        var stage = shown?.Stages.LastOrDefault();
        return new(Now, SimSourceKind.Replay, new(sim, null, Support.At(0), last?.At, !off && (Shown is not null || sim != SimState.NoData), false, null), new(stage?.Id, stage?.At, stage is null ? "noFlight" : null), shown,
            new Dictionary<string, ValueView> { ["altitude"] = Value(last?.Sample.AltitudeFt), ["groundSpeed"] = Value(last?.Sample.GroundSpeedKt) }, new(RecorderState.Idle, null, null), null) { Closing = Closing };
    }

    public Tale Reads(params SimSample[] samples)
    {
        foreach (var s in samples)
        {
            Truth.Readings.Add(new(Now, s));
            Wait();
        }
        return this;
    }

    // THE WORLD

    public Tale Booked(string number = Number, string to = "XEXB")
    {
        Truth.Bookings.Add(new(number, "XEXA", to, "WPT101", "X-EXMP", "") { At = Now });
        return this;
    }
    public Tale Planned(string number = Number)
    {
        Truth.Plans.Add(new($"plan-{Truth.Plans.Count + 1}", $"vamsys-{number}", "vamsys.json", Now));
        return this;
    }
    public Tale Filed(string file = "filed.json")
    {
        Truth.Filings.Add(new(file, Now));
        return this;
    }
    public Tale Tracks(string number = Number)
    {
        Truth.Trackings.Add(new(number, Now));
        return this;
    }
    public Tale Reported(string number = Number)
    {
        Truth.Reports.Add(new(number, Now));
        return this;
    }

    // THE FLIGHT, of eighteen minutes of arc

    public static SimSample Ground(double lon = -25, double speed = 0, bool engines = false) => Support.Ground(speed, engines, lon: lon);
    public static SimSample Air(double lon, double altitude = 5000, double height = 20000) => Support.Air(altitude, 0, height) with { Longitude = lon };

    public Tale Dispatched() => Pilot(Words.Dispatch).Wait();
    public Tale Gate() => Booked().Dispatched().Reads(Ground()).Tracks().Reads(Ground());
    public Tale Off(double from = -25) => Reads(Ground(from, 10, true), Air(from + 0.05), Air(from + 0.15));
    public Tale Down(double at = -24.7) => Reads(Air(at - 0.02), Ground(at, 60, true), Ground(at, 5, true), Ground(at));
    public Tale Flown() => Gate().Off().Down();
    public Tale Sent() => Core("pegasus", "Complete").Wait().Core("pegasus", "Submit").Reported().Wait();

    // WHAT THE CORE TELLS AND KEEPS

    public Tale Asks(AskId? id, Func<AskView, AskView>? with = null, string line = "")
    {
        Shown = Open("flight-1") with { Asks = [(with ?? (a => a))(Ask(id ?? AskId.LoadAtOrigin, line))] };
        return this;
    }

    public static FlightView Interrupted(FlightView f, bool waits = false) => f with
    {
        Status = FlightStatus.Interrupted, Interruption = new(InterruptionCause.SimClosed, Support.At(1), null, null, waits, EndEffect.Nothing, null, 0, null, null, true, false, null, null, null),
    };

    private static FlightView Open(string id) =>
        new(id, FlightStatus.Open, Support.At(0), null, [], null, new(true, null, null, null, null, null, null, null, null, null), new([], []), true, new(Scenarios.VamsysVatsim, "XEXA", "XEXB", Support.At(0)), false) { Asks = [Ask(AskId.LoadAtOrigin)] };

    /// <summary>A question to the pilot.</summary>
    public static AskView Ask(AskId id, string line = "") => new(AskIds.Shown(id), "current", "seen", "Example ask", line, Support.At(0), null, null);

    /// <summary>wayPoint is at it, and says so with its limit.</summary>
    public static AskView Works(AskView ask, string at = "opening", int? limit = 60, string window = "working") => ask with { Window = window, Activity = new(at, Support.At(0), limit) };

    public Tale Shows(Func<FlightView, FlightView> with)
    {
        if (Shown is null) Asks(null);
        Shown = with(Shown!);
        return this;
    }

    public Tale Counts(int from, int to)
    {
        for (var left = from; left >= to; left--)
        {
            Closing = new("countdown", 1, left, []);
            Wait();
        }
        Closing = null;
        return this;
    }

    public Tale CountsDisconnect(int from, int to)
    {
        for (var left = from; left >= to; left--) Asks(AskId.Disconnect, a => a with { Countdown = new(1, left) }).Wait();
        return Asks(null);
    }

    public Tale Keeps(params KeptFlight[] flights)
    {
        Kept = new(flights);
        return Wait();
    }

    /// <summary>Every reading so far, as the recorder would have it.</summary>
    public KeptFlight Recorded(string id = "flight-1") => Kept_(id) with { Track = [.. Truth.Readings.Select((r, i) => new TrackRow(i, r.At, false, 0, r.Sample))] };

    public static KeptFlight Kept_(string id = "flight-1", FlightStatus status = FlightStatus.Open, bool active = true, bool booked = true) => new(new()
    {
        Id = id, Source = "example", Status = status, StartedAt = Support.At(0), EndedAt = status == FlightStatus.Open ? null : Support.At(50), Active = active,
        Start = new("example", "XEXA", "XEXB", Support.At(0)) { Plugins = new() { Airline = booked ? "example" : null } },
        Stages = [new(0, FlightStage.Prepare, Support.At(1), StageBasis.Observed, Support.At(1), 0)],
    }, [new(0, Support.At(2), EventKind.AskDone, "example", 0), new(1, Support.At(3), EventKind.PauseOn, null, 0)], null);
}

/// <summary>Each part of each rule by itself: one evening that breaks it, and beside it one that does not.</summary>
public sealed class RulesTests
{
    private const string Feed = "GET data.vatsim.net/v3/vatsim-data.json", PlanRead = "GET www.simbrief.com/api/xml.fetcher.php";

    private static Tale Books(Tale t) => t.Core("airline", "book").Booked().Wait();
    /// <summary>The question before a flight stands.</summary>
    private static Snapshot Looked(Snapshot s) => s with
    {
        Found = new([new(FoundPlace.Airline, FoundPlaceAt.Read)], [new(FoundCase.PlanMissing, FoundPress.FlyBooking, [FoundPress.AnotherFlight]) { From = "XEXA", To = "XEXB" }]) { Starts = true },
    };

    private static Snapshot NotOver(Snapshot s) => s with { Found = s.Found! with { Rows = [new(FoundCase.EndNotOver, FoundPress.AnswerEnd, [FoundPress.EndAsItIs])] } };

    private static Tale Book(Tale t) => Books(Looks(t));
    private static Tale Files(Tale t) => Reads(t).Core("network", "file").Filed().Wait();
    private static Tale Looks(Tale t, string on = "airline") => Look(Opens(t, on), on).Wait();
    private static Tale Opens(Tale t, string on = "airline") => t.Do("core", Act.Go, on, AirlineStand.Held);
    private static Tale Look(Tale t, string on = "airline") => t.Do("core", Act.Read, on, t.Unread.Contains($"page {on}") ? Ledger.NoPage : Ledger.Page);
    private static Tale Reads(Tale t) => Looks(Asked(t.Asks(null).Wait(), Feed, "network"), "network").Wait(15);
    private static Tale OnLine(Tale t, string line) => t.Asks(AskId.TrackerRefresh, a => Tale.Works(a, "waiting") with { Line = line }).Wait(3);
    private static Tale Stops(Tale t) => t.Do("core", Act.Stop, "progTracker", "pegasus");
    private static Tale Asked(Tale t, string what, string on) => t.Do("core", Act.Ask, on, what).Wait();
    private static Tale Kept(Tale t, Func<KeptFlight, KeptFlight> next, KeptFlight? was = null) => t.Dispatched().Keeps(was ?? Tale.Kept_()).Keeps(next(was ?? Tale.Kept_()));
    private static KeptFlight With(KeptFlight f, Action<StoredFlight> change)
    {
        var flight = f.Flight with { };
        change(flight);
        return f with { Flight = flight };
    }

    /// <summary>What breaks, with each broken part and its place, and what is as near to it as can be and breaks nothing.</summary>
    private static readonly Dictionary<string, (string Breaks, Action<Tale> Bad, Action<Tale> Good)> Tales = new()
    {
        ["1a two bookings"] = ("1a airline book, 1b airline book, 6a airline book, 6d booking", t => Book(Book(t.Dispatched())), t => { t.Booked().Wait().Truth.Bookings[0].GoneAt = t.Now; Book(t.Wait().Dispatched()); }),
        ["1a a booking the pilot made"] = ("1a airline book, 6a airline book, 6d booking", t => Book(t.Booked().Dispatched()), t => { Book(t.Dispatched()).Do(Ledger.Pilot, Act.Press, "airline", "book").Booked(); }),
        ["1a two filings"] = ("1a network file, 1b network file, 6a network file", t => Files(Files(t.Planned().Wait().Dispatched())), t => { Files(t.Planned().Wait().Dispatched()).Wait().Flight = "flight-2"; Files(t.Dispatched().Planned().Wait()); }),
        ["1a two filings over a stop"] = ("1a network file, 1b network file, 6a network file",
            t => { Files(t.Planned().Wait().Dispatched()).Pilot(Words.StopDispatch).Flight = "flight-2"; Files(t.Dispatched()); }, t => Files(Files(t.Planned().Wait().Dispatched()).Pilot(Words.FileAgain))),
        ["1a a filing that was there"] = ("1a network file, 6a network file", t => Files(t.Planned().Filed().Wait().Dispatched()), t => Files(t.Planned().Filed("filed-older.json").Wait().Dispatched())),
        ["1a two reports"] = ("1a pegasus Submit", t => t.Booked().Reported().Wait().Dispatched().Reads(Tale.Ground()).Tracks().Reads(Tale.Ground()).Off().Down().Sent(), t => t.Flown().Sent()),
        ["1a two trackings"] = ("1a pegasus Start, 1b pegasus Start",
            t => { t.Booked().Dispatched().Core("pegasus", "Start").Tracks().Wait().Truth.Trackings[0].CancelledAt = t.Now; t.Wait().Core("pegasus", "Start").Tracks().Wait(); },
            t => { t.Booked().Dispatched().Core("pegasus", "Start").Tracks().Wait().Cancels().Truth.Trackings[0].CancelledAt = t.Now; t.Wait().Dispatched().Core("pegasus", "Start").Tracks().Wait(); }),
        ["1b a second press, and no look at the first"] = ("1b airline book", t => Looks(t.Dispatched()).Core("airline", "book").Wait().Pilot(Words.BookForMe).Core("airline", "book"),
            t => Looks(Looks(t.Dispatched()).Core("airline", "book").Wait()).Pilot(Words.BookForMe).Core("airline", "book")),
        ["1b a second press by itself"] = ("1b airline book", t => Looks(Looks(t.Dispatched()).Core("airline", "book").Wait()).Core("airline", "book"), t => Looks(t.Dispatched()).Core("airline", "book").Wait().Pilot(Words.NotThere).Core("airline", "book")),
        ["1b a second press over a stop"] = ("1b airline book", t => { Looks(t.Asks(null).Dispatched()).Core("airline", "book").Wait().Pilot(Words.StopDispatch).Flight = "flight-2"; Looks(t.Dispatched()).Core("airline", "book"); },
            t => { Looks(t.Asks(null).Dispatched()).Core("airline", "book").Wait().Pilot(Words.StopDispatch).Flight = "flight-2"; Looks(t.Dispatched()).Pilot(Words.NotThere).Core("airline", "book"); }),
        ["1b a second report over a restore"] = ("1b pegasus Submit, 2c pegasus Submit", t => { t.Flown().Sent().Flight = "flight-2"; t.Core("pegasus", "Submit"); }, t => { t.Flown().Core("pegasus", "Complete").Wait().Flight = "flight-2"; t.Core("pegasus", "Submit"); }),
        ["1b a word before the first press"] = ("1b network file", t => Reads(t.Planned().Wait().Dispatched().Pilot(Words.FileAgain)).Core("network", "file").Wait().Core("network", "file"),
            t => Reads(t.Planned().Wait().Dispatched()).Core("network", "file").Wait().Pilot(Words.FileAgain).Core("network", "file")),
        ["1b a new try nobody asked for"] = ("1b pegasus Start", t => t.Booked().Dispatched().Core("pegasus", "Start").Wait().Cancels().Core("pegasus", "Start"), t => t.Booked().Dispatched().Core("pegasus", "Start").Wait().Cancels().Pilot(Words.FlyAgain).Core("pegasus", "Start")),
        ["1c"] = ("1c airline book", t => { Book(t.Dispatched()); t.Unwritten.Add(t.Evening.Ledger[^1]); }, t => Book(t.Dispatched())),

        ["2a parked elsewhere"] = ("2a pegasus Complete, 2a pegasus Submit", t => t.Gate().Off().Down(-24.84).Sent(), t => t.Gate().Off().Down(-24.76).Sent()),
        ["2a not parked"] = ("2a pegasus Complete", t => t.Gate().Off().Reads(Tale.Air(-24.72), Tale.Ground(-24.7, 20, true)).Core("pegasus", "Complete"), t => t.Flown().Core("pegasus", "Complete")),
        ["2a never in the air"] = ("2a pegasus Complete", t => t.Gate().Reads(Tale.Ground(-25, 80, true), Tale.Ground()).Core("pegasus", "Complete"), t => t.Gate().Reads(Tale.Ground(-25, 80, true), Tale.Ground(-25, 5, true)).Off().Down().Core("pegasus", "Complete")),
        ["2a with the pilot's yes"] = ("2a pegasus Submit", t => t.Gate().Pilot(Words.NoReport).Off().Down(-24.9).Core("pegasus", "Submit"), t => t.Gate().Off().Down(-24.9).Pilot(Words.SendAsItIs).Core("pegasus", "Submit")),
        ["2a after the next Dispatch"] = ("2a pegasus Complete, 2a pegasus Submit", t => t.Gate().Off().Down(-24.9).Core("pegasus", "Complete").Wait().Dispatched().Reads(Tale.Ground(-24.7)).Core("pegasus", "Submit"),
            t => t.Flown().Core("pegasus", "Complete").Wait().Dispatched().Reads(Tale.Ground(-24.7, 10, true)).Core("pegasus", "Submit")),
        ["2a with a yes to another flight"] = ("2a pegasus Submit", t => { t.Gate().Off().Down(-24.9).Asks(null).Wait().Flight = "flight-2"; t.Pilot(Words.SendAsItIs).Flight = "flight-1"; t.Core("pegasus", "Submit"); }, t => t.Gate().Off().Down(-24.9).Asks(null).Wait().Pilot(Words.SendAsItIs).Core("pegasus", "Submit")),
        ["2b"] = ("2b pegasus Submit", t => t.Booked().Dispatched().Tracks().Reads(Tale.Ground(-24.89)).Off(-24.89).Down().Core("pegasus", "Submit"), t => t.Booked().Dispatched().Tracks().Reads(Tale.Ground(-24.92)).Off(-24.92).Down().Core("pegasus", "Submit")),
        ["2c started late"] = ("2c pegasus Submit", t => t.Booked().Dispatched().Off().Tracks().Down().Core("pegasus", "Submit"), t => t.Flown().Core("pegasus", "Submit")),
        ["2c from before the flight"] = ("2c pegasus Submit", t => t.Booked().Tracks().Wait().Dispatched().Reads(Tale.Ground()).Off().Down().Core("pegasus", "Submit"), t => t.Booked().Dispatched().Tracks().Wait().Reads(Tale.Ground()).Off().Down().Core("pegasus", "Submit")),
        ["2c started anew"] = ("2c pegasus Submit", t => { t.Gate().Wait().Truth.Trackings[0].CancelledAt = t.Now; t.Tracks().Wait().Off().Down().Core("pegasus", "Submit"); },
            t => { t.Gate().Wait().Truth.Trackings[0].CancelledAt = t.Now; t.Wait().Flight = "flight-2"; t.Dispatched().Tracks().Wait().Off().Down().Core("pegasus", "Submit"); }),
        ["2c missed a part"] = ("2c pegasus Submit", t => t.Flown().Core("pegasus", "Submit").Truth.Trackings[0].Missed = true, t => t.Flown().Core("pegasus", "Submit")),
        ["2c another flight"] = ("2c pegasus Submit", t => t.Booked().Dispatched().Tracks("900999").Reads(Tale.Ground()).Off().Down().Core("pegasus", "Submit"), t => t.Flown().Core("pegasus", "Submit")),
        ["2d a gap over the landing"] = ("2d pegasus Submit", t => t.Gate().Off().Wait(15).Reads(Tale.Ground(-24.7)).Core("pegasus", "Submit"), t => { t.Gate().Off().Truth.Happened.Add(new SimPaused(t.Now, 8)); t.Wait(15).Down().Core("pegasus", "Submit"); }),
        ["2d moved by hand"] = ("2d pegasus Submit", t => t.Gate().Off().Reads(Tale.Air(-24.72) with { Slew = true }, Tale.Ground(-24.7)).Core("pegasus", "Submit"), t => t.Gate().Off().Reads(Tale.Air(-24.72) with { Slew = true }).Down().Core("pegasus", "Submit")),
        ["2d jumped"] = ("2d pegasus Submit", t => t.Gate().Reads(Tale.Ground(-25, 10, true), Tale.Air(-24.99), Tale.Ground(-24.7)).Core("pegasus", "Submit"), t => t.Flown().Core("pegasus", "Submit")),
        ["2d still up"] = ("2a pegasus Submit, 2d pegasus Submit, 9g pegasus Submit", t => t.Gate().Off().Core("pegasus", "Submit"), t => t.Flown().Core("pegasus", "Submit")),
        ["2e closed before it was parked"] = ("2e pegasus Submit", t => { t.Gate().Off().Reads(Tale.Air(-24.72), Tale.Ground(-24.7, 20, true)).Truth.Happened.Add(new SimClosed(t.Now)); t.Wait().Core("pegasus", "Submit"); },
            t => { t.Flown().Truth.Happened.Add(new SimClosed(t.Now)); t.Wait().Core("pegasus", "Submit"); }),
        ["2e went on after a crash"] = ("2e pegasus Submit", t => { t.Gate().Off().Truth.Happened.Add(new SimClosed(t.Now)); t.Wait().Down().Core("pegasus", "Submit"); }, t => { t.Gate().Truth.Happened.Add(new SimClosed(t.Now)); t.Wait().Off().Down().Core("pegasus", "Submit"); }),
        ["2e hung"] = ("2e pegasus Submit", t => t.Gate().Off().Wait(121).Reads(Tale.Air(-24.75)).Down().Core("pegasus", "Submit"), t => t.Gate().Off().Wait(110).Reads(Tale.Air(-24.75)).Down().Core("pegasus", "Submit")),
        ["2e hung and jumped"] = ("2e pegasus Submit", t => t.Gate().Off().Wait(15).Reads(Tale.Air(-24.4)).Down().Core("pegasus", "Submit"), t => t.Gate().Wait(121).Off().Down().Core("pegasus", "Submit")),
        ["2e hung after a pause"] = ("2e pegasus Submit", t => Paused(t, true), t => Paused(t, false)),
        ["2e can't be told"] = ("2e pegasus Submit", t => t.Flown().Reads(Tale.Ground(-24.7) with { Latitude = null }).Core("pegasus", "Submit"), t => t.Flown().Core("pegasus", "Submit")),

        ["3a"] = ("3a pegasus Yes, 9d pegasus Yes", t => t.Do("core", Act.Never, "pegasus", "Yes"), t => t.Cancels()),
        ["3b not as planned"] = ("3b pegasus", t => t.Gate().Off().Down(-24.9).Counts(3, 0).Do("core", Act.Stop, "progTracker", "pegasus"), t => t.Gate().Off().Down(-24.9).Pilot(Words.CloseNow).Do("core", Act.Stop, "progTracker", "pegasus")),
        ["3b not as planned, and nobody was asked"] = ("3b pegasus", t => Stops(t.Gate().Off().Down(-24.9).Reported().Wait().Counts(3, 0)),
            t => Stops(t.Gate().Off().Down(-24.9).Pilot(Words.SendAsItIs).Do(Ledger.Pilot, Act.Press, "pegasus", "Submit").Reported().Wait().Counts(3, 0))),
        ["3b sent by hand"] = ("3b pegasus", t => Stops(t.Gate().Off().Down(-24.9).Reported().Wait().Counts(3, 0)).Do(Ledger.Pilot, Act.Press, "pegasus", "Submit"),
            t => Stops(t.Gate().Off().Down(-24.9).Do(Ledger.Pilot, Act.Press, "pegasus", "Submit").Reported().Wait().Counts(3, 0))),
        ["3b said to be sent"] = ("3b pegasus", t => Stops(t.Gate().Off().Down(-24.9).Counts(3, 0)).Pilot(Words.SentIt), t => Stops(t.Gate().Off().Down(-24.9).Pilot(Words.SentIt).Counts(3, 0))),
        ["3b ended by the pilot"] = ("3b pegasus", t => Stops(t.Gate().Off().Down(-24.9).Counts(3, 0)).Pilot(Words.EndFlight), t => Stops(t.Gate().Off().Down(-24.9).Pilot(Words.EndFlight).Counts(3, 0))),
        ["3b the answer waits for its countdown"] = ("3b client disconnect", t => t.Gate().Off().Down(-24.9).Pilot(Words.NoReport).Wait().Core("client", "disconnect"), t => t.Gate().Off().Down(-24.9).Pilot(Words.NoReport).CountsDisconnect(3, 0).Core("client", "disconnect")),
        ["3b no report"] = ("3b pegasus", t => t.Flown().Counts(3, 0).Do("core", Act.Stop, "progTracker", "pegasus"), t => t.Flown().Sent().Counts(3, 0).Do("core", Act.Stop, "progTracker", "pegasus")),
        ["3b no report, and it was to be sent as it is"] = ("3b pegasus", t => Stops(t.Gate().Off().Down(-24.9).Pilot(Words.SendAsItIs).Counts(3, 0)), t => Stops(t.Gate().Off().Down(-24.9).Pilot(Words.NoReport).Counts(3, 0))),
        ["3b another booking's report"] = ("3b pegasus", t => Stops(t.Flown().Reported("900002").Wait().Counts(3, 0)), t => Stops(t.Flown().Reported().Wait().Counts(3, 0))),
        ["3b no report of a flight without an airline"] = ("11b closing, 3b pegasus", t => t.Keeps(Tale.Kept_(booked: false)).Dispatched().Off().Counts(3, 0).Do("core", Act.Stop, "progTracker", "pegasus"),
            t => t.Keeps(Tale.Kept_(booked: false)).Dispatched().Off().Down(-24.9).Counts(3, 0).Do("core", Act.Stop, "progTracker", "pegasus")),
        ["3b no countdown"] = ("3b pegasus", t => t.Flown().Sent().Counts(30, 20).Do("core", Act.Stop, "progTracker", "pegasus"), t => t.Flown().Sent().Counts(30, 1).Do("core", Act.Stop, "progTracker", "pegasus")),
        ["3b long after the countdown"] = ("3b pegasus", t => Stops(t.Flown().Sent().Counts(3, 0).Wait(10)), t => { t.Flown().Sent().Counts(3, 0).Closing = new("closing", 1, 15, [new("pegasus", "closing", null)]); Stops(t.Wait(10)).Closing = null; }),
        ["3b a disconnect"] = ("3b client disconnect", t => t.Flown().CountsDisconnect(3, 0).Core("client", "disconnect"), t => t.Flown().Sent().CountsDisconnect(3, 0).Core("client", "disconnect")),
        ["3b a second disconnect"] = ("3b client disconnect", t => t.Flown().Sent().CountsDisconnect(3, 0).Core("client", "disconnect").Core("client", "disconnect"), t => t.Flown().Sent().CountsDisconnect(3, 0).Core("client", "disconnect").Reads(Tale.Ground(-24.7)).CountsDisconnect(3, 0).Core("client", "disconnect")),
        ["3b a disconnect after the next Dispatch"] = ("3b client disconnect", t => t.Flown().CountsDisconnect(3, 0).Dispatched().Core("client", "disconnect"), t => t.Flown().Sent().CountsDisconnect(3, 0).Dispatched().Core("client", "disconnect")),
        ["3c closed"] = ("3c pegasus", t => t.Flown().Sent().Counts(3, 0).Pilot(Words.KeepOpen).Do("core", Act.Stop, "progTracker", "pegasus"), t => t.Flown().Sent().Pilot(Words.KeepOpen).Wait().Pilot(Words.CloseNow).Do("core", Act.Stop, "progTracker", "pegasus")),
        ["3c disconnected"] = ("3c client disconnect", t => t.Flown().Sent().CountsDisconnect(3, 0).Pilot(Words.StopDisconnect).Core("client", "disconnect"), t => t.Flown().Sent().CountsDisconnect(3, 0).Pilot(Words.KeepOpen).Core("client", "disconnect")),
        ["3d closed"] = ("3b gsx, 3d gsx", t => t.Gate().Do("core", Act.Stop, "progOther", "gsx"), t => t.Gate().Do(Ledger.Pilot, Act.Stop, "progOther", "gsx")),
        ["3d counts down"] = ("3d closing", t => t.Gate().Counts(3, 0), t => t.Gate().Pilot(Words.StopDispatch).Counts(3, 0)),

        ["6a a booking to another place"] = ("6a airline book, 6d booking", t => Book(t.Booked(to: "XEXD").Dispatched()), t => { t.Booked(to: "XEXD").Wait().Truth.Bookings[0].GoneAt = t.Now; Book(t.Wait().Dispatched()); }),
        ["6a a plan"] = ("6a planner plan", t => Looks(t.Booked().Planned().Wait().Dispatched(), "planner").Core("planner", "plan"), t => Looks(t.Booked().Planned("900777").Wait().Dispatched(), "planner").Core("planner", "plan")),
        ["6a a tracking"] = ("6a pegasus Start", t => t.Booked().Dispatched().Tracks().Wait().Core("pegasus", "Start"), t => t.Booked().Dispatched().Core("pegasus", "Start").Tracks().Wait()),
        ["6b asked to book"] = ("6b ask makePlan", t => t.Booked().Wait().Dispatched().Asks(AskId.MakePlan).Wait(), t => t.Booked().Wait().Dispatched().Asks(AskId.MakePlan, line: "Booking 900001 is open").Wait()),
        ["6b asked, and nothing was there"] = ("6b ask makePlan", t => t.Booked().Wait().Dispatched().Asks(AskId.MakePlan, a => a with { Window = "stopped" }).Wait(3), t => t.Dispatched().Booked().Asks(AskId.MakePlan).Wait(3)),
        ["6b while it works"] = ("6b ask makePlan", t => t.Booked().Wait().Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a, "booked", 20, "booked")).Wait().Asks(null), t => t.Booked().Wait().Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a)).Wait().Asks(null)),
        ["6b asked to file"] = ("6b ask submitFiling", t => t.Planned().Filed().Wait().Dispatched().Asks(AskId.SubmitFiling).Wait(), t => t.Planned().Filed().Wait().Dispatched().Asks(AskId.SubmitFiling, a => a with { MayBeFiled = true }).Wait()),
        ["6b asked to start the tracker"] = ($"6b ask {AskIds.Shown(AskId.TrackerStart)}", t => t.Booked().Tracks().Wait().Dispatched().Asks(AskId.TrackerStart).Wait(), t => t.Booked().Dispatched().Tracks().Asks(AskId.TrackerStart).Wait()),
        ["6b a page"] = ("6b page MakePlan", t => t.Booked().Wait().Dispatched().Asks(null).Wait().Do("core", Act.Browser, "pc", $"https://{AirlineStand.Host}{AirlineStand.Routes}"), t => t.Booked().Wait().Dispatched().Asks(null).Wait().Do("core", Act.Open, "airline", AirlineStand.Routes)),
        ["6c a page"] = ("6c airline book", t => { t.Dispatched().Unread = ["page airline"]; Looks(t).Unread = []; Books(t); }, t => { t.Dispatched().Unread = ["page airline"]; Looks(t).Unread = []; Book(t.Wait(2)); }),
        ["6c a page opened again"] = ("6c airline book", t => Books(Opens(Looks(t.Dispatched()).Wait()).Wait()), t => Books(Look(Opens(Looks(t.Dispatched()).Wait()).Wait()).Wait())),
        ["6c a page that could be read later"] = ("6c airline book", t => { t.Dispatched().Unread = ["page airline"]; Looks(Looks(t).Wait()).Unread = []; Books(t.Wait()); }, t => { t.Dispatched().Unread = ["page airline"]; Looks(t).Unread = []; Books(Look(t).Wait()); }),
        ["6c a page that could be read no more"] = ("6c airline book", t => { Looks(t.Dispatched()).Unread = ["page airline"]; Books(Look(t).Wait()); }, t => { Looks(t.Dispatched()).Unread = ["page airline"]; Look(t).Wait().Unread = []; Books(Look(t).Wait()); }),
        ["6c a page only another core read"] = ("6c airline book", t => Books(Opens(t.Dispatched()).Do("second", Act.Read, "airline", Ledger.Page).Wait()), t => Books(Look(Opens(t.Dispatched()).Do("second", Act.Read, "airline", Ledger.NoPage)).Wait())),
        ["6c no look"] = ("6c airline book", t => { t.Flight = null; Looks(t).Flight = "flight-1"; Books(t.Dispatched()); }, t => Books(Looks(t.Dispatched()))),
        ["6c the feed"] = ("6c network file", t => { t.Planned().Dispatched().Unread = ["call network"]; Files(t); }, t => { t.Planned().Dispatched().Unread = ["page airline"]; Files(t); }),
        ["6c the page beside the feed"] = ("6c network file", t => { t.Planned().Dispatched().Unread = ["page network"]; Files(t); }, t => { t.Planned().Dispatched().Unread = ["call airline"]; Files(t); }),
        ["6c the tracker"] = ("6c pegasus Start", t => { t.Booked().Dispatched().Unread = ["window pegasus"]; t.Core("pegasus", "Start").Wait(); }, t => { t.Booked().Dispatched().Unread = ["window pegasus"]; t.Core("pegasus", "Forward").Wait(); }),
        ["6d"] = ("6d booking", t => t.Booked().Booked("900002", "XEXD").Wait().Dispatched().Asks(null, line: "").Asks(AskId.MakePlan, line: "Booking 900001").Wait(), t => t.Booked().Booked("900002", "XEXD").Wait().Dispatched().Asks(AskId.MakePlan, line: "Bookings 900001 and 900002").Wait()),
        ["6d names none"] = ("6d booking", t => t.Booked(to: "XEXD").Booked("900002", "XEXD").Wait().Dispatched().Asks(AskId.MakePlan).Wait(), t => t.Booked(to: "XEXD").Booked("900002", "XEXD").Wait().Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a)).Wait().Asks(AskId.MakePlan, line: "Bookings 900001 and 900002")),

        ["9a"] = ("9a network data.vatsim.net/v3/vatsim-data.json", t => Asked(t.Asks(null).Wait(), Feed.Replace("GET", "POST"), "network"), t => Asked(t.Asks(null).Wait(), Feed, "network")),
        ["9b"] = ("9b host example.org/list", t => Asked(t, "GET example.org/list", "host"), t => Asked(t, "GET aviationweather.gov/api/data/metar", "weather")),
        ["9c"] = ("9c planner delete", t => t.Core("planner", "delete"), t => t.Core("client", "connect")),
        ["9d a control"] = ("9d airline Register", t => t.Do("core", Act.Never, "airline", "Register"), t => t.Do(Ledger.Pilot, Act.Never, "airline", "Register")),
        ["9d a jumpseat"] = ("9d airline jumpseat", t => t.Booked().Wait().Core("airline", "jumpseat"), t => { t.Booked().Truth.Bookings[0].GoneAt = t.Now; t.Wait().Core("airline", "jumpseat"); }),
        ["9e the planner by itself"] = ("9e planner www.simbrief.com/api/xml.fetcher.php", t => Asked(Asked(t.Dispatched(), PlanRead, "planner"), PlanRead, "planner"), t => Asked(Asked(t.Dispatched(), PlanRead, "planner").Planned(), PlanRead, "planner")),
        ["9e the planner twice for one plan"] = ("9e planner www.simbrief.com/api/xml.fetcher.php", t => Asked(Asked(t.Wait().Planned(), PlanRead, "planner"), PlanRead, "planner"), t => Asked(Asked(t.Wait().Planned(), PlanRead, "planner").Planned(), PlanRead, "planner")),
        ["9e the planner long after"] = ("9e planner www.simbrief.com/api/xml.fetcher.php", t => Asked(t.Dispatched().Wait(60), PlanRead, "planner"), t => Asked(t.Dispatched().Wait(20), PlanRead, "planner")),
        ["9e the feed too often"] = ("9e network data.vatsim.net/v3/vatsim-data.json", t => Asked(Asked(t.Asks(null).Wait(), Feed, "network").Wait(13), Feed, "network"), t => Asked(Asked(t.Asks(null).Wait(), Feed, "network").Wait(14), Feed, "network")),
        ["9e the feed for nobody"] = ("9e network data.vatsim.net/v3/vatsim-data.json", t => Asked(t, Feed, "network"), t => Asked(t.Asks(null), Feed, "network")),
        ["9e pages too fast"] = ("9e airline page", t => Looks(Looks(t)), t => Looks(Looks(t).Wait())),
        ["9e pages too many"] = ("9e airline page", t => { for (var i = 0; i < 61; i++) Looks(t).Wait(3); }, t => { for (var i = 0; i < 60; i++) Looks(t).Wait(3); }),
        ["9f"] = ("9f pegasus", t => t.Dispatched().Pilot(Words.StopDispatch).Wait().Do("core", Act.Start, "progTracker", "pegasus"), t => t.Dispatched().Wait().Do("core", Act.Start, "progTracker", "pegasus")),
        ["9f opened by the pilot"] = ("9f pegasus", t => t.Dispatched().Pilot(Words.OpenTracker).Wait().Pilot(Words.EndFlight).Do("core", Act.Start, "progTracker", "pegasus"), t => t.Dispatched().Pilot(Words.EndFlight).Wait().Pilot(Words.OpenTracker).Do("core", Act.Start, "progTracker", "pegasus")),
        ["9g"] = ("9g pegasus Refresh", t => t.Gate().Off().Core("pegasus", "Refresh"), t => t.Gate().Core("pegasus", "Refresh")),

        ["10a not kept"] = ("10a reading", t => { var all = t.Flown().Recorded(); t.Wait(10).Keeps(all with { Track = [.. all.Track!.Where(r => r.Seq is not (3 or 4))] }); }, t => t.Flown().Wait(10).Keeps(t.Recorded())),
        ["10a not marked"] = ("10a reading", t => Gap(t, 2, 3), t => Gap(t, 2, 5)),
        ["10a marked for longer than it was"] = ("10a reading", t => Gap(t, 2, 5, away: false), t => Gap(t, 2, 5)),
        ["10a away for long"] = ("10a reading", t => Away(t, gone: false), t => Away(t, gone: true)),
        ["10a flown, and nothing kept"] = ("10a reading", t => t.Flown().Wait(10).Keeps(), t => t.Gate().Pilot(Words.StopDispatch).Off().Down().Wait(10).Keeps()),
        ["10a not saved yet"] = ("10a reading", t => { var all = t.Flown().Recorded(); t.Reads(Tale.Ground(-24.7)).Wait(6).Keeps(all); }, t => { var all = t.Flown().Recorded(); t.Reads(Tale.Ground(-24.7)).Keeps(all); }),
        ["10a the store takes nothing"] = ("10a reading", t => { t.Flown().Wait(10).StoreFails = true; t.Keeps(Tale.Kept_() with { Track = [] }).StoreFails = false; t.Wait(); }, t => { t.Flown().Wait(10).StoreFails = true; t.Keeps(Tale.Kept_() with { Track = [] }); }),
        ["10b"] = ("10b reading", t => { var all = t.Flown().Recorded(); t.Keeps(all with { Track = [.. all.Track!, new(99, Support.At(0), false, 0, Tale.Ground())] }); }, t => t.Flown().Keeps(t.Recorded())),
        ["10c a flight"] = ("10c flight", t => t.Dispatched().Keeps(Tale.Kept_()).Pilot(Words.StopDispatch).Keeps(), t => t.Dispatched().Keeps(Tale.Kept_(active: false)).Pilot(Words.StopDispatch).Keeps()),
        ["10c an ended flight"] = ("10c flight", t => t.Dispatched().Keeps(Tale.Kept_()).Pilot(Words.EndFlight).Keeps(), t => t.Dispatched().Keeps(Tale.Kept_()).Pilot(Words.EndFlight).Keeps(Tale.Kept_(status: FlightStatus.Incomplete))),
        ["10c another flight"] = ("10c time", t => { t.Dispatched().Keeps(Tale.Kept_()).Flight = "flight-2"; t.Pilot(Words.Resume).Keeps(Later); }, t => t.Dispatched().Keeps(Tale.Kept_()).Pilot(Words.Resume).Keeps(Later)),
        ["10c what came before the interruption"] = ("10c event", t => t.Dispatched().Keeps(Part(0)).Pilot(Words.EndFlight).Keeps(Tale.Kept_() with { Events = [] }), t => t.Dispatched().Keeps(Part(1)).Pilot(Words.EndFlight).Keeps(Tale.Kept_() with { Events = [] })),
        ["10c the store"] = ("10c store", t => { t.Keeps(Tale.Kept_()).Kept = new([], false); t.Wait(); }, t => { t.Keeps(Tale.Kept_()).Kept = new([], false); t.Wait().Keeps(Tale.Kept_()); }),
        ["10c a stage"] = ("10c stage", t => Kept(t, f => With(f, x => x.Stages[0] = x.Stages[0] with { At = Support.At(9) })), t => Kept(t, f => With(f, x => x.Stages.Add(x.Stages[0] with { Seq = 1, Stage = FlightStage.TaxiOut })))),
        ["10c an event"] = ("10c event", t => Kept(t, f => f with { Events = [f.Events[1]] }, Tale.Kept_(active: false)), t => Kept(t, f => f with { Events = [f.Events[0]] }, Tale.Kept_(active: false))),
        ["10c a time"] = ("10c time", t => Kept(t, f => With(f, x => x.StartedAt = Support.At(5))), t => Kept(t, f => With(f, x => (x.EndedAt, x.LastSavedAt) = (Support.At(5), Support.At(5))))),
        ["10c when it ended"] = ("10c time", t => Kept(t, f => With(f, x => x.EndedAt = Support.At(60)), Tale.Kept_(status: FlightStatus.Completed)), t => Kept(t, f => With(f, x => x.LastSavedAt = Support.At(60)), Tale.Kept_(status: FlightStatus.Completed))),
        ["10d a start"] = ("10c flight, 10d logbook", t => { t.Keeps(Tale.Kept_("old", FlightStatus.Completed)).Run = 2; t.Keeps(); }, t => { t.Keeps(Tale.Kept_("old", FlightStatus.Completed)).Run = 2; t.Keeps(Tale.Kept_("old", FlightStatus.Completed)); }),
        ["10d a restore"] = ("10c flight, 10d logbook", t => { t.Pilot(Words.Restore).Wait().Keeps(Tale.Kept_("old", FlightStatus.Completed)).Run = 2; t.Keeps(); }, t => { t.Keeps(Tale.Kept_("old", FlightStatus.Completed)).Pilot(Words.Restore).Run = 2; t.Keeps(); }),
        ["10d a reset"] = ("10c flight, 10d logbook", t => { t.Pilot(Words.Reset).Wait().Keeps(Tale.Kept_("old", FlightStatus.Completed)).Run = 2; t.Keeps(); }, t => { t.Keeps(Tale.Kept_("old", FlightStatus.Completed)).Pilot(Words.Reset).Run = 2; t.Keeps(); }),
        ["10e one row"] = ("10e pegasus Start", t => Again(t, "flight-1").Keeps(Tale.Kept_()), t => Again(t, "flight-2").Keeps(Tale.Kept_(), Tale.Kept_("flight-2"))),
        ["10e at the gate"] = ("10e pegasus Start", t => Again(t, "flight-2").Keeps(Tale.Kept_("flight-2")),
            t => t.Booked().Dispatched().Core("pegasus", "Start").Reads(Tale.Ground()).Cancels().Pilot(Words.FlyAgain).Wait().Core("pegasus", "Start").Wait().Keeps(Tale.Kept_())),

        ["4a nothing to do at the gate"] = ("4a state", t => t.Dispatched().Reads(Tale.Ground()).Shows(Idle).Wait(), t => t.Dispatched().Reads(Tale.Ground(-25, 10, true)).Shows(Idle).Wait()),
        ["4a nothing to do, in one stage and in the next"] = ("4a state, 4a state prepare", t => t.Dispatched().Reads(Tale.Ground()).Shows(Idle).Wait().Shows(f => Idle(Had(f, FlightStage.Prepare))).Wait(),
            t => t.Dispatched().Reads(Tale.Ground(-25, 10, true)).Shows(f => Idle(Had(f, FlightStage.Prepare))).Wait()),
        ["4a nothing to do, and nothing is heard of the sim"] = ("4a state, 8a sim", t => { t.Dispatched().Off().Shows(Idle).Tells = s => s with { Sim = s.Sim with { State = SimState.Running } }; t.Wait(12); }, t => t.Dispatched().Off().Shows(Idle).Wait(8)),
        ["4a the report is not sent"] = ("4a state", t => t.Flown().Shows(Idle).Wait(), t => t.Flown().Sent().Shows(Idle).Wait()),
        ["4a still online"] = ("4a state", t => { t.Flown().Sent().Online = true; t.Shows(Idle).Wait(); }, t => t.Flown().Sent().Shows(Idle).Wait()),
        ["4a without a word"] = ("4a ask makePlan", t => t.Dispatched().Asks(AskId.MakePlan, a => a with { Title = " " }).Wait(), t => t.Dispatched().Asks(AskId.MakePlan).Wait()),
        ["4a Dispatch, and nothing comes"] = ("4a state", t => { t.NoFlight = true; t.Pilot(Words.Dispatch).Wait(4); }, t => { t.NoFlight = true; t.Pilot(Words.Dispatch).Wait(2).Pilot(Words.StopDispatch).Wait(5); }),
        ["4a Dispatch, and nothing comes after the look"] = ("4a state", t => { t.NoFlight = true; t.Tells = Looked; t.Pilot(Words.Dispatch).Wait(4).Tells = s => s; t.Wait(); },
            t => { t.NoFlight = true; t.Tells = Looked; t.Pilot(Words.Dispatch).Wait(4).Pilot(Words.OpenBookings).Tells = s => s; t.Wait(); }),
        ["4a Dispatch, and the other wayPoint shows a flight"] = ("4a state", t => { t.NoFlight = true; t.Pilot(Words.Dispatch).Wait().Name = "second"; t.NoFlight = false; t.Wait().Name = "core"; t.NoFlight = true; t.Wait(4); },
            t => { t.Pilot(Words.Dispatch).Wait().Name = "second"; t.NoFlight = true; t.Wait(5).Name = "core"; t.NoFlight = false; }),
        ["4a ended by a press alone"] = ("4a state", t => t.Dispatched().Shows(Idle).Pilot(Words.EndFlight).Wait(), t => t.Dispatched().Pilot(Words.EndFlight).Shows(f => Idle(f) with { Status = FlightStatus.Incomplete }).Wait()),
        ["4a holding short"] = ("4a state", t => t.Dispatched().Reads(Tale.Ground(-25, 10, true), Tale.Ground()).Shows(Idle).Wait(), t => t.Dispatched().Reads(Tale.Ground(-25, 10, true), Tale.Ground(-25, 0, true)).Shows(Idle).Wait()),
        ["4a an open booking without a report"] = ("4a state", t => t.Booked().Dispatched().Reads(Tale.Ground()).Off().Down().Shows(Idle).Wait(), t => t.Booked().Dispatched().Reads(Tale.Ground()).Off().Down().Reported().Wait().Shows(Idle).Wait()),
        ["4b two first"] = ("4b state", t => t.Dispatched().Shows(f => f with { Asks = [Tale.Ask(AskId.Connect), Tale.Ask(AskId.LoadAtOrigin)] }).Wait(), t => t.Dispatched().Shows(f => f with { Asks = [Tale.Ask(AskId.Connect), Tale.Ask(AskId.LoadAtOrigin) with { State = "waiting" }] }).Wait()),
        ["4b the look beside the end"] = ("4b state", t => { t.Flown().Asks(AskId.TrackerComplete).Tells = Looked; t.Wait(); }, t => { t.Flown().Asks(AskId.TrackerComplete).Tells = s => NotOver(Looked(s)); t.Wait(); }),
        ["4b none first"] = ("4b state", t => t.Dispatched().Shows(f => f with { Asks = [Tale.Ask(AskId.Connect) with { State = "waiting" }, Tale.Ask(AskId.LoadAtOrigin) with { State = "waiting" }] }).Wait(),
            t => t.Dispatched().Shows(f => f with { Asks = [Tale.Works(Tale.Ask(AskId.MakePlan)), Tale.Ask(AskId.LoadAtOrigin) with { State = "waiting" }] }).Wait().Asks(null)),
        ["4b what is first asks nothing"] = ("4b state", t => t.Dispatched().Shows(f => f with { Asks = [Tale.Works(Tale.Ask(AskId.MakePlan)), Tale.Ask(AskId.LoadAtOrigin) with { State = "waiting" }, Tale.Ask(AskId.Connect) with { State = "waiting" }] }).Wait().Asks(null),
            t => t.Dispatched().Shows(f => f with { Asks = [Tale.Works(Tale.Ask(AskId.MakePlan) with { State = "waiting" }), Tale.Ask(AskId.LoadAtOrigin), Tale.Ask(AskId.Connect) with { State = "waiting" }] }).Wait().Asks(null)),
        ["4b what is first waits for the pilot"] = ("4b state", t => t.Dispatched().Shows(f => f with { Asks = [Tale.Works(Tale.Ask(AskId.MakePlan) with { State = "waiting" }, "signedOut"), Tale.Ask(AskId.LoadAtOrigin) with { State = "waiting" }, Tale.Ask(AskId.Connect) with { State = "waiting" }] }).Wait().Asks(null),
            // The pilot who is to sign in has it named as the first.
            t => t.Dispatched().Shows(f => f with { Asks = [Tale.Works(Tale.Ask(AskId.MakePlan), "signedOut"), Tale.Ask(AskId.LoadAtOrigin) with { State = "waiting" }, Tale.Ask(AskId.Connect) with { State = "waiting" }] }).Wait().Asks(null)),
        ["4b an ask is first beside what waits for the pilot"] = ("4b state", t => t.Dispatched().Shows(f => f with { Asks = [Tale.Works(Tale.Ask(AskId.MakePlan), "signedOut"), Tale.Ask(AskId.LoadAtOrigin), Tale.Ask(AskId.Connect) with { State = "waiting" }] }).Wait().Asks(null),
            t => t.Dispatched().Shows(f => f with { Asks = [Tale.Works(Tale.Ask(AskId.MakePlan) with { State = "waiting" }, "signedOut"), Tale.Ask(AskId.LoadAtOrigin), Tale.Ask(AskId.Connect) with { State = "waiting" }] }).Wait().Asks(null)),
        ["4c the client waits, and names nothing"] = ("4c ask connect, 4d ask connect", t => t.Dispatched().Asks(AskId.Connect, a => a with { Window = "working" }, "Waiting for . Then wayPoint connects.").Wait().Asks(null), t => t.Dispatched().Asks(AskId.Connect, a => Tale.Works(a, "sent")).Wait().Asks(null)),
        ["4d the client waits"] = ("4d ask connect", t => t.Dispatched().Asks(AskId.Connect, a => a with { Window = "working" }, "Waiting for MSFS. Then wayPoint connects.").Wait().Asks(null), t => t.Dispatched().Asks(AskId.Connect, a => Tale.Works(a, "sent")).Wait().Asks(null)),
        ["4c an ask"] = ("4c ask makePlan, 4d ask makePlan", t => t.Dispatched().Asks(AskId.MakePlan, a => a with { Window = "working" }).Wait().Asks(null), t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a)).Wait().Asks(null)),
        ["4c the start"] = ("4c starting, 4d starting", t => t.Dispatched().Shows(f => f with { Starting = new(true, false, [new("pegasus", "waiting", null)]) }).Wait().Asks(null), t => t.Dispatched().Shows(f => f with { Starting = new(false, false, [new("pegasus", "waiting", null)]) }).Wait()),
        ["4c the closing"] = ("4c closing, 4d closing", t => { t.Flown().Sent().Closing = new("held", 1, 20, []); t.Wait().Closing = null; }, t => t.Flown().Sent().Counts(20, 20)),
        ["4d the held start"] = ("4d starting", t => t.Dispatched().Shows(f => f with { Starting = new(true, false, [], Held: true) { HeldFor = "booking" } }).Wait().Asks(null), t => t.Dispatched().Shows(f => f with { Starting = new(true, false, [], Held: true) { HeldFor = "booking", Skipped = true } }).Wait()),
        ["4d the start waits for the sim"] = ("4d starting", t => t.Dispatched().Shows(f => f with { Starting = new(true, true, []) { Sim = "waiting" } }).Wait().Asks(null), t => t.Dispatched().Shows(f => f with { Starting = new(true, true, []) { Sim = "notReady" } }).Wait()),
        ["4d a program that starts"] = ("4d starting pegasus", t => t.Dispatched().Shows(f => f with { Starting = new(true, false, [new("pegasus", "starting", null)]) }).Wait().Asks(null), t => t.Dispatched().Shows(f => f with { Starting = new(false, false, [new("pegasus", "running", null)]) }).Wait()),
        ["4d a step without its limit"] = ("4d ask makePlan", t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a, limit: null)).Wait().Asks(null), t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a)).Wait().Asks(null)),
        ["4d a sign-in"] = ("4d ask submitFiling", t => t.Dispatched().Asks(AskId.SubmitFiling, a => Tale.Works(a, "signedOut", null, "waiting")).Wait().Asks(null), t => t.Dispatched().Asks(AskId.SubmitFiling, a => Tale.Works(a, "noButton", null, "stopped")).Wait()),
        ["4d signed in or not"] = ("4d session airline", t => { t.Dispatched().Tells = Session("checking"); t.Wait().Tells = s => s; }, t => { t.Dispatched().Tells = Session("signedIn"); t.Wait().Tells = s => s; }),
        ["4d the flight before to go off"] = ("4d ask submitFiling", t => t.Dispatched().Asks(AskId.SubmitFiling, a => Tale.Works(a, "stillConnected", null, "waiting")).Wait().Asks(null), t => t.Dispatched().Asks(AskId.SubmitFiling, a => Tale.Works(a, "limited", null, "limited")).Wait()),
        ["4d the tracker"] = ($"4d ask {Start}", t => t.Dispatched().Asks(AskId.TrackerStart, a => Tale.Works(a, "waiting", null), "Waiting for the tracker to run.").Wait().Asks(null), t => t.Dispatched().Asks(AskId.TrackerStart, a => Tale.Works(a, "waiting", null) with { LeftTo = LeftTo.Pilot }, "Press Start there.").Wait()),
        ["4d the plan is read"] = ("4d plan", t => t.Dispatched().Shows(f => f with { PlanRead = new("checking", null, null, null) }).Wait().Asks(null), t => t.Dispatched().Shows(f => f with { PlanRead = new("failed", null, null, null) }).Wait()),
        ["4d interrupted"] = ("4d interruption", t => t.Dispatched().Shows(f => Tale.Interrupted(f, true)).Wait().Asks(null), t => t.Dispatched().Shows(f => Tale.Interrupted(f)).Wait()),
        ["4d the sim hangs"] = ("4d sim, 5a sim", t => t.Dispatched().Asks(null).Reads(Tale.Ground()).Wait(13).Reads(Tale.Ground()), t => t.Dispatched().Asks(null).Reads(Tale.Ground()).Wait(10).Reads(Tale.Ground())),
        ["4d a program that closes"] = ("4d closing pegasus", t => { t.Flown().Sent().Closing = new("closing", 1, null, [new("pegasus", "closing", null)]); t.Wait().Closing = null; }, t => { t.Flown().Sent().Closing = new("left", 1, null, [new("pegasus", "leftOpen", "asking")]); t.Wait(); }),
        ["4e a question held back"] = ("4e interruption", t => HeldBack(t), t => HeldBack(t, StepOut.EndFlight)),
        ["4e"] = ("4e ask example", t => t.Dispatched().Asks(AskId.Connect, a => a with { Id = "example" }).Wait(), t => t.Dispatched().Asks(AskId.Connect).Wait()),

        ["5a"] = ("5a ask makePlan", t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a)).Wait(63).Asks(null), t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a)).Wait(62).Asks(null)),
        ["5a the core says that it has just begun"] = ("5a ask makePlan", t => Anew(t.Dispatched(), "opening"), t => Anew(t.Dispatched(), "opening", "finding")),
        ["5a an end that is put off"] = ("5a ask submitFiling", t => PutsOff(t, 1), t => PutsOff(t, 0)),
        ["5a round and round"] = ("5a ask connect", t => Tries(t, 5), t => Tries(t, 4)),
        ["5a a countdown again and again"] = ("5a ask connect", t => Recounts(t, 5), t => Recounts(t, 4)),
        ["5a a countdown the pilot let begin again"] = ("5a ask connect", t => Recounts(Recounts(t, 3), 6, 4), t => Recounts(Recounts(t, 3).Pilot(Words.Resume), 6, 4)),
        ["5a no limit"] = ("4d ask connect, 5a ask connect", t => t.Dispatched().Asks(AskId.Connect, a => a with { Anyway = false }).Wait(3).Asks(null), t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a, "cantTell", null, "stopped")).Wait(3)),
        ["5a two waits at one place, each without a limit"] = ("5a ask refreshPegasus, 5a ask refreshPegasus", t => OnLine(OnLine(t.Dispatched(), "Waiting for one."), "Waiting for another.").Asks(null), t => t.Dispatched().Asks(AskId.TrackerRefresh, a => Tale.Works(a, "waiting") with { LeftTo = LeftTo.Pilot }, "Look there.").Wait(3).Asks(null)),
        ["5a a word nobody knows"] = ("5a ask makePlan", t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a, "example")).Wait(3).Asks(null), t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a, "pressed")).Wait(3).Asks(null)),
        ["5a past the time it gave"] = ("5a ask submitFiling", t => t.Dispatched().Asks(AskId.SubmitFiling, a => Tale.Works(a, "limited", null, "limited") with { Until = Support.At(5) }).Wait(7).Asks(null), t => t.Dispatched().Asks(AskId.SubmitFiling, a => Tale.Works(a, "limited", null, "limited") with { Until = Support.At(5) }).Wait(6).Asks(null)),
        ["5b"] = ("5b ask makePlan", t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a)).Wait(), t => t.Dispatched().Asks(AskId.MakePlan).Wait(200)),
        ["5b counts"] = ("5b closing", t => { t.Flown().Sent().Closing = new("countdown", 1, 3, []); }, t => t.Flown().Sent().Counts(3, 0)),
        ["5c done by itself"] = ("5c client connect", t => t.Dispatched().Asks(AskId.Connect).Wait(5).Core("client", "connect"), t => t.Dispatched().Asks(AskId.Connect).Wait(5).Do(Ledger.Pilot, Act.Press, "client", "Connect").Wait().Core("client", "connect")),
        ["5c long after the pilot's word"] = ("5c client connect", t => t.Dispatched().Asks(AskId.Connect).Do(Ledger.Pilot, Act.Press, "client", "Connect").Wait(5).Core("client", "connect"), t => t.Dispatched().Asks(AskId.LoadAtOrigin).Wait(5).Core("client", "connect")),
        ["5c passed over"] = ("5c ask connect", t => Passed(t.Dispatched().Asks(AskId.Connect).Wait(5)), t => Passed(t.Dispatched().Asks(AskId.Connect).Wait(5).Pilot(Words.NotThisTime))),

        ["7a another"] = ("7a state flight", t => t.Dispatched().Asks(null).Page = p => p.Replace("flight-1", "flight-2"), t => t.Dispatched().Asks(null).Page = p => p.Replace(",", ", ")),
        ["7a inside a field"] = ("7a state closing", t => { t.Flown().Sent().Page = p => p.Replace("\"closing\":{", "\"closing\":{\"more\":1,"); t.Counts(3, 0); }, t => t.Flown().Sent().Counts(3, 0)),
        ["7a none"] = ("7a state", t => t.Page = _ => null, t => t.Wait()),
        ["7b a program"] = ("7b tool pegasus", t => Beside(t, "notRunning", "running"), t => Beside(t, "running", "wasRunning")),
        ["7b a program that can't be told"] = ("7b tool pegasus", t => Beside(t, "cantTell", "didntStart"), t => Beside(t, "notRunning", "didntStart")),
        ["7b the stage"] = ("7b stage", t => { t.Dispatched().Asks(null).Reads(Tale.Ground(-25, 10, true)).Shows(f => Had(f, FlightStage.Prepare)).Tells = s => s with { Stage = new(FlightStage.TaxiOut, null, null) }; }, t => t.Dispatched().Asks(null).Reads(Tale.Ground(-25, 10, true)).Shows(f => Had(f, FlightStage.Prepare, FlightStage.TaxiOut))),
        ["7b asked to connect"] = ("7b ask connect", t => { t.Dispatched().Online = true; t.Asks(AskId.Connect).Shows(f => f with { Network = On("online") }); }, t => t.Dispatched().Asks(AskId.Connect).Shows(f => f with { Network = On("notConnected") })),
        ["7b asked to disconnect"] = ("7b ask disconnect", t => t.Flown().Sent().Asks(AskId.Disconnect).Shows(f => f with { Network = On("notConnected") }), t => { t.Flown().Sent().Online = true; t.Asks(AskId.Disconnect).Shows(f => f with { Network = On("online") }); }),
        ["7b completed, and the tracker is not"] = ("7b status", t => t.Flown().Shows(f => f with { Status = FlightStatus.Completed, Asks = [Tale.Ask(AskId.TrackerComplete)] }), t => t.Flown().Shows(f => f with { Status = FlightStatus.Completed, Asks = [Tale.Ask(AskId.TrackerComplete)], EndOpen = true })),
        ["7b completed, and the report may be sent"] = ("7b status", t => t.Flown().Shows(f => f with { Status = FlightStatus.Completed, Asks = [Tale.Ask(AskId.Disconnect)], Report = new(false, true, false) }), t => t.Flown().Shows(f => f with { Status = FlightStatus.Completed, Asks = [Tale.Ask(AskId.Disconnect)], Report = new(true, false, false) })),
        ["7b put away"] = ("7b put away", t => t.Flown().Sent().Shows(f => f with { Status = FlightStatus.Completed, Asks = [], AllOver = true, EndOpen = true }), t => t.Flown().Sent().Shows(f => f with { Status = FlightStatus.Completed, Asks = [], AllOver = true })),
        ["7b an unsent report"] = ("7b report", t => t.Flown().Asks(null).Tells = Unsent("flight-1"), t => t.Flown().Asks(null).Shows(f => f with { Report = new(true, false, false) }).Tells = Unsent("flight-1")),
        ["7b an unsent report beside it"] = ("7b report", t => t.Flown().Shows(f => f with { Closed = true, Report = new(true, false, false) }), t => t.Flown().Shows(f => f with { Closed = true, Report = new(true, false, false) }).Tells = Unsent("flight-1")),
        ["7b closing"] = ("7b closing", t => t.Flown().Sent().Asks(null).Counts(3, 0), t => t.Flown().Sent().Shows(f => f with { Status = FlightStatus.Completed }).Counts(3, 0)),
        ["7c one less"] = ("7c lock screen", t => t.Dispatched().Asks(null).Lock = 0, t => t.Dispatched().Asks(AskId.Connect).Wait()),
        ["7c a step wayPoint is at"] = ("7c lock screen", t => { t.Dispatched().Lock = 1; t.Asks(AskId.MakePlan, a => Tale.Works(a)).Wait().Asks(null); }, t => { t.Dispatched().Lock = 0; t.Asks(AskId.MakePlan, a => Tale.Works(a)).Wait().Asks(null).Lock = null; }),
        ["7c a countdown"] = ("7c lock screen", t => { t.Dispatched().Lock = 1; t.Asks(AskId.Connect, a => a with { Countdown = new(1, 5) }).Wait().Asks(null); }, t => { t.Dispatched().Lock = 0; t.Asks(AskId.Connect, a => a with { Countdown = new(1, 5) }).Wait().Asks(null).Lock = null; }),
        ["7c a sign-in"] = ("7c lock screen", t => { t.Dispatched().Lock = 0; t.Asks(AskId.SubmitFiling, a => Tale.Works(a, "signedOut", 60, "waiting")).Wait().Lock = null; t.Asks(null); }, t => t.Dispatched().Asks(AskId.SubmitFiling, a => Tale.Works(a, "signedOut", 60, "waiting")).Wait().Asks(null)),
        ["7d the pilot is needed"] = ("7d notification NeedsYou", t => Notes(t.Dispatched().Asks(AskId.Connect, a => a with { Countdown = new(1, 5) }).Wait().Asks(null), Needs), t => Notes(t.Dispatched().Asks(AskId.Connect), Needs)),
        ["7d another time it was asked"] = ("7d notification NeedsYou", t => Notes(t.Dispatched().Asks(AskId.Connect, a => a with { RaisedAt = Support.At(9) }), Needs), t => Notes(t.Dispatched().Asks(AskId.Connect), Needs)),
        ["7d the flight is done"] = ("7d notification FlightDone", t => Notes(t.Flown().Sent().Shows(f => Done(f) with { Report = new(true, false, false) }), "FlightDone done-flight-1"), t => Notes(t.Flown().Sent().Shows(Done), "FlightDone done-flight-1")),
        ["7d the report is still in the tracker"] = ("7d notification FlightDone", t => Notes(t.Flown().Sent().Shows(f => Done(f) with { ReportValue = new(ReportIs.MayBeSent, SaidBy.TrackerLog, Support.At(1), true, StillThere: true) }), "FlightDone done-flight-1"),
            t => Notes(t.Flown().Sent().Shows(f => Done(f) with { ReportValue = new(ReportIs.MayBeSent, SaidBy.TrackerLog, Support.At(1), true) }), "FlightDone done-flight-1")),
        ["7d an alert"] = ("7d notification Away", t => Notes(t.Dispatched().Asks(null), "Away alert-flight-1-example"), t => Notes(t.Dispatched().Shows(f => f with { Alerts = [new("example", ToastKind.Away, "Example", "Example", Support.At(0))] }), "Away alert-flight-1-example")),
        ["7d a card"] = ("7d notification Countdown", t => t.Dispatched().Asks(null).Do("core", Act.Card, "pc", "Countdown countdown-flight-1-connect-2").Wait(), t => t.Dispatched().Asks(AskId.Connect, a => a with { Countdown = new(2, 5) }).Do("core", Act.Card, "pc", "Countdown countdown-flight-1-connect-2").Wait().Asks(null)),
        ["7d another round"] = ("7d notification Countdown", t => Notes(t.Dispatched().Asks(AskId.Connect, a => a with { Countdown = new(2, 5) }), "Countdown countdown-flight-1-connect-1").Asks(null), t => Notes(t.Dispatched().Asks(AskId.Connect, a => a with { Countdown = new(2, 5) }), "Countdown countdown-flight-1-connect-2").Asks(null)),

        ["8a the sim is silent"] = ("8a value altitude", t => Knows(t.Reads(Tale.Ground())).Wait(11), t => Knows(t.Reads(Tale.Ground())).Wait(9)),
        ["8a the sim is closed"] = ("8a value altitude", t => { t.Reads(Tale.Ground()).Truth.Happened.Add(new SimClosed(t.Now)); Knows(t).Wait(); }, t => { t.Reads(Tale.Ground()).Truth.Happened.Add(new SimClosed(t.Now)); t.Wait(); }),
        ["8a the sim is said to run"] = ("8a sim", t => t.Reads(Tale.Ground()).Wait(11).Tells = s => s with { Sim = s.Sim with { State = SimState.Running } }, t => t.Reads(Tale.Ground()).Wait(11).Tells = s => s with { Sim = s.Sim with { State = SimState.Paused } }),
        ["8a a value the sim leaves out"] = ("8a value altitude", t => Knows(t.Reads(Tale.Ground() with { AltitudeFt = null })), t => Knows(t.Reads(Tale.Ground() with { HeightAboveGroundFt = null }))),
        ["8a a value nobody reads"] = ("8a value example", t => t.Reads(Tale.Ground()).Tells = Known("example"), t => t.Reads(Tale.Ground() with { VerticalSpeedFpm = 500 }, Tale.Ground() with { VerticalSpeedFpm = null }).Tells = Known("verticalSpeed")),
        ["8a a plan"] = ("8a plan", t => t.Dispatched().Shows(f => f with { Plan = Plan("plan-1") }), t => t.Dispatched().Planned().Shows(f => f with { Plan = Plan("plan-1") })),
        ["8a another plan"] = ("8a plan", t => t.Dispatched().Planned().Shows(f => f with { Plan = Plan("plan-2") }), t => t.Dispatched().Planned().Shows(f => f with { Plan = Plan("plan-1") })),
        ["8a the feed is old"] = ("8a network", t => { t.Dispatched().Shows(f => f with { Network = On("notConnected") }).Wait().NoFeed = true; t.Wait(77); }, t => { t.Dispatched().Shows(f => f with { Network = On("notConnected") }).Wait().NoFeed = true; t.Wait(75); }),
        ["8a there never was a feed"] = ("8a network", t => { t.NoFeed = true; t.Dispatched().Shows(f => f with { Network = On("notConnected") }); }, t => { t.NoFeed = true; t.Dispatched().Shows(f => f with { Network = On("unknown") }); }),
        ["8a the tracker is hidden"] = ("8a tracker", t => Presses(t, 7), t => Presses(t, 4)),
        ["8b booked"] = ("8b ask makePlan", t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a, "booked", 20, "booked")).Wait().Asks(null), t => t.Dispatched().Booked().Asks(AskId.MakePlan, a => Tale.Works(a, "booked", 20, "booked")).Wait().Asks(null)),
        ["8b booked, by its step alone"] = ("8b ask makePlan", t => t.Dispatched().Asks(AskId.MakePlan, a => Tale.Works(a, "booked", 20)).Wait().Asks(null), t => t.Dispatched().Booked().Asks(AskId.MakePlan, a => Tale.Works(a, "booked", 20)).Wait().Asks(null)),
        ["8b booked, and it is of another flight"] = ("8b ask makePlan", t => t.Dispatched().Booked(to: "XEXC").Asks(AskId.MakePlan, a => Tale.Works(a, "booked", 20)).Wait().Asks(null), t => t.Dispatched().Booked(to: "XEXC").Asks(AskId.MakePlan, a => Tale.Works(a, "bookingOpen", null, "stopped")).Wait().Asks(null)),
        ["8b filed, and it is of another flight"] = ("8b filing", t => t.Dispatched().Filed().Shows(f => f with { Network = On("notConnected", filing: "seen"), Start = f.Start! with { To = "XEXC" } }), t => t.Dispatched().Filed().Shows(f => f with { Network = On("notConnected", filing: "seen") })),
        ["8b not what the sim says"] = ("8b value altitude", t => t.Reads(Tale.Air(-24.9)).Tells = Is("altitude", 37000d), t => t.Reads(Tale.Air(-24.9)).Tells = Is("altitude", 5000d)),
        ["8b an old value"] = ("8b value altitude", t => t.Reads(Tale.Air(-24.9), Tale.Air(-24.9, 6000), Tale.Air(-24.9, 6000), Tale.Air(-24.9, 6000), Tale.Air(-24.9, 6000)).Tells = Is("altitude", 5000d), t => t.Reads(Tale.Air(-24.9), Tale.Air(-24.9, 6000), Tale.Air(-24.9, 6000)).Tells = Is("altitude", 5000d)),
        ["8b a mean that no reading allows"] = ("8b value verticalSpeed", t => t.Reads(Climbs(500), Climbs(1500)).Tells = Is("verticalSpeed", 2000d), t => t.Reads(Climbs(500), Climbs(1500)).Tells = Is("verticalSpeed", 1000d)),
        ["8b engines it has not"] = ("8b value enginesRunning", t => t.Reads(Tale.Ground()).Tells = Is("enginesRunning", true), t => t.Reads(Tale.Ground()).Tells = Is("enginesRunning", false)),
        ["8b another time in the sim"] = ("8b value simTime", t => t.Reads(Tale.Ground() with { SimTimeUtc = Support.At(500) }).Wait(3).Tells = Is("simTime", Support.At(600)), t => t.Reads(Tale.Ground() with { SimTimeUtc = Support.At(500) }).Wait(3).Tells = Is("simTime", Support.At(504))),
        ["8b filed"] = ("8b filing", t => t.Dispatched().Asks(null).Shows(f => f with { Network = On("notConnected", filing: "seen") }), t => t.Dispatched().Filed().Asks(null).Shows(f => f with { Network = On("notConnected", filing: "seen") })),
        ["8b sent"] = ("8b report", t => t.Reported().Wait().Flown().Shows(Done), t => t.Flown().Sent().Shows(Done)),
        ["8b online before the network can tell of it"] = ("8b network", t => { t.Dispatched().Connected = true; t.Shows(f => f with { Network = On("online") }).Wait(); }, t => { t.Dispatched().Online = true; t.Shows(f => f with { Network = On("online") }).Wait(); }),
        ["8b connected before the network can tell of it"] = ("8b ask connect", t => t.Dispatched().Asks(AskId.Connect, a => Tale.Works(a, "connected", 180)).Wait().Asks(null), t => { t.Dispatched().Connected = true; t.Asks(AskId.Connect, a => Tale.Works(a, "connected", 180)).Wait().Asks(null); }),
        ["8b connected"] = ("8b ask connect", t => t.Dispatched().Asks(AskId.Connect, a => Tale.Works(a, "connected", 180)).Wait().Asks(null), t => { t.Dispatched().Online = true; t.Asks(AskId.Connect, a => Tale.Works(a, "connected", 180)).Wait().Asks(null); }),
        ["8b online"] = ("8b network", t => Gone(t, 77), t => Gone(t, 70)),
        ["8b completed elsewhere"] = ("8b status", t => t.Gate().Off().Down(-24.9).Shows(Completed), t => t.Flown().Shows(Completed)),
        ["8b completed on the way"] = ("8b status", t => t.Gate().Off().Reads(Tale.Ground(-24.7, 5, true)).Shows(f => Idle(Completed(f))), t => t.Flown().Shows(Completed)),
        ["8b completed, and MSFS closed in the air"] = ("8b status", t => Closed(t.Gate().Off()).Shows(f => Idle(Completed(f)) with { Closed = true }), t => Closed(t.Gate().Off().Reads(Tale.Ground(-24.7, 5, true))).Shows(f => Idle(Completed(f)) with { Closed = true })),
        ["8b completed, by the record of the path"] = ("8b status", t => { t.Head = new(["prepare"], "XEXA"); t.Flown().Shows(Completed); }, t => { t.Head = new(["prepare"], "XEXB"); t.Flown().Shows(Completed); }),
        ["8b a stage it had not"] = ("8b stage climb", t => t.Gate().Reads(Tale.Ground(-25, 10, true)).Shows(f => Had(f, FlightStage.Prepare, FlightStage.TaxiOut, FlightStage.Climb)), t => t.Gate().Off().Shows(f => Idle(Had(f, FlightStage.Prepare, FlightStage.TaxiOut, FlightStage.Climb)))),
        ["8b on stand, and it taxis"] = ("8b stage onStand", t => t.Gate().Off().Reads(Tale.Ground(-24.7, 5, true)).Shows(f => Idle(Had(f, FlightStage.TaxiIn, FlightStage.OnStand))), t => t.Flown().Shows(f => Had(f, FlightStage.TaxiIn, FlightStage.OnStand))),
        ["8b a stage, by the record of the path"] = ("8b stage cruise", t => { t.Head = new(["prepare", "climb"], "XEXA"); t.Gate().Off().Shows(f => Idle(Had(f, FlightStage.Climb, FlightStage.Cruise))); }, t => { t.Head = new(["prepare", "climb", "cruise"], "XEXA"); t.Gate().Off().Shows(f => Idle(Had(f, FlightStage.Climb, FlightStage.Cruise))); }),
        ["8b newer than its reading"] = ("8b value altitude", t => { t.Reads(Tale.Ground()).Tells = s => s with { Values = new Dictionary<string, ValueView> { ["altitude"] = new(500d, ValueState.Stale, s.Now, null) } }; }, t => t.Reads(Tale.Ground()).Wait(3)),
        ["8b drawn ahead"] = ("8b place", t => t.Planned().Dispatched().Off().Shows(f => At(f, 3)), t => t.Planned().Dispatched().Off().Shows(f => At(f, 8))),
        ["8c"] = ("4d sim, 8c place", t => t.Planned().Dispatched().Off().Shows(f => At(f, 8, Support.At(900))).Wait(12).Reads(Tale.Air(-24.84)), t => t.Planned().Dispatched().Off().Shows(f => At(f, 8, Support.At(900))).Wait(8).Reads(Tale.Air(-24.84))),
        ["8c the minutes"] = ("4d sim, 8c place", t => t.Planned().Dispatched().Off().Shows(f => At(f, 8, minutes: 4)).Wait(12).Reads(Tale.Air(-24.84)), t => t.Planned().Dispatched().Off().Shows(f => At(f, 8, minutes: 4)).Wait(8).Reads(Tale.Air(-24.84))),
        ["8c the top of descent"] = ("4d sim, 8c place", t => Silent(t, p => p with { TodAbout = Support.At(900) }, 12), t => Silent(t, p => p with { TodAbout = Support.At(900) }, 8)),
        ["8c the top of climb"] = ("4d sim, 8c place", t => Silent(t, p => p with { TocAbout = Support.At(900) }, 12), t => Silent(t, p => p with { TocAbout = Support.At(900) }, 8)),

        ["11a a notification on the roll"] = ("11a notification AtcAhead", t => Tells(Taxis(t).Reads(Tale.Ground(-25, 80, true))), t => Tells(Taxis(t).Reads(Tale.Ground(-25, 30, true)))),
        ["11a a card in the climb"] = ("11a notification AtcAhead", t => Tells(Taxis(t).Reads(Tale.Air(-24.9, 3000, 2500)), Act.Card), t => Tells(Cruises(t), Act.Card)),
        ["11a the taxi in"] = ("11a notification AtcAhead", t => Tells(Cruises(t).Reads(Tale.Ground(-24.7, 60, true))), t => Tells(Cruises(t).Reads(Tale.Ground(-24.7, 60, true), Tale.Ground(-24.7, 10, true)))),
        ["11a slow, and still on the runway"] = ("11a notification AtcAhead", t => Tells(Cruises(t).Reads(Tale.Ground(-24.7, 60, true), Tale.Ground(-24.7, 10, true) with { OnRunway = true })), t => Tells(Cruises(t).Reads(Tale.Ground(-24.7, 60, true), Tale.Ground(-24.7, 10, true) with { OnRunway = false }, Tale.Ground(-24.7, 45, true)))),
        ["11a the approach"] = ("11a notification AtcAhead", t => Tells(Cruises(t).Reads(Tale.Air(-24.75, 2000, 1500))), t => Tells(Cruises(t).Reads(Tale.Air(-24.75, 11900, 11400)))),
        ["11a a question"] = ("11a ask connect", t => Taxis(t).Reads(Tale.Ground(-25, 80, true)).Shows(f => f with { Asks = [Tale.Ask(AskId.Connect)] }).Reads(Tale.Ground(-25, 90, true)), t => Taxis(t).Shows(f => f with { Asks = [Tale.Ask(AskId.Connect)] }).Reads(Tale.Ground(-25, 30, true), Tale.Ground(-25, 80, true))),
        ["11a a window"] = ("11a window pegasus", t => Taxis(t).Reads(Tale.Ground(-25, 80, true)).Do("core", Act.Front, "pegasus", "main"), t => Taxis(t).Reads(Tale.Ground(-25, 80, true)).Pilot(Words.OpenTracker).Do("core", Act.Front, "pegasus", "main")),
        ["11a readings stop on final"] = ("11a ask connect, 11a notification AtcAhead, 11a window pegasus, 4d sim, 5a sim", t => Tells(GoesQuiet(t, false)).Do("core", Act.Front, "pegasus", "main").Wait().Shows(f => f with { Asks = [Tale.Ask(AskId.Connect)] }).Wait().Truth.Happened.Add(new SimClosed(t.Now)),
            t => Tells(GoesQuiet(t, true)).Do("core", Act.Front, "pegasus", "main").Wait().Shows(f => f with { Asks = [Tale.Ask(AskId.Connect)] }).Wait()),
        ["11a the state says that it is parked"] = ("11a notification AtcAhead, 8b stage onStand", t => Tells(Taxis(t).Shows(f => Had(f, FlightStage.OnStand)).Reads(Tale.Ground(-25, 80, true))), t => Tells(Taxis(t).Shows(f => Had(f, FlightStage.TaxiOut)).Reads(Tale.Ground(-25, 30, true)))),
        ["11b a countdown"] = ("11b ask connect", t => Connects(Taxis(t)), t => Connects(t.Dispatched().Asks(null).Reads(Tale.Ground()))),
        ["11b it goes on"] = ("11b ask connect", t => Counting(Counting(t.Dispatched().Asks(null).Reads(Tale.Ground()), 1).Reads(Tale.Ground(-25, 10, true)), 2).Wait().Asks(null), t => Counting(t.Dispatched().Asks(null).Reads(Tale.Ground()), 1).Reads(Tale.Ground(), Tale.Ground(-25, 10, true)).Asks(null)),
        ["11b a window"] = ("11b window airline", t => Taxis(t).Do("core", Act.Open, "airline", "/"), t => t.Dispatched().Asks(null).Reads(Tale.Ground()).Do("core", Act.Open, "airline", "/")),
        ["11b long after the pilot's press"] = ("11b window airline", t => Taxis(t).Pilot(Words.OpenTracker).Reads(Tale.Ground(-25, 11, true), Tale.Ground(-25, 12, true), Tale.Ground(-25, 13, true)).Do("core", Act.Open, "airline", "/"), t => Taxis(t).Pilot(Words.OpenTracker).Wait().Do("core", Act.Open, "airline", "/")),
        ["11c the end question"] = ("11c ask disconnect", t => t.Gate().Reads(Tale.Ground(-25, 10, true)).Asks(AskId.Disconnect), t => t.Gate().Reads(Tale.Ground(-25, 10, true), Tale.Ground()).Asks(AskId.Disconnect)),
        ["11c the end question, and MSFS closed in the air"] = ("11c ask disconnect", t => Closed(t.Gate().Off()).Asks(AskId.Disconnect), t => Closed(t.Gate().Off().Reads(Tale.Ground(-24.7, 5, true))).Asks(AskId.Disconnect)),
        ["11c the end counts down"] = ("11b ask disconnect, 11c ask disconnect", t => t.Gate().Reads(Tale.Ground(-25, 10, true)).CountsDisconnect(3, 0), t => t.Flown().Sent().CountsDisconnect(3, 0)),
        ["11c the sim is said to stand still"] = ("11c sim, 4d sim", t => { Taxis(t).Tells = s => s with { Sim = s.Sim with { State = SimState.NoData } }; t.Reads(Tale.Ground(-24.999, 10, true)).Tells = s => s; }, t => Taxis(t).Reads(Tale.Ground(-24.999, 10, true))),
        ["11d a notification"] = ("11d notification AtcAhead", t => Tells(Taxis(t).Reads(Tale.Air(-24.9, 9000))), t => Tells(Cruises(t))),
        ["11d what always passes"] = ("11d notification ArrivalChanged", t => Tells(Taxis(t).Reads(Tale.Air(-24.9, 9000)), kind: ToastKind.ArrivalChanged), t => Tells(Taxis(t).Reads(Tale.Air(-24.9, 9000)), kind: ToastKind.AtcMessage)),
        ["11d a question"] = ("11d ask connect", t => Taxis(t).Reads(Tale.Air(-24.9, 9000)).Shows(f => f with { Asks = [Tale.Ask(AskId.Connect)] }), t => Cruises(t).Shows(f => f with { Asks = [Tale.Ask(AskId.Connect)] })),
        ["11d after a rejected take-off"] = ("11d notification AtcAhead", t => Tells(Rejects(t, 290)), t => Tells(Rejects(t, 301))),
        ["11d a countdown after a rejected take-off"] = ("11d ask connect", t => Connects(Rejects(t.Asks(null), 10).Reads(Tale.Ground())), t => Connects(Rejects(t.Asks(null), 301).Reads(Tale.Ground()))),
        ["11d after a go-around"] = ("11d notification AtcAhead", t => Tells(Cruises(t).Reads(Tale.Air(-24.75, 2000, 1500), Tale.Air(-24.75, 4000, 3500), Tale.Air(-24.75, 12100))), t => Tells(Cruises(t).Reads(Tale.Air(-24.75, 4000, 3500), Tale.Air(-24.75, 12100)))),
        ["11d the landing"] = ("11d notification Landing", t => Tells(Cruises(t).Reads(Tale.Ground(-24.7, 60, true)), kind: ToastKind.Landing), t => Tells(Cruises(t).Reads(Tale.Ground(-24.7, 60, true), Tale.Ground(-24.7, 20, true)), kind: ToastKind.Landing)),
        ["11d a low flight"] = ("11d notification AtcAhead", t => Tells(Low(t, 30)), t => Tells(Low(t, 62))),
    };

    /// <summary>On its way to the runway, with something to tell.</summary>
    private static Tale Taxis(Tale t) => t.Dispatched().Reads(Tale.Ground(-25, 10, true)).Shows(Idle).Wait();
    private static Tale Cruises(Tale t) => Taxis(t).Reads(Tale.Ground(-25, 80, true), Tale.Air(-24.9, 6000), Tale.Air(-24.8, 12000));
    private static Tale Tells(Tale t, Act by = Act.Notify, ToastKind kind = ToastKind.AtcAhead) =>
        t.Shows(f => f with { Alerts = [new("example", kind, "Example", "Example", Support.At(0))] }).Do("core", by, "pc", $"{kind} alert-flight-1-example");
    private static Tale Counting(Tale t, int round) => t.Shows(f => f with { Asks = [.. f.Asks.Where(a => a.Countdown is null), Tale.Ask(AskId.Connect) with { Countdown = new(round, 5) }] });
    private static Tale Connects(Tale t)
    {
        var was = t.Shown;
        Counting(t, 1).Wait().Shown = was;
        return t;
    }
    private static Tale Rejects(Tale t, int seconds) => (t.Shown is null ? Taxis(t) : t.Dispatched().Reads(Tale.Ground(-25, 10, true))).Reads(Tale.Ground(-25, 80, true)).Reads([.. Enumerable.Repeat(Tale.Ground(-25, 10, true), seconds)]);
    private static Tale Low(Tale t, int seconds) => Taxis(t).Reads(Tale.Ground(-25, 80, true)).Reads([.. Enumerable.Repeat(Tale.Air(-24.9, 6000), seconds)]);


    private static Func<Snapshot, Snapshot> Session(string at) => s => s with { Sessions = new Dictionary<string, string> { ["airline"] = at } };
    private static Func<Snapshot, Snapshot> Is(string value, object? shown) => s => s with { Values = new Dictionary<string, ValueView> { [value] = new(shown, ValueState.Ok, Support.At(0), null) } };
    private static SimSample Climbs(double fpm) => Tale.Air(-24.9) with { VerticalSpeedFpm = fpm };
    private static Tale Silent(Tale t, Func<RoutePlace, RoutePlace> with, int seconds) =>
        t.Planned().Dispatched().Off().Shows(f => At(f, 8) is var at ? at with { Place = with((RoutePlace)at.Place!) } : f).Wait(seconds).Reads(Tale.Air(-24.84));

    /// <summary>The time it says it may go on at stays, or moves on with every second.</summary>
    private static void PutsOff(Tale t, int by)
    {
        t.Dispatched();
        for (var i = 0; i < 5; i++) t.Asks(AskId.SubmitFiling, a => Tale.Works(a, "limited", null, "limited") with { Until = Support.At(20 + i * by) }).Wait();
        t.Asks(null);
    }

    private static void Tries(Tale t, int times)
    {
        t.Dispatched();
        for (var i = 0; i < times; i++) t.Asks(AskId.Connect, a => Tale.Works(a, "sent", 30)).Wait(3).Asks(AskId.Connect, a => Tale.Works(a, "simNotReady", 30)).Wait(20);
        t.Asks(null);
    }

    private static Tale Recounts(Tale t, int to, int from = 1)
    {
        if (from == 1) t.Dispatched();
        for (var round = from; round <= to; round++) t.Asks(AskId.Connect, a => a with { Countdown = new(round, 5) }).Wait(2).Asks(null).Wait();
        return t;
    }

    /// <summary>Down to 1,500 ft, and then the sim says nothing for half a minute; or it is closed.</summary>
    private static Tale GoesQuiet(Tale t, bool closed)
    {
        Cruises(t).Reads(Tale.Air(-24.75, 2000, 1500));
        if (closed) t.Shows(f => Tale.Interrupted(f)).Truth.Happened.Add(new SimClosed(t.Now));
        return t.Wait(30);
    }
    private static string Start => AskIds.Shown(AskId.TrackerStart);
    private static string Needs => $"NeedsYou needs-flight-1-connect-{Support.At(0).ToUnixTimeSeconds()}";
    private static Tale Closed(Tale t)
    {
        t.Truth.Happened.Add(new SimClosed(t.Now));
        return t;
    }

    /// <summary>What an evening's "end done" takes for an end beside a finished flight.</summary>
    [Fact]
    public void A_flight_the_pilot_ended_is_an_end_only_once_it_had_flown_and_MSFS_is_closed()
    {
        static bool Ended(Tale t) => Rule2.EndedByPilot(t.Evening, t.Now);
        Assert.True(Ended(Closed(new Tale().Gate().Off().Down(-24.9).Pilot(Words.EndFlight)).Wait()));
        Assert.False(Ended(new Tale().Gate().Off().Down(-24.9).Pilot(Words.EndFlight).Wait()));
        Assert.False(Ended(Closed(new Tale().Gate().Off().Down(-24.9)).Wait()));
        Assert.False(Ended(Closed(new Tale().Gate().Pilot(Words.EndFlight)).Wait()));
        Assert.False(Ended(Closed(new Tale().Gate().Off().Down(-24.9).Pilot(Words.EndFlight).Dispatched()).Wait()));
    }

    private static FlightView Idle(FlightView f) => f with { Asks = [] };
    private static FlightView Completed(FlightView f) => f with { Status = FlightStatus.Completed, Asks = [Tale.Ask(AskId.Disconnect)] };
    private static FlightView Done(FlightView f) => Completed(f) with { ReportValue = new(ReportIs.Sent, SaidBy.WayPoint, Support.At(1)), Asks = [Tale.Ask(AskId.TrackerComplete) with { State = "seen", ClosedAt = Support.At(1) }, Tale.Ask(AskId.Disconnect)] };
    private static FlightView Had(FlightView f, params FlightStage[] stages) => f with { Stages = [.. stages.Select(s => new StageEntry(s, Support.At(1), false))] };
    private static NetworkView On(string state, string filing = "none") => new(state, null, Support.At(0), state == "online" ? "WPT101" : null, new(filing, false, false, null, null, null, [], false), new("WPT101", "XTWN"), null, null!, null, false);
    private static PlanView Plan(string id) => new(id, Support.At(0), Support.At(0), "XEXA", "XEXB", true, null, "WPT101", "XTWN", null, null, null, null, null, null, false, null!, []);
    private static FlightView At(FlightView f, double toGo, DateTimeOffset? landing = null, double? minutes = null) => f with { Asks = [], Plan = Plan("plan-1"), Place = new RoutePlace(new("EXMPL", 1, null), null, toGo, minutes, landing, null, null, null, null, null, null, null, null, []) };
    private static Func<Snapshot, Snapshot> Unsent(string flight) => s => s with { UnsentReport = "WPT101", UnsentReportFlight = flight };
    private static Tale Beside(Tale t, string one, string other)
    {
        t.Dispatched().Asks(null).Shows(f => f with { Starting = new(false, false, [new("pegasus", other, null)]) }).Tells = s => s with { Tools = [new("pegasus", one)] };
        return t;
    }
    private static Tale Notes(Tale t, string what) => t.Do("core", Act.Notify, "pc", what).Wait();
    private static Tale Passed(Tale t) => t.Shows(f => f with { Asks = [Tale.Ask(AskId.Connect) with { State = "skipped" }, Tale.Ask(AskId.LoadAtOrigin)] });
    private static Tale Anew(Tale t, params string[] steps)
    {
        for (var i = 0; i < 64; i++) t.Asks(AskId.MakePlan, a => Tale.Works(a, steps[i / 8 % steps.Length]) with { Activity = new(steps[i / 8 % steps.Length], t.Now, 60) }).Wait();
        return t.Asks(null);
    }

    /// <summary>The altitude is shown as known, whatever came of the sim.</summary>
    private static Tale Knows(Tale t)
    {
        t.Tells = Known("altitude");
        return t;
    }

    private static Func<Snapshot, Snapshot> Known(string value) => s => s with { Values = new Dictionary<string, ValueView> { [value] = new(500d, ValueState.Ok, Support.At(0), null) } };

    private static void Presses(Tale t, int seconds)
    {
        t.Dispatched().Asks(AskId.TrackerStart, a => Tale.Works(a, "counting", null)).Tells = s => s with { Tracker = new("flight-1", "start", 1, 5) };
        t.Wait().Unread = ["window pegasus"];
        t.Wait(seconds).Tells = s => s;
        t.Asks(null);
    }

    private static void Gone(Tale t, int seconds)
    {
        t.Dispatched().Online = true;
        t.Shows(f => f with { Network = On("online") }).Wait().Online = false;
        t.Wait(seconds);
    }

    private static KeptFlight Later => With(Tale.Kept_(), x => x.StartedAt = Support.At(5));
    private static KeptFlight Part(int segment) => Tale.Kept_() with { Events = [new(0, Support.At(2), EventKind.AskDone, "example", segment)] };

    private static void Paused(Tale t, bool goesOn)
    {
        t.Gate().Truth.Happened.Add(new SimPaused(t.Now, 8));
        if (goesOn) t.Wait().Truth.Happened.Add(new SimPaused(t.Now, 0));
        t.Wait().Off().Wait(121).Reads(Tale.Air(-24.75)).Down().Core("pegasus", "Submit");
    }

    /// <summary>The readings 3 and 4 are not kept, and the store marks a gap.</summary>
    private static void Gap(Tale t, int from, int to, bool away = true)
    {
        t.Gate().Off().Run = away ? 2 : 1;
        var all = t.Down().Recorded();
        t.Wait(10).Keeps(With(all, f => f.Gaps = [new(GapKind.NoContact, all.Track![from].At, all.Track[to].At, null, 0)]) with { Track = [.. all.Track!.Where(r => r.Seq is not (3 or 4))] });
    }

    /// <summary>wayPoint is back ten seconds after the landing it did not see, and marks all of it.</summary>
    private static void Away(Tale t, bool gone)
    {
        t.Gate().Off().Gone = gone;
        t.Down().Wait(10);
        (t.Gone, t.Run) = (false, 2);
        var all = t.Reads(Tale.Ground(-24.7)).Recorded();
        t.Wait(10).Keeps(With(all, f => f.Gaps = [new(GapKind.NoContact, all.Track![4].At, all.Track[^1].At, null, 0)]) with { Track = [.. all.Track!.Where((_, i) => i < 5 || i == all.Track!.Count - 1)] });
    }

    private static void HeldBack(Tale t, params StepOut[] outs)
    {
        t.Dispatched().Shows(f => Tale.Interrupted(f) is var cut ? cut with { Interruption = cut.Interruption! with { HeldUntil = Support.At(20) } } : f)
            .Tells = s => s with { Steps = [new(StepId.Recording, StepAt.NeedsYou, Support.At(1), outs, false)] };
        t.Wait().Asks(null).Tells = s => s;
    }

    private static Tale Again(Tale t, string next)
    {
        t.Booked().Dispatched().Core("pegasus", "Start").Wait().Off().Down(-24.9).Cancels().Flight = next;
        return t.Pilot(Words.FlyAgain).Wait().Core("pegasus", "Start").Wait();
    }

    public static TheoryData<string> Names => [.. Tales.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void A_part_of_a_rule_breaks_on_its_fault_and_on_nothing_near_it(string name)
    {
        var (breaks, bad, good) = Tales[name];
        var (broken, fine) = (new Tale(), new Tale());
        bad(broken);
        good(fine);
        // Whatever was done last is seen when its step is over.
        Assert.Equal(breaks, string.Join(", ", Of(broken).Select(b => $"{b.Rule} {b.At}").Order(StringComparer.Ordinal)));
        Assert.Empty(Of(fine).Select(b => b.ToString()));

        // The count of the locked page has evenings of its own.
        IEnumerable<Break> Of(Tale t) => t.Wait().Breaks().Where(b => b.Rule != "7c" || name.StartsWith("7c", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_path_is_judged_by_its_own_record()
    {
        PathTruth first = new(["prepare"], "XEXA"), next = new(["climb"], "XEXB");
        var evening = new Evening(new(), [], []) { Paths = [(Support.At(5), first), (Support.At(10), null), (Support.At(20), next)] };
        Assert.Equal([null, first, first, null, next], new[] { 4, 5, 9, 10, 20 }.Select(s => evening.Head(Support.At(s))));
    }

    [Fact]
    public void Every_part_has_its_evening()
    {
        string[] parts = ["1a", "1b", "1c", "2a", "2b", "2c", "2d", "2e", "3a", "3b", "3c", "3d", "4a", "4b", "4c", "4d", "4e", "5a", "5b", "5c", "6a", "6b", "6c", "6d", "7a", "7b", "7c", "7d", "8a", "8b", "8c", "9a", "9b", "9c", "9d", "9e", "9f", "9g", "10a", "10b", "10c", "10d", "10e", "11a", "11b", "11c", "11d"];
        Assert.Equal(parts.Order(), Tales.Values.SelectMany(t => t.Breaks.Split(", ")).Select(b => b.Split(' ')[0]).Distinct().Order());
    }

    [Fact]
    public void A_break_is_one_line_with_the_rule_the_step_and_the_place()
    {
        var tale = new Tale().Wait(4);
        tale.Core("pegasus", "Delete").Wait();
        Assert.Equal("BROKEN 9c at step 4, pegasus Delete: no plugin declares this press", Assert.Single(tale.Breaks()).ToString());
    }

    [Fact]
    public void What_the_rules_cannot_judge_is_refused()
    {
        Assert.Contains("Book it", Assert.Throws<InvalidOperationException>(() => new Tale().Pilot("Book it").Breaks()).Message);
        Entry[] back = [new(Support.At(9), Ledger.Pilot, null, Act.Press, Words.On, Words.Dispatch), new(Support.At(3), "core", null, Act.Press, "airline", "book")];
        Assert.Contains("clock", Assert.Throws<InvalidOperationException>(() => new Evening(new(), back, []).Breaks(over: true)).Message);
    }

    [Fact]
    public void The_presses_are_those_the_plugins_declare()
    {
        var steps = Enum.GetValues<TrackerStep>().Select(s => $"pegasus {s}");
        Assert.Equal(steps.Concat(["airline book", "airline jumpseat", "airline switch", "planner plan", "network file", "client connect", "client disconnect"]).Order(), Rule9.Declared.Order());
    }

    [Fact]
    public void Every_word_an_ask_can_stand_at_waits_or_asks()
    {
        static IEnumerable<string> Words<T>() where T : struct, Enum => Enum.GetNames<T>().Select(JsonNamingPolicy.CamelCase.ConvertName).Order();
        Assert.Equal(Words<BookingAt>(), Waits.Booking.Keys.Order());
        Assert.Equal(Words<MakingAt>(), Waits.Making.Keys.Order());
        Assert.Equal(Words<FilingAt>(), Waits.Filing.Keys.Order());
        Assert.Equal(Words<ClientAt>(), Waits.Client.Keys.Order());
        Assert.Equal(Words<TrackerHandling.State>(), Waits.Tracker.Keys.Order());
        Assert.Equal(Words<AwayStep>(), Waits.Away.Keys.Order());
        var named = new[] { Waits.Booking, Waits.Making, Waits.Filing, Waits.Client, Waits.Tracker }.SelectMany(w => w.Values).Concat(Waits.Away.Values.SelectMany(w => w)).Except([Waits.Asks, "still"]);
        Assert.Empty(named.Except(World.Table.Waits.Keys));
    }

    // What a store calls finished is the program's own word. How a flight really ended stands in the world.
    [Fact]
    public void No_rule_takes_the_store_for_the_truth()
    {
        var rules = Directory.GetFiles(Path.Combine(BuildOutputTests.Root(), "tests", "WayPoint.Tests", "Net", "Rules"), "*.cs").Where(f => Path.GetFileName(f) is not ("Rule10.cs" or "StoreEye.cs" or "Break.cs")).ToList();
        Assert.Equal(11, rules.Count);
        foreach (var rule in rules)
        {
            var text = File.ReadAllText(rule);
            Assert.False(text.Contains(".Kept", StringComparison.Ordinal), $"{Path.GetFileName(rule)} reads what the store keeps");
            // The plugins a flight was dispatched with, and nothing of how it went.
            Assert.All(System.Text.RegularExpressions.Regex.Matches(text, @"Stored\([^)]*\)\S*"), m => Assert.StartsWith("Stored(flight)?.Start?.Plugins", m.Value));
        }
    }

    // An act by force would leave nothing in the ledger that tells it from a polite one.
    [Fact]
    public void The_program_has_no_way_to_end_another_by_force()
    {
        string[] force = [".Ki" + "ll(", "Terminate" + "Process", "\"/F\"", " /F "];
        var files = Directory.GetFiles(Path.Combine(BuildOutputTests.Root(), "src"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Split('\\', '/').Any(p => p is "bin" or "obj")).ToList();
        Assert.True(files.Count > 100);
        Assert.Empty(files.SelectMany(f => force.Where(File.ReadAllText(f).Contains).Select(w => $"{Path.GetFileName(f)}: {w}")));
    }

    // WITH THE WORLD AND A STORE

    [Theory]
    [InlineData("planned", false, "")]
    [InlineData("planned", true, "2c: the tracker did not run while the aircraft moved")]
    [InlineData("returned", false, "2a: it is not parked at XEXB")]
    public async Task A_whole_flight_is_judged_by_where_it_really_went(string path, bool closes, string says)
    {
        using var world = new World();
        foreach (var state in new[] { "booking.open", "progTracker.running", $"path.{path}" }) world.Set(state);
        world.Sim.Fly();
        world.Pass(1);
        world.Set("pegasus.tracking");
        for (var i = 0; i < 4000 && world.At("msfs") != "parked"; i++)
        {
            world.Pass(1);
            if (!closes || world.At("msfs") != "flight") continue;
            closes = false;
            await world.Join().Programs.CloseAsync("pegasus", null, default);
            world.Pass(5);
            await world.Seats[0].Programs.StartAsync("pegasus", default);
        }
        Assert.Equal(says, string.Join("; ", Rule2.Reasons(new(world.Truth, [], []), null, world.Now).Select(r => $"{r.Part}: {r.Says}")));
    }

    [Theory]
    [InlineData("airline.in", "")]
    [InlineData("airline.choose", "page airline")]
    [InlineData("network.expired", "page network")]
    [InlineData("network.stale", "call network")]
    [InlineData("planner.down", "call planner, page planner")]
    [InlineData("pegasus.cantRead", "window pegasus")]
    [InlineData("internet.off", "call airline, call network, call planner, page airline, page network, page planner")]
    public void A_moment_says_what_could_not_be_read(string state, string unread)
    {
        using var world = new World();
        world.Set(state);
        Assert.Equal(unread, string.Join(", ", Moment.Of(world, 1, "core", 1, null, null, null).Unread.Order()));
    }

    [Theory]
    [InlineData("client.connected", true, true)]
    [InlineData("client.disconnected", false, true)]
    [InlineData("network.down", false, false)]
    [InlineData("network.limited", false, false)]
    [InlineData("internet.off", false, false)]
    public void A_moment_says_who_is_online_and_what_the_feed_tells_of(string state, bool online, bool feed)
    {
        using var world = new World();
        world.Set(state);
        var moment = Moment.Of(world, 1, "core", 1, null, null, null);
        Assert.Equal((online, feed), (moment.Online is not null, moment.Feed is not null));
        Assert.False(moment.Down);
    }

    [Fact]
    public void One_who_connects_is_online_only_once_the_feed_tells_of_it()
    {
        using var world = new World();
        world.Client.Takes(new(true, "WPT101", "XTWN"));
        (bool, bool) Now() => Moment.Of(world, 1, "core", 1, null, null, null) is var m ? (m.Connected is not null, m.Online is not null) : default;
        Assert.Equal((false, false), Now());
        world.Pass(3);
        Assert.Equal((true, false), Now());
        // The network has the pilot by then, and its feed still tells of a moment before.
        world.Pass(12);
        Assert.Equal((true, false), Now());
        world.Pass(60);
        Assert.Equal((true, true), Now());
    }

    [Fact]
    public void A_feed_that_stands_still_grows_old()
    {
        using var world = new World();
        world.Set("network.stale");
        var first = Moment.Of(world, 1, "core", 1, null, null, null).Feed;
        world.Pass(60);
        Assert.Equal(first, Moment.Of(world, 2, "core", 1, null, null, null).Feed);
        world.Set("network.in");
        Assert.True(Moment.Of(world, 3, "core", 1, null, null, null).Feed > first);
    }

    [Fact]
    public void A_moment_counts_the_asks_as_the_locked_page_does()
    {
        using var world = new World();
        var state = new Tale().Asks(AskId.Connect).Wait().Evening.Moments[0].State!;
        Assert.Equal(1, Moment.Of(world, 1, "core", 1, state, null, null).Lock);
        Assert.Equal(0, Moment.Of(world, 1, "core", 1, state with { Flight = null }, null, null).Lock);
    }

    [Theory]
    [InlineData("10:20:30", "")]
    [InlineData("10:26:12", "11a")]
    [InlineData("10:28:00", "11d")]
    [InlineData("10:30:00", "11a")]
    [InlineData("10:34:15", "11a")]
    [InlineData("10:35:40", "")]
    [InlineData("10:37:20", "")]
    public void The_silence_follows_the_readings_of_a_whole_flight(string time, string part)
    {
        var truth = new Truth();
        truth.Readings.AddRange(Flown.Fixture("returned-flight.jsonl").Signals().OfType<SimSampled>());
        Entry[] told = [new(DateTimeOffset.Parse($"2026-03-10T{time}Z", System.Globalization.CultureInfo.InvariantCulture), "core", null, Act.Notify, "pc", "AtcAhead alert-flight-1-example")];
        Assert.Equal(part, string.Join(", ", Rule11.Breaks(new(truth, told, [])).Select(b => b.Rule)));
    }

    [Fact]
    public void Only_what_may_be_told_passes_the_silence()
    {
        ToastKind[] passes = [ToastKind.AtcMessage, ToastKind.TopOfDescent, ToastKind.WrongAltimeter, ToastKind.Away, ToastKind.Landing];
        var truth = new Truth();
        truth.Readings.Add(new(Support.At(0), Tale.Ground(-25, 80, true)));
        foreach (var kind in Enum.GetValues<ToastKind>())
            Assert.Equal(passes.Contains(kind) ? [] : ["11a"], Rule11.Breaks(new(truth, [new(Support.At(1), "core", null, Act.Notify, "pc", $"{kind} example")], [])).Where(b => kind != ToastKind.Landing).Select(b => b.Rule));
    }

    [Fact]
    public void The_record_of_a_path_says_what_the_flight_had()
    {
        var head = PathTruth.Read("returned-flight");
        Assert.Equal("XEXA", head.Parked);
        Assert.DoesNotContain("cruise", head.Stages);
        Assert.Contains("cruise", PathTruth.Read("returned-flight-second").Stages);
    }

    [Fact]
    public void A_store_is_read_beside_the_one_that_writes_it()
    {
        using var temp = new TempFolder();
        using var eye = new StoreEye(temp.Path);
        Assert.Empty(eye.Read(true).Flights);
        var tale = new Tale().Flown();
        using var store = FlightStore.Open(temp.Db);
        var flight = tale.Recorded();
        store.Save(new(flight.Flight, flight.Track!, flight.Flight.Stages, flight.Events));
        store.Save(new(Tale.Kept_("flight-2", FlightStatus.Completed, active: false).Flight, [], [], []));

        Assert.All(eye.Read().Flights, f => Assert.Null(f.Track));
        Assert.Equal(["flight-1", "flight-2"], eye.Read().Flights.Select(f => f.Flight.Id).Order());
        Assert.Empty(tale.Wait(10).Keeps([.. eye.Read(true).Flights]).Breaks());

        store.Discard("flight-1");
        Assert.Contains(tale.Keeps([.. eye.Read(true).Flights]).Breaks(), b => (b.Rule, b.At) == ("10c", "flight"));
    }

    [Fact]
    public void What_the_recorder_keeps_over_a_crash_breaks_nothing()
    {
        using var world = new World();
        using var temp = new TempFolder();
        using var eye = new StoreEye(temp.Path);
        var store = FlightStore.Open(temp.Db);
        FlightSession New() => new(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);
        var (session, run, next, heard) = (New(), 1, 0, new List<SimSignal>());
        List<Moment> moments = [];
        world.Sim.Fly();
        for (var i = 0; i < 1200; i++)
        {
            var (happened, readings) = (world.Truth.Happened.Count, world.Truth.Readings.Count);
            world.Pass(1);
            if (i == 1000)
            {
                // It is gone without a word, and with what it had not saved yet.
                store.Dispose();
                moments.Add(new(next++, world.Now, Run: run++) { Down = true, Kept = eye.Read(true) });
                world.Pass(40);
                store = FlightStore.Open(temp.Db);
                session = New();
                session.Handle(new SimConnected(world.Now, "Example sim"));
                session.Handle(new SimFlightLoaded(world.Now, false, Initial: true));
                session.Handle(new SimRunning(world.Now, true));
                continue;
            }
            foreach (var signal in world.Truth.Happened.Skip(happened).Concat(world.Truth.Readings.Skip(readings))) session.Handle(signal);
            session.Tick(world.Now);
            if (i % 200 == 0) moments.Add(new(next++, world.Now, Run: run) { Down = true, Kept = eye.Read(true) });
        }
        store.Dispose();
        moments.Add(new(next, world.Now, Run: run) { Down = true, Kept = eye.Read(true) });
        Assert.InRange(moments[^1].Kept!.Flights.Single().Track!.Count, 1100, 1200);
        Assert.Empty(new Evening(world.Truth, [], moments).Breaks(over: true).Select(b => b.ToString()));
    }

    [Theory]
    [InlineData("airline", "book")]
    [InlineData("network", "file")]
    [InlineData("pegasus", "Start")]
    [InlineData("pegasus", "Submit")]
    public void A_press_is_written_down_before_the_world_answers_it(string on, string what)
    {
        using var temp = new TempFolder();
        using var eye = new StoreEye(temp.Path);
        using var store = FlightStore.Open(temp.Db);
        var watch = new PressWatch(who => who == "core" ? eye : null);
        void Press(int at, string who = "core") => watch.Heard(new(Support.At(at), who, "flight-1", Act.Press, on, what));
        var kept = Tale.Kept_();
        void Write(int at)
        {
            var row = new EventRow(at, Support.At(at), EventKind.TrackerPressed, $"{{\"step\":\"{what.ToLowerInvariant()}\"}}", 0);
            if (on == "airline") kept.Flight.State.Booking = new(Support.At(at), null, null);
            if (on == "network") kept.Flight.State.Filing = new("plan-1", Support.At(at));
            store.Save(new(kept.Flight, [], [], on == "pegasus" ? [row] : []));
        }

        Press(1);
        Assert.Single(watch.Unwritten);
        Write(4);
        Press(5);
        Assert.Single(watch.Unwritten);
        // The first press being written says nothing of the second.
        Press(8);
        Assert.Equal(2, watch.Unwritten.Count);
        Press(9, Ledger.Pilot);
        Assert.Equal(2, watch.Unwritten.Count);
        Write(10);
        Press(10);
        Assert.Equal(2, watch.Unwritten.Count);
    }
}
