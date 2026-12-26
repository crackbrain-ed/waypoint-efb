using System.Collections.Immutable;
using System.Text.RegularExpressions;
using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Stages;
using PlanMatch = WayPoint.Core.Plugins.Contracts.PlanMatch;

namespace WayPoint.Tests.Plugins;

/// <summary>K23.4: booking, jumpseat, the switch and the plan that comes through the airline are parts it may not have. An airline without any is flown all the same.</summary>
public sealed class AirlinePartsTests
{
    private const string Id = "0123456789abcdef0123";
    private static readonly StartInfo Start = new(Tools.VamsysOffline, "XEXA", "XEXB", Support.At(0));
    private static readonly Core.Aircraft.FlightPick Pick = new("X-EXMP", "XTWN", null, Support.At(3600));

    private static PluginRegistry Example => Registries.Start([() => new WayPoint.Plugins.SimBrief.SimBriefPlugin(), () => new ExampleAir()], _ => { },
        WayPoint.App.Services.HostParts(new Core.Plugins.FixtureLoopback("none", () => TimeSpan.Zero), PluginPc.Invented("none", _ => null), PluginOutside.Nothing, PluginPages.Nothing), scenarios: Registries.With(airline: "exampleair"));

    [Fact]
    public void Its_flight_asks_to_book_there_and_takes_the_pilot_s_own_plan()
    {
        var flow = new PlanFlow(Id, Start, [], Pick, plugins: Example);
        var ask = flow.Asks().Single(a => a.Id == "makePlan");
        Assert.Equal(("current", "Book your flight with Example Air",
            "Book it on your airline's site and make its plan in SimBrief. Come back and press I've booked it: wayPoint then reads the plan."), (ask.State, ask.Title, ask.Line));
        Assert.DoesNotContain("vAMSYS", string.Join(' ', flow.Asks().Select(a => $"{a.Title} {a.Line}")));
        // The pilot's own plan carries no tag of the airline's.
        flow.Read(AirlinePlanTestsPlan("wp-anything"), Support.At(40));
        Assert.NotNull(flow.Plan);
        Assert.Equal("seen", flow.Asks().Single(a => a.Id == "makePlan").State);
        // With the built-in airline the same plan is not the booking's.
        var tagged = new PlanFlow(Id, Start, [], Pick, plugins: SimBriefPlugged.Quiet);
        tagged.Read(AirlinePlanTestsPlan("wp-anything"), Support.At(40));
        Assert.Equal((null, "notAirline"), (tagged.Plan, tagged.ReadView.Latest!.Verdict));
    }

    private sealed class Air(string how) : IPlugin, IAirline
    {
        private readonly WayPoint.Plugins.Vamsys.VamsysPlugin _own = new();
        public PluginManifest Manifest => how == "refused" ? _own.Manifest with { Contract = 99 } : _own.Manifest;
        public AirlineFacts Facts => how == "facts" ? throw new InvalidOperationException("Invented failure.") : ((IAirline)_own).Facts;
        public void Start(IPluginHost host) { if (how == "start") throw new InvalidOperationException("Invented failure."); }
    }

    /// <param name="how">start, refused, facts: what fails; flight: it fails later; works.</param>
    private static PluginRegistry With(string how)
    {
        var registry = TestPlugin.Started([new WayPoint.Plugins.SimBrief.SimBriefPlugin(), new Air(how)]).Registry;
        if (how == "flight") registry.Find("vamsys")!.Fail("an invented failure");
        Assert.Equal(how is "start" or "refused" or "flight", registry.All.Any(p => p.Failed is not null));
        return registry;
    }

    /// <summary>A failed plugin's word on its plans stays: a plan without the booking's tag is not the booking's, and one with it is.</summary>
    [Theory]
    [InlineData("start")]
    [InlineData("flight")]
    [InlineData("works")]
    public void An_airline_whose_plugin_failed_keeps_its_tag_check(string how)
    {
        var flow = new PlanFlow(Id, Start, [], Pick, plugins: With(how));
        flow.ReadAndUse((PlanAnswer.Got)AirlinePlanTestsPlan("wp-anything"), Support.At(40));
        Assert.Equal((null, "notAirline"), (flow.Plan, flow.ReadView.Latest!.Verdict));
        Assert.Null(flow.Asks().Single(a => a.Id == "makePlan").Offers);
        flow.Read(AirlinePlanTestsPlan("vamsys-900001"), Support.At(41));
        Assert.NotNull(flow.Plan);
        // It says what it is called, and does nothing.
        var air = FlightAirline.Of(With(how), "vamsys");
        Assert.Equal(("vAMSYS", null, null), (air.Name, air.Books, air.JumpseatSite));
    }

