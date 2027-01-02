using System.Net;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using Evening = WayPoint.Tests.BookingStandingTests.Evening;

namespace WayPoint.Tests;

/// <summary>The pilot books in their own browser and comes back. Each evening also holds that nothing was pressed at the airline.</summary>
public sealed class BookingBackTests
{
    private static AskView Ask(Evening e) => e.Host.Latest.Flight!.Asks!.Single(a => a.Id == "makePlan");
    // A command is answered a moment before its state is published.
    private static Task Published(Evening e) => e.Host.Command((_, _) => true);
    private static async Task Back(Evening e)
    {
        await e.Host.Ok($"/api/flights/{e.Id}/booking/back");
        await Published(e);
    }

    private static async Task Over(Evening e)
    {
        await e.Said(null, 5);
        await Published(e);
        Assert.NotEqual(true, Ask(e).Back?.Looks);
    }

    [Theory]
    [InlineData("its", null)]
    [InlineData("none", ListsAt.Ready)]
    [InlineData("other airports", ListsAt.Ready)]
    [InlineData("another airline", ListsAt.None)]
    [InlineData("signedOut", ListsAt.SignedOut)]
    [InlineData("robotCheck", ListsAt.RobotCheck)]
    [InlineData("noticesFirst", ListsAt.NoticesFirst)]
    [InlineData("down", ListsAt.SiteDown)]
    [InlineData("its page is down", ListsAt.SiteDown)]
    public async Task Risk_1_and_2_one_look_closes_the_step_only_for_this_flight_s_booking(string what, ListsAt? why)
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder, booked: false);
        await e.Said(null, 1);
        await Published(e);
        Assert.Equal(new BackView(false, null, null, false), Ask(e).Back);
        (e.Booked, e.To) = (what is not ("none" or "signedOut" or "robotCheck" or "noticesFirst"), what == "other airports" ? "XEXC" : "XEXB");
        if (what == "another airline") e.Pilot = "EXB0001";
        if (why is ListsAt.SignedOut or ListsAt.RobotCheck or ListsAt.NoticesFirst || what == "its page is down") e.Case = what;
        e.Pages.Down = what == "down";
        await Back(e);
        Assert.Equal(("working", true, true), (Ask(e).Window, Ask(e).Back!.Looks, Ask(e).Back!.Since is not null));
        await Over(e);
        Assert.Equal((what == "its", what == "its" ? null : new BackView(false, null, why, false)), (Ask(e).Window == "booked", Ask(e).Back));
        Assert.Equal([0], e.Looks.Select(w => w.Fronts));
        Assert.All(e.Looks, w => Assert.Empty(w.Pressed));
    }

    [Fact]
    public async Task Risk_1_a_list_read_in_part_at_Dispatch_proves_no_booking_new()
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder, booked: false, dispatched: "cut");
        (e.Case, e.Booked) = ("", true);
        await Back(e);
        await Over(e);
        Assert.Equal(("current", false, new BackView(false, null, null, false) { Unsure = true }), (Ask(e).State, Ask(e).Window == "booked", Ask(e).Back));
        Assert.Single(e.Looks);
    }

    [Fact]
    public async Task Risk_4_a_return_that_can_not_be_looked_at_is_given_up()
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder, booked: false);
        // Another reading has the window.
        e.Case = "silent";
        e.Host.Lists.Read(BookingSite.For(AirlineSite.Parse("airline.example")!, "vamsys"), again: true, quiet: true);
        Assert.True(e.Host.Lists.Busy);
        await Back(e);
        e.Case = "";
        e.Host.Lists.Stop();
        await e.Said(null, 5);
        Assert.Single(e.Looks);
    }

    [Fact]
    public async Task Risk_4_and_6_one_look_for_a_return_none_beside_it_and_none_over_the_site_s_limit()
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder, booked: false);
        await Task.WhenAll(Back(e), Back(e));
        await Back(e);
        await Over(e);
        Assert.Single(e.Looks);
        await e.Said(null, 30);
        Assert.Single(e.Looks);
        // Held back it looks at nothing, and what the last look said stays.
        e.Pages.Limit = OutsideHold.Refused("vAMSYS", e.Pages.Clock.GetUtcNow().AddMinutes(10), e.Pages.Clock.GetUtcNow());
        await Back(e);
        Assert.Equal(new BackView(false, null, ListsAt.Ready, false), Ask(e).Back);
        // A fault is news to a pilot who comes back.
        e.Pages.Limit = e.Fault();
        await Back(e);
        Assert.Equal(new BackView(false, null, ListsAt.SiteDown, false), Ask(e).Back);
        e.Pages.Limit = null;
        await e.Said(null, 30);
        Assert.Single(e.Looks);
        await Back(e);
        await Over(e);
        Assert.Equal(2, e.Looks.Count);
    }

    [Fact]
    public async Task With_the_switch_for_the_airline_off_a_return_reads_nothing_there()
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder, books: false, booked: false);
        await Back(e);
        await e.Said(null, 5);
        Assert.Equal((0, null), (e.Looks.Count, Ask(e).Back));
    }

    [Theory]
    [InlineData("plan/read", "I've booked it")]
    [InlineData("asks/makePlan/skip", "Skip booking")]
    [InlineData("cancel", "Stop Dispatch")]
    public async Task Risk_5_a_look_that_ends_after_the_pilot_s_press_changes_nothing(string press, string label)
    {
        using var folder = new TempFolder();
        await using var e = await Evening.Open(folder, booked: false);
        e.Booked = true;
        await Back(e);
        Assert.True(Ask(e).Back!.Looks, label);
        await e.Host.Post($"/api/flights/{e.Id}/{press}", new { reason = "made" });
        await e.Host.Command((_, _) => true);
        Assert.All(e.Looks, w => Assert.True(w.Closed));
        await e.Said(null, 5);
        var flight = e.Host.Latest.Flight;
        Assert.Equal(press != "cancel", flight?.Id == e.Id);
        if (press != "cancel") Assert.Equal((press == "plan/read" ? "current" : "skipped", false), (Ask(e).State, Ask(e).Window == "booked"));
        Assert.DoesNotContain("The booking was seen", string.Join('\n', e.Host.Log));
        Assert.Equal(HttpStatusCode.OK, (await e.Host.Post($"/api/flights/{e.Id}/booking/back")).Item1);
        Assert.Single(e.Looks);
    }
}
