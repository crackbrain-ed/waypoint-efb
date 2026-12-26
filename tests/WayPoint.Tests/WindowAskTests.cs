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

    private static AskView Booking(BookingAt at, bool pressed = false)
    {
        var flow = new PlanFlow("flight", new(Tools.VamsysOffline, "XEXA", "XEXB", Support.T0), [], plugins: SimBriefPlugged.Quiet)
        {
            BooksInWindow = true, Booking = new(at), BookPressed = pressed,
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
        Assert.Equal(("Making your plan", "wayPoint fills in SimBrief's form, checks it and presses Generate Flight once. Nothing to press."),
            (Making(MakingAt.Working).Title, Making(MakingAt.Working).Line));
        Assert.Equal(("Booking your flight", "wayPoint is booking: finding the flight. Nothing to press."),
            (Booking(BookingAt.Finding).Title, Booking(BookingAt.Finding).Line));
        Assert.Equal("You are not signed in to SimBrief. Press Sign in to SimBrief: wayPoint goes on by itself after that.", Making(MakingAt.SignedOut).Line);
        Assert.Equal("You are not signed in to vAMSYS. Press Sign in to vAMSYS: wayPoint goes on by itself after that.", Booking(BookingAt.SignedOut).Line);
        Assert.Equal("SimBrief asks for a security check. Press Do the security check: wayPoint goes on by itself after that.", Making(MakingAt.RobotCheck).Line);
        Assert.Equal("vAMSYS asks for a security check. Press Do the security check: wayPoint goes on by itself after that.", Booking(BookingAt.RobotCheck).Line);
        Assert.Equal("vAMSYS asks which airline. Press Choose the airline: wayPoint goes on by itself after that.", Booking(BookingAt.ChooseAirline).Line);
        Assert.Equal("Press Fill in SimBrief: wayPoint fills in its form with this flight.",
            Making(null).Line);
        // The press of this flight was not made: another try is offered.
        Assert.Equal("vAMSYS is open at another airline than the one you picked this flight from, so wayPoint did not press. Press Look at vAMSYS, change the airline there, then press Try again.",
            Booking(BookingAt.OtherAirline).Line);
        Assert.Equal("vAMSYS's page is closed. Press Open vAMSYS again to go on.", Booking(BookingAt.Closed).Line);
        Assert.Equal("SimBrief's page is closed. Press Open SimBrief again to go on, or I've generated it if the plan is made.", Making(MakingAt.Closed).Line);
    }

    /// <summary>A stop or a wait names its own button in its line; while wayPoint works there is no button and nothing to press.</summary>
    [Fact]
    public void The_line_names_the_button()
    {
        foreach (var at in Enum.GetValues<BookingAt>())
            foreach (var pressed in new[] { false, true })
                Names(Booking(at, pressed), new BookingStep(at).Works);
        foreach (var at in Enum.GetValues<MakingAt>())
            if (at != MakingAt.Working) Names(Making(at), new MakingStep(at).Works);

        static void Names(AskView ask, bool works)
        {
            Assert.DoesNotContain("the window", ask.Line);
            if (works)
            {
                Assert.Null(ask.Open);
                Assert.Contains("Nothing to press.", ask.Line);
            }
            else if (ask.Open is { } words) Assert.Contains(words, ask.Line);
        }
    }

    [Fact]
    public void A_value_that_differs_comes_with_both_sides_unless_a_booking_may_exist()
    {
        static AskDifference? Of(bool pressed) => new PlanFlow("flight", new(Tools.VamsysOffline, "XEXA", "XEXB", Support.T0), [], plugins: SimBriefPlugged.Quiet)
        {
            BooksInWindow = true, Booking = new(BookingAt.Differs, "Network", "Offline", "VATSIM"), BookPressed = pressed,
        }.Asks().Single(x => x.Id == "makePlan").Differs;
        Assert.Equal(new AskDifference("wayPoint did not book: Network is not the same.", "Check the form, correct it and press Create Booking there.",
            new("This flight", "Offline"), new("The vAMSYS form", "VATSIM")), Of(false));
        Assert.Null(Of(true));
        Assert.Null(Booking(BookingAt.Missing).Differs);
    }

    /// <summary>Once the press is used a stop on the form only ever looks: no second booking is invited.</summary>
    [Fact]
    public void After_the_press_the_button_only_looks()
    {
        Assert.Equal((null, true), (Booking(BookingAt.Differs, pressed: true).Open, Booking(BookingAt.Differs, pressed: true).CanRetry));
        Assert.EndsWith("Press Try again: wayPoint only looks for the booking.", Booking(BookingAt.Differs, pressed: true).Line);
        Assert.True(Booking(BookingAt.NoPlanYet).Reads);
        Assert.False(Booking(BookingAt.Booked).Reads);
    }

    [Fact]
    public void A_robot_check_after_the_press_invites_no_second_booking()
    {
        var ask = Booking(BookingAt.RobotCheck, pressed: true);
        Assert.True(ask.MayBeBooked);
        Assert.EndsWith(": wayPoint looks for the booking after that.", ask.Line);
        Assert.False(Booking(BookingAt.RobotCheck).MayBeBooked);
    }
}