    /// <summary>Nothing is known of the airline: no plan is taken by itself, tagged or not. The page says so, and the pilot may take it by name.</summary>
    [Theory]
    [InlineData("refused", "wp-anything")]
    [InlineData("refused", "vamsys-900001")]
    [InlineData("facts", "wp-anything")]
    [InlineData("none", "wp-anything")]
    public void With_nothing_known_of_the_airline_only_the_pilot_takes_a_plan(string how, string tag)
    {
        var plugins = how == "none" ? TestPlugin.Started([new WayPoint.Plugins.SimBrief.SimBriefPlugin()]).Registry : With(how);
        var flow = new PlanFlow(Id, Start, [], Pick, plugins: plugins);
        var got = AirlinePlanTestsPlan(tag);
        flow.Read(got, Support.At(40));
        Assert.Equal((null, "cantTell"), (flow.Plan, flow.ReadView.Latest!.Verdict));
        Assert.DoesNotContain("make its plan", flow.Asks().Single(a => a.Id == "makePlan").Line);
        var ask = flow.Asks().Single(a => a.Id == "makePlan");
        Assert.Equal((null, "wayPoint can't tell which plan is yours",
            "wayPoint doesn't know how this airline marks its plans, so it can't tell whether SimBrief's latest plan, XEXA to XEXB, is your booking's. If it is, press Use this plan."), (flow.Plan, ask.Title, ask.Line));
        var offer = ask.Offers!;
        Assert.Equal(("XEXA", "XEXB"), (offer.From, offer.To));
        flow.UseOffered(offer.RequestId, Support.At(43));
        Assert.NotNull(flow.Plan);
        Assert.Equal("seen", flow.Asks().Single(a => a.Id == "makePlan").State);
        // As any plan taken by hand it is known as chosen, so it is not filed without the pilot.
        Assert.Contains(flow.Rewrite(), e => e.Kind == EventKind.PlanPicked && e.Detail.Contains("\"chosen\":true"));

        // A restart in the middle keeps what the pilot chose, and a newer plan does not take its place by itself.
        var again = new PlanFlow(Id, Start, [], Pick, plugins: plugins);
        again.Restore(flow.Record, flow.Rewrite().Select((e, i) => new EventRow(i, e.At, e.Kind, e.Detail, 0)).ToList());
        Assert.NotNull(again.Plan);
        again.Read(got, Support.At(50));
        Assert.Equal(("tonights", "seen"), (again.ReadView.Latest!.Verdict, again.Asks().Single(a => a.Id == "makePlan").State));
        var newer = (PlanAnswer.Got)got;
        again.Read(newer with { Plan = newer.Plan with { RequestId = "900000009", MadeAt = Support.At(60) } }, Support.At(70));
        Assert.Equal((flow.Plan!.RequestId, "cantTell"), (again.Plan!.RequestId, again.ReadView.Latest!.Verdict));
    }

    /// <summary>The plugin worked when the plan was read, and is gone after the restart: the flight's plan stays its plan.</summary>
    [Theory]
    [InlineData("start")]
    [InlineData("refused")]
    public void A_restart_that_loses_the_plugin_keeps_the_plan_and_takes_no_other(string how)
    {
        var flow = new PlanFlow(Id, Start, [], Pick, plugins: With("works"));
        flow.Read(AirlinePlanTestsPlan("vamsys-900001"), Support.At(40));
        var again = new PlanFlow(Id, Start, [], Pick, plugins: With(how));
        again.Restore(flow.Record, flow.Rewrite().Select((e, i) => new EventRow(i, e.At, e.Kind, e.Detail, 0)).ToList());
        Assert.Equal((flow.Plan!.RequestId, "seen", "matches"), (again.Plan!.RequestId, again.Asks().Single(a => a.Id == "makePlan").State, again.Checks().First(c => c.Id == "tonights").State));
        // Read once more it is still the flight's.
        again.Read(AirlinePlanTestsPlan("vamsys-900001"), Support.At(50));
        Assert.Equal("tonights", again.ReadView.Latest!.Verdict);
        // Before a plan was there: the untagged one is still not the booking's.
        var empty = new PlanFlow(Id, Start, [], Pick, plugins: With(how));
        empty.Restore(null, []);
        empty.Read(AirlinePlanTestsPlan("wp-anything"), Support.At(40));
        Assert.Null(empty.Plan);
    }

