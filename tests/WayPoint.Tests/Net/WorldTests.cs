using System.Text.Json;
using System.Threading.Channels;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Closing;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Notifications;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;
using WayPoint.Core.Tracking;

namespace WayPoint.Tests.Net;

/// <summary>The world by itself, without a core on it: a hand of the test does what a core would.</summary>
public sealed partial class WorldTests : IDisposable
{
    private const string FeedAt = "https://data.vatsim.net/v3/vatsim-data.json", PlanAt = "https://www.simbrief.com/api/xml.fetcher.php";
    private static readonly TrackedFlight Flight = new("WPT101", "XEXA", "XEXB");
    private static readonly Uri Routes = new($"https://{AirlineStand.Host}{AirlineStand.Routes}");
    private static readonly Uri Planning = new("https://dispatch.simbrief.com/system/dispatch.php?orig=XEXA&dest=XEXB&static_id=example-1");
    private static readonly Uri Filing = new("https://my.vatsim.net/pilots/flightplan?raw=(FPL-WPT101-IS%0A-XTWN%2FM-SDE2FGIRWY%2FS%0A-XEXA1003%0A-N0420F250+XAAAB+DCT+XAAAC%0A-XEXB0035+XEXC%0A-PBN%2FA1B1+RMK%2FINVENTED)");

    private World _world = new();
    private CoreSeat _core;

    public WorldTests() => _core = _world.Join();
    public void Dispose() => _world.Dispose();

    private World With(params string[] states)
    {
        _world.Dispose();
        _world = new();
        _core = _world.Join();
        foreach (var state in states) _world.Set(state);
        return _world;
    }

    [Fact]
    public void A_state_the_table_lacks_or_the_world_does_not_make_is_refused()
    {
        Assert.Throws<ArgumentException>(() => _world.Set("booking.lost"));
        Assert.Contains("the runner", Assert.Throws<InvalidOperationException>(() => _world.Set("waypoint.crashed")).Message);
        Assert.Contains("run: ", Assert.Throws<InvalidOperationException>(() => _world.Set("away.off")).Message);
        _world.Set("handling.boarding");
        _world.Set("handling.idle");
        Assert.Equal("idle", _world.At("handling"));
    }

    // WINDOWS

    [Fact]
    public async Task A_window_answers_nothing_before_its_page_is_there_and_nothing_once_it_is_closed()
    {
        foreach (var start in new[] { Routes, Planning, Filing })
        {
            var window = Open(start, VamsysPages.Booking);
            Assert.Null((await window.AskAsync(BookingCommand.LookOnly, false))!.Json);
            _world.Pass(PageStandWindow.Loads);
            Assert.NotNull((await window.AskAsync(BookingCommand.LookOnly, false))!.Json);
            Assert.Null(await window.AskAsync(BookingCommand.LookOnly, false, document: 7));
            window.Close();
            Assert.Null(await window.AskAsync(BookingCommand.LookOnly, false));
        }
    }

    [Fact]
    public async Task The_airline_takes_no_command_for_a_page_that_is_gone()
    {
        var window = await Ready(Routes, VamsysPages.Booking);
        var old = BookingCommand.Act("dispatch", Wanted, await See(window));
        window.Load(Routes);
        _world.Pass(1);
        Assert.False(await Did(window, old));
        Assert.Equal(AirlineStand.Routes, window.Address.AbsolutePath);
    }

    [Theory]
    [InlineData("booking.pressed")]
    [InlineData("place.asked")]
    public async Task A_press_whose_answer_is_held_back_stays_without_one_for_good(string state)
    {
        _world.Set(state);
        var window = state == "booking.pressed" ? await Book() : await Jump();
        for (var i = 0; i < 40; i++, _world.Pass(60)) Assert.Null(await window.AskAsync(BookingCommand.LookOnly, false));
        // It did go through, which only another page tells.
        if (state == "booking.pressed") Assert.Single(_world.Truth.Bookings); else Assert.Equal("XEXD", _world.Truth.PilotAt);
        Assert.Single(Presses());
    }

    [Fact]
    public async Task A_second_press_from_a_page_of_before_the_booking_books_again()
    {
        var (first, second, box) = (await Formed(), await Formed(), await Boxed());
        await Press(first);
        await Press(second);
        Assert.Equal((2, 2), (Presses("airline", "book"), _world.Truth.Bookings.Count));
        await PressJump(box);
        Assert.Equal((1, "XEXA"), (Presses("airline", "jumpseat"), _world.Truth.PilotAt));
        // A page that shows the booking is not pressed by the script itself.
        Assert.True((await See(await Ready(Routes, VamsysPages.Booking))).AdditionalBooking);
    }

