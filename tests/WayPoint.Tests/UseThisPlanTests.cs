using WayPoint.Tests.Plugins;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>"Use this plan" on Fly: the SimBrief plan already made is the flight's, and no other is made.</summary>
public sealed class UseThisPlanTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private FlightStore _store;
    private FlightSession _session;

    public UseThisPlanTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _session = New();
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private FlightSession New() => new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => Plans.Setup, plugins: SimBriefPlugged.Quiet);

    private static readonly PlanAnswer.Got Made = Plans.Read("matching.json", "another-flight");

    /// <summary>A Start some hours after the plan was made.</summary>
    private static DateTimeOffset Later => Made.Plan.MadeAt.AddHours(5);

    private static StartRequest Offline(string? planId) => Plans.Start(Tools.SimBriefOffline) with
        { PlanId = planId, DepartureTime = null, DepartureAt = Later.AddMinutes(40).ToString("O") };

    private string Start(string? planId, DateTimeOffset at)
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Offline(planId), at));
        return _session.FlightId!;
    }

    private void Read(DateTimeOffset at)
    {
        var ticket = _session.PressedTicket();
        // The latest plan is asked for, not one made with this flight's own id.
        Assert.Null(ticket.StaticId);
        _session.PlanArrived(ticket, Made, at);
    }

    private string MakePlan(DateTimeOffset at) => _session.Snapshot(at).Flight!.Asks!.Single(a => a.Id == "makePlan").State;

    [Fact]
    public void The_chosen_plan_is_taken_though_it_was_made_before_and_a_plain_Start_never_takes_it()
    {
        Start(null, Later);
        Read(Later.AddSeconds(1));
        Assert.Equal("current", MakePlan(Later.AddSeconds(2)));
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, Later.AddSeconds(3)));

        Start(Made.Plan.RequestId, Later.AddSeconds(4));
        Read(Later.AddSeconds(5));
        Assert.Equal("seen", MakePlan(Later.AddSeconds(6)));
    }

    [Fact]
    public void After_a_cancel_the_choice_comes_back_and_can_be_made_again()
    {
        Start(Made.Plan.RequestId, Later);
        Read(Later.AddSeconds(1));
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, Later.AddSeconds(2)));
        Assert.Equal(Made.Plan.RequestId, _session.Snapshot(Later.AddSeconds(3)).Offer!.Kept!.PlanId);
        Start(Made.Plan.RequestId, Later.AddSeconds(4));
        Read(Later.AddSeconds(5));
        Assert.Equal("seen", MakePlan(Later.AddSeconds(6)));
    }

    [Fact]
    public void The_plan_of_a_stopped_Dispatch_is_offered_to_the_next_one_and_taken_only_by_the_press()
    {
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.SimBriefOffline), At(0)));
        var plan = Plans.Read("matching.json", SimBriefAddress.StaticId(_session.FlightId!));
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, At(60)));
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.SimBriefOffline), At(120)));
        for (var press = 0; press < 2; press++)
        {
            _session.PlanArrived(_session.PressedTicket(), plan, At(130));
            Assert.Null(_session.Snapshot(At(131)).Flight!.Plan);
        }
        var ask = _session.Snapshot(At(132)).Flight!.Asks!.Single(a => a.Id == "makePlan");
        Assert.Equal(("current", plan.Plan.RequestId), (ask.State, ask.Offers?.RequestId));
        Assert.Equal(CommandResult.Ok, _session.UseOffered(_session.FlightId!, plan.Plan.RequestId, At(133)));
        Assert.Equal(plan.Plan.RequestId, _session.Snapshot(At(134)).Flight!.Plan!.RequestId);
    }

    [Fact]
    public void Another_plan_than_the_chosen_one_is_not_taken()
    {
        Start("another", Later);
        Read(Later.AddSeconds(1));
        Assert.Equal("current", MakePlan(Later.AddSeconds(2)));
    }

    [Fact]
    public void SimBrief_needs_two_airports_and_a_free_flight_does_not()
    {
        Assert.Equal(CommandResult.SameAirports, _session.Start(Plans.Start(Tools.SimBriefOffline, to: "XEXA"), At(0)));
        Assert.Equal(CommandResult.Ok, _session.Start(new(Tools.JustFly, "XEXA", "XEXA"), At(0)));
    }
}