    /// <summary>A flight without an airline asks nothing of one, whatever became of the plugin.</summary>
    [Fact]
    public void A_flight_without_an_airline_takes_its_plan_as_ever()
    {
        foreach (var how in new[] { "works", "refused", "start" })
        {
            var flow = new PlanFlow(Id, Start with { Scenario = Tools.SimBriefOffline }, [], Pick, plugins: With(how));
            flow.Read(AirlinePlanTestsPlan("wp-anything"), Support.At(40));
            Assert.Equal((true, "tonights"), (flow.Plan is not null, flow.ReadView.Latest!.Verdict));
        }
    }

    private static PlanAnswer AirlinePlanTestsPlan(string tag) => WayPoint.Tests.Plans.Read("matching.json", tag);

    [Fact]
    public void It_has_no_page_to_press_on_and_each_window_says_so_without_opening()
    {
        var plugins = Example;
        var site = BookingSite.For(AirlineSite.Parse("airline.example")!);
        var air = FlightAirline.Of(plugins, "exampleair");
        Assert.Equal(("Example Air", null, null, null, null), (air.Name, air.Books, air.JumpseatSite, air.PlanOfBooking, air.PlanTag));
        var pages = new ScriptedPages();
        var own = new PluginPages(pages, () => plugins) { PilotsHost = _ => "airline.example" };
        var told = new Told();
        var booking = new BookingWindow(pages, new ManualClock(), at => own.Airline(at.Start));
        booking.Book(new("f1", site, new("XEXA", "XEXB", "X-EXMP", null, Support.At(3600), "none"), false, told));
        var jumpseat = new JumpseatWindow(pages, new ManualClock(), at => own.Airline(at.Start));
        jumpseat.Begin(site, JumpseatStepsTests.Ask, told);
        Assert.Equal((1, JumpseatAt.NoWindow, false, false), (told.NoParts, told.Over!.At, told.Over.Pressed, booking.Busy || jumpseat.Busy));
        Assert.Empty(pages.Windows);
        // And so it is with no airline's plugin at all.
        Assert.Equal((null, null, "your airline"), (FlightAirline.Of(null, null).Books, FlightAirline.Of(null, null).JumpseatSite, FlightAirline.Of(null, null).Name));
    }

