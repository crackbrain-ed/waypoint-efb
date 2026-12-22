using WayPoint.Core.Plans;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>When the session asks for the real flight, what it keeps of the answer, and what the view says.</summary>
public sealed partial class PlanSessionTests
{
    private static TwinFound Found(TwinRecord? record = null) => new(record ?? new TwinRecord(At(0), "fr24", "found", null, "XX972", "A320",
        new DateOnly(2026, 1, 10), "XEXA-XEXB", false, false, false, 0, null, new DateOnly(2026, 1, 10)), At(2000), null);

    private static TwinFound Failed(string why, bool spent = false) => Found(new TwinRecord(At(0), "fr24", "cantTell", why, null, null, null,
        "XEXA-XEXB", spent, false, false, 0, null, new DateOnly(2026, 1, 10)));

    [Fact]
    public void A_twin_is_asked_for_once_the_plan_is_seen_and_not_before()
    {
        Assert.Null(_session.TakeWantedTwin(At(0)));
        var id = Picked(1);
        var ticket = _session.TakeWantedTwin(At(5))!;
        Assert.Equal((id, "XEXA", "XEXB", "XAMPLE1", new DateTimeOffset(2026, 1, 10, 10, 3, 0, TimeSpan.Zero)),
            (ticket.FlightId, ticket.Ask.Origin, ticket.Ask.Destination, ticket.Ask.Callsign, ticket.Ask.PlannedOff));
        Assert.Null(_session.TakeWantedTwin(At(6)));
    }

    [Fact]
    public void A_just_fly_flight_never_asks()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Offline with { Scenario = Tools.JustFly }, At(0)));
        Assert.Null(_session.TakeWantedTwin(At(1)));
    }

    [Fact]
    public void The_answer_stays_on_the_view_and_one_for_an_older_generation_is_dropped()
    {
        var id = Picked();
        var ticket = _session.TakeWantedTwin(At(5))!;
        _session.TwinArrived(ticket with { Generation = ticket.Generation - 1 }, Found(), At(6));
        Assert.Null(Flight().Twin);
        _session.TwinArrived(ticket, Found(), At(7));
        var twin = Flight().Twin!;
        Assert.Equal(("fr24", "found", "XX972", "A320", At(2000)), (twin.Source, twin.Outcome, twin.Number, twin.Type, twin.OffAt));
        Assert.Null(_session.TakeWantedTwin(At(8)));
        Assert.Equal(id, Flight().Id);
    }

    [Fact]
    public void A_dropped_answer_is_read_back_from_the_store_and_asks_nothing_again()
    {
        var id = Picked();
        var ticket = _session.TakeWantedTwin(At(5))!;
        // The finder stores its answer before the session hears of it.
        _store.SaveTwin(id, Found().Record);
        _session.TwinArrived(ticket with { Generation = ticket.Generation - 1 }, Found(), At(6));
        Assert.Null(_session.TakeWantedTwin(At(7)));
        Assert.Equal("found", Flight().Twin!.Outcome);
    }

    [Fact]
    public void A_stored_twin_of_this_route_and_day_blocks_a_new_lookup()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Offline, At(0)));
        var ticket = _session.PressedTicket();
        _store.SaveTwin(ticket.FlightId, Found().Record);
        _session.PlanArrived(ticket, Plans.Read("matching.json", SimBriefAddress.StaticId(ticket.FlightId)), At(1));
        Assert.Null(_session.TakeWantedTwin(At(5)));
        Assert.Equal("found", Flight().Twin!.Outcome);
    }

    [Fact]
    public void A_lookup_that_met_a_passing_trouble_is_asked_again_once_after_ten_minutes()
    {
        Picked();
        var ticket = _session.TakeWantedTwin(At(5))!;
        _session.TwinArrived(ticket, Failed("unreachable"), At(6));
        Assert.Null(_session.TakeWantedTwin(At(60)));
        var again = _session.TakeWantedTwin(At(6 + 601))!;
        Assert.True(again.Ask.RetryUsed);
        _session.TwinArrived(again, Failed("unreachable", spent: true), At(700));
        Assert.Null(_session.TakeWantedTwin(At(700 + 3600)));
    }

    /// <summary>The source's plugin was not in use: nothing is said or kept, and the flight is looked up as if it had not been asked for.</summary>
    [Fact]
    public void A_lookup_that_was_not_made_leaves_nothing_and_is_asked_again()
    {
        var id = Picked();
        var none = Failed("notInUse") with { NotInUse = true };
        _session.TwinArrived(_session.TakeWantedTwin(At(5))!, none, At(6));
        Assert.Null(Flight().Twin);
        Assert.Null(_store.LoadTwin(id));
        Assert.Null(_session.TakeWantedTwin(At(6 + 599)));
        var again = _session.TakeWantedTwin(At(6 + 601))!;
        Assert.False(again.Ask.RetryUsed);
        // One that waits for its one retry still has it afterwards.
        _session.TwinArrived(again, Failed("unreachable"), At(700));
        _session.TwinArrived(_session.TakeWantedTwin(At(1301))!, none, At(1302));
        Assert.Equal("unreachable", Flight().Twin!.Why);
        Assert.Null(_session.TakeWantedTwin(At(1302 + 599)));
        Assert.True(_session.TakeWantedTwin(At(1302 + 601))!.Ask.RetryUsed);
    }

    [Fact]
    public void A_key_or_ceiling_change_asks_again_after_a_ceiling_cant_tell()
    {
        Picked();
        var ticket = _session.TakeWantedTwin(At(5))!;
        _session.TwinArrived(ticket, Failed("ceiling"), At(6));
        Assert.Null(_session.TakeWantedTwin(At(9000)));
        _session.TwinAgain();
        Assert.NotNull(_session.TakeWantedTwin(At(9001)));
    }
}
