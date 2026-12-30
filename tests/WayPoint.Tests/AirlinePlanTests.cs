using WayPoint.Tests.Plugins;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class AirlinePlanTests
{
    private const string Id = "0123456789abcdef0123";
    private static readonly StartInfo Online = new(Tools.VamsysVatsim, "XEXA", "XEXB", At(0));
    private static readonly StartInfo Offline = Online with { Scenario = Tools.VamsysOffline };
    private static readonly string[] Flow = [ProgramId.SimBrief, ProgramId.ActiveSky, ProgramId.Msfs2024, ProgramId.Gsx, ProgramId.Any2Gsx, ProgramId.Pegasus];
    private static readonly FlightPick Pick = new("X-EXMP", "XTWN", null, At(3600));

    private static PlanFlow NewFlow(StartInfo? start = null, string? lastArrival = null, IReadOnlySet<string>? flown = null, IReadOnlyList<CancelledFlight>? cancelled = null) =>
        new(Id, start ?? Online, Flow, Pick, lastArrival, flown, cancelled, plugins: BuiltIns());

    private static PlanSummary Tagged(string file = "matching.json") => Plans.Read(file, "vamsys-900001").Plan;
    private static AskView Ask(PlanFlow flow, string id) => flow.Asks().Single(a => a.Id == id);

    [Fact]
    public void The_booking_ask_says_what_to_book_and_on_which_network()
    {
        var online = Ask(NewFlow(), "makePlan");
        Assert.Equal(("Book your flight in vAMSYS", "In your browser, choose your flight. Set network VATSIM and SimBrief on, then press Create Booking. Press I've booked it here after that: wayPoint then reads the plan."), (online.Title, online.Line));
        Assert.Contains("Set network Offline and SimBrief on", Ask(NewFlow(Offline), "makePlan").Line);
    }

    [Fact]
    public void Without_a_step_the_booking_ask_says_wayPoint_presses_only_while_the_press_is_unused()
    {
        var flow = NewFlow();
        flow.BooksInWindow = true;
        Assert.Equal("wayPoint will fill in vAMSYS's form and press Create Booking once.",
            Ask(flow, "makePlan").Line);
        flow.BookPressed = true;
        Assert.EndsWith("then press Create Booking.", Ask(flow, "makePlan").Line);
    }

    [Fact]
    public void An_untagged_plan_is_not_the_airlines()
    {
        var flow = NewFlow();
        flow.Read(Plans.Read("matching.json", "wp-anything"), At(40));
        Assert.Null(flow.Plan);
        Assert.Equal("notAirline", flow.ReadView.Latest!.Verdict);
        flow.Read(Plans.Read("matching.json", "vamsys-900001"), At(41));
        Assert.NotNull(flow.Plan);
        Assert.Equal("seen", Ask(flow, "makePlan").State);
        // The number is never kept in a column of its own.
        Assert.Null(flow.Record!.StaticId);
    }

    [Fact]
    public void A_different_aircraft_names_both_and_blocks_nothing()
    {
        var flow = NewFlow();
        Assert.Equal(("waiting", "no plan yet"), (flow.Checks().Last().State, flow.Checks().Last().Note));
        flow.Read(Plans.Read("matching.json", "vamsys-900001"), At(40));
        var check = flow.Checks().Last();
        Assert.Equal(("aircraft", "differs", "plan has XTWN XX-EXA, you picked XTWN X-EXMP"), (check.Id, check.State, check.Note));

        var same = NewFlow();
        same.Read(Plans.Read("vamsys.json", "unused"), At(40));
        Assert.Equal(("matches", "XTWN X-EXMP"), (same.Checks().Last().State, same.Checks().Last().Note));
        Assert.Equal(["tonights", "atOrigin", "aircraft"], same.Checks().Select(c => c.Id));
    }

    [Fact]
    public void A_plan_without_a_registration_says_it_cannot_tell()
    {
        var flow = NewFlow();
        flow.Read(new PlanAnswer.Got(Tagged("vamsys.json") with { Registration = null }, "{}"), At(40));
        Assert.Equal(("cantTell", "Not known: the plan has no registration"), (flow.Checks().Last().State, flow.Checks().Last().Note));
        var other = NewFlow();
        other.Read(new PlanAnswer.Got(Tagged("vamsys.json") with { AircraftIcao = null }, "{}"), At(40));
        Assert.Equal("Not known: the plan has no type", other.Checks().Last().Note);
    }

    [Fact]
    public void Registrations_are_compared_without_hyphens_and_case()
    {
        var flow = NewFlow();
        flow.Read(new PlanAnswer.Got(Tagged("vamsys.json") with { Registration = "xexmp" }, "{}"), At(40));
        Assert.Equal("matches", flow.Checks().Last().State);
    }

    [Fact]
    public void Only_airline_flights_have_the_aircraft_check()
    {
        var flow = new PlanFlow(Id, new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), Flow, Pick, plugins: SimBriefPlugged.Quiet);
        Assert.DoesNotContain(flow.Checks(), c => c.Id == "aircraft");
    }

    [Theory]
    [InlineData("vamsys-")]
    [InlineData("vamsys-12x")]
    [InlineData("xvamsys-1")]
    [InlineData(null)]
    public void A_malformed_airline_tag_is_not_the_airlines(string? tag)
    {
        var plan = Tagged("vamsys.json") with { StaticId = tag };
        Assert.False(TonightsPlan.IsAirlinePlan(plan, "vamsys-"));
        var flow = NewFlow();
        flow.Read(new PlanAnswer.Got(plan, "{}"), At(40));
        Assert.Null(flow.Plan);
        Assert.Equal("notAirline", flow.ReadView.Latest!.Verdict);
        Assert.True(TonightsPlan.IsAirlinePlan(Tagged("vamsys.json") with { StaticId = "vamsys-12" }, "vamsys-"));
    }

    [Fact]
    public void A_plan_twelve_hours_older_than_Start_is_too_old()
    {
        var start = Online with { At = At(3600 * 20) };
        var plan = Tagged() with { Origin = Tagged().Origin, MadeAt = start.At - TimeSpan.FromHours(12) + TimeSpan.FromSeconds(1) };
        var none = new HashSet<string>();
        Assert.True(TonightsPlan.Acceptable(plan, start, none));
        Assert.False(TonightsPlan.Acceptable(plan with { MadeAt = start.At - TimeSpan.FromHours(12) }, start, none));

        var flow = NewFlow(start);
        flow.ReadAndUse(new PlanAnswer.Got(plan with { MadeAt = start.At - TimeSpan.FromHours(12) }, "{}"), At(3600 * 20 + 5));
        Assert.Null(flow.Plan);
        var taken = NewFlow(start);
        taken.ReadAndUse(new PlanAnswer.Got(plan, "{}"), At(3600 * 20 + 5));
        Assert.NotNull(taken.Plan);
    }

    internal static PlanAnswer.Got Older(string request = "900000001", bool real = false)
    {
        if (!real) return Raw(request);
        var raw = Plans.Text("matching.json", "vamsys-900001").Replace("2026-01-10T10:00:30Z", "2026-01-10T08:00:00Z").Replace("900000002", request);
        return new(SimBriefPlugged.Plan(raw), raw);
    }

    private static PlanAnswer.Got Raw(string request) =>
        new(Tagged("older.json") with { RequestId = request, StaticId = "vamsys-900001", MadeAt = At(-7200), Origin = Tagged().Origin, Destination = Tagged().Destination }, "{}");

    [Fact]
    public void An_older_plan_is_taken_only_by_a_press_of_Ive_booked()
    {
        var late = Online with { At = At(3600) };
        var flow = NewFlow(late);
        flow.Read(Older(real: true), At(3700));
        Assert.Null(flow.Plan);
        flow.ReadAndUse(Older(real: true), At(3701));
        Assert.NotNull(flow.Plan);
        Assert.Contains(flow.Rewrite(), e => e.Kind == EventKind.PlanPicked && e.Detail.Contains("\"chosen\":true"));
        // A later poll of the same plan still holds, after a restart too.
        var restarted = new PlanFlow(Id, late, Flow, Pick, plugins: SimBriefPlugged.Quiet);
        restarted.Restore(flow.Record, flow.Rewrite().Select((e, i) => new EventRow(i, e.At, e.Kind, e.Detail, 0)).ToList());
        Assert.NotNull(restarted.Plan);
        Assert.Equal("seen", Ask(restarted, "makePlan").State);
    }

    [Theory]
    [InlineData("the open booking's", true)]
    [InlineData("flown", false)]
    [InlineData("twelve hours old", false)]
    [InlineData("not the airline's", false)]
    [InlineData("another route", false)]
    public void Of_the_plans_of_a_stopped_Dispatch_only_one_that_can_be_the_bookings_is_offered(string plan, bool offered)
    {
        var got = Older();
        got = got with { Plan = plan switch
        {
            "twelve hours old" => got.Plan with { MadeAt = At(3600) - TimeSpan.FromHours(12) },
            "not the airline's" => got.Plan with { StaticId = "other-900001" },
            "another route" => got.Plan with { Destination = got.Plan.Destination with { Icao = "XEXD" } },
            _ => got.Plan,
        } };
        var flow = NewFlow(Online with { At = At(3600) }, flown: plan == "flown" ? new HashSet<string> { got.Plan.RequestId } : null,
            cancelled: [new(At(60), "wp-gone", true, [got.Plan.RequestId])]);
        flow.Read(got, At(3700));
        var ask = Ask(flow, "makePlan");
        Assert.Equal((offered, offered), (ask.Offers is not null, ask.Line.Contains("Use this plan")));
        Assert.Equal(offered, flow.UseOffered(got.Plan.RequestId, At(3701)).Result == CommandResult.Ok);
        Assert.Equal(offered, flow.Plan is not null);
    }

    [Fact]
    public void A_flown_plan_is_not_tonights()
    {
        var late = Online with { At = At(3600) };
        var flow = NewFlow(late, flown: new HashSet<string> { "900000001" });
        flow.ReadAndUse(Older(), At(3700));
        Assert.Null(flow.Plan);
        var tooOld = NewFlow(Online with { At = At(3600 * 20) });
        tooOld.ReadAndUse(Older(), At(3600 * 20 + 5));
        Assert.Null(tooOld.Plan);
        var wrongAirports = NewFlow(late with { To = "XEXD" });
        wrongAirports.ReadAndUse(Older(), At(3700));
        Assert.Null(wrongAirports.Plan);
    }

    [Fact]
    public void Jumpseat_names_both_places_and_closes_with_the_booking()
    {
        var flow = NewFlow(lastArrival: "XEXC");
        var ask = Ask(flow, "jumpseat");
        Assert.Equal(("Jumpseat to XEXA first", "wayPoint last saw you arrive at XEXC. This flight starts at XEXA.", "done", true),
            (ask.Title, ask.Line, ask.Kind, ask.CanDone));
        flow.Read(Plans.Read("vamsys.json", "unused"), At(40));
        Assert.Equal("seen", Ask(flow, "jumpseat").State);
        Assert.Equal("Your flight from XEXA is booked.", Ask(flow, "jumpseat").Fact);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("XEXA")]
    public void No_jumpseat_when_the_location_is_not_known_or_is_the_departure(string? last) =>
        Assert.DoesNotContain(NewFlow(lastArrival: last).Asks(), a => a.Id == "jumpseat");

    [Fact]
    public void The_jumpseat_is_skipped_or_done_by_the_pilot()
    {
        var flow = NewFlow(lastArrival: "XEXC");
        Assert.Equal(CommandResult.Ok, flow.Done(AskId.Jumpseat, At(1)).Result);
        Assert.Equal("done", Ask(flow, "jumpseat").State);
    }

    [Fact]
    public void Not_this_time_on_the_booking_ask_removes_every_airline_ask()
    {
        var flow = NewFlow(lastArrival: "XEXC");
        flow.Skip(AskId.MakePlan, At(1));
        Assert.DoesNotContain(flow.Asks(), a => a.Id is "jumpseat" or "refreshPegasus" or "startPegasus" or "completePegasus");
    }

    [Fact]
    public void Ask_ids_on_stand_are_the_report_and_the_disconnect()
    {
        Assert.All(new[] { AskId.TrackerComplete, AskId.Disconnect }, id => Assert.True(AskIds.OnStand(id)));
        Assert.All(new[] { "completePegasus", "disconnect" }, id => Assert.True(AskIds.OnStand(id)));
        // In the case they are kept in, and no other.
        Assert.All(new[] { "CompletePegasus", "Disconnect" }, id => Assert.False(AskIds.OnStand(id)));
        Assert.All(Enum.GetValues<AskId>().Where(id => id is not (AskId.TrackerComplete or AskId.Disconnect)), id => Assert.False(AskIds.OnStand(id)));
    }

    private static PlanAnswer.Got Newer(string request = "900000002", string made = "2026-01-10T11:05:00Z")
    {
        var raw = Plans.Text("matching.json", "vamsys-900001").Replace("2026-01-10T10:00:30Z", made).Replace("900000002", request);
        return new(SimBriefPlugged.Plan(raw), raw);
    }

    /// <summary>A flight started at 11:00 that took an 08:00 plan by hand, with its import ask open.</summary>
    private static PlanFlow HandTaken(StartInfo start)
    {
        var flow = NewFlow(start);
        flow.ReadAndUse(Older(real: true), At(3700));
        flow.Skip(AskId.LoadAtOrigin, At(3701));
        return flow;
    }

    private static WayPoint.Core.Network.Filing Filed(double at) => new("XAMPLE1", "XEXA", "XEXB", "XEXC", "25000", "XTWN", "XAAAB", At(at));

    private static List<EventRow> Rows(PlanFlow flow) => flow.Rewrite().Select((e, i) => new EventRow(i, e.At, e.Kind, e.Detail, 0)).ToList();

    [Theory]
    [InlineData(3000.0, "open")]
    [InlineData(3800.0, "open")]
    [InlineData(4000.0, "seen")]
    public void A_newer_airline_plan_replaces_an_older_one_taken_by_hand(double filedAt, string filing)
    {
        // Filed after the 08:00 plan, so it closes the ask for that plan; the new plan is made at 11:05 (3900 s).
        var flow = HandTaken(Online with { At = At(3600) });
        flow.Network(Filed(filedAt), null, null, At(3702));
        Assert.Equal("seen", flow.StateOf(AskId.SubmitFiling));

        flow.Read(Newer(), At(4100));

        Assert.Equal("900000002", flow.Record!.RequestId);
        Assert.Equal("Plan read, made 11:05Z, XEXA to XEXB.", Ask(flow, "makePlan").Fact);
        Assert.Equal(filing, flow.StateOf(AskId.SubmitFiling));
    }

    [Fact]
    public void A_plan_made_after_Start_is_not_replaced_and_a_skipped_filing_stays_skipped()
    {
        var own = NewFlow(Online with { At = At(3600) });
        own.Read(Newer(), At(3950));
        own.Read(Newer("900000003", "2026-01-10T11:10:00Z"), At(4300));
        Assert.Equal("900000002", own.Record!.RequestId);

        var taken = HandTaken(Online with { At = At(3600) });
        taken.Skip(AskId.SubmitFiling, At(3710));
        taken.Read(Newer(), At(4100));
        Assert.Equal("900000002", taken.Record!.RequestId);
        Assert.Equal("skipped", taken.StateOf(AskId.SubmitFiling));
        // The replacement was not taken by hand, so it is not replaced in turn.
        taken.Read(Newer("900000003", "2026-01-10T11:10:00Z"), At(4300));
        Assert.Equal("900000002", taken.Record!.RequestId);
    }

    [Fact]
    public void A_replaced_plan_is_the_same_after_a_restore()
    {
        var start = Online with { At = At(3600) };
        var flow = HandTaken(start);
        flow.Network(Filed(3000), null, null, At(3702));
        Assert.Equal("seen", flow.StateOf(AskId.SubmitFiling));
        flow.Read(Newer(), At(4100));

        var restarted = new PlanFlow(Id, start, Flow, Pick, plugins: SimBriefPlugged.Quiet);
        restarted.Restore(flow.Record, Rows(flow));
        Assert.Equal(("seen", "Plan read, made 11:05Z, XEXA to XEXB."), (restarted.StateOf(AskId.MakePlan), Ask(restarted, "makePlan").Fact));
        Assert.Equal("open", restarted.StateOf(AskId.SubmitFiling));
        restarted.Read(Newer("900000003", "2026-01-10T11:10:00Z"), At(4300));
        Assert.Equal("900000002", restarted.Record!.RequestId);
    }

    [Fact]
    public void The_same_filing_counts_for_the_replacement_only_once_it_is_filed_again()
    {
        var flow = HandTaken(Online with { At = At(3600) });
        var network = new NetworkFlow("flight", OnVatsim, "SimBrief");
        var id = MemberId.Parse("9000001")!;
        void Apply(NetworkAnswer answer, double at)
        {
            network.Apply(answer, id, flow.Picked, At(at));
            flow.Network(network.Filed, null, network.NetworkCallsign, At(at));
        }
        void Filings(double filed, double at) => Apply(new(Filings: new NetworkRead<FilingList>.Got(new([Filed(filed)]), At(at))), at);
        NetworkView View(double at) => network.View(flow.Picked, flow.Start, flow.StateOf(AskId.SubmitFiling), false, false, new(null, null), At(at));

        // Filed at 10:40 for the 08:00 plan; the new plan is made at 11:05.
        Filings(2400, 3702);
        Assert.Equal("seen", flow.StateOf(AskId.SubmitFiling));
        flow.Read(Newer(), At(4100));

        Filings(2400, 4101);
        // The connected entry's time is its last position update, not a filing.
        Apply(new(new NetworkRead<NetworkFeed>.Got(new(At(4102), [new(id.Value, "XAMPLE1", "2000", null, Filed(4102))], [], []), At(4102))), 4102);
        Assert.Equal("open", flow.StateOf(AskId.SubmitFiling));
        Assert.Equal(("waiting", "not filed yet"), (network.FilingCheck(flow.Picked, false)!.State, network.FilingCheck(flow.Picked, false)!.Note));
        Assert.Equal(("none", (DateTimeOffset?)null, (string?)null), (View(4102).Filing.State, View(4102).Filing.FiledAt, View(4102).Filing.Callsign));

        // Filed again at 11:10, with the same route, level and aircraft.
        Filings(4200, 4201);
        Assert.Equal("seen", flow.StateOf(AskId.SubmitFiling));
        Assert.Equal(("seen", (DateTimeOffset?)At(4200)), (View(4201).Filing.State, View(4201).Filing.FiledAt));
        Assert.EndsWith("11:10Z", Ask(flow, "submitFiling").Fact);
    }

    [Fact]
    public void There_is_no_status_for_a_plan_that_is_not_tonights_yet()
    {
        var flow = NewFlow();
        flow.Read(Plans.Read("differs.json", "vamsys-900001"), At(40));
        flow.Skip(AskId.LoadAtOrigin, At(41));
        flow.Read(new PlanAnswer.Got(flow.Picked! with { RequestId = "900000077" }, "{}"), At(50));
        Assert.Equal("open", flow.StateOf(AskId.MakePlan));
        Assert.Null(flow.ReadView.Status);
    }

    [Theory]
    [InlineData(null, "XABC", "plan has XABC without a registration, you picked XTWN X-EXMP")]
    [InlineData("X-OTHR", null, "plan has X-OTHR without a type, you picked XTWN X-EXMP")]
    public void A_difference_names_a_value_the_plan_does_not_have(string? registration, string? type, string note)
    {
        var flow = NewFlow();
        flow.Read(new PlanAnswer.Got(Tagged("vamsys.json") with { Registration = registration, AircraftIcao = type }, "{}"), At(40));
        Assert.Equal(("differs", note), (flow.Checks().Last().State, flow.Checks().Last().Note));
    }

    [Fact]
    public void Only_the_online_airline_flight_asks_for_the_filing_and_the_connection()
    {
        foreach (var (start, online) in new[] { (Online, true), (Offline, false) })
        {
            var flow = NewFlow(start);
            flow.Read(Plans.Read("vamsys.json", "unused"), At(40));
            flow.Skip(AskId.LoadAtOrigin, At(41));
            flow.Network(Filed(4000), false, null, At(43));
            Assert.Equal(online ? "seen" : null, flow.StateOf(AskId.SubmitFiling));
            Assert.Equal(online ? "open" : null, flow.StateOf(AskId.Connect));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_airline_plan_to_another_airport_differs_until_corrected_or_accepted(bool corrected)
    {
        var flow = NewFlow(lastArrival: "XEXC");
        flow.Read(Plans.Read("differs.json", "vamsys-900001"), At(40));
        Assert.Equal("differs", flow.Checks().First().State);
        Assert.Equal(("open", "open"), (flow.StateOf(AskId.MakePlan), flow.StateOf(AskId.Jumpseat)));
        if (corrected) flow.Read(Plans.Read("vamsys.json", "unused"), At(50));
        else Assert.Equal(CommandResult.Ok, flow.UseAirports(new(flow.Picked!.RequestId, "XEXA", "XEXB"), At(50)).Result);
        Assert.Equal(("seen", "seen"), (flow.StateOf(AskId.MakePlan), flow.StateOf(AskId.Jumpseat)));
    }

    [Fact]
    public void The_jumpseat_can_be_skipped()
    {
        var flow = NewFlow(lastArrival: "XEXC");
        Assert.Equal(CommandResult.Ok, flow.Skip(AskId.Jumpseat, At(1)).Result);
        Assert.Equal("skipped", Ask(flow, "jumpseat").State);
        flow.Read(Plans.Read("vamsys.json", "unused"), At(40));
        Assert.Equal("skipped", Ask(flow, "jumpseat").State);
    }
}
