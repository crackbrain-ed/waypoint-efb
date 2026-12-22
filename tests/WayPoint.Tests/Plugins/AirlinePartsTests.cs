using System.Collections.Immutable;
using System.Text.RegularExpressions;
using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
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
        public Task<bool> MayPressAsync(BookingValues read) => throw new InvalidOperationException();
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
        string Said(BookingStep step, bool window = true, bool used = false, bool before = false)
        {
            var flow = new PlanFlow(Id, Start, [], Pick, plugins: SimBriefPlugged.Quiet) { Booking = step, BooksInWindow = window, BookPressed = used, PressedBefore = before };
            return flow.Asks().Single(a => a.Id == "makePlan").Line!;
        }
        Assert.Equal("wayPoint can't book in vAMSYS now, so your airline's site is in your browser. Press Create Booking there, then come back and press I've booked it.",
            Said(new(BookingAt.NoRuntime) { NoPart = true }));
        Assert.Equal("wayPoint could not press Create Booking. Press Look at the form and press it there, or press Try again.", Said(new(BookingAt.NotPressed) { NoPart = true }));
        // An earlier press may have booked: nothing invites another.
        Assert.Equal("wayPoint could not press Create Booking. Press Look at vAMSYS to see whether the booking was made.", Said(new(BookingAt.NotPressed) { NoPart = true }, used: true, before: true));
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
