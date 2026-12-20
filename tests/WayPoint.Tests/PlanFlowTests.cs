using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed partial class PlanFlowTests
{
    private const string Id = "0123456789abcdef0123";
    private static readonly string Static = SimBriefAddress.StaticId(Id);
    private static readonly StartInfo Typed = new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0));
    private static readonly ToolId[] All = [ToolId.SimBrief, ToolId.ActiveSky, ToolId.Msfs2024, ToolId.Gsx, ToolId.Any2Gsx];

    private static PlanFlow Flow(params ToolId[] tools) => new(Id, Typed, tools.Length == 0 ? All : tools);
    private static AskView Ask(PlanFlow flow, string id) => flow.Asks().Single(a => a.Id == id);
    private static SimSample AtStand => Ground();
    private static Any2GsxRead Status(long ofp) => new Any2GsxRead.Answer("Session", "Preparation", ofp);

    private static PlanFlow Picked(params ToolId[] tools)
    {
        var flow = Flow(tools);
        flow.Read(Plans.Read("matching.json", Static), At(40));
        return flow;
    }

    [Fact]
    public void A_plan_made_after_start_with_matching_airports_is_tonights()
    {
        var plan = Plans.Read("matching.json", "someone-else").Plan;
        Assert.IsType<Verdict.Tonights>(TonightsPlan.Judge(plan, Typed, Static, []));
        Assert.IsType<Verdict.NotTonights>(TonightsPlan.Judge(plan, Typed with { At = At(60) }, Static, []));
        Assert.IsType<Verdict.NotTonights>(TonightsPlan.Judge(plan, Typed with { At = plan.MadeAt }, Static, []));
        Assert.IsType<Verdict.Tonights>(TonightsPlan.Judge(plan with { StaticId = Static }, Typed with { At = At(600) }, Static, []));
    }

    [Fact]
    public void A_cancelled_flights_plan_is_never_tonights()
    {
        var plan = Plans.Read("matching.json", "wp-gone").Plan;
        var gone = new WayPoint.Core.Recording.CancelledFlight(At(100), "wp-gone", false, []);
        Assert.IsType<Verdict.Cancelled>(TonightsPlan.Judge(plan, Typed, Static, [gone]));
        Assert.IsType<Verdict.Cancelled>(TonightsPlan.Judge(plan with { StaticId = Static }, Typed, Static,
            [gone with { RequestIds = [plan.RequestId] }]));
        // A flight without an airline owns no booking, so it blocks none by its time.
        Assert.IsType<Verdict.Tonights>(TonightsPlan.Judge(plan with { StaticId = "other" }, Typed, Static, [gone]));
    }

    [Fact]
    public void An_older_plan_is_not_tonights_even_with_other_airports()
    {
        var flow = Flow();
        flow.Read(Plans.Read("older.json"), At(1));
        Assert.Null(flow.Plan);
        Assert.Equal("notTonights", flow.ReadView.Latest!.Verdict);
        Assert.IsType<Verdict.NotTonights>(TonightsPlan.Judge(Plans.Read("older.json").Plan, Typed with { To = "XEXD" }, Static, []));
    }

    [Fact]
    public void Tonights_with_another_destination_differs_and_names_both()
    {
        var flow = Flow();
        flow.Read(Plans.Read("differs.json", Static), At(40));
        var check = flow.Checks().Single(c => c.Id == "tonights");
        Assert.Equal(("differs", "plan to XEXD, you typed XEXB"), (check.State, check.Note));
        Assert.Equal("current", Ask(flow, "makePlan").State);
    }

    [Fact]
    public void The_first_picked_plan_stays_and_a_newer_read_only_raises_wait()
    {
        var flow = Picked();
        flow.Skip(AskId.LoadAtOrigin, At(41));
        flow.Read(Plans.Read("made-again.json", Static), At(50));
        Assert.Equal("900000002", flow.Plan!.RequestId);
        Assert.Equal("900000004", flow.ReadView.Latest!.RequestId);
        Assert.Equal("otherFlight", flow.ReadView.Status!.State);
    }

    [Fact]
    public void Make_the_plan_closes_seen_with_its_fact()
    {
        var flow = Flow();
        var effects = flow.Read(Plans.Read("matching.json", Static), At(40));
        Assert.Equal([EventKind.PlanPicked, EventKind.AskSeen], effects.Events.Select(e => e.Kind));
        var ask = Ask(flow, "makePlan");
        Assert.Equal(("seen", "Plan made 10:00Z, XEXA to XEXB."), (ask.State, ask.Fact));
        Assert.Equal("current", Ask(flow, "loadAtOrigin").State);
        Assert.Equal("Load the XTWN at XEXA", Ask(flow, "loadAtOrigin").Title);
    }

    [Fact]
    public void Load_at_origin_closes_within_5_nm_on_the_ground_with_a_flight_loaded()
    {
        var flow = Picked();
        flow.Sample(AtStand, false, At(41));
        Assert.Equal("current", Ask(flow, "loadAtOrigin").State);
        flow.Sample(AtStand with { OnGround = false }, true, At(42));
        Assert.Equal("current", Ask(flow, "loadAtOrigin").State);
        flow.Sample(AtStand, true, At(43));
        Assert.Equal("seen", Ask(flow, "loadAtOrigin").State);
        Assert.Equal("matches", flow.Checks().Single(c => c.Id == "atOrigin").State);
    }

    [Fact]
    public void Load_at_origin_differs_beyond_5_nm_and_says_the_distance()
    {
        var flow = Picked();
        flow.Sample(Ground(lat: -35.5), true, At(41));
        var check = flow.Checks().Single(c => c.Id == "atOrigin");
        Assert.Equal(("differs", "30 nm from XEXA"), (check.State, check.Note));
        Assert.Equal("current", Ask(flow, "loadAtOrigin").State);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Load_at_origin_without_coordinates_is_a_done_ask_and_cant_tell(string lineEnd)
    {
        var json = JsonNode.Parse(Plans.Read("matching.json", Static).Raw.ReplaceLineEndings(lineEnd))!;
        var origin = json["origin"]!.AsObject();
        Assert.True(origin.Remove("pos_lat"));
        Assert.True(origin.Remove("pos_long"));
        var raw = json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }).ReplaceLineEndings(lineEnd);
        var flow = Flow();
        flow.Read(new SimBriefRead.Got(((PlanParse.Ok)PlanDocument.Parse(raw)).Plan, raw), At(40));
        flow.Sample(AtStand, true, At(41));
        Assert.Equal(("current", "done"), (Ask(flow, "loadAtOrigin").State, Ask(flow, "loadAtOrigin").Kind));
        Assert.Equal("cantTell", flow.Checks().Single(c => c.Id == "atOrigin").State);
        Assert.Equal(CommandResult.Ok, flow.Done(AskId.LoadAtOrigin, At(42)).Result);
        Assert.Equal("done", Ask(flow, "loadAtOrigin").State);
    }

    [Fact]
    public void Not_this_time_on_make_the_plan_drops_the_plan_asks_and_reads()
    {
        var flow = Flow();
        flow.Skip(AskId.MakePlan, At(1));
        Assert.Equal(("makePlan", "skipped"), (Assert.Single(flow.Asks()).Id, flow.Asks()[0].State));
        Assert.True(flow.ReadContext.MakePlanSkipped);
        Assert.Equal(CommandResult.AskClosed, flow.Skip(AskId.MakePlan, At(2)).Result);
        Assert.Equal(CommandResult.NoAsk, flow.Skip(AskId.LoadAtOrigin, At(2)).Result);
    }

    [Fact]
    public void GSX_states_map_to_words_and_done_is_latched()
    {
        var flow = Picked();
        LoadingView After(int boarding, int refuel, int boarded = 0)
        {
            flow.Sample(AtStand with { GsxBoardingState = boarding, GsxRefuelState = refuel, GsxBoarded = boarded }, true, At(50));
            return flow.Loading()!;
        }
        Assert.Equal(("Not yet", "Called in GSX"), (After(1, 4).Boarding.Words, flow.Loading()!.Refuel.Words));
        Assert.Equal("called", After(1, 4).Refuel.State);
        Assert.Equal(("running", (int?)10, (int?)120), (After(5, 5, 10).Boarding.State, flow.Loading()!.Boarded, flow.Loading()!.PaxPlanned));
        Assert.Equal("done", After(6, 6, 120).Boarding.State);
        Assert.Equal(("done", "done"), (After(1, 1).Boarding.State, flow.Loading()!.Refuel.State));
    }

    [Fact]
    public void GSX_zero_is_cant_tell_and_absent_outside_the_flow()
    {
        var flow = Picked();
        flow.Sample(AtStand with { GsxBoardingState = 0, GsxRefuelState = 0 }, true, At(50));
        Assert.Equal("cantTell", flow.Loading()!.Boarding.State);
        Assert.Equal("absent", Picked(ToolId.Any2Gsx).Loading()!.Boarding.State);
        Assert.Null(Picked(ToolId.SimBrief).Loading());
    }

    [Fact]
    public void Planned_times_are_the_estimates_and_the_navlog_tops()
    {
        var times = PlanTimes.From(Plans.Read("matching.json").Plan);
        Assert.Equal(DateTimeOffset.Parse("2026-01-10T10:08:00Z"), times.TakeOff);
        Assert.Equal(DateTimeOffset.Parse("2026-01-10T10:20:15Z"), times.TopOfClimb);
        Assert.Equal(DateTimeOffset.Parse("2026-01-10T10:28:30Z"), times.TopOfDescent);
    }

    [Fact]
    public void A_real_form_plan_gives_both_tops_and_every_fix_time()
    {
        var plan = Plans.Read("matching.json").Plan;
        Assert.Contains("\"est_time_enroute\": \"00:35:00\"", Plans.Text("matching.json"));
        Assert.Equal([0, 300, 735, 1010, 1170, 1230, 1650, 1950], plan.Fixes.Select(f => f.SecondsFromTakeOff!.Value));
        var times = PlanTimes.From(plan);
        Assert.NotNull(times.TopOfClimb);
        Assert.NotNull(times.TopOfDescent);
    }

    [Fact]
    public void The_aircraft_is_placed_on_the_plan_route()
    {
        var plan = Plans.Read("matching.json").Plan;
        var place = Assert.IsType<RoutePlace>(PlanRoute.Place(plan, -35, -23.4, 420, At(0)));
        Assert.Equal("XAAAC", place.Next.Ident);
        Assert.Equal("XEXB", place.LastIdent);
        Assert.InRange(place.ToGoNm, 117, 122);
        Assert.InRange(place.TodNm!.Value, 40, 45);
        Assert.Equal(place.TodNm.Value / 420 * 60, place.TodMinutes!.Value, 3);
        Assert.Null(place.TocNm);
        Assert.Equal(25000, place.PlannedLevelFt);
        Assert.Equal(6300 - 900, place.PlanFuelHereKg);
        Assert.Equal(3, place.Upcoming.Count);
    }

    [Fact]
    public void Off_the_route_is_cant_tell_and_slow_has_no_times()
    {
        var plan = Plans.Read("matching.json").Plan;
        Assert.Contains("50 nm", Assert.IsType<CantTellPlace>(PlanRoute.Place(plan, -33, -23.4, 420, At(0))).CantTell);
        Assert.IsType<CantTellPlace>(PlanRoute.Place(plan, null, null, 420, At(0)));
        var slow = Assert.IsType<RoutePlace>(PlanRoute.Place(plan, -35, -23.4, 10, At(0)));
        Assert.Null(slow.ToGoMinutes);
        Assert.Null(slow.LandingAbout);
    }

    [Fact]
    public void Use_airports_rechecks_what_was_shown()
    {
        var flow = Flow();
        flow.Read(Plans.Read("differs.json", Static), At(40));
        Assert.Equal(CommandResult.QuestionChanged, flow.UseAirports(new("900000002", "XEXA", "XEXB"), At(41)).Result);
        Assert.Equal(CommandResult.QuestionChanged, flow.UseAirports(new("900000003", "XEXA", "XEXE"), At(41)).Result);
        Assert.Equal("XEXB", flow.Start.To);
        Assert.Equal(CommandResult.Ok, flow.UseAirports(new("900000003", "XEXA", "XEXB"), At(41)).Result);
        Assert.Equal(("XEXD", "seen"), (flow.Start.To, Ask(flow, "makePlan").State));
    }
}