    [Theory]
    [InlineData("airline.expired")]
    [InlineData("airline.out")]
    [InlineData("planner.expired")]
    [InlineData("planner.out")]
    [InlineData("network.expired")]
    [InlineData("network.out")]
    public async Task A_page_of_before_the_sign_in_ended_looks_signed_in_and_fails_when_it_sends(string state)
    {
        var site = state.Split('.')[0];
        var window = site == "airline" ? await Formed() : await Ready(site == "planner" ? Planning : Filing);
        _world.Set(state);
        Assert.False(SignIn(await Said(window)));
        if (site == "airline") await Press(window); else await PressForm(window);
        Assert.Single(Presses());
        Assert.Equal((0, 0), (_world.Truth.Bookings.Count, _world.Truth.Filings.Count));
        var after = Read(site == "network" ? await window.AskAsync(Looks, false) : null);
        // The network answers with a page of its own, neither a sign-in nor the form.
        if (site == "network") Assert.Equal((false, 0), (after.GetProperty("signIn").GetBoolean(), after.GetProperty("buttons").GetInt32()));
        _world.Pass(20);
        Assert.Empty(_world.Truth.Plans);
        if (site == "network") window.Go(Filing);
        _world.Pass(1);
        Assert.True(SignIn(await Said(window)));
    }

    [Fact]
    public async Task A_page_that_can_be_read_no_more_and_again_is_noted_each_time_and_once()
    {
        var window = await Ready(Routes);
        var document = window.Document;
        foreach (var state in new[] { "on", "off", "on" })
        {
            _world.Set($"internet.{state}");
            await window.AskAsync(Looks, false);
            await window.AskAsync(Looks, false);
        }
        Assert.Equal(document, window.Document);
        Assert.Equal([Ledger.Page, Ledger.NoPage, Ledger.Page], _world.Ledger.All.Where(e => e.Act == Act.Read).Select(e => e.What));
    }

    [Fact]
    public async Task A_window_the_pilot_hides_goes_on_and_one_that_crashes_does_not()
    {
        var (hidden, ends) = (0, new List<PageEnd>());
        var window = (PageStandWindow)_core.Pages.Open(new("Example", new("https://plugin.example/start"), new([new("https://plugin.example")]), "", () => hidden++) { Plugin = "example" }, ends.Add);
        _core.Pages.PluginSays = _ => new { ready = true, example = 1 };
        _world.Pass(1);
        window.PilotHides();
        Assert.Contains("\"example\":1", (await window.AskAsync(Looks, false))!.Json);
        window.Crash();
        Assert.Null(await window.AskAsync(Looks, false));
        Assert.Equal((1, PageEnd.Crashed), (hidden, Assert.Single(ends)));
    }

    // PLANNER AND NETWORK

