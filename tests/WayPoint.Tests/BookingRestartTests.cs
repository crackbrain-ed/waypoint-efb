using WayPoint.Core.Aircraft;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The one press of a booking: in the file before the click, and never given twice.</summary>
public sealed class BookingRestartTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private FlightStore _store;
    private FailsOnce _fails;
    private FlightSession _session;
    private readonly List<string> _log = [];
    /// <summary>Where the note of earlier presses is; null: beside the flight file.</summary>
    private string? _notes;
    private string Note => Path.Combine(_folder.Path, BookingPressFile.FileName);
    private SetupSettings _setup = Plans.Setup with
    {
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"),
        Member = MemberId.Parse("9000001"), BookForMe = true,
    };

    public BookingRestartTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _fails = new(_store);
        _session = New(_fails);
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    /// <summary>Refuses every save until told otherwise.</summary>
    private sealed class Broken(IFlightStore inner) : IFlightStore
    {
        public bool Fail;
        public StoredFlight? Load(string id) => inner.Load(id);
        public IReadOnlyList<RecentFlight> LoadRecent(int count) => inner.LoadRecent(count);
        public StoredFlight? LoadUnfinished() => inner.LoadUnfinished();
        public IReadOnlyList<TrackRow> LoadTrack(string id) => inner.LoadTrack(id);
        public void Save(FlightBatch batch)
        {
            if (Fail) throw new StoreException("store-unavailable", "no");
            inner.Save(batch);
        }
        public void RequestResume(string id, DateTimeOffset at) => inner.RequestResume(id, at);
        public void Resume(ResumeBatch batch) => inner.Resume(batch);
        public void EndAsIncomplete(string id, IReadOnlyList<SplitFlight> kept) => inner.EndAsIncomplete(id, kept);
        public void Discard(string id) => inner.Discard(id);
        public IReadOnlyList<StoredFlight> LoadNewest(string source, int count, bool completedOnly = false) => inner.LoadNewest(source, count, completedOnly);
        public IReadOnlyList<AirportSeen> LoadAirports(string source, IReadOnlyList<string>? flightIds = null) => inner.LoadAirports(source, flightIds);
        public void Cancel(string id, CancelledFlight cancelled)
        {
            if (Fail) throw new StoreException("store-unavailable", "no");
            inner.Cancel(id, cancelled);
        }
        public IReadOnlyList<CancelledFlight> LoadCancelled() => inner.LoadCancelled();
        public void SavePlan(string flightId, PlanRecord plan) => inner.SavePlan(flightId, plan);
        public PlanRecord? LoadPlan(string flightId) => inner.LoadPlan(flightId);
        public NetworkRows LoadNetwork(string flightId) => inner.LoadNetwork(flightId);
        public IReadOnlyList<EventRow> LoadEvents(string id) => inner.LoadEvents(id);
        public IReadOnlyList<WayPoint.Core.Insights.Metric> LoadMetrics(string flightId) => inner.LoadMetrics(flightId);
        public void SaveMetrics(string flightId, IReadOnlyList<WayPoint.Core.Insights.Metric> metrics) => inner.SaveMetrics(flightId, metrics);
        public IReadOnlyList<EarlierFlight> LoadEarlier(string flightId) => inner.LoadEarlier(flightId);
        public IReadOnlyList<EarlierFlight> LoadCompleted(string source) => inner.LoadCompleted(source);
        public TrackEnds LoadEnds(string id) => inner.LoadEnds(id);
        public IReadOnlyList<CoachingRow> LoadCoaching() => inner.LoadCoaching();
        public void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) => inner.SaveCoaching(kind, rows);
        public DateTimeOffset? LoadSince(string topic) => inner.LoadSince(topic);
        public IReadOnlyList<ImportedSession> LoadImported(string origin) => inner.LoadImported(origin);
        public int SaveImported(string origin, string source, IReadOnlyList<WayPoint.Core.Network.HistorySession> sessions, DateTimeOffset at) => inner.SaveImported(origin, source, sessions, at);
        public int RemoveImported(string origin) => inner.RemoveImported(origin);
        public void SaveReal(string flightId, string provider, string kind, string body, string? attribution, DateTimeOffset receivedAt) => inner.SaveReal(flightId, provider, kind, body, attribution, receivedAt);
        public WayPoint.Core.Recording.RealRow? LoadReal(string flightId, string kind) => inner.LoadReal(flightId, kind);
        public int PurgeReal(DateTimeOffset now) => inner.PurgeReal(now);
        public bool RebuildOnce() => inner.RebuildOnce();
        public void SaveTwin(string flightId, WayPoint.Core.Recording.TwinRecord twin) => inner.SaveTwin(flightId, twin);
        public WayPoint.Core.Recording.TwinRecord? LoadTwin(string flightId) => inner.LoadTwin(flightId);
        public WayPoint.Core.Recording.ApproachRecord? LoadApproach(string flightId) => inner.LoadApproach(flightId);
        public void SaveApproach(string flightId, WayPoint.Core.Recording.ApproachRecord approach) => inner.SaveApproach(flightId, approach);
        public WayPoint.Core.Recording.BriefingRecord? LoadBriefing(string flightId) => inner.LoadBriefing(flightId);
        public void SaveBriefing(string flightId, WayPoint.Core.Recording.BriefingRecord briefing) => inner.SaveBriefing(flightId, briefing);
        public IReadOnlyList<string> TwinsAwaitingFull(DateTimeOffset since) => inner.TwinsAwaitingFull(since);
        public void SaveCall(string provider, string call, int credits, DateTimeOffset at) => inner.SaveCall(provider, call, credits, at);
        public int CreditsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => inner.CreditsBetween(provider, from, to);
        public int CallsBetween(string provider, DateTimeOffset from, DateTimeOffset to) => inner.CallsBetween(provider, from, to);
        public DateTimeOffset? HeldUntil(string provider) => inner.HeldUntil(provider);
        public void Hold(string provider, DateTimeOffset until) => inner.Hold(provider, until);
        public void Unhold(string provider) => inner.Unhold(provider);
        public void Dispose() { }
    }

    private sealed class Silent : IBookingJobTold
    {
        public void At(string icao) { }
        public void Step(BookingStep step) { }
        public Task<DateTimeOffset?> MayPressAsync(BookingValues read) => Task.FromResult<DateTimeOffset?>(null);
        public void NotMade(DateTimeOffset recorded, bool noPart) { }
        public void Booked(string number) { }
        public void NoWindow() { }
    }

    private FlightSession New(IFlightStore store)
    {
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, plugins: Switched(),
            presses: new(_notes ?? _folder.Path, _log.Add));
        session.ToolsFound(Support.Programs.All.ToDictionary(t => t, _ => true));
        return session;
    }

    /// <summary>A registry of its own: which plugins are off is what the settings say.</summary>
    private Core.Plugins.PluginRegistry Switched()
    {
        var plugins = BuiltIns();
        plugins.SwitchedOn = p => _setup.HasOn(p);
        return plugins;
    }

    /// <summary>A Start as the running program takes it: with its run of programs.</summary>
    private string StartWithPrograms(int t = 0, string scenario = Tools.VamsysOffline)
    {
        var id = Start(t, scenario);
        _session.BeginStarts(At(t), TimeSpan.FromSeconds(t));
        return id;
    }

    /// <summary>One look of the run; a program it is not told about does not run.</summary>
    private string? Step(int t, params string[] running)
    {
        var look = _session.StartLook(TimeSpan.FromSeconds(t));
        if (look.Count == 0) return null;
        return _session.StartStep(look.ToDictionary(x => x, x => (bool?)running.Contains(x)), new HashSet<string>(),
            TimeSpan.FromSeconds(t), TimeSpan.FromSeconds(t), At(t))?.Entry.Tool;
    }

    private List<string> Steps(int from, int count, params string[] running) =>
        Enumerable.Range(from, count).Select(t => Step(t, running)).OfType<string>().ToList();

    private string? Tried(string id, string tool) =>
        _store.Load(id)!.State.Starts?.Tools.Single(m => m.Tool == tool).State;

    /// <summary>A file whose network rows can't be read until told otherwise.</summary>
    private void ReopenUnread()
    {
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _fails = new(_store) { FailNetworkAlways = true };
        _session = New(_fails);
    }

    private void Reopen()
    {
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _fails = new(_store);
        _session = New(_fails);
    }

    private string Start(int t = 0, string scenario = Tools.VamsysOffline, string from = "XEXA", string to = "XEXB")
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(scenario, from: from, to: to), At(t)));
        return _session.FlightId!;
    }

    private FlightView? Flight(double t = 500) => _session.Snapshot(At(t)).Flight;
    private AskView Ask(double t = 500) => Flight(t)!.Asks.Single(a => a.Id == "makePlan");
    private BookingJob? Job(string id) => _session.BookingJobFor(id, new Silent());
    private const string CantTell = "wayPoint pressed Create Booking once, so your flight may already be booked. wayPoint books nothing now.";
    private const string CantKnow = "wayPoint doesn't know if it pressed Create Booking before, so it does not press.";
    private bool Press(string id, int t = 1) => Job(id) is { } job && _session.MayBook(id, job.Site, job.Values, At(t));

    /// <summary>The flight's rows in the file. Each kind must be there, or "nothing was deleted" proves nothing.</summary>
    private sealed record FileRows(List<string> Events, List<string> Asks, List<string> Track)
    {
        public static FileRows Of(IFlightStore store, string id) => new(
            Text(store.LoadEvents(id)), Text(store.LoadNetwork(id).Asks), Text(store.LoadTrack(id)));

        private static List<string> Text<T>(IEnumerable<T> rows) => rows.Select(r => System.Text.Json.JsonSerializer.Serialize(r)).ToList();

        public void AssertPresent()
        {
            Assert.NotEmpty(Events);
            Assert.NotEmpty(Asks);
            Assert.NotEmpty(Track);
        }

        public void AssertKeptIn(FileRows later)
        {
            Assert.Empty(Events.Except(later.Events));
            Assert.Empty(Track.Except(later.Track));
        }
    }

    /// <summary>The backup holds the flight from before its booking, whose press was answered and is written down nowhere now.</summary>
    [Fact]
    public void A_flight_of_before_a_restored_backup_is_looked_for_before_it_is_booked()
    {
        var id = StartWithPrograms();
        Assert.False(Job(id)!.CheckFirst);
        FilingStopTests.Backup(_folder.Db);
        _session.Shutdown(At(5));
        _store.Dispose();
        FilingStopTests.Restore(_folder.Db, 10);
        Reopen();
        Assert.Equal((id, true), (_session.FlightId, Job(id)?.CheckFirst));
    }

    [Fact]
    public void While_a_restored_backup_cant_be_read_a_booking_is_looked_for_first()
    {
        var unread = System.Reflection.DispatchProxy.Create<IFlightStore, FilingStopTests.Unreadable>();
        (((FilingStopTests.Unreadable)unread).Inner, ((FilingStopTests.Unreadable)unread).What) = (_store, nameof(IFlightStore.LoadSince));
        _session = New(unread);
        Assert.True(Job(StartWithPrograms())!.CheckFirst);
    }

    [Fact]
    public void In_an_emergency_no_program_starts()
    {
        var id = InEmergency();
        Assert.Empty(Steps(38, 5, Core.Setup.ProgramList.Sim));
        _session.Emergency(id, false, At(44));
        Assert.NotEmpty(Steps(45, 5, Core.Setup.ProgramList.Sim));
    }

    private string InEmergency()
    {
        var id = StartWithPrograms();
        Connect(1);
        Run(2, 5, _ => Ground());
        Run(7, 30, t => Ground(12, true, lon: -25 + t * 1e-5));
        Assert.Equal(CommandResult.Ok, _session.Emergency(id, true, At(37)));
        return id;
    }

    [Fact]
    public void In_an_emergency_no_booking_is_pressed_or_answered()
    {
        var id = InEmergency();
        var job = Job(id)!;
        var line = Ask(43).Line;
        Assert.False(_session.MayBook(id, job.Site, job.Values, At(43)));
        Assert.Equal(line, Ask(43).Line);
        _session.Emergency(id, false, At(44));
        Assert.False(_session.MayBook(id, job.Site, job.Values, At(44)));
        Assert.NotEqual(line, Ask(44).Line);
    }

    /// <summary>Parked samples and one booking event, so that the file holds rows of every kind.</summary>
    private void RecordRows(string id)
    {
        Connect(0);
        Run(1, 3, _ => Ground());
        _session.Booking(id, new(BookingAt.SignedOut), At(4));
    }

    private void Connect(int t)
    {
        _session.Handle(new SimConnected(At(t), "MSFS 2024"));
        _session.Handle(new SimRunning(At(t), true));
    }

    private void Run(int from, int seconds, Func<int, SimSample> sample)
    {
        for (var t = from; t < from + seconds; t++)
        {
            _session.Handle(new SimSampled(At(t), sample(t)));
            _session.Tick(At(t));
        }
    }

    [Fact]
    public void Try_again_with_an_open_press_writes_nothing_and_only_looks_also_after_a_restart()
    {
        var broken = new Broken(_store);
        _session = New(broken);
        var id = Start();
        Assert.True(Press(id));
        var record = _store.Load(id)!.State.Booking;
        _session.Booking(id, new(BookingAt.CantTell), At(2));
        // Nothing is written, so a file that refuses does not hold the look back.
        broken.Fail = true;
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(3 + i)));
            Assert.Equal((true, false, false), (Job(id)!.LookOnly, Job(id)!.CheckFirst, Job(id)!.ByHand));
            Assert.False(Press(id, 4 + i));
        }
        broken.Fail = false;
        Assert.Equal(record, _store.Load(id)!.State.Booking);
        Reopen();
        Assert.True(Job(id)!.LookOnly);
        Assert.False(Press(id, 9));
        Assert.Equal(record, _store.Load(id)!.State.Booking);
    }

    /// <summary>A1-R3: a file of an older version, in which "Try again" had freed the press or a second one was made.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void An_older_file_with_a_retry_or_a_second_press_lets_no_press_through(bool retry, bool again)
    {
        var id = Start();
        Assert.True(Press(id));
        var old = _store.Load(id)!;
        old.State.Booking = new(At(1), null, null, retry ? At(3) : null, again);
        _store.Save(new FlightBatch(old, [], [], []));
        Reopen();
        Assert.Equal((id, At(1)), (Flight()!.Id, _session.OpenPress));
        Assert.True(Job(id)!.LookOnly);
        Assert.False(Press(id, 10));
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(11)));
        Assert.False(Press(id, 12));
        Assert.True(Ask().MayBeBooked);
    }

    /// <summary>A1-R2: a look that stops at another airline says nothing of the press.</summary>
    [Fact]
    public void A_look_never_gives_the_press_back()
    {
        var id = Start();
        Assert.True(Press(id));
        _session.Booking(id, new(BookingAt.CantTell), At(2));
        foreach (var step in new BookingStep[] { new(BookingAt.OtherAirline), new(BookingAt.Closed), new(BookingAt.Limited, Shown: "Later."), new(BookingAt.NotPressed),
            new(BookingAt.CantTell) { Looked = true }, new(BookingAt.ListUnread), new(BookingAt.AlreadyBooked) })
        {
            Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(3)));
            _session.Booking(id, step, At(4));
            Assert.Equal((At(1), true), (_session.OpenPress, Ask().MayBeBooked));
            Assert.False(Press(id, 5));
            _session.Booking(id, step, At(6));
        }
        Assert.Equal(At(1), _store.Load(id)!.State.Booking!.PressedAt);
        // Nor does the read of the plan after the sign of a booking claim that this one was booked.
        _session.Booking(id, new(BookingAt.NoPlanYet), At(7));
        Assert.DoesNotContain("Booked", Ask().Line);
    }

    /// <summary>A1-R5: whatever is switched off beside the airline, an open press is only looked for and never booked by hand.</summary>
    [Theory]
    [InlineData("book", "Look at vAMSYS")]
    [InlineData("planner", "Try again")]
    public void With_booking_or_the_planner_off_an_open_press_is_looked_for(string off, string button)
    {
        var id = Start();
        Assert.True(Press(id));
        _setup = off == "book" ? _setup with { BookForMe = false } : _setup with { PluginsOff = ["simbrief"] };
        Assert.Equal((true, false, "XEXA", "XEXB"), (Job(id)!.LookOnly, Job(id)!.ByHand, Job(id)!.Values.From, Job(id)!.Values.To));
        Assert.Equal(("wayPoint pressed Create Booking once, so your flight may already be booked. wayPoint books nothing now.",
            button), (Ask().Line, Ask().Open ?? (Ask().CanRetry ? "Try again" : null)));
    }

    [Fact]
    public void With_the_airline_off_there_is_no_job_and_the_words_stay()
    {
        var id = Start();
        Assert.True(Press(id));
        _setup = _setup with { PluginsOff = ["vamsys"] };
        Assert.Null(Job(id));
        Assert.Equal(("wayPoint pressed Create Booking once, so your flight may already be booked. Look in vAMSYS in your browser. Press No booking there only if it shows none.", "Look at vAMSYS", true),
            (Ask().Line, Ask().Open, Ask().MayBeBooked));
    }

    private static TheoryData<A, B> Each<A, B>(A[] all, B[] with)
    {
        var data = new TheoryData<A, B>();
        foreach (var a in all)
            foreach (var b in with) data.Add(a, b);
        return data;
    }

    public static TheoryData<string, string> OpenPresses => Each<string, string>(["on", "book", "planner", "airline"], ["own", "earlier", "no route", "locked", "unread"]);

    /// <summary>
    /// A1-R6: every state with an open press, with each switch: a button leads on, the line names only buttons that are there, and nothing
    /// invites a booking. The same (A2a-R2) for a press an earlier flight left, and where the note of them can't be used.
    /// </summary>
    [Theory]
    [MemberData(nameof(OpenPresses))]
    public void No_state_with_an_open_press_is_a_dead_end_or_invites_a_booking(string off, string press)
    {
        FileStream? held = null;
        if (press is "own") Press(Start());
        else if (press is "earlier") Left();
        else
        {
            File.WriteAllText(Note, press == "unread" ? "{" : """[{"plugin":"vamsys","host":"airline.example","from":"<b>","to":"XEXB","at":"2026-01-10T10:00:01+00:00"}]""");
            if (press == "locked") held = new(Note, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            _session = New(_fails);
        }
        using var _ = held;
        var id = press == "own" ? _session.FlightId! : Start();
        Assert.True(Job(id)!.LookOnly);
        Assert.False(Press(id, 2));
        _setup = off switch
        {
            "book" => _setup with { BookForMe = false }, "planner" => _setup with { PluginsOff = ["simbrief"] }, "airline" => _setup with { PluginsOff = ["vamsys"] }, _ => _setup,
        };
        List<BookingStep> steps = [.. Enum.GetValues<BookingAt>().Where(a => a != BookingAt.Booked).Select(a => new BookingStep(a, "From", "XEXA", "The airline's own words.")),
            new(BookingAt.CantTell) { Looked = true }];
        _session.BookingLooks = true;
        foreach (var step in steps)
        {
            _session.DropBooking();
            _session.Booking(id, step, At(3));
            var ask = Ask();
            Assert.DoesNotContain("<b>", ask.Line);
            if (press is "locked" or "unread" && step is { Works: false, Waits: false } and not { At: BookingAt.AlreadyBooked }) Assert.Contains("wayPoint doesn't know if it pressed Create Booking before, so it does not press", ask.Line);
            if (press == "earlier" && step.At == BookingAt.CantTell)
                Assert.StartsWith(step.Looked && off != "airline" ? "XEXA to XEXB may already be booked. vAMSYS shows none yet, so wayPoint books nothing." : "wayPoint tried to book XEXA to XEXB on 10 Jan, 10:00Z", ask.Line);
            if (press == "no route" && step.At == BookingAt.CantTell)
                Assert.StartsWith(step.Looked && off != "airline" ? "A flight may already be booked. vAMSYS shows none yet, so wayPoint books nothing." : "wayPoint tried to book a flight on 10 Jan, 10:00Z", ask.Line);
            if (press == "earlier" && step.Looked && off != "airline")
                Assert.Equal("XEXA to XEXB may already be booked. vAMSYS shows none yet, so wayPoint books nothing. Press No booking there only if none comes.", ask.Line);
            if (press == "unread" && step is { Works: false, Waits: false } and not { At: BookingAt.AlreadyBooked })
                Assert.Equal(CantKnow + (off == "airline" || step.InBrowser || step.At == BookingAt.NoRuntime ? " Look in vAMSYS in your browser." : "") + " Press No booking there only if vAMSYS shows none.", ask.Line);
            // The word that ends the press lets wayPoint book again: at rest it never stands without its condition.
            if (ask.OpenPress is { MayEnd: true } && !step.Waits) Assert.Matches("Press No booking there only if (none comes|(vAMSYS|it) shows none)\\.$", ask.Line);
            if (press == "own" && step.At is BookingAt.Refused or BookingAt.NoAnswer) Assert.Contains("wayPoint pressed Create Booking once and does not press again.", ask.Line);
            if (press == "own" && step is { At: BookingAt.CantTell, Looked: false }) Assert.StartsWith("wayPoint pressed Create Booking once, so your flight may already be booked.", ask.Line);
            if (press != "own" && step.At == BookingAt.NoAnswer) Assert.DoesNotContain("wayPoint pressed", ask.Line);
            var what = $"{off}, {step.At}: {ask.Title} | {ask.Line} | {ask.Open}";
            Assert.True(ask.MayBeBooked, what);
            Assert.Null(ask.Differs);
            List<string> buttons = [ask.Open ?? "Open vAMSYS", .. ask.CanRetry ? ["Try again"] : Array.Empty<string>(), .. ask.OpenPress is { MayEnd: true } ? ["No booking there"] : Array.Empty<string>()];
            Assert.Equal((press is "own" ? "flight" : press is "earlier" or "no route" ? "earlier" : "note", press is "locked" or "unread" ? null : (DateTimeOffset?)At(1)), (ask.OpenPress?.Of, ask.OpenPress?.At));
            if (ask.Window == "working") Assert.DoesNotMatch("\\b[Pp]ress \\w", ask.Line);
            else Assert.True(ask.Open is not null || ask.CanRetry, what);
            foreach (System.Text.RegularExpressions.Match named in System.Text.RegularExpressions.Regex.Matches(ask.Line, "\\b[Pp]ress ([A-Z][A-Za-z ]*?)(?=[:.,]| in a few| only if| to see)"))
                Assert.True(buttons.Contains(named.Groups[1].Value), $"{what}: {named.Groups[1].Value}");
            foreach (var word in new[] { "press Create Booking", "Press Create Booking", "Book it for me", "Choose the flight", "Finish the booking", "Book it there", "goes on from its form", "Book your flight" })
                foreach (var said in new[] { ask.Title, ask.Line, ask.Open ?? "" }) Assert.False(said.Contains(word, StringComparison.Ordinal), $"{what}: {word}");
            Assert.True(ask.Line.Split("does not press").Length < 3, what);
        }
    }

    /// <summary>
    /// The page calls the press of "Try again" "Look for the booking" where the open press has a time, or without one where the title says that
    /// the booking is looked for: what it starts then only looks. A booking that is open is no such sign, as the flight may be booked once that one is gone.
    /// </summary>
    [Theory]
    [InlineData("none")]
    [InlineData("own")]
    [InlineData("earlier")]
    [InlineData("said")]
    public void Where_trying_again_is_called_a_look_it_never_books(string press)
    {
        if (press == "earlier") Left();
        var id = Start(10);
        if (press == "own") Assert.True(Press(id, 11));
        if (press == "said") _session.SaidBooked(id, () => { }, At(11));
        var tried = 0;
        foreach (var step in Enum.GetValues<BookingAt>().Select(at => new BookingStep(at, "From", "XEXA", "No.")).Append(Looked).Append(new(BookingAt.CantTell, Shown: "vAMSYS has a fault.") { Again = At(20) }))
        {
            _session.DropBooking();
            _session.Booking(id, step, At(12));
            var (ask, look) = (Ask(), press != "none");
            Assert.Equal(step.Again, ask.Until);
            if (!ask.CanRetry) continue;
            tried++;
            Assert.True(look == (ask.OpenPress is { } open ? open.At is not null : ask.MayBeBooked && ask.Title.StartsWith("Check your booking", StringComparison.Ordinal)), $"{step.At}: {ask.Title}");
            Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(13)));
            Assert.True(Job(id)!.LookOnly == look, $"{step.At}: {ask.Line}");
            if (look) Assert.False(Press(id, 14));
            if (step.At == BookingAt.AlreadyBooked) Assert.True(ask.MayBeBooked);
        }
        Assert.True(tried > (press == "said" ? 1 : 10), $"{tried}");
    }

    // ---- "No booking there" (A2b) ----

    private static BookingStep Looked => new(BookingAt.CantTell) { Looked = true };
    private bool Offered(double t = 500) => Ask(t).OpenPress is { MayEnd: true };
    /// <summary>The word as the page sends it: with the press the ask shows.</summary>
    private CommandResult None(string id, int t, Action? stop = null) => _session.NoBookingThere(id, Ask(t).OpenPress?.At, stop ?? (() => { }), At(t));

    /// <summary>A2b.2: after a look, or where none can be made. Not while a job works, at the sign of a booking, or before a look.</summary>
    [Fact]
    public void The_word_is_offered_once_a_look_has_ended_or_can_t_be_made()
    {
        var id = Start();
        Assert.True(Press(id));
        Assert.False(Offered());
        List<BookingAt> ends = [BookingAt.Refused, BookingAt.ListUnread, BookingAt.PageChanged, BookingAt.NoAnswer, BookingAt.OtherAirline, BookingAt.NoRuntime],
            waits = [BookingAt.SignedOut, BookingAt.ChooseAirline, BookingAt.RobotCheck, BookingAt.NoticesFirst];
        foreach (var looks in new[] { true, false })
        {
            _session.BookingLooks = looks;
            foreach (var at in Enum.GetValues<BookingAt>().Where(a => a != BookingAt.Booked))
            {
                _session.DropBooking();
                _session.Booking(id, new(at, Shown: "No."), At(3));
                Assert.True(Offered() == (ends.Contains(at) || (looks && waits.Contains(at))), $"{at}, {looks}");
                if (!Offered()) Assert.NotEqual(CommandResult.Ok, None(id, 4));
            }
            _session.DropBooking();
            _session.Booking(id, Looked, At(3));
            Assert.True(Offered());
        }
        Assert.Equal(At(1), _session.OpenPress);
        // The pilot looked at the page and closed it: what the look found stays said, with the word.
        _session.Booking(id, new(BookingAt.Closed), At(5));
        Assert.True(Offered());
        Assert.StartsWith("vAMSYS shows no booking yet, so wayPoint books nothing.", Ask().Line);
    }

    /// <summary>A2b-R1: the job that pressed works, or waits at the robot check: its press may still book.</summary>
    [Theory]
    [InlineData(BookingAt.Pressed)]
    [InlineData(BookingAt.RobotCheck)]
    public void The_word_never_ends_a_press_that_is_still_in_flight(BookingAt at)
    {
        var id = Start();
        Assert.True(Press(id));
        _session.Booking(id, new(at), At(2));
        Assert.Equal(CommandResult.BookingBusy, _session.NoBookingThere(id, At(1), () => Assert.Fail("the job was stopped"), At(3)));
        Assert.Equal((At(1), At(1)), (_session.OpenPress, new BookingPressFile(_folder.Path, _ => { }).Of("airline.example")!.At));
        // A look that works is not cut short either.
        _session.BookingLooks = true;
        _session.Booking(id, new(BookingAt.Finding), At(4));
        Assert.Equal(CommandResult.BookingBusy, None(id, 5));
    }

    /// <summary>A2b-R2: a tablet that lags behind shows an older press, or none.</summary>
    [Fact]
    public void The_word_about_another_press_ends_nothing()
    {
        var id = Start();
        Assert.True(Press(id));
        _session.Booking(id, Looked, At(2));
        foreach (var other in new DateTimeOffset?[] { At(0), At(1).AddTicks(1), At(1).ToOffset(TimeSpan.FromHours(1)), null })
            Assert.Equal(CommandResult.QuestionChanged, _session.NoBookingThere(id, other, () => Assert.Fail("the job was stopped"), At(3)));
        Assert.Equal(CommandResult.NoAsk, _session.NoBookingThere("another", At(1), () => { }, At(3)));
        Assert.Equal((At(1), At(1)), (_session.OpenPress, new BookingPressFile(_folder.Path, _ => { }).Of("airline.example")!.At));
        // Said twice: the second is about a press that has ended.
        Assert.Equal(CommandResult.Ok, _session.NoBookingThere(id, At(1), () => { }, At(4)));
        Assert.Equal(CommandResult.QuestionChanged, _session.NoBookingThere(id, At(1), () => Assert.Fail("the job was stopped"), At(5)));
    }

    public static TheoryData<string, bool> Stuck => Each<string, bool>(["looked", "book off", "airline off", "no runtime", "again", "earlier", "earlier, airline off", "unread", "unread, airline off"], [false, true]);

    /// <summary>A2b-R5: whatever stands in the way, the word ends the press. The next job looks first and may press once (A2b-R6: also after a restart).</summary>
    [Theory]
    [MemberData(nameof(Stuck))]
    public void The_word_always_ends_the_press_and_one_press_is_allowed_after_a_look(string how, bool restart)
    {
        string id;
        if (how.Contains("unread"))
        {
            File.WriteAllText(Note, "{");
            Reopen();
            id = Start();
        }
        else if (how.Contains("earlier"))
        {
            Left();
            id = Start(10, from: "XEXC", to: "XEXD");
        }
        else
        {
            id = Start();
            Assert.True(Press(id));
        }
        if (how == "again")
        {
            var old = _store.Load(id)!;
            old.State.Booking = new(At(1), null, null, At(3), true);
            _store.Save(new FlightBatch(old, [], [], []));
            Reopen();
        }
        if (how.Contains("airline off")) _setup = _setup with { PluginsOff = ["vamsys"] };
        else if (how == "book off") _setup = _setup with { BookForMe = false };
        // With the airline off no look is made, and the word is there at once, as it is with a note that says nothing.
        if (!how.Contains("airline off") && how != "unread") _session.Booking(id, how == "no runtime" ? new(BookingAt.NoRuntime) : Looked, At(20));
        // A2b-R3: the job is over before anything is written.
        var before = (_session.OpenPress, _store.Load(id)!.State.Booking);
        var stops = 0;
        Assert.Equal(CommandResult.Ok, None(id, 21, () => { stops++; Assert.Equal(before, (_session.OpenPress, _store.Load(id)!.State.Booking)); }));
        Assert.Equal(1, stops);
        Assert.Equal((null, new BookingRecord(null, null, null, At(21))), (_session.OpenPress, _store.Load(id)!.State.Booking));
        Assert.Null(Ask(22).OpenPress);
        _setup = _setup with { PluginsOff = [], BookForMe = true };
        Assert.Equal(("wayPoint will fill in vAMSYS's form and press Create Booking once.", "Book it for me", false), (Ask(22).Line, Ask(22).Open, Ask(22).MayBeBooked));
        if (how.Contains("unread")) Assert.Equal(("[]", "{"), (File.ReadAllText(Note), File.ReadAllText(Path.Combine(_folder.Path, "booking-presses.unreadable.json"))));
        if (restart)
        {
            Reopen();
            Assert.Equal(id, Flight(23)!.Id);
        }
        Assert.Equal((false, true, false), (Job(id)!.LookOnly, Job(id)!.CheckFirst, Job(id)!.ByHand));
        Assert.True(Press(id, 24));
        Assert.False(Press(id, 25));
        Assert.DoesNotContain(_log, l => l.Contains("example") || l.Contains("XEX"));
    }

    private const string NotYet = "wayPoint reads it again once you say it is booked.";

    /// <summary>
    /// The pilot booked and says so: the ask reads the plan or says that it is not there, at every step no job of wayPoint's is at. It
    /// never tells how to book, also after "No booking there" and after a restart.
    /// </summary>
    [Theory]
    [MemberData(nameof(PilotBooked))]
    public void After_Ive_booked_it_nothing_tells_how_to_book(BookingAt? at, bool ended, bool restart)
    {
        var id = Start();
        if (ended)
        {
            Assert.True(Press(id));
            _session.Booking(id, Looked, At(2));
            Assert.Equal(CommandResult.Ok, None(id, 3));
        }
        if (restart)
        {
            Reopen();
            Assert.Equal(id, Flight(4)?.Id);
        }
        if (at is { } step) _session.Booking(id, new(step, Shown: "The site was opened too often."), At(5));
        // Before that press the words are where the step stands.
        var before = Ask(6);
        Assert.Contains(at switch { null => "wayPoint will fill in", BookingAt.Yours => "Choose your flight in vAMSYS", BookingAt.NoRuntime => "in your browser. Press Create Booking there", BookingAt.Closed => "page is closed", _ => "Until then you can book in your browser" }, before.Line);
        _session.SaidBooked(id, () => { }, At(6));

        var ticket = _session.PlanRead(id, ReadReason.MadeThePlan).Ticket!;
        _session.PlanChecking(ticket);
        Assert.Equal(("Reading your plan", "Waiting for SimBrief."), (Ask(7).Title, Ask(7).Line));
        _session.PlanArrived(ticket, AirlinePlanTests.Older(), At(8));
        Says("SimBrief has an older plan", 9, "before you pressed Dispatch. Is it your booking's?");
        ticket = _session.PlanRead(id, ReadReason.MadeThePlan).Ticket!;
        _session.PlanArrived(ticket, new PlanAnswer.NotFound(), At(10));
        Says("The plan was not read", 11);

        void Says(string title, int t, string ends = NotYet)
        {
            var ask = Ask(t);
            Assert.Equal((title, null, false, true), (ask.Title, ask.Open, ask.CanRetry, ask.Stalled));
            Assert.EndsWith(ends, ask.Line);
            Assert.DoesNotContain("Create Booking", ask.Line);
            Assert.DoesNotContain("Book it", ask.Line);
        }
    }

    public static TheoryData<BookingAt?, bool, bool> PilotBooked
    {
        get
        {
            var all = new TheoryData<BookingAt?, bool, bool>();
            foreach (var at in new BookingAt?[] { null, BookingAt.Yours, BookingAt.Closed, BookingAt.NoRuntime, BookingAt.Limited })
                // A flight on its stand that no press was ever made for is not taken up after a restart.
                foreach (var (ended, restart) in new[] { (false, false), (true, false), (true, true) }) all.Add(at, ended, restart);
            return all;
        }
    }

    /// <summary>The record as 1.0.14 reads it.</summary>
    private sealed record OldBooking(DateTimeOffset? PressedAt, string? Number, DateTimeOffset? BookedAt, DateTimeOffset? RetryAt = null, bool Again = false);

    /// <summary>B2-R2: "I've booked it" stands after a restart. Every job looks, until a look found none and "Book it for me" was pressed; that job looks first, and presses once.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void B2_R2_Ive_booked_it_holds_wayPoints_booking_back(bool restart)
    {
        var id = Start();
        Assert.Equal((false, false), (Job(id)!.LookOnly, Job(id)!.CheckFirst));
        _session.Booking(id, new(BookingAt.SignedOut), At(1));
        var stops = 0;
        _session.SaidBooked(id, () => stops++, At(2));
        Assert.Equal((1, new BookingRecord(null, null, null, PilotBooked: true)), (stops, _store.Load(id)!.State.Booking));
        // An older wayPoint sees a record without a press: it looks before it books.
        Assert.Equal(new OldBooking(null, null, null), System.Text.Json.JsonSerializer.Deserialize<OldBooking>(System.Text.Json.JsonSerializer.Serialize(_store.Load(id)!.State.Booking)));
        if (restart)
        {
            Reopen();
            Assert.Equal(id, Flight(3)?.Id);
        }
        Holds("You said it is booked. wayPoint books nothing.", "Look at vAMSYS");
        foreach (var (step, line, open) in new (BookingStep, string, string?)[]
        {
            (new(BookingAt.Finding), "Looking in vAMSYS.", null),
            (new(BookingAt.SignedOut), "You're signed out of vAMSYS. Once you are signed in, wayPoint looks for the booking.", "Sign in to vAMSYS"),
            (new(BookingAt.ListUnread), "The flight list was not read, so wayPoint doesn't know if you are booked.", "Look at vAMSYS"),
            (new(BookingAt.NoAnswer), "vAMSYS didn't answer.", "Look at vAMSYS"),
            (new(BookingAt.AlreadyBooked), "vAMSYS has a booking open, so wayPoint did not book again.", "Look at vAMSYS"),
            (new(BookingAt.OtherAirline), "vAMSYS is at another airline, so wayPoint can't look and books nothing. Switch to this flight's airline there.", null),
            (new(BookingAt.Limited, Shown: "Later."), "Later. wayPoint books nothing.", "Look at vAMSYS"),
            (new(BookingAt.CantTell, Shown: "vAMSYS has a fault.") { Again = At(9) }, "vAMSYS has a fault. wayPoint books nothing.", "Look at vAMSYS"),
            (new(BookingAt.NoRuntime), "You said it is booked. wayPoint goes on once you say it again.", null),
            (new(BookingAt.Closed), "You said it is booked. wayPoint books nothing.", "Look at vAMSYS"),
        })
        {
            _session.Booking(id, step, At(4));
            Holds(line, open);
        }
        _session.Booking(id, Looked, At(8));
        // Closing the page keeps what the look found.
        _session.Booking(id, new(BookingAt.Closed), At(8));
        Assert.Equal(("Book it for me", false, "vAMSYS shows no booking. Once you press, wayPoint looks again and books once, if none is there."), (Ask(9).Open, Ask(9).CanRetry, Ask(9).Line));
        Assert.False(Press(id, 9));
        // The word again: what that look found is over.
        _session.SaidBooked(id, () => { }, At(9));
        Assert.Equal("Look at vAMSYS", Ask(9).Open);
        _session.Booking(id, Looked, At(10));

        Assert.Equal(CommandResult.Ok, _session.BookForMe(id, () => stops++, At(11)));
        Assert.Equal(2, stops);
        Assert.Equal((false, true, false), (Job(id)!.LookOnly, Job(id)!.CheckFirst, Job(id)!.ByHand));
        Assert.True(Press(id, 12));
        Assert.False(Press(id, 13));

        void Holds(string line, string? open)
        {
            var ask = Ask(5);
            Assert.Equal((line, open, true), (ask.Line, ask.Open, ask.MayBeBooked));
            Assert.Null(ask.OpenPress);
            Assert.Equal(CommandResult.Ok, _session.BookForMe(id, () => Assert.Fail("Nothing is ended before the look has."), At(6)));
            Assert.True(Job(id)!.LookOnly);
            Assert.False(Press(id, 7));
            Assert.Null(_session.OpenPress);
            if (_session.BookingStepOf(id)?.At == BookingAt.CantTell) _session.DropBooking();
        }
    }

    /// <summary>
    /// B2-R2: "No booking there" ends a press, an earlier flight's or this one's, and not "I've booked it": wayPoint still only looks, and
    /// "Book it for me" is there again after a look that found none.
    /// </summary>
    [Theory]
    [InlineData("earlier", false)]
    [InlineData("earlier", true)]
    [InlineData("own", false)]
    [InlineData("own", true)]
    [InlineData("unread", false)]
    [InlineData("unread", true)]
    public void B2_R2_No_booking_there_leaves_Ive_booked_it_standing(string press, bool restart)
    {
        string id;
        if (press == "earlier")
        {
            Left();
            id = Start(10, from: "XEXC", to: "XEXD");
        }
        else
        {
            if (press == "unread")
            {
                File.WriteAllText(Note, "{");
                Reopen();
            }
            id = Start();
            if (press == "own") Assert.True(Press(id));
        }
        _session.SaidBooked(id, () => Assert.Fail("A look for a press goes on."), At(11));
        _session.Booking(id, Looked, At(12));
        Assert.Equal(CommandResult.Ok, None(id, 13));
        Assert.Equal((null, new BookingRecord(null, null, null, At(13), PilotBooked: true)), (_session.OpenPress, _store.Load(id)!.State.Booking));
        if (restart)
        {
            Reopen();
            Assert.Equal(id, Flight(14)!.Id);
        }
        // Neither opening the airline nor "Try again" books.
        Assert.Equal(("Look at vAMSYS", true), (Ask(15).Open, Ask(15).MayBeBooked));
        Assert.Equal(CommandResult.Ok, _session.BookForMe(id, () => { }, At(15)));
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(15)));
        Assert.True(Job(id)!.LookOnly);
        Assert.False(Press(id, 16));
        _session.DropBooking();
        _session.Booking(id, Looked, At(17));
        Assert.Equal(("Book it for me", (OpenPressView?)null), (Ask(18).Open, Ask(18).OpenPress));
        Assert.Equal(CommandResult.Ok, _session.BookForMe(id, () => { }, At(19)));
        Assert.Equal((false, true), (Job(id)!.LookOnly, Job(id)!.CheckFirst));
        Assert.True(Press(id, 20));
        Assert.False(Press(id, 21));
    }

    /// <summary>A read of wayPoint's own that finds no plan is no word of the pilot's: the ask stays as its window stands, with its reason and its presses.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(BookingAt.Limited)]
    [InlineData(BookingAt.Yours)]
    [InlineData(BookingAt.Closed)]
    [InlineData(BookingAt.NoRuntime)]
    [InlineData(BookingAt.NotPressed)]
    public void Without_Ive_booked_it_a_read_without_the_plan_changes_nothing(BookingAt? at)
    {
        foreach (var reason in new[] { ReadReason.Start, ReadReason.BookingSeen })
        {
            var id = Start();
            if (at is { } step) _session.Booking(id, new(step, Shown: "The site was opened too often."), At(1));
            var before = Said();
            var ticket = new ReadTicket(id, _session.Generation, reason, new ReadContext(), _setup.Planner!);
            _session.PlanChecking(ticket);
            Assert.Equal(before, Said());
            _session.PlanArrived(ticket, AirlinePlanTests.Older(), At(3));
            Assert.True(Ask(4).Stalled);
            // Where the pilot books, the line is the general one, and "Try again" stays.
            if (at is BookingAt.Yours or BookingAt.Closed or BookingAt.NoRuntime) Assert.Equal((before.Title, null, before.CanRetry, false), (Ask(4).Title, Ask(4).Open, Ask(4).CanRetry, Ask(4).MayBeBooked));
            else Assert.Equal(before, Said());
            Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(5)));
        }

        (string Title, string Line, string? Open, bool CanRetry, bool MayBeBooked) Said() => Ask(4) is var a ? (a.Title, a.Line, a.Open, a.CanRetry, a.MayBeBooked) : default;
    }

    /// <summary>With "Book for me" off the pilot books in the window as before; switched on again, "I've booked it" still stands.</summary>
    [Fact]
    public void B2_R2_With_the_switch_off_the_pilot_books_and_the_word_stands()
    {
        var id = Start();
        _setup = _setup with { BookForMe = false };
        _session.Booking(id, new(BookingAt.Yours), At(1));
        _session.SaidBooked(id, () => { }, At(2));
        Assert.Equal(BookingAt.Yours, _session.BookingStepOf(id)!.At);
        Assert.True(Job(id)!.ByHand);
        _setup = _setup with { BookForMe = true };
        Assert.True(Job(id)!.LookOnly);
        // "No booking there" is about a press, and there is none.
        Assert.Equal(CommandResult.QuestionChanged, None(id, 3));
        Assert.True(_session.Booked(id, "900001", At(4)));
        Assert.Equal(new BookingRecord(null, "900001", At(4)), _store.Load(id)!.State.Booking);
    }

    /// <summary>With a press that is still open the words are of that press, whatever the read found, also after a restart.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_an_open_press_the_words_stay_after_Ive_booked_it(bool restart)
    {
        var id = Start();
        Assert.True(Press(id));
        if (restart) Reopen();
        foreach (var step in new BookingStep?[] { null, new(BookingAt.Closed), new(BookingAt.NoRuntime), new(BookingAt.Limited), Looked, new(BookingAt.Refused, Shown: "No.") })
        {
            if (step is not null) _session.Booking(id, step, At(5));
            var before = (Ask(6).Title, Ask(6).Line, Ask(6).Open, Ask(6).CanRetry);
            var ticket = _session.PlanRead(id, ReadReason.MadeThePlan).Ticket!;
            _session.PlanArrived(ticket, AirlinePlanTests.Older(), At(8));
            var after = Ask(9);
            Assert.True(after.MayBeBooked);
            Assert.Equal(before, (after.Title, after.Line, after.Open, after.CanRetry));
        }
    }

    /// <summary>A2b.11: the note can't be opened, for good. The word ends the press in the flight, so Cancel and End go through, and nothing is pressed.</summary>
    [Theory]
    [InlineData("cancel", false)]
    [InlineData("end", false)]
    [InlineData("cancel", true)]
    [InlineData("end", true)]
    public void With_the_note_locked_for_good_nobody_is_stuck_and_nothing_is_pressed(string how, bool restart)
    {
        var id = Start();
        Assert.True(Press(id));
        var bytes = File.ReadAllBytes(Note);
        CommandResult Goes(int t) => how == "cancel" ? _session.Cancel(id, At(t)) : _session.End(id, At(t));
        using (new FileStream(Note, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Reopen();
            Assert.Equal(CommandResult.StoreUnavailable, Goes(2));
            _session.Booking(id, Looked, At(3));
            Assert.Equal(CommandResult.Ok, None(id, 4));
            for (var i = 0; i < 2; i++)
            {
                // It does not say that wayPoint books again, and there is no word left to say.
                Assert.Equal(("wayPoint doesn't know if it pressed Create Booking before, so it does not press now.", true, false, null),
                    (Ask().Line, Ask().CanRetry, Ask().OpenPress!.MayEnd, Ask().OpenPress!.At));
                Assert.True(Job(id)!.LookOnly);
                Assert.False(Press(id, 5));
                if (restart) Reopen();
            }
            Assert.Equal(CommandResult.Ok, Goes(6));
            if (restart) Reopen();
            var next = Start(10);
            Assert.False(Press(next, 11));
            Assert.Equal(CommandResult.Ok, _session.Cancel(next, At(12)));
        }
        Assert.Equal(bytes, File.ReadAllBytes(Note));
        // It opens again and still has the press, so it holds the site back as before.
        var last = Start(20);
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(last, At(21)));
        Assert.Equal((At(1), true), (_session.OpenPress, Job(last)!.LookOnly));
        Assert.False(Press(last, 22));
    }

    /// <summary>A2b.11: the note opens and can't be written.</summary>
    [Fact]
    public void With_the_note_read_only_nobody_is_stuck_and_nothing_is_pressed()
    {
        var id = Start();
        Assert.True(Press(id));
        // Of before the note: the flight alone knows of its press, and the file takes nothing.
        File.WriteAllText(Note, "[]");
        File.SetAttributes(Note, FileAttributes.ReadOnly);
        try
        {
            foreach (var restart in new[] { false, true })
            {
                Reopen();
                Assert.Equal(CommandResult.StoreUnavailable, restart ? _session.End(id, At(2)) : _session.Cancel(id, At(2)));
            }
            _session.Booking(id, Looked, At(3));
            Assert.Equal(CommandResult.Ok, None(id, 4));
            Assert.StartsWith("wayPoint tried to book XEXA to XEXB on ", Ask().Line);
            Assert.False(Press(id, 5));
            // An earlier press that stays in the note can't be ended there, and that is said.
            _session.Booking(id, Looked, At(6));
            Assert.Equal((CommandResult.StoreUnavailable, true), (None(id, 7), Offered()));
            Assert.Null(_store.Load(id)!.State.Booking!.PressedAt);
            Assert.False(Press(id, 8));
            Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(9)));
            Reopen();
            Assert.False(Press(Start(10), 11));
        }
        finally { File.SetAttributes(Note, FileAttributes.Normal); }
    }

    /// <summary>A2b.11: "Skip booking" takes the ask away, and the word with it. The press is in the note since before its click.</summary>
    [Theory]
    [InlineData("cancel")]
    [InlineData("end")]
    public void A_flight_whose_booking_was_skipped_goes_with_the_note_locked(string how)
    {
        var id = Start();
        Assert.True(Press(id));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(2)));
        using (new FileStream(Note, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Reopen();
            Assert.Equal(CommandResult.Ok, how == "cancel" ? _session.Cancel(id, At(3)) : _session.End(id, At(3)));
        }
        Reopen();
        Assert.True(Job(Start(10))!.LookOnly);
        Assert.False(Press(_session.FlightId!, 11));
    }

    /// <summary>The flight file refuses the word: nothing has ended.</summary>
    [Fact]
    public void A_word_that_can_t_be_saved_ends_nothing()
    {
        var broken = new Broken(_store);
        _session = New(broken);
        var id = Start();
        Assert.True(Press(id));
        _session.Booking(id, Looked, At(2));
        broken.Fail = true;
        Assert.Equal(CommandResult.StoreUnavailable, None(id, 3));
        Assert.Equal((At(1), true, At(1)), (_session.OpenPress, Offered(), new BookingPressFile(_folder.Path, _ => { }).Of("airline.example")!.At));
        broken.Fail = false;
        Assert.Equal(CommandResult.Ok, None(id, 14));
    }

    // ---- The press beyond its flight (A2a) ----

    /// <summary>A flight whose press has no answer, and that is gone.</summary>
    private string Left(string how = "cancel")
    {
        var id = Start();
        Assert.True(Press(id));
        if (how.Contains("old")) File.Delete(Note);
        if (how.Contains("skip")) Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(2)));
        // A wayPoint from before the note wrote none: only the flight file knows of the press.
        if (how.Contains("restart") || how.Contains("old")) Reopen();
        if (how.Contains("cancel")) Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(3)));
        if (how.Contains("end")) Assert.Equal(CommandResult.Ok, _session.End(id, At(3)));
        if (how.Contains("overdue")) StoppedLate(id);
        Assert.Null(_session.Snapshot(At(3)).Flight);
        if (how.Contains("again")) Reopen();
        return id;
    }

    /// <summary>A flight of long ago, which the pilot leaves.</summary>
    private void StoppedLate(string id)
    {
        _session.Tick(At(3600 * 14));
        Assert.Equal("longAgo", Flight(3600 * 14)!.AtGate);
        Assert.Equal(CommandResult.Ok, _session.StopForTonight(id, At(3600 * 14)));
    }

    public static TheoryData<string, bool> Goes => Each<string, bool>(["cancel", "cancel, again", "restart, cancel", "restart, overdue", "end", "end, again", "skip, restart", "skip, restart, again",
        "old, cancel", "old, end, again", "old, skip", "old, skip, again", "old, overdue"], [true, false]);

    /// <summary>A2a-R1: however the flight goes, the next one at that site only looks, for the booking of the press before.</summary>
    [Theory]
    [MemberData(nameof(Goes))]
    public void A_press_outlives_its_flight(string how, bool sameRoute)
    {
        Left(how);
        var at = how.Contains("overdue") ? 3600 * 15 : 10;
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline, from: sameRoute ? "XEXA" : "XEXC", to: sameRoute ? "XEXB" : "XEXD") with { DepartureTime = "01:30" }, At(at)));
        var id = _session.FlightId!;
        Assert.Equal((true, false, "XEXA", "XEXB"), (Job(id)!.LookOnly, Job(id)!.ByHand, Job(id)!.Values.From, Job(id)!.Values.To));
        for (var i = 0; i < 3; i++)
        {
            Assert.False(Press(id, at + 1 + i));
            Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(at + 2 + i)));
            Assert.Null(_store.Load(id)!.State.Booking);
        }
        Assert.Equal((At(1), true), (_session.OpenPress, Ask(at + 5).MayBeBooked));
        Assert.Equal("wayPoint tried to book XEXA to XEXB on 10 Jan, 10:00Z. It may already be booked. wayPoint books nothing.", Ask(at + 5).Line);
        Assert.Contains(BookingPressFile.FileName, Directory.GetFiles(_folder.Path).Select(Path.GetFileName));
    }

    /// <summary>A2a-R1: a press known from the flight's record alone goes with no flight while it can't be written down.</summary>
    [Theory]
    [InlineData("cancel")]
    [InlineData("end")]
    [InlineData("skip")]
    public void A_flight_whose_press_can_t_be_written_down_stays(string how)
    {
        var id = Start();
        Assert.True(Press(id));
        if (how == "skip") Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(2)));
        File.Delete(Note);
        using (new FileStream(Note, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            Reopen();
            Assert.Equal(id, Flight()!.Id);
            if (how != "skip") Assert.Equal(CommandResult.StoreUnavailable, how == "cancel" ? _session.Cancel(id, At(3)) : _session.End(id, At(3)));
            Assert.Equal(id, Flight()!.Id);
        }
        File.Delete(Note);
        Assert.Equal(CommandResult.Ok, how == "end" ? _session.End(id, At(4)) : _session.Cancel(id, At(4)));
        Reopen();
        Assert.False(Press(Start(10), 11));
    }

    /// <summary>A2a-R1: a press of before the note is written down at the start already, so that a program ended by force loses none.</summary>
    [Fact]
    public void A_press_of_an_older_wayPoint_is_written_down_at_the_start()
    {
        var id = Start();
        Assert.True(Press(id));
        File.Delete(Note);
        // Locked at the start, it is written when the flight goes.
        using (new FileStream(Note, FileMode.Create, FileAccess.ReadWrite, FileShare.None)) Reopen();
        File.Delete(Note);
        StoppedLate(id);
        Assert.Null(_session.Snapshot(At(3600 * 14)).Flight);
        Assert.Equal(At(1), new BookingPressFile(_folder.Path, _ => { }).Of("airline.example")!.At);
        File.Delete(Note);
        _session = New(_fails);
        id = Start(3600 * 15);
        Assert.True(Press(id, 3600 * 15 + 1));
        File.Delete(Note);
        Reopen();
        Assert.Equal(id, Flight(3600 * 15)!.Id);
        Assert.Equal(new BookingPress("vamsys", "airline.example", "XEXA", "XEXB", At(3600 * 15 + 1)), new BookingPressFile(_folder.Path, _ => { }).Of("airline.example"));
    }

    /// <summary>The same for a flight that was under way when wayPoint stopped.</summary>
    [Fact]
    public void A_press_of_an_older_wayPoint_is_written_down_for_an_interrupted_flight()
    {
        var id = Start();
        Assert.True(Press(id));
        Connect(2);
        Run(3, 5, _ => Ground(engines: true));
        Assert.True(Flight()!.Active);
        _session.Shutdown(At(10));
        File.Delete(Note);
        Reopen();
        Assert.Equal((id, FlightStatus.Interrupted), (Flight()!.Id, Flight()!.Status));
        Assert.Equal(new BookingPress("vamsys", "airline.example", "XEXA", "XEXB", At(1)), new BookingPressFile(_folder.Path, _ => { }).Of("airline.example"));
    }

    /// <summary>A2a-R3: a press at another site is another one, and neither overwrites the other.</summary>
    [Fact]
    public void Each_site_has_its_own_press()
    {
        Left();
        _setup = _setup with { Airline = AirlineSite.Parse("other.example") };
        var second = Start(10);
        Assert.False(Job(second)!.LookOnly);
        Assert.True(Press(second, 11));
        Assert.Equal(CommandResult.Ok, _session.Cancel(second, At(12)));
        foreach (var (host, at) in new[] { ("airline.example", 1), ("AIRLINE.EXAMPLE", 1), ("www.airline.example", 1), ("other.example", 11) })
        {
            _setup = _setup with { Airline = AirlineSite.Parse(host) };
            var next = Start(20);
            Assert.Equal((At(at), true), (_session.OpenPress, Job(next)!.LookOnly));
            Assert.False(Press(next, 21));
            Assert.Equal(CommandResult.Ok, _session.Cancel(next, At(22)));
        }
    }

    /// <summary>A2a-R4: a press known not made leaves nothing behind, whether the flight still stands when that is told or is gone.</summary>
    [Theory]
    [InlineData("before")]
    [InlineData("after")]
    [InlineData("under the next")]
    public void A_press_not_made_blocks_no_later_flight(string told)
    {
        var id = Start();
        Assert.True(Press(id));
        if (told == "before") _session.Booking(id, new(BookingAt.NotPressed) { NotMade = At(1) }, At(2));
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(3)));
        // Word of another press ends nothing.
        _session.BookingNotMade(id, At(1).AddTicks(1), At(4));
        if (told == "after") _session.BookingNotMade(id, At(1), At(4));
        var next = Start(10);
        if (told == "under the next")
        {
            _session.Booking(next, new(BookingAt.Closed), At(11));
            Assert.True(Ask().MayBeBooked);
            _session.BookingNotMade(id, At(1), At(12));
            Assert.Equal((false, "Book it for me"), (Ask().MayBeBooked, Ask().Open));
            // The look that still runs says that it found none: it has nothing to look for any more.
            _session.Booking(next, new(BookingAt.CantTell) { Looked = true }, At(13));
            Assert.Equal("Book it for me", Ask().Open);
        }
        Reopen();
        Assert.Equal(next, _session.FlightId);
        Assert.False(Job(next)!.LookOnly);
        Assert.True(Press(next, 21));
        Assert.False(Press(next, 22));
    }

    /// <summary>A2a-R5: the sign of a booking, every other word of a look, and the plan of another flight end nothing.</summary>
    [Fact]
    public void Nothing_that_proves_nothing_ends_an_earlier_press()
    {
        Left();
        var id = Start(10);
        foreach (var at in Enum.GetValues<BookingAt>()) _session.Booking(id, new(at), At(11));
        _session.Booking(id, new(BookingAt.CantTell) { Looked = true }, At(12));
        Assert.Equal(At(1), _session.OpenPress);
        PlanCame(id, 13);
        Assert.Equal("seen", Ask().State);
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(14)));
        Assert.True(Job(Start(20))!.LookOnly);
    }

    private void PlanCame(string id, double t) => _session.PlanArrived(new ReadTicket(id, _session.Generation, ReadReason.Start, new ReadContext(true), _setup.Planner!), Plans.Read("vamsys.json"), At(t));

    /// <summary>The flight's own plan answers its own press, also where a restart finds the two together.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_own_plan_ends_the_own_press(bool restart)
    {
        var id = Start();
        Assert.True(Press(id));
        PlanCame(id, 5);
        Assert.Equal("seen", Ask().State);
        if (restart) Reopen();
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(6)));
        Assert.False(Job(Start(20))!.LookOnly);
    }

    [Fact]
    public void With_the_planner_off_the_pilot_s_word_ends_the_own_press()
    {
        var id = Start();
        Assert.True(Press(id));
        _setup = _setup with { PluginsOff = ["simbrief"] };
        Assert.Equal(CommandResult.Ok, _session.DoneAsk(id, AskId.MakePlan, At(5)));
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(6)));
        _setup = _setup with { PluginsOff = [] };
        Assert.False(Job(Start(20))!.LookOnly);
    }

    /// <summary>End 2 for an earlier press: its booking is found. On the same route it is this flight's too; on another it stands in this flight's way.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_earlier_press_ends_with_its_booking(bool sameRoute)
    {
        Left();
        var id = Start(10, from: sameRoute ? "XEXA" : "XEXC", to: sameRoute ? "XEXB" : "XEXD");
        _session.Booking(id, new(BookingAt.Booked), At(11));
        Assert.Equal(sameRoute, _session.Booked(id, "AB12", At(11), _session.OpenPress));
        Assert.Null(_session.OpenPress);
        Assert.Equal(sameRoute ? "AB12" : null, _store.Load(id)!.State.Booking?.Number);
        if (!sameRoute) Assert.Equal("vAMSYS already has a booking open. wayPoint never changes or cancels one.", Ask().Line);
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(12)));
        // A2a.6: nothing is kept of a booking whose number was seen.
        Reopen();
        Assert.False(Job(Start(20))!.LookOnly);
    }

    [Fact]
    public void A_booking_found_after_its_flight_has_gone_ends_the_press()
    {
        var id = Left();
        Assert.False(_session.Booked(id, "AB12", At(5), At(1)));
        Assert.False(Job(Start(20))!.LookOnly);
    }

    /// <summary>A2a-R6: the note refuses the write, so there is no press. A1-R7: the flight file refuses it, and the note is taken back.</summary>
    [Theory]
    [InlineData("note")]
    [InlineData("flight file")]
    public void A_press_that_is_not_in_both_files_is_not_made(string refuses)
    {
        var broken = new Broken(_store);
        _notes = Path.Combine(_folder.Path, "notes");
        _session = New(broken);
        var id = Start();
        if (refuses == "note") File.WriteAllText(_notes, "");
        else broken.Fail = true;
        Assert.False(Press(id));
        Assert.Equal((BookingAt.NotRecorded, null, false), (_session.BookingStepOf(id)!.At, _session.OpenPress, Ask().MayBeBooked));
        if (refuses == "note") File.Delete(_notes);
        else Assert.Null(new BookingPressFile(_notes, _ => { }).Of("airline.example"));
        broken.Fail = false;
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(3)));
        Assert.True(Press(id, 4));
        Assert.Equal(At(4), new BookingPressFile(_notes, _ => { }).Of("airline.example")!.At);
    }

    /// <summary>A2a-R7: a note that can't be read lets no press through at any site, also after a restart. One that is only locked is read again by "Try again".</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_the_note_nothing_is_pressed_at_any_site(bool locked)
    {
        File.WriteAllText(Note, locked ? "[]" : "{");
        var before = File.ReadAllBytes(Note);
        var held = locked ? new FileStream(Note, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null;
        foreach (var host in new[] { "airline.example", "other.example", "airline.example" })
        {
            Reopen();
            if (_session.FlightId is { } open) Assert.Equal(CommandResult.Ok, _session.Cancel(open, At(9)));
            _setup = _setup with { Airline = AirlineSite.Parse(host) };
            var id = Start(10);
            Assert.Equal((true, null), (Job(id)!.LookOnly, _session.OpenPress));
            Assert.False(Press(id, 11));
            Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(12)));
            Assert.False(Press(id, 13));
            Assert.Equal(locked ? "wayPoint doesn't know if it pressed Create Booking before, so it does not press now."
                : "wayPoint doesn't know if it pressed Create Booking before, so it does not press. Press No booking there only if vAMSYS shows none.", Ask().Line);
        }
        held?.Dispose();
        Assert.Equal(before, File.ReadAllBytes(Note));
        var last = _session.FlightId!;
        // Without the pilot's press nothing is read again.
        Assert.True(Job(last)!.LookOnly);
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(last, At(20)));
        _session.DropBooking();
        Assert.Equal(locked, Press(last, 21));
        Assert.DoesNotContain(_log, l => l.Contains("example") || l.Contains("XEX"));
    }

    [Fact]
    public void The_words_of_a_look()
    {
        var id = Start();
        Assert.True(Press(id));
        (string Title, string Line) Said(BookingStep step)
        {
            _session.Booking(id, step, At(3));
            return (Ask().Title, Ask().Line);
        }
        Assert.Equal(("Booking your flight", "wayPoint pressed Create Booking. Waiting for vAMSYS to show your booking. If none shows within a minute, wayPoint says so here."), Said(new(BookingAt.Pressed)));
        Assert.Equal(("Looking for your booking", "Looking in vAMSYS."), Said(new(BookingAt.Opening)));
        Assert.Equal(("Looking for your booking", "Looking in vAMSYS."), Said(new(BookingAt.Finding)));
        Assert.Equal("You're signed out of vAMSYS. Once you are signed in, wayPoint looks for the booking.", Said(new(BookingAt.SignedOut)).Line);
        Assert.Equal("vAMSYS asks which airline. Once it is chosen, wayPoint looks for the booking.", Said(new(BookingAt.ChooseAirline)).Line);
        Assert.Equal("vAMSYS asks for a security check. Once it is done, wayPoint looks for the booking.", Said(new(BookingAt.RobotCheck)).Line);
        // A1-R4: the look can't surely see at which airline the site is.
        Assert.Equal("vAMSYS shows no booking yet, so wayPoint books nothing. Look again in a few minutes. Press No booking there only if none comes.",
            Said(new(BookingAt.CantTell) { Looked = true }).Line);
        Assert.Equal("vAMSYS says: No aircraft. wayPoint pressed Create Booking once and does not press again. Press No booking there only if vAMSYS shows none.", Said(new(BookingAt.Refused, Shown: "No aircraft")).Line);
        Assert.Equal("The flight list was not read, so wayPoint doesn't know if you are booked. Press No booking there only if vAMSYS shows none.", Said(new(BookingAt.ListUnread)).Line);
        Assert.Equal("wayPoint can't read vAMSYS's page, so it doesn't know if you are booked. Press No booking there only if vAMSYS shows none.", Said(new(BookingAt.PageChanged)).Line);
        Assert.Equal("vAMSYS is at another airline, so wayPoint can't look and books nothing. Switch to this flight's airline there. Press No booking there only if vAMSYS shows none.", Said(new(BookingAt.OtherAirline)).Line);
        Assert.Equal(("Check your booking in vAMSYS", "vAMSYS has a fault. wayPoint tries again at 10:05Z. wayPoint pressed Create Booking once and does not press again."),
            Said(new(BookingAt.CantTell, Shown: "vAMSYS has a fault. wayPoint tries again at 10:05Z.") { Again = At(9) }));
        Assert.False(Offered(3));
        Assert.Equal("vAMSYS has a booking open, so wayPoint did not book again.", Said(new(BookingAt.AlreadyBooked)).Line);
        Assert.Equal("wayPoint pressed Create Booking once, so your flight may already be booked. Look in vAMSYS in your browser. Press No booking there only if it shows none.", Said(new(BookingAt.NoRuntime)).Line);
        Assert.Equal(("Look at vAMSYS", false), (Ask().Open, Ask().CanRetry));
    }

    [Fact]
    public void A_booking_nobody_saw_is_only_looked_for()
    {
        string Said(bool unseen, BookingStep? step) => new PlanFlow("f", new(Tools.VamsysOffline, "XEXA", "XEXB", At(0)), [], plugins: Plugins.SimBriefPlugged.Quiet)
        {
            PilotBooked = true, BookingUnseen = unseen, Booking = step,
        }.Asks().Single(a => a.Id == "makePlan").Line;
        Assert.Equal(
        [
            "wayPoint doesn't know if your flight is booked, so it books nothing.",
            "vAMSYS shows no booking yet, so wayPoint books nothing. Look again in a few minutes.",
        ], new[] { Said(true, null), Said(false, Looked) });
    }

    [Fact]
    public void The_job_carries_the_Start_and_the_pick()
    {
        var id = Start(scenario: Tools.VamsysVatsim);
        var job = Job(id)!;
        Assert.Equal(("XEXA", "XEXB", "X-EXMP", "VATSIM"), (job.Values.From, job.Values.To, job.Values.Registration, job.Values.Network));
        Assert.Null(job.Values.Callsign);
        Assert.False(job.LookOnly);
        // The saved host alone: which page of it the window begins on is what the plugin declares.
        Assert.Equal("https://airline.example/", job.Site.Start.AbsoluteUri);
        Assert.Equal("https://airline.example/phoenix/flight-center/routes", VamsysPages.At(job.Site)!.Place!.Flights.AbsoluteUri);
        _setup = _setup with { BookForMe = false };
        // Switched off, the pilot books in the same window.
        Assert.Equal((true, BookingValues.None), (Job(id)!.ByHand, Job(id)!.Values));
        Assert.False(_session.MayBook(id, job.Site, job.Values, At(2)));
    }

    [Fact]
    public void MayBook_is_true_only_once_saved_and_only_once()
    {
        var id = Start();
        Assert.True(Press(id));
        Assert.NotNull(_store.Load(id)!.State.Booking!.PressedAt);
        Assert.False(Press(id, 2));
        Assert.True(Job(id)!.LookOnly);
    }

    [Fact]
    public void A_failed_save_makes_no_press_and_Try_again_looks_and_then_presses_once()
    {
        var broken = new Broken(_store);
        _session = New(broken);
        var id = Start();
        broken.Fail = true;
        Assert.False(Press(id));
        Assert.Equal(("wayPoint can't save the flight, so it did not press. Trying again looks for a booking first.", false), (Ask().Line, Ask().MayBeBooked));
        Assert.Null(_session.OpenPress);
        Assert.Equal(CommandResult.StoreUnavailable, _session.RetryBooking(id, At(3)));
        Assert.False(Press(id, 4));
        Assert.Null(_session.OpenPress);
        broken.Fail = false;
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(5)));
        Assert.Equal((false, true), (Job(id)!.LookOnly, Job(id)!.CheckFirst));
        Assert.True(Press(id, 6));
        Assert.False(Press(id, 7));
        Assert.Equal(At(6), _store.Load(id)!.State.Booking!.PressedAt);
    }

    private string StartSoon(int t = 0)
    {
        // What a page says of the time beside it does not count.
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline) with { Soon = true, DepartureTime = "19:00" }, At(t)));
        return _session.FlightId!;
    }
    private ValueSource? Whose(int t) => Flight(t)!.Values.DepartureTime.Source;
    private bool PressAt(string id, DateTimeOffset form, int t = 1) => Job(id) is { } job && _session.MayBook(id, job.Site, job.Values with { Departure = form }, At(t));
    private (DateTimeOffset, string?, bool) OffBlocks(string id, int t = 2000) => (_store.Load(id)!.State.Pick!.DepartureTime, Flight(t)!.Values.DepartureTime.Value, Job(id)!.Values.Soon);

    [Fact]
    public void Booked_for_now_the_time_of_the_form_is_the_flights_from_the_press_on()
    {
        // Dispatch at 10:30:00: ten minutes from then, whatever the page had.
        var id = StartSoon(1800);
        Assert.Equal((At(2400), "2026-01-10T10:40:00Z", true), OffBlocks(id));
        Assert.Equal(ValueSource.Soonest, Whose(1800));
        Reopen();
        Assert.Equal((At(2400), "2026-01-10T10:40:00Z", true), OffBlocks(id));
        Assert.Equal(default, Job(id)!.Values.Departure);
        // Without the form's time nothing is known to be booked, so nothing is pressed.
        Assert.False(Press(id, 1801));
        Assert.Null(_session.OpenPress);
        var form = At(3180);
        var read = Job(id)!.Values with { Departure = form };
        Assert.True(PressAt(id, form, 1900));
        // The press it was allowed stands: the time it brought is no change of the flight.
        Assert.Null(_session.BookingOff(id, read));
        Assert.Equal(ValueSource.Booking, Whose(1900));
        Assert.Equal((form, "2026-01-10T10:53:00Z", true), OffBlocks(id));
        Reopen();
        Assert.Equal((form, "2026-01-10T10:53:00Z", true), OffBlocks(id));
        Assert.False(PressAt(id, form, 1901));
    }

    [Fact]
    public void Booked_for_now_a_press_that_was_not_made_leaves_the_next_form_its_own_time()
    {
        var broken = new Broken(_store);
        _session = New(broken);
        var id = StartSoon();
        broken.Fail = true;
        Assert.False(PressAt(id, At(780)));
        broken.Fail = false;
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(2)));
        Assert.Equal((At(600), "2026-01-10T10:10:00Z", true), OffBlocks(id, 2));
        Assert.Equal(ValueSource.Soonest, Whose(2));
        Assert.True(PressAt(id, At(780), 3));
        _session.BookingTakenBack(id, _session.OpenPress!.Value, BookingAt.NotPressed, At(4));
        Assert.Equal(ValueSource.Soonest, Whose(5));
        Assert.True(PressAt(id, At(1500), 1000));
        Assert.Equal((At(1500), "2026-01-10T10:25:00Z", true), OffBlocks(id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_chosen_time_stays_chosen_over_a_restart_and_a_flight_stored_without_the_word_reads_so(bool now)
    {
        var at = At(now ? 600 : 14.5 * 3600);
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline) with { DepartureTime = null, DepartureAt = at.ToString("O") }, At(0)));
        var id = _session.FlightId!;
        Reopen();
        Assert.DoesNotContain("Soon", System.Text.Json.JsonSerializer.Serialize(_store.Load(id)!.State.Pick));
        Assert.Equal((false, at), (Job(id)!.Values.Soon, Job(id)!.Values.Departure));
        Assert.Equal(ValueSource.Pilot, Whose(1));
        Assert.True(Press(id, 2));
        Assert.Equal(ValueSource.Booking, Whose(3));
        Assert.Equal(at, _store.Load(id)!.State.Pick!.DepartureTime);
    }

    [Fact]
    public void Airports_changed_meanwhile_give_no_press()
    {
        var id = Start();
        var job = Job(id)!;
        var values = job.Values with { To = "XEXC" };
        Assert.False(_session.MayBook(id, job.Site, values, At(1)));
        Assert.True(Press(id, 2));
    }

    [Fact]
    public void A_flight_that_has_moved_gets_no_press()
    {
        var id = Start();
        var job = Job(id)!;
        Connect(1);
        Run(2, 3, _ => Ground(engines: true));
        Assert.False(_session.MayBook(id, job.Site, job.Values, At(6)));
        Assert.Null(_store.Load(id)!.State.Booking);
    }

    [Fact]
    public void A_pressed_unmoved_flight_is_restored_and_not_pressed_again()
    {
        var id = Start();
        Assert.True(Press(id));
        Reopen();
        var flight = Flight()!;
        Assert.Equal((id, FlightStatus.Open, false), (flight.Id, flight.Status, flight.Active));
        Assert.Null(flight.Interruption);
        Assert.Equal(CantTell, Ask().Line);
        Assert.Equal(CommandResult.FlightOpen, _session.Start(Plans.Start(Tools.VamsysOffline), At(600)));
        Assert.False(Press(id, 601));
        Assert.DoesNotContain(_store.LoadEvents(id), e => e.Kind == EventKind.Interrupted);
    }

    /// <summary>Booked by hand: what is there counts only as this flight's, and never while a press may have booked.</summary>
    [Theory]
    [InlineData("its", true, null)]
    [InlineData("another was open at Dispatch", true, null)]
    [InlineData("open at Dispatch", false, ListsAt.Ready)]
    [InlineData("flown already", false, ListsAt.Ready)]
    [InlineData("Dispatch read nothing", false, null)]
    [InlineData("Dispatch read a part", false, null)]
    [InlineData("Dispatch read before the pilot was there", false, null)]
    [InlineData("Dispatch read no number", false, null)]
    [InlineData("nobody named", false, ListsAt.Unreadable)]
    [InlineData("no number", false, ListsAt.Unreadable)]
    [InlineData("no airports", false, ListsAt.Unreadable)]
    public void Risk_1_a_booking_found_on_the_way_back_has_to_be_this_flight_s(string what, bool booked, ListsAt? why)
    {
        _setup = _setup with { BookForMe = false };
        Reopen();
        var id = Start();
        if (what == "flown already")
            _store.Save(new(new StoredFlight { Id = "flown", Status = FlightStatus.Completed, Source = "real", StartedAt = At(-9000), EndedAt = At(-3600), Start = new(Tools.VamsysOffline, "XEXA", "XEXB", At(-9000)),
                State = new() { Booking = new(At(-9000), "AB12", At(-9000)) { ReportSaid = true } } }, [], [], []));
        var open = what is "open at Dispatch" or "another was open at Dispatch" or "Dispatch read no number";
        var before = BookingsBefore.Of(new("1", what == "Dispatch read nothing" ? ListsAt.NoAnswer : ListsAt.Ready, null, open ? null : "XEXA", what == "Dispatch read a part", [], null) { Open = open ? new(null, null, null, null) : null },
            open ? new(what == "open at Dispatch" ? "AB12" : what == "another was open at Dispatch" ? "AB11" : null, null) : null, old: what == "Dispatch read before the pilot was there");
        var number = what == "no number" ? null : "AB12";
        _session.BackCounts = true;
        Assert.True(_session.CameBack(id));
        Assert.True(_session.StandingBegins(_session.StandingDue()!.Value, At(5)));
        Assert.Equal(booked, _session.BackRead(id, new(ListsAt.Ready, Whole: true, SamePilot: what != "nobody named",
            Open: what == "no airports" ? new(null, null, null, null) : new("XEXA", "XEXB", null, null), Number: number)
            { Made = before.MadeSince(number), PilotUnread = what == "nobody named" }, At(6)));
        Assert.Equal((booked ? null : new BackView(false, null, why, true) { Unsure = why is null }, booked), (Ask().Back, _store.Load(id)!.State.Booking is { Known: true }));
        Assert.Equal(booked ? null : "Open vAMSYS", Ask().Open);
    }

    [Theory]
    [InlineData("pressed")]
    [InlineData("pressed, after a restart")]
    [InlineData("said")]
    public void Risk_3_while_a_press_may_have_booked_or_the_pilot_said_so_a_return_looks_at_nothing(string what)
    {
        var id = Start();
        if (what == "said") _session.SaidBooked(id, () => { }, At(2));
        else Assert.True(Press(id, 2));
        if (what == "pressed, after a restart") Reopen();
        _session.BackCounts = true;
        foreach (var at in new[] { BookingAt.Pressed, BookingAt.CantTell, BookingAt.Closed, BookingAt.Yours })
        {
            // Switched off after the press, the airline's page is the pilot's.
            if (at == BookingAt.Yours) _setup = _setup with { BookForMe = false };
            _session.Booking(id, new(at), At(3));
            Assert.Equal((false, null), (_session.CameBack(id), _session.StandingDue()));
        }
    }

    [Fact]
    public void A_booking_the_pilot_made_is_kept_over_a_restart()
    {
        var id = Start();
        Assert.True(_session.Booked(id, "AB12", At(5)));
        Reopen();
        Assert.Equal(id, Flight()!.Id);
        Assert.Equal("AB12", _store.Load(id)!.State.Booking!.Number);
        Assert.Equal("The plan is not read yet. Generate it in SimBrief if it is missing.", Ask().Line);
        Assert.False(Press(id, 10));
    }

    [Theory]
    [InlineData("none", "Your booking's plan isn't in SimBrief yet. Generate it on the booking's page in vAMSYS.")]
    [InlineData("no answer", "No answer from SimBrief.")]
    [InlineData("limit", "SimBrief was asked too often.")]
    [InlineData("answered before the booking", "The plan is not read yet. Generate it in SimBrief if it is missing.")]
    public void Only_a_planner_that_answered_has_no_plan_of_the_booking(string what, string line)
    {
        var (id, before) = (Start(), what == "answered before the booking");
        if (!before) Assert.True(_session.Booked(id, "AB12", At(5)));
        var ticket = new ReadTicket(id, _session.Generation, ReadReason.BookingSeen, new ReadContext(), _setup.Planner!);
        _session.PlanChecking(ticket);
        _session.PlanArrived(ticket, before || what == "none" ? AirlinePlanTests.Older() : new PlanAnswer.NoAnswer("timeout", what == "limit" ? "SimBrief was asked too often." : null), At(6));
        if (before) Assert.True(_session.Booked(id, "AB12", At(6)));
        _session.Booking(id, new(BookingAt.NoPlanYet), At(6));
        Assert.Equal(line, Ask().Line);
    }

    [Fact]
    public void A_flight_without_a_press_is_kept_and_may_be_booked_once()
    {
        var id = Start();
        Reopen();
        Assert.Equal(id, Flight()!.Id);
        Assert.True(Press(id, 30));
        Assert.False(Press(id, 31));
    }

    [Fact]
    public void Not_this_time_lets_a_restart_discard_the_pressed_flight()
    {
        var id = Start();
        Assert.True(Press(id));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(2)));
        Reopen();
        Assert.Null(Flight());
        Assert.Null(_store.Load(id));
        // Fly is filled as it was, and nothing starts from it.
        KeptStart? Kept(int t) => _session.Snapshot(At(t)).Offer!.Kept;
        Assert.Equal(new KeptStart(Tools.VamsysOffline, "XEXA", "XEXB", "X-EXMP", "XTWN", null, "11:00"), Kept(3));
        for (var t = 4; t < 60; t++) _session.Tick(At(t));
        Assert.Equal((null, false), (_session.FlightId, _session.Looks));
        Assert.Empty(_log);
        // What was typed for a later flight is the newer one.
        var later = Start(60, to: "XEXC");
        Assert.Null(_session.Snapshot(At(61)).Offer?.Kept);
        Assert.Equal(CommandResult.Ok, _session.Cancel(later, At(62)));
        Assert.Equal("XEXC", Kept(63)!.To);
        // A flight under way puts it away.
        Connect(64);
        Run(65, 3, _ => Ground());
        Run(68, 10, _ => Ground(engines: true));
        Assert.Null(_session.Snapshot(At(78)).Offer?.Kept);
    }

    [Theory]
    [InlineData("load")]
    [InlineData("close")]
    [InlineData("jump")]
    public void The_press_survives_the_flight_being_held_anew(string how)
    {
        var id = Start();
        Connect(0);
        Run(1, 3, _ => Ground());
        Assert.True(Press(id, 5));
        if (how == "load") _session.Handle(new SimFlightLoaded(At(6), false, false));
        else if (how == "close") _session.Handle(new SimClosed(At(6)));
        else Run(6, 2, _ => Ground(lat: 10, lon: 10));
        Assert.NotNull(_store.Load(id)!.State.Booking!.PressedAt);
        Reopen();
        Assert.Equal(id, Flight()!.Id);
        Assert.False(Press(id, 30));
        Assert.Single(_store.LoadRecent(10).Select(f => f.Id).Append(Flight()!.Id));
    }

    [Fact]
    public void A_save_that_fails_during_the_load_keeps_the_press()
    {
        var id = Start();
        Connect(0);
        Assert.True(Press(id, 1));
        _fails.Fail = true;
        _session.Handle(new SimFlightLoaded(At(2), false, false));
        // Nothing was deleted by the failed write.
        Assert.NotNull(_store.Load(id)!.State.Booking!.PressedAt);
        _session.Tick(At(10));
        _session.Shutdown(At(20));
        Reopen();
        Assert.Equal(id, Flight()!.Id);
        Assert.False(Press(id, 30));
    }

    [Fact]
    public void The_press_survives_an_interruption_Resume_and_another_restart()
    {
        var id = Start();
        Connect(0);
        Assert.True(Press(id, 1));
        Run(2, 5, _ => Ground(engines: true));
        _session.Shutdown(At(10));
        Reopen();
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(20)));
        Connect(21);
        Run(22, 5, _ => Ground(engines: true));
        Assert.Equal(FlightStatus.Open, Flight()!.Status);
        _session.Shutdown(At(40));
        Reopen();
        Assert.NotNull(_store.Load(id)!.State.Booking!.PressedAt);
        Assert.False(Press(id, 50));
    }

    [Fact]
    public void A_store_that_refuses_the_end_is_asked_again()
    {
        var id = Start();
        Assert.True(Press(id));
        Reopen();
        var file = new SessionRestartTests.Breakable(_store);
        _session = New(file);
        Connect(3600 * 14 - 1);
        file.SaveFails = true;
        // It moves before the pilot said to go on with it.
        _session.Handle(new SimSampled(At(3600 * 14), Ground(engines: true)));
        Assert.Equal(FlightStatus.Open, _store.Load(id)!.Status);
        // Not on every tick: a locked file holds the channel each time.
        var tried = file.Failures;
        _session.Tick(At(3600 * 14 + 1));
        Assert.Equal((true, tried), (tried > 0, file.Failures));
        file.SaveFails = false;
        _session.Tick(At(3600 * 14 + 10));
        var stored = _store.Load(id)!;
        Assert.Equal((FlightStatus.Incomplete, At(3600 * 14)), (stored.Status, stored.EndedAt!.Value));
        Assert.NotNull(stored.State.Booking!.PressedAt);
        Assert.NotEqual(id, _session.FlightId);
    }

    [Theory]
    [InlineData(600)]
    [InlineData(3600 * 14)]
    public void Start_them_starts_the_apps_and_goes_on_with_no_flight_of_long_ago(int pressed)
    {
        var id = StartWithPrograms();
        Assert.Equal(ProgramId.ActiveSky, Step(1));
        Steps(2, 500);
        Reopen();
        _session.Tick(At(pressed));
        Steps(pressed, 5);
        Assert.Equal(CommandResult.Ok, _session.StartRest(id, At(pressed + 5), TimeSpan.FromSeconds(pressed + 5)));
        Assert.Equal(ProgramId.ActiveSky, Step(pressed + 6));
        var late = 3600 * 14 + 10;
        _session.Tick(At(late));
        Assert.Equal((id, "longAgo"), (Flight(late)!.Id, Flight(late)!.AtGate));
        Assert.False(Press(id, late));
    }

    [Fact]
    public void A_skipped_ask_read_back_late_discards_the_flight()
    {
        var id = Start();
        Assert.True(Press(id));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(2)));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _fails = new(_store) { FailNetwork = true };
        _session = New(_fails);
        Assert.Equal(id, Flight()!.Id);
        _session.Tick(At(100));
        Assert.Null(Flight());
        Assert.Null(_store.Load(id));
        Assert.Equal("XEXB", _session.Snapshot(At(101)).Offer!.Kept!.To);
    }

    [Fact]
    public void Read_back_failing_once_before_a_load_deletes_nothing()
    {
        var id = Start();
        RecordRows(id);
        Assert.True(Press(id, 5));
        _session.Shutdown(At(6));
        var before = FileRows.Of(_store, id);
        before.AssertPresent();
        ReopenUnread();
        Connect(0);
        _session.Handle(new SimFlightLoaded(At(2), false, false));
        var after = FileRows.Of(_store, id);
        before.AssertKeptIn(after);
        Assert.Equal(before.Asks, after.Asks);
        Assert.False(_session.BookingWanted(id));
        _fails.FailNetworkAlways = false;
        _session.Tick(At(20));
        Assert.NotNull(_store.Load(id)!.State.Booking!.PressedAt);
        Assert.False(Press(id, 30));
    }

    [Fact]
    public void A_moved_flight_put_under_a_restored_one_is_not_deleted_by_a_close_after_Resume()
    {
        var id = Start();
        Assert.True(Press(id));
        _store.Dispose();
        var locked = true;
        using var late = new ReopeningStore(() => locked ? throw new StoreException("store-unavailable", "locked") : FlightStore.Open(_folder.Db));
        _session = New(late);
        Connect(100);
        Run(101, 5, _ => Ground(engines: true));
        locked = false;
        _session.Tick(At(120));
        Assert.Equal(id, Flight()!.Id);
        var rows = late.LoadTrack(id).Count;
        Assert.True(rows > 0);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(121)));
        Run(122, 5, _ => Ground());
        Assert.Equal(FlightStatus.Open, Flight()!.Status);
        _session.Handle(new SimClosed(At(130)));
        Assert.Equal(rows, late.LoadTrack(id).Count(r => r.At < At(120)));
    }

    [Fact]
    public void A_skipped_flight_dropped_beside_one_under_way_does_not_fill_Fly_after_it()
    {
        var skipped = Start();
        Assert.True(Press(skipped));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(skipped, AskId.MakePlan, At(2)));
        _store.Dispose();
        var locked = true;
        using var late = new ReopeningStore(() => locked ? throw new StoreException("store-unavailable", "locked") : FlightStore.Open(_folder.Db));
        _session = New(late);
        Connect(100);
        Run(101, 5, _ => Ground(engines: true));
        var flown = Flight(106)!.Id;
        locked = false;
        _session.Tick(At(120));
        Assert.Equal((flown, null), (Flight(120)!.Id, late.Load(skipped)));
        Assert.Equal(CommandResult.Ok, _session.End(flown, At(121)));
        var offer = _session.Snapshot(At(122)).Offer;
        Assert.NotNull(offer);
        Assert.Null(offer.Kept);
    }

    [Fact]
    public void An_overdue_restored_flight_is_ended_before_the_first_sample_is_recorded()
    {
        var id = Start();
        Assert.True(Press(id));
        Reopen();
        var late = 3600 * 14;
        Connect(late);
        _session.Handle(new SimSampled(At(late + 1), Ground(engines: true)));
        var stored = _store.Load(id)!;
        Assert.Equal((FlightStatus.Incomplete, false), (stored.Status, stored.Active));
        Assert.Empty(_store.LoadTrack(id));
    }

    [Fact]
    public void After_12_h_a_restored_flight_is_kept_and_nothing_is_booked_for_it_before_the_pilot_goes_on()
    {
        var id = StartWithPrograms();
        Assert.Equal(ProgramId.ActiveSky, Step(1));
        Reopen();
        _session.Tick(At(600));
        Assert.NotEqual("longAgo", Flight(600)!.AtGate);
        var late = 3600 * 14;
        _session.Tick(At(late));
        Assert.Equal((id, FlightStatus.Open, "longAgo"), (Flight(late)!.Id, _store.Load(id)!.Status, Flight(late)!.AtGate));
        Assert.False(Press(id, late));
        Assert.Empty(Steps(late + 1, 5));
        Assert.Equal(CommandResult.NoFlight, _session.GoOnWithOld("other"));
        Assert.Equal(CommandResult.Ok, _session.GoOnWithOld(id));
        _session.Tick(At(late + 7));
        Assert.NotEqual("longAgo", Flight(late + 7)!.AtGate);
        Assert.True(Press(id, late + 8));
    }

    [Fact]
    public void A_skipped_ask_read_back_during_a_load_discards_the_flight()
    {
        var id = Start();
        Assert.True(Press(id));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(2)));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _fails = new(_store) { FailNetwork = true };
        _session = New(_fails);
        Connect(0);
        _session.Handle(new SimFlightLoaded(At(1), false, false));
        Assert.Null(Flight());
        Assert.Null(_store.Load(id));
    }

    [Fact]
    public void A_skipped_ask_read_back_after_the_flight_moved_discards_nothing()
    {
        var id = Start();
        Assert.True(Press(id));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(2)));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        _fails = new(_store) { FailNetworkAlways = true };
        _session = New(_fails);
        Connect(10);
        Run(11, 5, _ => Ground(engines: true));
        _fails.FailNetworkAlways = false;
        Run(40, 3, _ => Ground(engines: true));
        Assert.Equal(id, Flight()!.Id);
        Assert.NotEmpty(_store.LoadTrack(id));
    }

    [Theory]
    [InlineData(BookingAt.Closed)]
    [InlineData(BookingAt.Limited)]
    public void With_the_press_used_a_lost_window_says_it_cannot_tell(BookingAt at)
    {
        var id = Start();
        Assert.True(Press(id));
        _session.Booking(id, new(at), At(3));
        Assert.Equal(CantTell, Ask().Line);
    }

    [Fact]
    public void A_press_for_the_old_airline_is_refused_once_the_airline_changed()
    {
        var id = Start();
        var job = Job(id)!;
        _setup = _setup with { Airline = AirlineSite.Parse("other.example") };
        Assert.False(_session.MayBook(id, job.Site, job.Values, At(1)));
        Assert.Null(_store.Load(id)!.State.Booking);
    }

    [Fact]
    public void The_next_flight_gets_a_press_of_its_own_once_the_one_before_is_answered()
    {
        var first = Start();
        Assert.True(Press(first));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(first, AskId.MakePlan, At(2)));
        Reopen();
        var second = Start(600);
        Assert.NotEqual(first, second);
        Assert.True(Job(second)!.LookOnly);
        Assert.False(Press(second, 601));
        // The page says after all that it did not click.
        _session.BookingNotMade(first, At(1), At(602));
        Assert.False(Job(second)!.LookOnly);
        Assert.True(Press(second, 603));
    }

    [Fact]
    public void The_CantTell_line_stays_with_the_switch_turned_off_after_a_press()
    {
        var id = Start();
        Assert.True(Press(id));
        _setup = _setup with { BookForMe = false };
        Reopen();
        Assert.Equal(CantTell, Ask().Line);
    }

    [Fact]
    public void An_ask_closed_in_this_run_keeps_the_restored_flight_through_a_load()
    {
        var id = Start();
        Assert.True(Press(id));
        Reopen();
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(2)));
        Connect(3);
        _session.Handle(new SimFlightLoaded(At(4), false, false));
        Assert.Equal(id, Flight()!.Id);
        Assert.NotNull(_store.Load(id)!.State.Booking!.PressedAt);
    }

    [Fact]
    public void The_flight_in_the_sim_is_recorded_once_the_overdue_one_has_ended()
    {
        var id = Start();
        Assert.True(Press(id));
        Reopen();
        var late = 3600 * 14;
        Connect(late);
        Run(late + 1, 10, _ => Ground(engines: true));
        var now = Flight(late + 11)!;
        Assert.NotEqual(id, now.Id);
        Assert.NotEmpty(_store.LoadTrack(now.Id));
        Assert.Empty(_store.LoadTrack(id));
    }

    [Fact]
    public void An_end_that_could_not_be_saved_takes_no_samples_and_is_saved_later()
    {
        var id = Start();
        Assert.True(Press(id));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        var broken = new Broken(_store);
        _session = New(broken);
        var late = 3600 * 14;
        broken.Fail = true;
        Connect(late);
        Run(late + 1, 12, _ => Ground(engines: true));
        var now = Flight(late + 13)!;
        Assert.NotEqual(id, now.Id);
        Assert.Equal(FlightStatus.Open, _store.Load(id)!.Status);
        broken.Fail = false;
        Run(late + 13, 10, _ => Ground(engines: true));
        var stored = _store.Load(id)!;
        Assert.Equal((FlightStatus.Incomplete, false), (stored.Status, stored.Active));
        Assert.Empty(_store.LoadTrack(id));
        // Nothing of the new flight was lost while the file refused.
        Assert.Contains(_store.LoadTrack(now.Id), r => r.At == At(late + 2));
    }

    [Fact]
    public void The_ask_says_when_the_booking_may_exist()
    {
        var id = Start();
        _session.Booking(id, new(BookingAt.SignedOut), At(1));
        Assert.False(Ask().MayBeBooked);
        Assert.True(Press(id, 2));
        // Between the record and the click.
        _session.Booking(id, new(BookingAt.Checking), At(3));
        Assert.True(Ask().MayBeBooked);
        _session.Booking(id, new(BookingAt.Pressed), At(4));
        Assert.True(Ask().MayBeBooked);
        // The job that was to press did not click: the pilot may.
        _session.Booking(id, new(BookingAt.NotPressed) { NotMade = At(2) }, At(5));
        Assert.False(Ask().MayBeBooked);
        // That is in the file at once.
        Reopen();
        Assert.False(Ask().MayBeBooked);
    }

    [Theory]
    [InlineData(BookingAt.Differs)]
    [InlineData(BookingAt.NoTimeZone)]
    [InlineData(BookingAt.DayUnclear)]
    [InlineData(BookingAt.NoAircraft)]
    [InlineData(BookingAt.SeveralAircraft)]
    [InlineData(BookingAt.Missing)]
    [InlineData(BookingAt.NotReady)]
    [InlineData(BookingAt.NoButton)]
    [InlineData(BookingAt.PageChanged)]
    [InlineData(BookingAt.NotPressed)]
    public void After_a_retry_no_stop_invites_a_second_press(BookingAt stop)
    {
        var id = Start();
        Assert.True(Press(id, 2));
        _session.Booking(id, new(BookingAt.CantTell), At(3));
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(4)));
        _session.Booking(id, new(stop, "From", "XEXA", "XEXC"), At(5));
        Assert.True(Ask().MayBeBooked);
        Assert.DoesNotContain("press Create Booking", Ask().Line);
        Assert.DoesNotContain("Finish the booking", Ask().Line);
        Assert.DoesNotContain("Book it there", Ask().Line);
    }

    /// <summary>"Not made" is of one press, by its own time: late word of an old one leaves a newer one open.</summary>
    [Fact]
    public void Late_word_of_an_old_press_leaves_a_newer_one_open()
    {
        var id = Start();
        Assert.True(Press(id, 2));
        _session.BookingNotMade(id, At(2), At(3));
        Assert.Null(_session.OpenPress);
        Assert.True(Press(id, 4));
        _session.BookingNotMade(id, At(2), At(5));
        _session.Booking(id, new(BookingAt.NotPressed) { NotMade = At(2) }, At(5));
        _session.BookingTakenBack(id, At(2), BookingAt.NotPressed, At(5));
        Assert.Equal((At(4), true), (_session.OpenPress, Ask().MayBeBooked));
        // Its own word ends it, also where the ask said meanwhile that wayPoint can't tell.
        _session.Booking(id, new(BookingAt.Closed), At(6));
        Assert.Equal(CantTell, Ask().Line);
        _session.BookingNotMade(id, At(4), At(7));
        Assert.Equal((null, false), (_session.OpenPress, Ask().MayBeBooked));
        Assert.DoesNotContain("wayPoint pressed", Ask().Line);
    }

    [Theory]
    [InlineData(BookingAt.OtherAirline, false)]
    [InlineData(BookingAt.NotPressed, false)]
    // The pilot looked at the page and closed it before they tried again.
    [InlineData(BookingAt.OtherAirline, true)]
    public void A_press_known_not_to_be_made_is_no_booking_also_at_the_limit(BookingAt stop, bool closes)
    {
        // A1-R8.
        const string Says = "wayPoint has asked vAMSYS as often as it may for now. Try again at 10:02Z.";
        var id = Start();
        Assert.True(Press(id, 2));
        _session.Booking(id, new(stop) { NotMade = At(2) }, At(3));
        Assert.Null(_session.OpenPress);
        if (closes)
        {
            _session.Booking(id, new(BookingAt.Closed), At(4));
            Assert.Equal(("vAMSYS's page is closed.", false), (Ask().Line, Ask().MayBeBooked));
        }
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(5)));
        // It still looks for a booking first.
        Assert.Equal((false, true), (Job(id)!.LookOnly, Job(id)!.CheckFirst));
        _session.Booking(id, new(BookingAt.Limited, Shown: Says), At(6));
        Assert.Equal((Says + " Until then you can book in your browser.", false), (Ask().Line, Ask().MayBeBooked));
        // The flight is kept over a restart, still with no booking claimed.
        Reopen();
        Assert.Equal(id, Flight()!.Id);
        Assert.False(Ask().MayBeBooked);
        // Nor does the restart forget that a look comes first.
        Assert.Equal((false, true), (Job(id)!.LookOnly, Job(id)!.CheckFirst));
        Assert.True(Press(id, 130));
        Assert.False(Press(id, 131));
    }

    [Theory]
    [InlineData(BookingAt.Pressed)]
    [InlineData(BookingAt.CantTell)]
    [InlineData(BookingAt.Refused)]
    public void A_press_that_was_made_or_may_have_been_stays_so_at_the_limit(BookingAt said)
    {
        var id = Start();
        Assert.True(Press(id, 2));
        _session.Booking(id, new(said), At(3));
        _session.Booking(id, new(BookingAt.CantTell), At(4));
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(5)));
        _session.Booking(id, new(BookingAt.Limited, Shown: "Later."), At(6));
        Assert.Equal((true, CantTell), (Ask().MayBeBooked, Ask().Line));
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(7)));
        Assert.False(Press(id, 8));
        _session.Booking(id, new(BookingAt.OtherAirline), At(9));
        Assert.Equal(CommandResult.Ok, _session.RetryBooking(id, At(10)));
        _session.Booking(id, new(BookingAt.Limited, Shown: "Later."), At(11));
        Assert.True(Ask().MayBeBooked);
    }

    [Fact]
    public void Unread_rows_release_nothing()
    {
        var id = Start();
        _session.BeginStarts(At(0), TimeSpan.Zero, held: true);
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(1)));
        Assert.True(_session.Snapshot(At(1)).Flight!.Starting!.Skipped);
        // The "Not this time" is in the file, but what the file says can't be read.
        ReopenUnread();
        Connect(0);
        Assert.Equal(CommandResult.NothingHeld, _session.StartAnyway(id, At(2), TimeSpan.Zero));
        _session.ReleaseStarts(At(2), TimeSpan.Zero);
        Assert.True(_session.Snapshot(At(2)).Flight!.Starting!.Held);
    }

    [Fact]
    public void A_booking_seen_may_be_said_to_exist()
    {
        var id = Start();
        Assert.True(_session.Booked(id, "AB12", At(5)));
        Assert.True(Ask().MayBeBooked);
    }

    [Fact]
    public void A_newer_never_flown_flight_does_not_hide_where_the_pilot_arrived()
    {
        var plan = Plans.Read("matching.json").Plan;
        var flown = new StoredFlight
        {
            Id = "last", Status = FlightStatus.Completed, Source = "real", StartedAt = At(-900), EndedAt = At(-800), LastSavedAt = At(-800), Active = true,
            State = new SavedState { Detector = new DetectorState { Latitude = plan.Destination.Lat, Longitude = plan.Destination.Lon, Stage = FlightStage.OnStand } },
            Start = new StartInfo(Tools.SimBriefOffline, "XEXC", "XEXB", At(-900)),
        };
        _store.Save(new FlightBatch(flown, [], [], []));
        _store.SavePlan("last", new PlanRecord("900000009", "wp-x", At(-800), At(-750), Plans.Text("matching.json")));
        _store.Save(new FlightBatch(flown with
        {
            Id = "unused", Status = FlightStatus.Incomplete, Active = false, EndedAt = At(-100), State = new SavedState { Booking = new(At(-700), null, null) },
        }, [], [], []));
        Start();
        Assert.Contains("wayPoint last saw you arrive at XEXB", Flight()!.Asks.Single(a => a.Id == "jumpseat").Line);
    }

    [Fact]
    public void A_flight_with_a_press_and_started_programs_does_neither_again_after_a_restart()
    {
        var id = StartWithPrograms();
        Assert.Equal(ProgramId.ActiveSky, Step(1));
        Assert.True(Press(id, 2));
        foreach (var at in new[] { 100, 1000 })
        {
            Reopen();
            Assert.Equal(id, Flight()!.Id);
            Assert.False(Press(id, at));
            Assert.Empty(Steps(at, 400));
            Assert.False(Flight(at + 400)!.Starting!.Live);
        }
    }

    [Theory]
    [InlineData("load")]
    [InlineData("close")]
    [InlineData("jump")]
    public void A_press_and_started_programs_are_both_kept_over_a_reload(string how)
    {
        var id = StartWithPrograms();
        Connect(0);
        Run(1, 3, _ => Ground());
        Assert.Equal(ProgramId.ActiveSky, Step(4));
        Assert.True(Press(id, 5));
        if (how == "load") _session.Handle(new SimFlightLoaded(At(6), false, false));
        else if (how == "close") _session.Handle(new SimClosed(At(6)));
        else Run(6, 2, _ => Ground(lat: 10, lon: 10));
        Assert.NotNull(_store.Load(id)!.State.Booking?.PressedAt);
        Assert.NotNull(_store.Load(id)!.State.Starts);
        Assert.False(Press(id, 8));
        // The run goes on with the next program; the tried one is not tried again.
        Assert.True(Flight(9)!.Starting!.Live);
        Assert.Equal(ProgramId.Msfs2024, Assert.Single(Steps(9, 10, ProgramId.ActiveSky)));
        Reopen();
        Assert.Equal(id, Flight()!.Id);
        Assert.False(Press(id, 30));
        Assert.Empty(Steps(30, 400));
        Assert.NotNull(_store.Load(id)!.State.Booking?.PressedAt);
        Assert.NotNull(_store.Load(id)!.State.Starts);
    }

    [Fact]
    public void A_save_that_fails_during_the_load_keeps_the_press_and_the_programs()
    {
        var id = StartWithPrograms();
        Connect(0);
        Assert.Equal(ProgramId.ActiveSky, Step(1));
        Assert.True(Press(id, 2));
        _fails.Fail = true;
        _session.Handle(new SimFlightLoaded(At(3), false, false));
        var stored = _store.Load(id)!.State;
        Assert.NotNull(stored.Booking?.PressedAt);
        Assert.NotNull(stored.Starts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_rows_unread_nothing_is_deleted_pressed_or_started(bool moves)
    {
        var id = StartWithPrograms();
        Assert.Equal(ProgramId.ActiveSky, Step(1));
        RecordRows(id);
        Assert.True(Press(id, 5));
        _session.Shutdown(At(6));
        var before = FileRows.Of(_store, id);
        before.AssertPresent();
        ReopenUnread();
        Connect(100);
        _session.Handle(new SimFlightLoaded(At(101), false, false));
        var after = FileRows.Of(_store, id);
        before.AssertKeptIn(after);
        Assert.Equal(before.Asks, after.Asks);
        Assert.False(Press(id, 102));
        // Nothing runs: a run that were wrongly live would give the sim.
        Assert.Empty(Steps(102, 10));
        if (moves)
        {
            Run(120, 5, _ => Ground(engines: true));
            Assert.True(Flight()!.Active);
        }
        _fails.FailNetworkAlways = false;
        _session.Tick(At(200));
        _session.Shutdown(At(201));
        Assert.Equal(id, Flight()!.Id);
        Assert.NotNull(_store.Load(id)!.State.Booking?.PressedAt);
        Assert.NotNull(_store.Load(id)!.State.Starts);
        Assert.Contains(Flight()!.Asks, a => a.Id == "makePlan");
        if (moves) Assert.NotEmpty(_store.LoadTrack(id));
    }

    [Fact]
    public void After_12_h_a_flight_with_both_ends_and_the_next_Start_has_its_own()
    {
        var id = StartWithPrograms();
        Assert.Equal(ProgramId.ActiveSky, Step(1));
        Assert.True(Press(id, 2));
        Reopen();
        var late = 3600 * 14;
        StoppedLate(id);
        Assert.Empty(Steps(late + 1, 400));
        Assert.Null(Job(id));
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline) with { DepartureTime = "01:00" }, At(late + 500)));
        _session.BeginStarts(At(late + 500), TimeSpan.FromSeconds(late + 500));
        var next = _session.FlightId!;
        Assert.NotEqual(id, next);
        Assert.Equal(ProgramId.ActiveSky, Step(late + 501));
        // The programs are its own; the press before may have booked.
        Assert.False(Press(next, late + 502));
        Assert.True(Job(next)!.LookOnly);
    }

    [Fact]
    public void A_flight_kept_for_its_programs_alone_does_not_end_after_12_h()
    {
        var id = StartWithPrograms();
        Reopen();
        _session.Tick(At(3600 * 14));
        Assert.Equal((id, FlightStatus.Open), (Flight(3600 * 14)!.Id, Flight(3600 * 14)!.Status));
    }

    [Fact]
    public void Both_records_survive_an_interruption_Resume_and_another_restart()
    {
        var id = StartWithPrograms();
        Connect(0);
        Assert.Equal(ProgramId.ActiveSky, Step(1));
        Assert.True(Press(id, 1));
        Run(2, 5, _ => Ground(engines: true));
        _session.Shutdown(At(10));
        Reopen();
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(20)));
        Connect(21);
        Run(22, 5, _ => Ground(engines: true));
        _session.Shutdown(At(40));
        Assert.NotNull(_store.Load(id)!.State.Booking?.PressedAt);
        Assert.NotNull(_store.Load(id)!.State.Starts);
        Reopen();
        Assert.False(Press(id, 50));
        Assert.Empty(Steps(50, 400));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Not_this_time_keeps_a_restored_flight_that_has_started_programs(bool readLate)
    {
        var id = StartWithPrograms();
        Assert.True(Press(id, 1));
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.MakePlan, At(2)));
        if (readLate)
        {
            ReopenUnread();
            _fails.FailNetworkAlways = false;
            _fails.FailNetwork = true;
            _session = New(_fails);
        }
        else Reopen();
        _session.Tick(At(100));
        Assert.Equal(id, Flight()!.Id);
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(101)));
        Assert.Null(_store.Load(id));
    }

    [Fact]
    public void A_file_opened_late_keeps_the_restored_flight_with_both_records_under_the_question()
    {
        var id = StartWithPrograms();
        Assert.Equal(ProgramId.ActiveSky, Step(1));
        RecordRows(id);
        Assert.True(Press(id, 5));
        _session.Shutdown(At(6));
        var before = FileRows.Of(_store, id);
        before.AssertPresent();
        _store.Dispose();
        var locked = true;
        using var late = new ReopeningStore(() => locked ? throw new StoreException("store-unavailable", "locked") : FlightStore.Open(_folder.Db));
        _session = New(late);
        Connect(100);
        Run(101, 5, _ => Ground(engines: true));
        locked = false;
        _session.Tick(At(120));
        Assert.Equal((id, FlightStatus.Interrupted), (Flight()!.Id, Flight()!.Status));
        before.AssertKeptIn(FileRows.Of(late, id));
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(121)));
        Run(122, 5, _ => Ground());
        _session.Shutdown(At(130));
        var stored = late.Load(id)!.State;
        Assert.NotNull(stored.Booking?.PressedAt);
        Assert.NotNull(stored.Starts);
    }

    [Fact]
    public void A_held_run_of_a_file_opened_late_is_not_let_go_after_Resume()
    {
        var id = Start();
        _session.BeginStarts(At(0), TimeSpan.Zero, held: true);
        RecordRows(id);
        Assert.True(Press(id, 5));
        _session.Shutdown(At(6));
        Assert.True(_store.Load(id)!.State.Starts!.Held);
        _store.Dispose();
        var locked = true;
        using var late = new ReopeningStore(() => locked ? throw new StoreException("store-unavailable", "locked") : FlightStore.Open(_folder.Db));
        _session = New(late);
        Connect(100);
        Run(101, 5, _ => Ground(engines: true));
        locked = false;
        _session.Tick(At(120));
        Assert.Equal((id, FlightStatus.Interrupted), (Flight()!.Id, Flight()!.Status));
        Assert.False(late.Load(id)!.State.Starts!.Held);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(121)));
        Run(121, 1, _ => Ground(engines: true));
        _session.ReleaseStarts(At(122), TimeSpan.FromSeconds(122));
        Assert.Equal((false, false), (Flight()!.Starting!.Held, Flight()!.Starting!.Live));
        Assert.Null(Step(123));
    }

    [Theory]
    [InlineData("working")]
    [InlineData("pressed")]
    [InlineData("seen")]
    [InlineData("elsewhere")]
    public void Cancel_takes_the_booking_job_and_record_with_the_flight(string at)
    {
        var id = StartWithPrograms();
        var job = Job(id)!;
        if (at == "working") _session.Booking(id, new(BookingAt.Aircraft), At(1));
        if (at is "pressed" or "elsewhere") Assert.True(Press(id, 1));
        if (at == "seen") Assert.True(_session.Booked(id, "AB12", At(1)));
        if (at == "elsewhere")
        {
            // Kept with its old detector, the restored flight could not be cancelled once the aircraft stood elsewhere.
            Connect(2);
            Run(3, 3, _ => Ground());
            _session.Shutdown(At(10));
            Reopen();
            Connect(100);
            Run(101, 3, _ => Ground(lat: -34.99));
        }
        Assert.Equal(CommandResult.Ok, _session.Cancel(id, At(200)));
        Assert.Null(_store.Load(id));
        Assert.False(_session.BookingWanted(id));
        Assert.False(_session.MayBook(id, job.Site, job.Values, At(201)));
        Assert.False(_session.Booked(id, "ZZ99", At(202)));
        Assert.Null(_store.Load(id));
        var next = StartWithPrograms(300);
        Assert.NotEqual(id, next);
        // What was pressed outlives the flight; what was not, or was answered, does not.
        Assert.Equal(at is "pressed" or "elsewhere", Job(next)!.LookOnly);
        Assert.Equal(ProgramId.ActiveSky, Step(301));
    }

    [Fact]
    public void A_cancel_the_file_refuses_leaves_the_press_the_job_and_the_flight()
    {
        var id = StartWithPrograms();
        Assert.True(Press(id, 1));
        _store.Dispose();
        _store = FlightStore.Open(_folder.Db);
        var broken = new Broken(_store);
        _session = New(broken);
        broken.Fail = true;
        Assert.Equal(CommandResult.StoreUnavailable, _session.Cancel(id, At(100)));
        Assert.Equal(id, Flight()!.Id);
        Assert.True(_session.BookingWanted(id));
        Assert.True(Job(id)!.LookOnly);
        Assert.NotNull(_store.Load(id)!.State.Booking?.PressedAt);
    }

    [Theory]
    [InlineData("cancelled")]
    [InlineData("overdue")]
    public void From_keeps_naming_the_last_completed_arrival(string how)
    {
        _store.Save(new FlightBatch(new StoredFlight
        {
            Id = "done", Source = "real", Status = FlightStatus.Completed, StartedAt = At(-600), EndedAt = At(-100), Active = true,
            Start = new StartInfo(Tools.JustFly, "XEXC", "XEXD", At(-600)),
            State = new SavedState { Detector = new DetectorState { Latitude = -35, Longitude = -20 } },
        }, [], [], []));
        var id = StartWithPrograms();
        Assert.True(Press(id, 1));
        Reopen();
        // Restored and open: nothing is offered, as the flight waits.
        Assert.Null(_session.Snapshot(At(500)).Offer);
        var at = At(how == "cancelled" ? 500 : 3600 * 14);
        if (how == "cancelled") Assert.Equal(CommandResult.Ok, _session.Cancel(id, at));
        else StoppedLate(id);
        Assert.Equal(new SuggestedFrom("XEXD", "lastFlight"), _session.Snapshot(at).Offer!.From);
    }
}
