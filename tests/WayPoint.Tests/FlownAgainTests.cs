using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Tracking;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A booking that is still open after its flight: its plan is flown again only when no report can be out.</summary>
public sealed class FlownAgainTests : ReportKeptSetUp
{
    private const string Number = "900001", Other = "900002", Request = "900000002";

    /// <summary>Dispatch, and "Fly this booking" with the plan the planner holds.</summary>
    /// <param name="linked">The plan the booking's page links to.</param>
    private FoundCase Again(string number = Number, string? linked = null)
    {
        var asked = Asked(number, linked);
        if (_session.FlyBooking(Tools.VamsysOffline, null, ("XEXA", "XEXB"), At(_now)) != CommandResult.Ok) return asked;
        Assert.IsType<LookNext.Fly>(Look());
        Assert.Equal(CommandResult.Ok, _session.StartFound(Tools.VamsysOffline, At(_now)));
        return asked;
    }

    private FoundCase Asked(string number = Number, string? linked = null)
    {
        _session.AirlineSeen(new(ListsAt.Ready, false, false, At(_now), new("XEXA", "XEXB", null, null), new(number, linked)));
        _session.LookFirst(Plans.Start(Tools.VamsysOffline) with { Asks = true }, At(_now));
        Look();
        return Snap().Found!.Rows[0].Case;
    }

    private LookNext? Look()
    {
        while (_session.NextOfLook(At(_now)) is { } next)
        {
            if (next is LookNext.ReadTracker) _session.TrackerFound(TrackerSeen.Nothing(At(_now)));
            else if (next is not LookNext.ReadPlan) return next;
            else
            {
                var plan = Plans.Read("vamsys.json");
                _session.PlanLooked(new("found", null, At(_now)), plan.Plan);
                _session.PlanAnswered(plan, At(_now));
            }
        }
        return null;
    }

    private string NoReport(string? number = null)
    {
        var id = Fly();
        if (number is not null) Restart(change: f => f.State.Booking = new BookingRecord(null, number, At(_now)));
        Assert.Equal(CommandResult.Ok, _session.Done(id, At(_now), without: true));
        return id;
    }

    private string Row(string id) =>
        JsonSerializer.Serialize(new { flight = _store.Load(id), network = _store.LoadNetwork(id), plan = _store.LoadPlan(id), events = _store.LoadEvents(id), track = _store.LoadTrack(id).Count });

    private void Holds(string first, bool again)
    {
        var flight = Snap().Flight!;
        Assert.NotEqual(first, flight.Id);
        Assert.Equal((again ? Request : null, again ? "seen" : "current"), (flight.Plan?.RequestId, flight.Asks.Single(a => a.Id == "makePlan").State));
    }