    /// <summary>"Send to" the network is said of an airline whose booking has that button, and of no other: there the pilot files as without an airline.</summary>
    [Theory]
    [InlineData("vamsys", "Press File it myself: your airline's site opens, and Send to VATSIM on your booking files the plan.", "https://airline.example/", null)]
    [InlineData("exampleair", "Press File it myself: myVATSIM opens, filled in from your plan, and Submit there files it.", "https://my.vatsim.net/", false)]
    [InlineData("gone", "Press File it myself: myVATSIM opens, filled in from your plan, and Submit there files it.", "https://my.vatsim.net/", false)]
    public void How_the_pilot_files_goes_by_what_the_airline_said_of_its_bookings(string airline, string line, string opens, bool? onBooking)
    {
        var plugins = Registries.Start([() => new ExampleAir(), .. WayPoint.Plugins.BuiltIn.All], _ => { }, scenarios: Registries.With(airline));
        Assert.Equal(airline == "vamsys", FlightAirline.Of(plugins, airline).SendsPlans);
        var setup = WayPoint.Tests.Plans.Setup with { Airline = AirlineSite.Parse("airline.example"), Member = MemberId.Parse("9000001"), FileForMe = false };
        using var folder = new TempFolder();
        using var store = FlightStore.Open(folder.Db);
        var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), setup: () => setup, plugins: plugins);
        Assert.Equal(CommandResult.Ok, session.Start(WayPoint.Tests.Plans.Start(Tools.VamsysVatsim), Support.At(10)));
        var id = session.FlightId!;
        var raw = WayPoint.Tests.Plans.Text("vamsys.json");
        session.PlanArrived(session.PlanRead(id, ReadReason.MadeThePlan).Ticket!, new PlanAnswer.Got(SimBriefPlugged.Plan(raw), raw), Support.At(40));
        if (session.Snapshot(Support.At(40)).Flight!.Plan is null)
            Assert.Equal(CommandResult.Ok, session.UseOffered(id, SimBriefPlugged.Plan(raw).RequestId, Support.At(41)));
        session.Tick(Support.At(42));
        var flight = session.Snapshot(Support.At(42)).Flight!;
        Assert.Equal(line, flight.Asks.Single(a => a.Id == "submitFiling").Line);
        Assert.Equal((true, onBooking), (flight.Network!.Filing.CanOpen, flight.Network.Filing.OnBooking));
        Assert.StartsWith(opens, session.OpenFiling(id).Address!.AbsoluteUri);
    }

    /// <summary>The built-in one has all of them, by what it declares.</summary>
    [Fact]
    public void The_built_in_airline_has_every_part()
    {
        var air = FlightAirline.Of(Support.BuiltIns(), "vamsys");
        Assert.Equal(("vAMSYS", "Create Booking", "VamsysBooking", "VamsysJumpseat", PlanMatch.Tag, "vamsys-", "Offline", "VATSIM"),
            (air.Name, air.Books!.Button, air.Books.Site, air.JumpseatSite, air.PlanOfBooking, air.PlanTag, air.NetworkWord(null), air.NetworkWord("VATSIM")));
    }

    private sealed class Told : IBookingJobTold, IJumpseatTold
    {
        public int NoParts;
        public JumpseatOver? Over;
        public void Step(BookingStep step) => Assert.Fail($"{step}");
        public void NotMade(DateTimeOffset recorded, bool noPart) => Assert.Fail("no press was allowed");
        public Task<DateTimeOffset?> MayPressAsync(BookingValues read) => throw new InvalidOperationException();
        public void Booked(string number) { }
        public void At(string icao) { }
        public void NoWindow() => Assert.Fail("said the wrong thing");
        public void NoPart() => NoParts++;
        public void Step(JumpseatAt at) { }
        public Task<bool> MayPressAsync() => throw new InvalidOperationException();
        void IJumpseatTold.Over(JumpseatOver over) => Over = over;
    }

    /// <summary>The words when the airline's plugin could not book or press: true, and with a way on.</summary>
    [Fact]
    public void What_is_said_when_the_plugin_can_t_book_or_press()
    {
        string Said(BookingStep step, bool window = true, bool used = false)
        {
            var flow = new PlanFlow(Id, Start, [], Pick, plugins: SimBriefPlugged.Quiet) { Booking = step, BooksInWindow = window, BookPressed = used };
            return flow.Asks().Single(a => a.Id == "makePlan").Line!;
        }
        Assert.Equal("wayPoint can't book in vAMSYS now, so your airline's site is in your browser. Press Create Booking there, then come back and press I've booked it.",
            Said(new(BookingAt.NoRuntime) { NoPart = true }));
        Assert.Equal("wayPoint could not press Create Booking. Press Look at the form and press it there, or press Try again.", Said(new(BookingAt.NotPressed) { NoPart = true }));
        // A press may have booked: nothing invites another.
        Assert.Equal("wayPoint pressed Create Booking once and can't tell if it was booked. Press Try again: wayPoint only looks for the booking.", Said(new(BookingAt.NotPressed) { NoPart = true }, used: true));
    }

    /// <summary>The same plans match as by the pattern of before, for every tag near it.</summary>
    [Fact]
    public void The_airline_s_tag_is_known_as_by_the_pattern_of_before()
    {
        var pattern = new Regex(@"^vamsys-[0-9]+\z", RegexOptions.CultureInvariant);
        var some = Plans.Read("matching.json", "x").Plan;
        foreach (var tag in new[] { "vamsys-1", "vamsys-900001", "vamsys-", "vamsys", "vamsys-1\n", "vamsys-1 ", " vamsys-1", "VAMSYS-1", "vamsys-1a", "vamsys--1", "vamsys-+1", "vamsys-1.0", "vamsys-\u0661", "vamsys-\uff11",
            "xvamsys-1", "", null, "wp-1", "vamsys-" + new string('9', 400) })
            Assert.Equal(tag is not null && pattern.IsMatch(tag), TonightsPlan.IsAirlinePlan(some with { StaticId = tag }, "vamsys-"));
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(null, "abc-", false)]
    [InlineData(PlanMatch.Values, null, true)]
    [InlineData(PlanMatch.Values, "abc-", false)]
    [InlineData(PlanMatch.Tag, "abc-", true)]
    [InlineData(PlanMatch.Tag, null, false)]
    [InlineData(PlanMatch.Tag, "", false)]
    [InlineData(PlanMatch.Tag, "abc", false)]
    [InlineData(PlanMatch.Tag, "1-", false)]
    [InlineData(PlanMatch.Tag, "a b-", false)]
    [InlineData((PlanMatch)9, null, false)]
    public void What_an_airline_says_of_its_plans_is_whole_or_not_taken(PlanMatch? how, string? tag, bool taken) =>
        Assert.Equal(taken, ManifestCheck.IsAirlineFacts(new() { PlanOfBooking = how, PlanTag = tag }));
}