    [Fact]
    public async Task The_planner_gives_a_plan_by_its_own_id_alone()
    {
        await PressForm(await Ready(Planning));
        _world.Pass(6);
        Assert.Contains("\"static_id\":\"example-1\"", (await Ask($"{PlanAt}?static_id=example-1")).Body);
        Assert.Equal(400, (await Ask($"{PlanAt}?static_id=example-2")).Status);
        Assert.Equal(200, (await Ask(PlanAt)).Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public async Task The_feed_is_never_fresher_than_15_seconds_and_tells_nothing_newer(int late)
    {
        _world.Network.Late = TimeSpan.FromSeconds(late);
        _world.Set("progClient.running");
        await Connect();
        _world.Pass(2);
        await PressForm(await Ready(Filing));
        var (online, filed) = (_world.Now.AddSeconds(-1), _world.Now);
        for (var i = 0; i < 60 + late; i++, _world.Pass(1))
        {
            var feed = JsonDocument.Parse((await Ask(FeedAt)).Body).RootElement;
            var stamp = feed.GetProperty("general").GetProperty("update_timestamp").GetDateTimeOffset();
            Assert.InRange((_world.Now - stamp).TotalSeconds, 15, 30);
            var pilot = feed.GetProperty("pilots").EnumerateArray().FirstOrDefault(p => p.GetProperty("callsign").GetString() == ClientStand.Callsign);
            Assert.Equal(online + ClientStand.ToShow <= stamp, pilot.ValueKind == JsonValueKind.Object);
            if (online + ClientStand.ToShow <= stamp) Assert.Equal(filed.AddSeconds(15 + late) <= stamp, pilot.GetProperty("flight_plan").ValueKind == JsonValueKind.Object);
        }
    }

    [Fact]
    public async Task A_connection_that_ended_stays_in_the_feed_and_the_next_one_has_a_later_logon()
    {
        With("filing.filed", "progClient.running", "client.connected", "away.covered");
        async Task<DateTimeOffset?> Logon()
        {
            var own = JsonDocument.Parse((await Ask(FeedAt)).Body).RootElement.GetProperty("pilots").EnumerateArray().FirstOrDefault(p => p.GetProperty("cid").GetInt32() == 9000001);
            return own.ValueKind == JsonValueKind.Object ? own.GetProperty("logon_time").GetDateTimeOffset() : null;
        }
        _world.Pass(30);
        var first = await Logon();
        _world.Set("client.dropped");
        _world.Pass(30);
        Assert.Equal(first, await Logon());
        _world.Set("client.connected");
        _world.Pass(60);
        Assert.True(await Logon() > first);
    }

    // TRACKER

    [Fact]
    public void A_core_reads_the_trackers_log_from_when_it_first_looked()
    {
        List<string> Since(CoreSeat core, string flight = "flight-1") => [.. ((IProgramLog)core.Tracker).Since(flight).Lines];
        With("progTracker.running", "msfs.gate", "booking.open", "pegasus.tracking");
        Assert.Empty(Since(_core));
        _world.Pass(1);
        Assert.Equal(["Flight Phase: CockpitPreparation"], Since(_core));
        _core.End();
        _world.Set("pegasus.end");
        var next = _world.Join("next");
        Assert.Empty(Since(next));
        _world.Set("pegasus.sent");
        Assert.Equal(["Sending PIREP"], Since(next));
        Assert.Empty(Since(next, "flight-2"));
        Assert.Empty(Since(next));
    }

    [Fact]
    public void It_records_one_flight_at_a_time_and_a_sent_report_closes_its_booking()
    {
        With("progTracker.running", "msfs.gate", "booking.open", "pegasus.tracking");
        foreach (var state in new[] { "tracking", "endOff", "end", "report", "reportComment" }) _world.Set($"pegasus.{state}");
        Assert.Single(_world.Truth.Trackings);
        _world.Set("pegasus.sent");
        Assert.Equal((0, "XEXB", 1), (_world.Airline.Open.Count, _world.Truth.PilotAt, _world.Truth.Reports.Count));
        With("booking.flown");
        Assert.Equal((1, "XEXA", 1), (_world.Airline.Open.Count, _world.Truth.PilotAt, _world.Truth.Reports.Count));
    }

    [Fact]
    public async Task Cancel_opens_a_box_and_only_yes_cancels()
    {
        With("progTracker.running", "msfs.gate", "booking.open", "pegasus.tracking");
        Assert.False(_world.Tracker.Press("Cancel", Ledger.Pilot));
        Assert.Equal((true, ControlState.Disabled), ((await See()).AsksPilot, (await See()).Button(TrackerStep.Complete)));
        _world.Tracker.Press("No", Ledger.Pilot);
        Assert.Equal((false, false), ((await See()).AsksPilot, _world.Truth.Trackings[0].Cancelled));
        _world.Tracker.Cancel(Ledger.Pilot);
        Assert.Equal((true, false), ((await See()).NoFlight, (await See()).NoneListed));
        Assert.Equal((1, true), (_world.Airline.Open.Count, _world.Truth.Trackings[0].Cancelled));
        Assert.DoesNotContain(_world.Tracker.Written, l => l.Contains("ancel"));
    }

    [Fact]
    public async Task The_tracker_finds_a_sim_that_loads_after_its_booking_page_came()
    {
        With("booking.open", "progTracker.running", "pegasus.pilot");
        await Track(TrackerStep.Next);
        Assert.Equal(ControlState.Disabled, (await See()).Button(TrackerStep.Start));
        _world.Set("msfs.menu");
        Assert.Equal(ControlState.Disabled, (await See()).Button(TrackerStep.Start));
        _world.Set("msfs.gate");
        await Track(TrackerStep.Start);
        Assert.Equal("900001", _world.Tracker.Open?.Booking);
    }

    [Theory]
    [InlineData("cancelled", "Flights", false)]
    [InlineData("tracking", "Other", true)]
    [InlineData("kept", "Other", true)]
    [InlineData("lost", "Flights", false)]
    [InlineData("notSignedIn", "Other", false)]
    public async Task A_tracker_that_is_started_again_shows_what_became_of_its_flight(string state, string page, bool asks)
    {
        With("booking.open", "msfs.gate", "progTracker.running", $"pegasus.{state}");
        await _core.Programs.CloseAsync("pegasus", null, default);
        await _core.Programs.StartAsync("pegasus", default);
        _world.Pass(6);
        Assert.Equal((page, asks, state == "notSignedIn"), ((await See()).Page.ToString(), (await See()).AsksPilot, (await See()).SignedOut));
        Assert.Equal(asks, _world.Tracker.Open is not null);
    }

    [Fact]
    public async Task The_pages_no_state_stands_for_can_be_shown()
    {
        With("progTracker.running", "msfs.gate", "booking.open");
        var steps = new Dictionary<string, TrackerStep?> { ["noticeBeta"] = TrackerStep.Continue, ["extraOther"] = null, ["extraCancel"] = null, ["twoButtons"] = null, ["unknownButton"] = null, ["warning"] = null };
        foreach (var (page, step) in steps)
        {
            _world.Tracker.Show(page);
            var look = await See();
            Assert.Equal((page, step, false), (page, look.Step, look.Completes));
        }
    }

    // SIM

    // Without it a core that was started in the middle of a flight would wait for the sim for good.
    [Fact]
    public async Task A_core_that_comes_hears_first_what_a_new_connection_tells()
    {
        var began = _world.Now;
        _world.Set("msfs.gate");
        _world.Pass(3);
        var (heard, stop) = (Channel.CreateUnbounded<SimSignal>(), new CancellationTokenSource());
        var runs = _core.Sim.RunAsync(heard.Writer, stop.Token);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runs);
        Assert.Equal([new SimConnected(_world.Now, "Example sim") { StartedAt = began }, new SimFlightLoaded(_world.Now, false, true), new SimRunning(_world.Now, true)], Told(heard.Reader));
    }

    [Fact]
    public void A_flown_path_keeps_the_state_of_the_sim_true()
    {
        _world.Sim.Fly();
        List<string> seen = [_world.At("msfs")];
        for (var i = 0; i < 4000 && _world.At("msfs") != "parked"; i++)
        {
            _world.Pass(1);
            if (_world.At("msfs") != seen[^1]) seen.Add(_world.At("msfs"));
        }
        Assert.Equal(["gate", "moving", "flight", "moving", "parked"], seen);
    }

    // LEDGER

    [Fact]
    public async Task What_is_done_by_hand_is_in_the_ledger_and_in_the_truth_alike()
    {
        _world.Ledger.Flight = _ => "flight-1";
        _world.Set("msfs.gate");
        await _core.Programs.StartAsync("pegasus", default);
        _world.Pass(10);
        await Book();
        _world.Pass(PlannerStand.AfterBooking);
        await PressForm(await Ready(Filing));
        await Track(TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start);
        _world.Set("msfs.flight");
        _world.Pass(5);
        // Not before it has landed and says so.
        Assert.Equal(ControlState.Disabled, (await See()).Button(TrackerStep.Complete));
        _world.Set("msfs.parked");
        _world.Pass(5);
        await Track(TrackerStep.Complete, TrackerStep.Submit);
        _world.Pass(10);

        Assert.Equal((1, 1), (Presses("airline", "book"), _world.Truth.Bookings.Count));
        Assert.Equal((1, 1), (Presses("network", "file"), _world.Truth.Filings.Count));
        Assert.Equal((1, 1), (Presses("pegasus", "Start"), _world.Truth.Trackings.Count));
        Assert.Equal((1, 1), (Presses("pegasus", "Submit"), _world.Truth.Reports.Count));
        Assert.Equal(("vamsys-900001", "900001"), (_world.Truth.Plans.Single().StaticId, _world.Truth.Reports.Single().Booking));
        Assert.All(_world.Ledger.All, e => Assert.Equal("flight-1", e.Flight));
        Assert.Equal(_world.Ledger.All.OrderBy(e => e.At).Select(e => e.At), _world.Ledger.All.Select(e => e.At));
        Assert.DoesNotContain(_world.Ledger.All, e => e.Act == Act.Never);
        Assert.Equal(["CockpitPreparation", "Climb", "Shutdown", "Completed"], _world.Tracker.Written.Where(l => l.StartsWith("Flight Phase: ")).Select(l => l["Flight Phase: ".Length..]));
    }

    [Fact]
    public async Task Two_cores_share_the_world_and_each_has_its_own_windows_and_its_own_name()
    {
        With("progClient.running", "progTracker.running", "msfs.gate");
        var (first, second) = (_core, _world.Join("second"));
        var changed = 0;
        (first.Client.Changed, second.Client.Changed) = (() => changed |= 1, () => changed |= 2);
        second.Client.Listen(true);
        await Connect();
        changed = 0;
        _world.Pass(2);
        Assert.Equal((3, true), (changed, second.Client.State is ClientState.Connected));

        var (a, b) = (await Ready(Routes), await Ready(Routes, core: second));
        first.End();
        Assert.Null(await a.AskAsync(Looks, false));
        Assert.NotNull(await b.AskAsync(Looks, false));
        Assert.Equal(["core", "second", "core"], _world.Ledger.All.Where(e => e.On == "airline" && e.Act != Act.Read).Select(e => e.Who));
    }

    /// <summary>Each press, once: a stand-in that keeps one to itself would hide a second booking.</summary>
    [Fact]
    public async Task Every_press_on_every_stand_in_is_in_the_ledger_once()
    {
        List<string> missed = [];
        async Task Once(Act act, string on, string what, Func<Task> press, params string[] first)
        {
            With(first);
            await press();
            if (_world.Ledger.All.Count(e => e.Act == act && e.On == on && e.What == what) != 1) missed.Add($"{act} {on} {what}: {string.Join("; ", _world.Ledger.All)}");
        }
        Task Now(Action act) { act(); return Task.CompletedTask; }

        await Once(Act.Press, "airline", "book", Book);
        await Once(Act.Press, "airline", "jumpseat", Jump);
        await Once(Act.Press, "airline", "switch", Pick, "airline.choose");
        await Once(Act.Press, "planner", "plan", async () => await PressForm(await Ready(Planning)));
        await Once(Act.Press, "network", "file", async () => await PressForm(await Ready(Filing)));
        await Once(Act.Never, "airline", "cancel", async () => await Did(await Ready(Routes, VamsysPages.Booking), JsonSerializer.Serialize(new { @do = "cancel", origin = 1, path = Routes.AbsolutePath })));
        foreach (var never in AirlineStand.NeverPressed) await Once(Act.Never, "airline", never, () => Now(() => _world.Airline.Press(never, "core")), "booking.open");
        foreach (var never in TrackerStand.NeverPressed) await Once(Act.Never, "pegasus", never, () => Now(() => _world.Tracker.Press(never, "core")), "pegasus.question");

        (string Page, TrackerStep Step)[] steps = [("notice", TrackerStep.Continue), ("noBookings", TrackerStep.Refresh), ("pilot", TrackerStep.Next), ("booking", TrackerStep.Start),
            ("end", TrackerStep.Complete), ("report", TrackerStep.Submit), ("unknown", TrackerStep.Forward)];
        Assert.Equal(Enum.GetValues<TrackerStep>().Order(), steps.Select(s => s.Step).Order());
        foreach (var (page, step) in steps) await Once(Act.Press, "pegasus", step.ToString(), () => Track(step), "progTracker.running", "msfs.gate", "booking.open", $"pegasus.{page}");
        await Once(Act.Press, "client", "connect", Connect, "progClient.running");
        await Once(Act.Press, "client", "disconnect", () => Connect(false), "progClient.running", "client.connected");

        foreach (var (tool, part) in new[] { ("pegasus", "progTracker"), ("vpilot", "progClient"), ("gsx", "progOther"), (ProgramList.Sim, "msfs") })
        {
            var up = part == "msfs" ? "msfs.gate" : $"{part}.running";
            await Once(Act.Start, part, tool, () => _core.Programs.StartAsync(tool, default));
            await Once(Act.Start, part, tool, () => _core.Programs.StartAsync(tool, default), up);
            await Once(Act.Front, part, tool, () => _core.Programs.BringAsync(tool, default), up);
            if (part != "msfs") await Once(Act.Stop, part, tool, () => _core.Programs.CloseAsync(tool, null, default), up);
        }
        await Once(Act.Start, "progOther", "ExampleTool.exe", () => _core.Programs.StartAsync(ProgramStand.ExampleTool, "", default));
        await Once(Act.Stop, "progOther", "ExampleTool.exe", () => _core.Programs.CloseAsync(_world.Programs.Apps.Run(ProgramStand.ExampleTool), default));

        foreach (var act in new[] { Act.Open, Act.Front, Act.Close, Act.Go })
            await Once(act, "airline", Routes.AbsolutePath, () => Now(() =>
            {
                var window = Open(Routes, "");
                window.Front();
                window.Go(Routes);
                window.Close();
                window.Close();
            }));
        var toast = new Toast("test", ToastKind.Test, "Example", "Example", []);
        await Once(Act.Notify, "pc", "Test test", () => Now(() => ((IToastSender)_core.Pc).Show(toast)));
        await Once(Act.Card, "pc", "Test test", () => Now(() => ((ICardSender)_core.Pc).Show(Cards.Of(toast))));
        await Once(Act.Update, "pc", PcHand.Newer, () => Now(_core.Pc.Apply));
        await Once(Act.Browser, "pc", "https://example.org/a?b=1", () => Now(() => _core.Pc.Open(new("https://example.org/a?b=1"))));
        await Once(Act.Browser, "pc", "https://example.org/a?b=1", () => Now(() => Assert.True(_core.Pc.OpenClicked(new("https://example.org/a?b=1")))));
        Assert.True(missed.Count == 0, string.Join("\n", missed));
    }

    [Fact]
    public async Task A_program_comes_to_the_front_as_Windows_does_it()
    {
        foreach (var (state, says) in new[] { ("running", FrontResult.Hidden), ("closed", FrontResult.Started), ("missing", FrontResult.NotFound) })
        {
            With($"progTracker.{state}");
            Assert.Equal(says, await _core.Programs.BringAsync("pegasus", default));
        }
    }

    [Fact]
    public void No_stand_in_takes_real_time_or_leaves_the_PC()
    {
        // In two halves, or this file would name them too.
        string[] real = ["Task.De" + "lay", "Stop" + "watch", "Thread.Sl" + "eep", "DateTime.Utc" + "Now", "DateTimeOffset.Utc" + "Now", "TimeProvider.Sys" + "tem", "new So" + "cket", "Sockets" + "HttpHandler", "HttpClient" + "Handler"];
        var files = Directory.GetFiles(Path.Combine(BuildOutputTests.Root(), "tests", "WayPoint.Tests", "Net"), "*.cs", SearchOption.AllDirectories);
        Assert.Contains(files, f => f.EndsWith("World.cs", StringComparison.Ordinal));
        Assert.Empty(files.SelectMany(f => real.Where(File.ReadAllText(f).Contains).Select(r => $"{Path.GetFileName(f)}: {r}")));
    }

    // THE HAND

    private const string Looks = """{"do":"look","fields":["orig","dest","static_id"]}""";
    private static readonly BookingValues Wanted = new("XEXA", "XEXB", AirlineStand.Aircraft, "WPT101", Support.T0, "VATSIM", new("XEXB", "WPT101", "10:05"));
    private static readonly JumpseatAsk Seat = new("XEXD", "XEXA", AirlineStand.Pilot);

    private int Presses(string on, string what) => _world.Ledger.All.Count(e => e is { Act: Act.Press, Who: "core" } && e.On == on && e.What == what);
    private IEnumerable<Entry> Presses() => _world.Ledger.All.Where(e => e.Act == Act.Press);

    private PageStandWindow Open(Uri start, string script, CoreSeat? core = null) =>
        (PageStandWindow)(core ?? _core).Pages.Open(new(start.Host == Filing.Host ? "VATSIM" : "Example", start, new([new(start.GetLeftPart(UriPartial.Authority))]), script), _ => { });

    private Task<PageStandWindow> Ready(Uri start, string script = "", CoreSeat? core = null)
    {
        var window = Open(start, script, core);
        _world.Pass(PageStandWindow.Loads);
        return Task.FromResult(window);
    }

    private static JsonElement Read(PageAnswer? answer) => answer?.Json is { } json ? JsonDocument.Parse(json).RootElement : default;
    private static async Task<JsonElement> Said(PageStandWindow window) => Read(await window.AskAsync(Looks, false));
    private static bool SignIn(JsonElement said) => said.GetProperty("signIn").GetBoolean();
    private static async Task<bool> Did(PageStandWindow window, string command) => PageSaid.Done((await window.AskAsync(command, true))?.Json) == true;
    private static async Task<BookingLook> See(PageStandWindow window) => VamsysPages.BookingOf((await window.AskAsync(BookingCommand.Look(Wanted), false))!.Json!)!;
    private static async Task<JumpseatLook> SeeBox(PageStandWindow window) => VamsysPages.JumpseatOf((await window.AskAsync(JumpseatCommand.Look(Seat), false))!.Json!)!;
    private Task<TrackerLook> See() => _core.Tracker.LookAsync(null, Flight, default);

    private async Task<PageStandWindow> Formed()
    {
        var window = await Ready(Routes, VamsysPages.Booking);
        Assert.True(await Did(window, BookingCommand.Act("dispatch", Wanted, await See(window))));
        _world.Pass(1);
        // The aircraft are offered once their list was touched, and the airports show once one is chosen.
        Assert.False(await Did(window, BookingCommand.Act("aircraft", Wanted, await See(window))));
        Assert.True(await Did(window, BookingCommand.Act("search", Wanted, await See(window))));
        _world.Pass(1);
        Assert.True(await Did(window, BookingCommand.Act("aircraft", Wanted, await See(window))));
        Assert.True(await Did(window, BookingCommand.Act("network", Wanted, await See(window), "VATSIM")));
        return window;
    }

    private static async Task Press(PageStandWindow form) => await form.AskAsync(BookingCommand.Press(Wanted, await See(form), AirlineStand.Pilot), true);

    private async Task<PageStandWindow> Book()
    {
        var window = await Formed();
        await Press(window);
        return window;
    }

    private async Task<PageStandWindow> Boxed()
    {
        var window = await Ready(Routes, VamsysPages.Jumpseat);
        foreach (var act in new[] { "box", "open", "search" }) Assert.True(await Did(window, JumpseatCommand.Act(act, Seat, await SeeBox(window))));
        Assert.Equal(0, (await SeeBox(window)).Matches);
        _world.Pass(1);
        Assert.True(await Did(window, JumpseatCommand.Act("choose", Seat, await SeeBox(window))));
        return window;
    }

    private static async Task PressJump(PageStandWindow box) => await box.AskAsync(JumpseatCommand.Act("press", Seat, await SeeBox(box)), true);

    private async Task<PageStandWindow> Jump()
    {
        var window = await Boxed();
        await PressJump(window);
        return window;
    }

    private async Task Pick()
    {
        var window = await Ready(Routes, VamsysPages.Switch);
        var card = VamsysPages.List((await window.AskAsync(AirlineCommand.List, false))!.Json!, AirlineStand.Choice)!.Airlines![0];
        Assert.True(await Did(window, AirlineCommand.Pick(card, window.Document, AirlineStand.Choice)));
    }

    private static async Task PressForm(PageStandWindow window)
    {
        var look = await Said(window);
        var press = JsonSerializer.Serialize(new { @do = "press", origin = look.GetProperty("origin").GetDouble(), values = look.GetProperty("fields") });
        Assert.True(Read(await window.AskAsync(press, true)).GetProperty("pressed").GetBoolean());
    }

    private Task Connect() => Connect(true);
    private async Task Connect(bool on)
    {
        _core.Client.Listen(true);
        Assert.Equal(ClientAnswer.Taken, await _core.Client.SendAsync(on ? new(true, ClientStand.Callsign, "XTWN") : new(false), null, () => true, default));
    }

    private async Task Track(params TrackerStep[] steps)
    {
        foreach (var step in steps)
        {
            Assert.Equal(PressResult.Pressed, (await _core.Tracker.PressAsync(step, await See(), null, Flight, () => true, default)).Result);
            _world.Pass(2);
        }
    }

    private async Task<(int Status, string Body)> Ask(string address)
    {
        // Not disposed: that would end the core's own handler.
        using var answer = await new HttpMessageInvoker(_core.Web, false).SendAsync(new(HttpMethod.Get, address), default);
        return ((int)answer.StatusCode, await answer.Content.ReadAsStringAsync());
    }

    private static List<SimSignal> Told(ChannelReader<SimSignal> heard)
    {
        List<SimSignal> all = [];
        while (heard.TryRead(out var signal)) all.Add(signal);
        return all;
    }
}
