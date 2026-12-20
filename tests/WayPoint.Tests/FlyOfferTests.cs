using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What Fly lists beside the airline's flights: routes flown before, and the SimBrief plan already made.</summary>
public sealed class FlyOfferTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static FlightSession Session(IFlightStore store) => new(new FlightRecorder(store), new StageRules(), new SessionRules());

    private static void Flown(IFlightStore store, string id, int daysEarlier, string from, string to)
    {
        DebriefSessionTests.Store(store, id, daysEarlier);
        var root = (JsonObject)JsonNode.Parse(Plans.Text("matching.json"))!;
        root["origin"]!["icao_code"] = from;
        root["destination"]!["icao_code"] = to;
        store.SavePlan(id, new("1", null, At(0), At(0), root.ToJsonString()));
    }

    [Fact]
    public void Routes_flown_before_come_from_the_logbook_by_direction()
    {
        using var store = FlightStore.Open(_folder.Db);
        Flown(store, "a", 3, "XEXA", "XEXB");
        Flown(store, "b", 2, "XEXA", "XEXB");
        Flown(store, "c", 1, "XEXB", "XEXA");
        var session = Session(store);
        Assert.Empty(session.Snapshot(At(3000)).Offer!.Flown);
        session.FillBook(10);
        var flown = session.Snapshot(At(3000)).Offer!.Flown;
        Assert.Equal([("XEXA", "XEXB", 2), ("XEXB", "XEXA", 1)], flown.Select(r => (r.From, r.To, r.Times)).OrderBy(r => r.From));
        Assert.All(flown, r => Assert.NotNull(r.BlockMinutes));
        // Sent as the page reads it.
        var sent = JsonSerializer.SerializeToNode(session.Snapshot(At(3000)), Snapshot.Json)!["offer"]!;
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", sent["flown"]![0]!["last"]!.GetValue<string>());
        Assert.Null(sent["plan"]);
    }

    [Fact]
    public void The_plan_already_made_is_offered_with_what_it_carries()
    {
        using var store = FlightStore.Open(_folder.Db);
        var session = Session(store);
        var plan = Plans.Read("vamsys.json").Plan;
        session.PlanLooked(new("found", null), plan);
        var offered = session.Snapshot(At(0)).Offer!.Plan!;
        Assert.Equal(("XEXA", "XEXB", "XAMPLE1", "XTWN", "X-EXMP", 45), (offered.From, offered.To, offered.Callsign, offered.AircraftIcao,
            offered.Registration, offered.BlockMinutes));
        Assert.Equal(plan.Times.SchedOut, offered.Departs);
        // Looked at again: what was read stays, with its time, until another plan is.
        session.PlanLooked(new("found", null, At(5)), plan);
        session.PlanLooked(new("checking", null), null);
        session.PlanLooked(new("failed", "Invented."), null);
        var after = session.Snapshot(At(0)).Offer!;
        Assert.Equal((At(5), "failed", "XEXA"), (after.PlanLook!.ReadAt, after.PlanLook.State, after.Plan!.From));
        session.PlanLooked(null, null);
        Assert.Null(session.Snapshot(At(0)).Offer!.Plan);
    }

    [Fact]
    public void A_plan_without_times_says_no_block_time()
    {
        var plan = Plans.Read("vamsys.json").Plan;
        var bare = plan with { Times = new(null, null, null, null, null, null), Callsign = null, Airline = "XMP", FlightNumber = "123" };
        var offered = PlanOffer.Of(bare);
        Assert.Equal((null, null, "XMP123"), (offered.BlockMinutes, offered.Departs, offered.Callsign));
    }

    [Fact]
    public async Task The_fixture_looks_at_the_latest_plan_without_moving_its_script()
    {
        var source = new FixtureSimBriefSource(Path.Combine(AppContext.BaseDirectory, "fixtures", "simbrief"), () => null);
        var id = new WayPoint.Core.Setup.SimBriefIdentity(WayPoint.Core.Setup.SimBriefIdKind.Username, "example-pilot");
        var peek = await source.PeekLatestAsync(id, default);
        Assert.IsType<SimBriefRead.Got>(peek);
        Assert.Equal((0, 0), (source.Reads, source.Log.Count));
        var peekAgain = await source.PeekLatestAsync(id, default);
        Assert.Equal(((SimBriefRead.Got)peek).Plan.RequestId, ((SimBriefRead.Got)peekAgain).Plan.RequestId);
    }
}