    [Theory]
    [InlineData("Finish without it", true)]
    [InlineData("Not this time", true)]
    [InlineData("It's sent", false)]
    [InlineData("the log's line", false)]
    [InlineData("the log's line after No report", false)]
    [InlineData("the log's line, and the file is behind", false)]
    [InlineData("left open", false)]
    public void Only_No_report_leaves_the_plan_to_its_booking(string end, bool again)
    {
        var id = Fly();
        if (end is "Not this time" or "the log's line after No report" or "the log's line, and the file is behind")
            Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.TrackerComplete, At(_now)));
        if (end.StartsWith("the log's line", StringComparison.Ordinal)) Log(TrackerSign.ReportSending);
        if (end == "It's sent") Assert.Equal(CommandResult.Ok, _session.ReportSent(id, At(_now)));
        if (end == "left open") Assert.Equal(CommandResult.Ok, FlyOn(id));
        if (end == "Finish without it") Assert.Equal(CommandResult.Ok, _session.Done(id, At(_now), without: true));
        // A file that is behind is caught up when the next flight ends this one's time at the stand.
        var first = Row(id);
        if (end.EndsWith("behind", StringComparison.Ordinal))
        {
            var file = _store.Load(id)!;
            file.State.Report = new(ReportIs.None, SaidBy.Pilot, At(_now));
            _store.Save(new(file, [], [], []));
        }

        Assert.Equal(again ? FoundCase.PlanProven : FoundCase.PlanMissing, Again());
        Holds(id, again);
        if (again)
        {
            Restart();
            Holds(id, again);
        }
        // The next flight ends its time at the stand, and changes nothing else of it.
        Assert.Equal(first.Replace("\"OnStand\":true", "\"OnStand\":false"), Row(id));
    }

    /// <summary>The value as it is kept, also what no press of this flight leaves by itself.</summary>
    [Theory]
    [InlineData(ReportIs.None, SaidBy.WayPoint, false, true)]
    [InlineData(ReportIs.None, SaidBy.Pilot, true, false)]
    [InlineData(ReportIs.MayBeSent, SaidBy.WayPoint, false, false)]
    [InlineData(ReportIs.NotSent, SaidBy.WayPoint, false, false)]
    [InlineData(null, SaidBy.WayPoint, false, false)]
    public void A_kept_report_that_may_be_out_uses_the_plan_up(ReportIs? value, SaidBy by, bool tried, bool again)
    {
        NoReport();
        Restart(change: f => f.State.Report = value is { } its ? new(its, by, At(_now), tried) : null);
        Assert.Equal(again ? FoundCase.PlanProven : FoundCase.PlanMissing, Again());
    }

    /// <summary>The plan's tag names <see cref="Number"/>.</summary>
    /// <param name="flown">The first flight's booking; null when its number was never read.</param>
    [Theory]
    [InlineData(Number, Number, null, FoundCase.PlanProven)]
    [InlineData(null, Number, null, FoundCase.PlanProven)]
    [InlineData(null, Other, null, FoundCase.PlanMissing)]
    [InlineData(Number, Other, null, FoundCase.PlanMissing)]
    [InlineData(Number, Other, Request, FoundCase.PlanMissing)]
    [InlineData(null, Other, Request, FoundCase.PlanMissing)]
    [InlineData(Other, Number, null, FoundCase.PlanMissing)]
    public void Another_booking_never_gets_the_plan_and_is_not_asked_about_it(string? flown, string open, string? linked, FoundCase said)
    {
        var id = NoReport(flown);
        Assert.Equal(said, Again(open, linked));
        Holds(id, said == FoundCase.PlanProven);
    }

    [Fact]
    public void Another_booking_seen_while_the_look_stands_does_not_get_the_plan()
    {
        NoReport(Number);
        Assert.Equal(FoundCase.PlanProven, Asked());
        _session.AirlineSeen(new(ListsAt.Ready, false, false, At(_now), new("XEXA", "XEXB", null, null), new(Other, Request)));
        Assert.Equal(FoundCase.PlanMissing, Snap().Found!.Rows[0].Case);
    }

    /// <summary>Whose plan it was is not known before its planner has read it again.</summary>
    [Fact]
    public async Task A_plan_that_is_still_to_be_read_is_offered_once_it_is()
    {
        NoReport();
        Restart();
        var read = new TaskCompletionSource();
        _session.KeptPlans.Behind(() => read.TrySetResult());
        Assert.Equal(FoundCase.PlanMissing, Asked());
        await read.Task;
        _session.KeptPlansRead(At(_now));
        Assert.Equal(FoundCase.PlanProven, Snap().Found!.Rows[0].Case);
    }

    [Fact]
    public void Flown_again_and_reported_the_plan_is_used_up()
    {
        var id = NoReport(Number);
        var second = new StoredFlight { Id = "second", Status = FlightStatus.Completed, Source = "real", StartedAt = At(_now), EndedAt = At(_now + 60), Start = _store.Load(id)!.Start,
            State = new() { Report = new(ReportIs.Sent, SaidBy.TrackerLog, At(_now + 60)) }, Plan = _store.LoadPlan(id) };
        _store.Save(new(second, [], [], []));
        _store.SavePlan(second.Id, second.Plan!);
        Assert.Equal(FoundCase.PlanMissing, Again());
    }
}
