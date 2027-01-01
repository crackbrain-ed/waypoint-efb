using WayPoint.Tests.Plugins;
using WayPoint.Core.Booking;
using WayPoint.Core.Plans;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>What the ask says while wayPoint's own browser has the step, and what its button reads.</summary>
public sealed class WindowAskTests
{
    private static AskView Making(MakingAt? at, bool pressed = false)
    {
        var flow = new PlanFlow("flight", new(Tools.SimBriefOffline, "XEXA", "XEXB", Support.T0), [], plugins: SimBriefPlugged.Quiet) { OpensWindow = true };
        if (pressed) flow.Press(Support.T0);
        flow.Making = at is { } a ? new(a) : null;
        return flow.Asks().Single(x => x.Id == "makePlan");
    }

    private static AskView Booking(BookingAt at, bool pressed = false, bool noPart = false, bool mine = true, int? notices = null)
    {
        var flow = new PlanFlow("flight", new(Tools.VamsysOffline, "XEXA", "XEXB", Support.T0), [], plugins: SimBriefPlugged.Quiet)
        {
            BooksInWindow = mine, Booking = new(at) { NoPart = noPart, Notices = notices }, BookPressed = pressed,
        };
        return flow.Asks().Single(x => x.Id == "makePlan");
    }

    [Theory]
    [InlineData(MakingAt.Working, "working", null)]
    [InlineData(MakingAt.Pressed, "working", null)]
    [InlineData(MakingAt.Reading, "working", null)]
    [InlineData(MakingAt.Yours, "stopped", "Generate it in SimBrief")]
    [InlineData(MakingAt.SignedOut, "stopped", "Sign in to SimBrief")]
    [InlineData(MakingAt.RobotCheck, "stopped", "Do the security check")]
    [InlineData(MakingAt.Differs, "stopped", "Look at the form")]
    [InlineData(MakingAt.NoAnswer, "stopped", "Look at SimBrief")]
    [InlineData(MakingAt.NotRecorded, "stopped", "Look at the form")]
    [InlineData(MakingAt.Closed, "stopped", "Open SimBrief again")]
    [InlineData(MakingAt.NoRuntime, "stopped", null)]
    [InlineData(MakingAt.InBrowser, null, null)]
    [InlineData(MakingAt.Changed, "stopped", "Fill in SimBrief")]
    [InlineData(MakingAt.NotFound, "stopped", null)]
    [InlineData(null, null, "Fill in SimBrief")]
    public void The_SimBrief_asks_window_and_button(MakingAt? at, string? window, string? open) =>
        Assert.Equal((window, open), (Making(at).Window, Making(at).Open));

    [Theory]
    [InlineData(BookingAt.Finding, null)]
    [InlineData(BookingAt.SignedOut, "Sign in to vAMSYS")]
    [InlineData(BookingAt.RobotCheck, "Do the security check")]
    [InlineData(BookingAt.ChooseAirline, "Choose the airline")]
    [InlineData(BookingAt.NoticesFirst, "Open the NOTAMs")]
    [InlineData(BookingAt.NoticesFirst, "Open the NOTAMs", true)]
    [InlineData(BookingAt.NoFlight, "Choose the flight")]
    [InlineData(BookingAt.CantTell, null)]
    [InlineData(BookingAt.OtherAirline, null, true)]
    [InlineData(BookingAt.SignedOut, "Sign in to vAMSYS", true)]
    [InlineData(BookingAt.Refused, "Look at vAMSYS", true)]
    [InlineData(BookingAt.Differs, "Look at the form")]
    [InlineData(BookingAt.SeveralAircraft, "Choose the aircraft")]
    [InlineData(BookingAt.NotPressed, null)]
    [InlineData(BookingAt.OtherAirline, "Look at vAMSYS")]
    [InlineData(BookingAt.Limited, "Open vAMSYS again")]
    [InlineData(BookingAt.NoPlanYet, null)]
    [InlineData(BookingAt.Closed, "Open vAMSYS again")]
    [InlineData(BookingAt.NoRuntime, null)]
    public void The_booking_asks_button(BookingAt at, string? open, bool pressed = false) => Assert.Equal(open, Booking(at, pressed).Open);

    [Fact]
    public void The_words()
    {
        Assert.Equal(("Generating your plan", "wayPoint fills in SimBrief's form and presses Generate Flight once."),
            (Making(MakingAt.Working).Title, Making(MakingAt.Working).Line));
        Assert.Equal(("Booking your flight", "Finding the flight."),
            (Booking(BookingAt.Finding).Title, Booking(BookingAt.Finding).Line));
        Assert.Equal("You're signed out of SimBrief. Once you are signed in, wayPoint goes on by itself.", Making(MakingAt.SignedOut).Line);
        Assert.Equal("You're signed out of vAMSYS. Once you are signed in, wayPoint goes on by itself.", Booking(BookingAt.SignedOut).Line);
        Assert.Equal("SimBrief asks for a security check. Once it is done, wayPoint goes on by itself.", Making(MakingAt.RobotCheck).Line);
        Assert.Equal("vAMSYS asks for a security check. Once it is done, wayPoint goes on by itself.", Booking(BookingAt.RobotCheck).Line);
        Assert.Equal("vAMSYS asks which airline. Once it is chosen, wayPoint goes on by itself.", Booking(BookingAt.ChooseAirline).Line);
        Assert.Equal("SimBrief's form is not filled in yet.",
            Making(null).Line);
        // The press of this flight was not made: another try is offered.
        Assert.Equal("vAMSYS is open at another airline, so wayPoint did not press. Change to this flight's airline there, then press Try again.",
            Booking(BookingAt.OtherAirline).Line);
        Assert.Equal("vAMSYS's page is closed.", Booking(BookingAt.Closed).Line);
        Assert.Equal("SimBrief's page is closed.", Making(MakingAt.Closed).Line);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(BookingAt.Yours)]
    [InlineData(BookingAt.Closed)]
    public void While_the_pilot_books_by_hand_and_a_return_looks_the_next_step_is_the_airline_s_page(BookingAt? at)
    {
        AskView Ask(bool looks, string network) => new PlanFlow("flight", new(network, "XEXA", "XEXB", Support.T0), [], plugins: Support.BuiltIns())
        {
            Booking = at is { } a ? new(a) : null, Back = new(looks, null, null, true),
        }.Asks().Single(x => x.Id == "makePlan");
        var ask = Ask(false, Tools.VamsysVatsim);
        Assert.Equal(("Book your flight in vAMSYS", "Set network VATSIM and SimBrief on, then press Create Booking. When you come back, wayPoint looks for your booking.", "Open vAMSYS"), (ask.Title, ask.Line, ask.Open));
        Assert.StartsWith("Set network Offline and SimBrief on,", Ask(false, Tools.VamsysOffline).Line);
        ask = Ask(true, Tools.VamsysVatsim);
        Assert.Equal(("Looking for your booking", "working", null, null, false), (ask.Title, ask.Window, ask.Open, ask.Activity, ask.CanRetry));
    }

    [Theory]
    [InlineData(3, false, "vAMSYS has 3 NOTAMs you must read first. Read them there. wayPoint goes on by itself.")]
    [InlineData(1, false, "vAMSYS has 1 NOTAM you must read first. Read it there. wayPoint goes on by itself.")]
    [InlineData(null, false, "vAMSYS has NOTAMs you must read first. Read them there. wayPoint goes on by itself.")]
    [InlineData(3, true, "vAMSYS has 3 NOTAMs you must read first. Read them there. wayPoint looks for the booking.")]
    public void Notices_to_read_are_said_with_their_number_and_never_as_a_page_it_can_not_read(int? count, bool pressed, string line) =>
        Assert.Equal(line, Booking(BookingAt.NoticesFirst, pressed, notices: count).Line);

    /// <summary>A stop has a way on beside "I've booked it" or "I've generated it", and its line names no button that is not there. While wayPoint works nothing is to be pressed.</summary>
    [Fact]
    public void A_stop_has_its_button_and_names_no_other()
    {
        foreach (var at in Enum.GetValues<BookingAt>())
            for (var i = 0; i < 8; i++)
                Names(Booking(at, (i & 1) > 0, (i & 2) > 0, (i & 4) > 0), new BookingStep(at).Works, at is BookingAt.NoRuntime or BookingAt.NoPlanYet);
        foreach (var at in Enum.GetValues<MakingAt>())
            if (at != MakingAt.Working) Names(Making(at), new MakingStep(at).Works, at is MakingAt.NoRuntime or MakingAt.InBrowser or MakingAt.NotFound);

        static void Names(AskView ask, bool works, bool pilots)
        {
            Assert.DoesNotContain("the window", ask.Line);
            if (works)
            {
                Assert.Null(ask.Open);
                Assert.DoesNotMatch("\\b[Pp]ress \\w", ask.Line);
            }
            else
            {
                Assert.True(ask.Open is not null || ask.CanRetry || pilots, ask.Line);
                foreach (var name in new[] { "Try again", "Look at the form", "Look at vAMSYS", "Look at SimBrief", "Open SimBrief again", "Fill in SimBrief", "Generate it in SimBrief", "Open vAMSYS again", "Choose the ", "Do the security check", "Sign in to ", "Book it" })
                    if (ask.Line.Contains("ress " + name)) Assert.True(name == "Try again" ? ask.CanRetry : ask.Open?.StartsWith(name) == true, ask.Line);
            }
        }
    }

    [Fact]
    public void A_value_that_differs_comes_with_both_sides_unless_a_booking_may_exist()
    {
        static AskDifference? Of(bool pressed) => new PlanFlow("flight", new(Tools.VamsysOffline, "XEXA", "XEXB", Support.T0), [], plugins: SimBriefPlugged.Quiet)
        {
            BooksInWindow = true, Booking = new(BookingAt.Differs, "Network", "Offline", "VATSIM"), BookPressed = pressed,
        }.Asks().Single(x => x.Id == "makePlan").Differs;
        Assert.Equal(new AskDifference("wayPoint did not book: Network is not the same.", "Correct it on the form, then press Create Booking there.",
            new("This flight", "Offline"), new("The vAMSYS form", "VATSIM")), Of(false));
        Assert.Null(Of(true));
        Assert.Null(Booking(BookingAt.Missing).Differs);
    }

    /// <summary>Once the press is used a stop on the form only ever looks: no second booking is invited.</summary>
    [Fact]
    public void After_the_press_the_button_only_looks()
    {
        Assert.Equal((null, true), (Booking(BookingAt.Differs, pressed: true).Open, Booking(BookingAt.Differs, pressed: true).CanRetry));
        Assert.EndsWith("wayPoint books nothing now.", Booking(BookingAt.Differs, pressed: true).Line);
        Assert.True(Booking(BookingAt.NoPlanYet).Reads);
        Assert.False(Booking(BookingAt.Booked).Reads);
    }

    [Fact]
    public void A_robot_check_after_the_press_invites_no_second_booking()
    {
        var ask = Booking(BookingAt.RobotCheck, pressed: true);
        Assert.True(ask.MayBeBooked);
        Assert.EndsWith(", wayPoint looks for the booking.", ask.Line);
        Assert.False(Booking(BookingAt.RobotCheck).MayBeBooked);
    }
}
