using WayPoint.Tests.Plugins;
using System.Net;
using System.Text.Json.Nodes;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Plugins.SimBrief;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class SimBriefTests
{
    private static readonly PlannerId Name = PlannerId.Parse("example-pilot")!;

    [Fact]
    public void Fetcher_address_has_json_v2_and_client()
    {
        Assert.Equal("?username=example-pilot&json=v2&client=wayPoint-1.0.0", new Uri(FetchAddress.Of(Name.Value, "wayPoint-1.0.0")).Query);
        Assert.StartsWith("?userid=0000000&", new Uri(FetchAddress.Of("0000000", "wayPoint-1")).Query);
    }

    private static FlightValues Full(string? type = "XTWN", string? reg = "X-EXMP", string? airline = "XMP", string? number = "123",
        string? callsign = null, DateTimeOffset? off = null) =>
        FlightValues.Resolve(new(Tools.SimBriefOffline, "XEXA", "XEXB", T0),
            new(type is null ? null : $"ATCCOM.AC_MODEL_{type}.0.text", null, reg, airline, number),
            off is null && callsign is null ? null : Plans.Read("matching.json").Plan with
            {
                Callsign = callsign, Times = Plans.Read("matching.json").Plan.Times with { EstOut = off },
            });

    [Fact]
    public void Prefill_carries_every_known_value_in_order() =>
        Assert.Equal("https://dispatch.simbrief.com/options/custom?orig=XEXA&dest=XEXB&type=XTWN&reg=X-EXMP&airline=XMP&fltnum=123&callsign=XMP123&deph=10&depm=03&static_id=wp-1",
            SimBriefPlugged.Prefill(Full(off: DateTimeOffset.Parse("2026-01-10T10:03:00Z")), "wp-1").AbsoluteUri);

    [Fact]
    public void A_slot_that_cant_be_told_adds_no_parameter()
    {
        var address = SimBriefPlugged.Prefill(FlightValues.Resolve(new(Tools.SimBriefOffline, "XEXA", "XEXB", T0), new(null, null, "", "Example Airways", "12A"), null), "wp-1");
        Assert.Equal("https://dispatch.simbrief.com/options/custom?orig=XEXA&dest=XEXB&static_id=wp-1", address.AbsoluteUri);
        Assert.DoesNotContain("units", address.Query);
    }

    [Fact]
    public void Hour_and_minute_come_together_or_not_at_all()
    {
        Assert.DoesNotContain("dep", SimBriefPlugged.Prefill(Full(), "x").Query.Replace("dest", ""));
        Assert.DoesNotContain("units", SimBriefPlugged.Prefill(Full(), "x").Query);
        var query = SimBriefPlugged.Prefill(Full(off: DateTimeOffset.Parse("2026-01-10T07:05:00Z")), "x").Query;
        Assert.Contains("deph=07&depm=05", query);
    }

    [Fact]
    public void Values_are_escaped()
    {
        var address = SimBriefPlugged.Prefill(Full(reg: "A B&C+é"), "wp-1");
        Assert.Contains("reg=A%20B%26C%2B%C3%A9", address.AbsoluteUri);
    }

    [Fact]
    public void Parse_reads_every_field_of_the_matching_fixture()
    {
        var p = Plans.Read("matching.json").Plan;
        Assert.Equal(("900000002", "wp-test", "XEXA", "XEXB", "XEXC"), (p.RequestId, p.StaticId, p.Origin.Icao, p.Destination.Icao, p.Alternate));
        Assert.Equal(("XAMPLE1", "XTWN", 25000d, 120), (p.Callsign, p.AircraftIcao, p.InitialAltitudeFt, p.PaxCount));
        Assert.Equal(((double?)6500, (double?)6300, (double?)3400), (p.Fuel.RampKg, p.Fuel.TakeoffKg, p.Fuel.LandingKg));
        Assert.Equal(2900, p.Fuel.TripKg);
        Assert.Equal((DateTimeOffset.Parse("2026-01-10T10:03:00Z"), 2100d), (p.Times.EstOut!.Value, p.Times.EnrouteSeconds!.Value));
        Assert.Equal(8, p.Fixes.Count);
        Assert.Equal((-35d, -25d), (p.Origin.Lat!.Value, p.Origin.Lon!.Value));
    }

    [Fact]
    public void Parse_missing_fields_are_null_not_zero()
    {
        var parsed = SimBriefPlugged.Plan(
            """{"params":{"request_id":1,"time_generated":"1767950000"},"origin":{"icao_code":"XEXA"},"destination":{"icao_code":"XEXB"},"fuel":{"plan_ramp":"x"}}""");
        var p = parsed;
        Assert.Null(p.Fuel.RampKg);
        Assert.Null(p.Origin.Lat);
        Assert.Null(p.Times.EstOut);
        Assert.Null(p.PaxCount);
        Assert.Empty(p.Fixes);
        Assert.Equal(1767950000, p.MadeAt.ToUnixTimeSeconds());
    }

    [Fact]
    public void Parse_pounds_to_kg_and_a_navlog_object()
    {
        var p = SimBriefPlugged.Plan("""
            {"params":{"request_id":"1","time_generated":"2026-01-10T10:00:00Z","units":"lbs"},"origin":{"icao_code":"XEXA"},
             "destination":{"icao_code":"XEXB"},"fuel":{"plan_ramp":12340},"navlog":{"fix":[{"ident":"TOC","pos_lat":"1","pos_long":"2","fuel_totalused":"100"}]}}
            """);
        Assert.Equal(5597.33, p.Fuel.RampKg!.Value, 2);
        Assert.Equal("12,340 lb", Weight.Text(p.Fuel.RampKg!.Value, p.InPounds));
        Assert.Equal(45.359237, Assert.Single(p.Fixes).FuelUsedKg!.Value, 3);
    }

    private static PlanSummary WithDurations(string enroute, string taxi, string total) => SimBriefPlugged.Plan(
        "{\"params\":{\"request_id\":1,\"time_generated\":\"2026-01-10T10:00:00Z\"},\"origin\":{\"icao_code\":\"XEXA\"},\"destination\":{\"icao_code\":\"XEXB\"},"
        + $"\"times\":{{\"est_time_enroute\":{enroute},\"taxi_out\":{taxi}}},"
        + $"\"navlog\":[{{\"ident\":\"TOC\",\"pos_lat\":\"1\",\"pos_long\":\"2\",\"time_total\":{total}}}]}}");

    [Theory]
    [InlineData("2100", 2100)]
    [InlineData("\"2100\"", 2100)]
    [InlineData("\"00:35:00\"", 2100)]
    [InlineData("\"0:05:00\"", 300)]
    [InlineData("\"25:10:00\"", 90600)]
    public void A_duration_is_seconds_in_either_form(string json, double seconds)
    {
        var p = WithDurations(json, json, json);
        Assert.Equal(((double?)seconds, (double?)seconds, (double?)seconds),
            (p.Times.EnrouteSeconds, p.Times.TaxiOutSeconds, Assert.Single(p.Fixes).SecondsFromTakeOff));
    }

    [Theory]
    [InlineData("\"1:2\"")]
    [InlineData("\"-00:01:00\"")]
    [InlineData("\"00:61:00\"")]
    [InlineData("\"00:00:60\"")]
    [InlineData("\"\"")]
    [InlineData("\"00:15\"")]
    [InlineData("{}")]
    [InlineData("\"999:00:00\"")]
    [InlineData("\"00:35:00\\n\"")]
    public void A_duration_that_is_not_one_is_null(string json)
    {
        var p = WithDurations(json, json, json);
        Assert.Equal(((double?)null, (double?)null, (double?)null),
            (p.Times.EnrouteSeconds, p.Times.TaxiOutSeconds, Assert.Single(p.Fixes).SecondsFromTakeOff));
    }

    [Fact]
    public void The_two_duration_forms_give_the_same_plan()
    {
        var (a, b) = (Plans.Read("matching.json").Plan, Plans.Read("matching-seconds.json").Plan);
        Assert.Equal(a.Times, b.Times);
        Assert.Equal(a.Fixes, b.Fixes);
    }

    [Fact]
    public void The_plans_winds_and_scheduled_times_are_read()
    {
        var p = Plans.Read("vamsys.json").Plan;
        Assert.Equal((270d, 18d), (p.Fixes[2].WindFromDeg, p.Fixes[2].WindSpeedKt));
        Assert.Equal((Support.At(300), Support.At(3000)), (p.Times.SchedOut, p.Times.SchedIn));

        var none = Plans.Read("older.json").Plan;
        Assert.All(none.Fixes, f => Assert.Equal((null, null), (f.WindFromDeg, f.WindSpeedKt)));
        Assert.Equal((null, null), (none.Times.SchedOut, none.Times.SchedIn));
    }

    [Theory]
    [InlineData("361", "-1")]
    [InlineData("-5", "501")]
    [InlineData("north", "")]
    public void A_wind_out_of_range_is_null(string from, string speed)
    {
        var p = Changed(n =>
        {
            var fix = n["navlog"]![0]!;
            (fix["wind_dir"], fix["wind_spd"]) = (from, speed);
        });
        Assert.Equal((null, null), (p.Fixes[0].WindFromDeg, p.Fixes[0].WindSpeedKt));
    }

    private static PlanSummary Changed(Action<JsonNode> change)
    {
        var node = JsonNode.Parse(Plans.Text("matching.json"))!;
        change(node);
        return SimBriefPlugged.Plan(node.ToJsonString());
    }

    [Theory]
    [InlineData("10:08")]
    [InlineData("2026-01-10")]
    [InlineData("10/01/2026 10:08")]
    public void A_time_without_its_date_and_clock_is_null(string text) =>
        Assert.Null(Changed(n => n["times"]!["est_out"] = text).Times.EstOut);

    [Theory]
    [InlineData("2026-01-10 10:08")]
    [InlineData("2026-01-10T10:08:00+0000")]
    [InlineData("2026-01-10T10:08:00.000+00:00")]
    [InlineData("2026-01-10T10:08:00")]
    public void A_dated_time_is_read(string text) => Assert.Equal(DateTimeOffset.Parse("2026-01-10T10:08:00Z"),
        Changed(n => n["times"]!["est_out"] = text).Times.EstOut);

    [Fact]
    public void The_alternate_is_a_list_or_one_object_and_an_empty_list_is_none()
    {
        string? Alternate(string json) => Changed(n => n["alternate"] = JsonNode.Parse(json)).Alternate;
        Assert.Equal("XEXC", Alternate("""[{"icao_code":"XEXC"},{"icao_code":"XEXD"}]"""));
        Assert.Equal("XEXC", Alternate("""{"icao_code":"XEXC"}"""));
        foreach (var none in new[] { "[]", "{}", "null", "\"\"", """{"icao_code":""}""", """{"icao_code":{}}""", """[{"icao_code":null}]""" }) Assert.Equal("", Alternate(none));
        // As in 1.0.12, also without the field: else wayPoint would stop filing such a plan by itself.
        Assert.Equal("", Changed(n => n.AsObject().Remove("alternate")).Alternate);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void Parse_never_throws(string text) => Assert.Null(SimBriefPlugged.Parsed(text));

    private sealed class Handler(Func<CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request);
            return answer(ct);
        }
    }

    private static Handler Answers(HttpStatusCode status, string file) =>
        new(_ => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(Plans.Text(file)) }));

    [Fact]
    public async Task Http_source_makes_one_get()
    {
        var handler = Answers(HttpStatusCode.OK, "matching.json");
        var read = await SimBriefPlugged.Over(new HttpClient(handler), "1").ReadLatestAsync(Name, default);
        Assert.IsType<PlanAnswer.Got>(read);
        Assert.Equal(HttpMethod.Get, Assert.Single(handler.Asked).Method);
    }

    [Fact]
    public async Task Http_source_400_is_an_unknown_user() => Assert.IsType<PlanAnswer.UnknownPilot>(
        await SimBriefPlugged.Over(new HttpClient(Answers(HttpStatusCode.BadRequest, "unknown-user.json")), "1").ReadLatestAsync(Name, default));

    [Fact]
    public async Task Http_source_timeout_is_no_answer()
    {
        var handler = new Handler(async ct => { await Task.Delay(Timeout.Infinite, ct); return new(); });
        var source = SimBriefPlugged.Over(new HttpClient(handler), sites: SimBriefPlugged.Within(TimeSpan.FromMilliseconds(50)));
        var read = await source.ReadLatestAsync(Name, default);
        Assert.Equal("No answer from SimBrief.", read.Problem("SimBrief"));
    }

    private static readonly ReadContext Waiting = new(HasPlan: true);

    [Fact]
    public void Gate_has_no_reason_that_a_timer_a_start_or_a_focus_could_give() => Assert.Equal(
        ["Start", "MadeThePlan", "ConnectionsSave", "FirstRunProof", "BriefingSeen", "BookingSeen"], Enum.GetNames<ReadReason>());

    [Fact]
    public void The_prefill_address_escapes_what_it_sends_and_uses_SimBriefs_names()
    {
        static FlightValue V(string v) => FlightValue.Of(v, ValueSource.Pilot);
        var none = FlightValue.None(FlightValues.NotTyped);
        var values = new FlightValues(V("XEXA"), V("XEXB"), V("XTWN"), V("X-EXMP"), none, none, V("XMP 12&A"), none, none);
        var page = SimBriefPlugged.Prefill(values, PlanTag.Of("ab-cd-ef"));
        Assert.Equal("https://dispatch.simbrief.com/options/custom?orig=XEXA&dest=XEXB&type=XTWN&reg=X-EXMP&callsign=XMP%2012%26A&static_id=wp_abcdef",
            page.AbsoluteUri);
        Assert.Matches("^[A-Za-z0-9_]+$", PlanTag.Of("0e8a8522-d191-4760-9d0a-123456789abc"));
    }

    [Fact]
    public void Gate_refuses_after_make_the_plan_is_skipped()
    {
        var gate = new ReadGate();
        foreach (var reason in new[] { ReadReason.Start, ReadReason.MadeThePlan })
            Assert.IsType<Decision.Refused>(gate.Ask(reason, Waiting with { MakePlanSkipped = true }, Support.At(0)));
    }

    [Fact]
    public async Task A_read_under_way_makes_the_next_one_busy_until_it_is_over()
    {
        var reader = new PlanReader(SimBriefPlugged.Played(() => null));
        Assert.IsType<Decision.Allowed>(reader.Claim(ReadReason.MadeThePlan, Waiting, At(0), "a"));
        Assert.IsType<Decision.Busy>(reader.Claim(ReadReason.MadeThePlan, Waiting, At(0), "b"));
        await reader.ReadAsync(ReadReason.MadeThePlan, Name, "a", default);
        Assert.IsType<Decision.Allowed>(reader.Claim(ReadReason.MadeThePlan, Waiting, At(0), "b"));
    }

    [Fact]
    public async Task Fixture_source_counts_reads_fills_static_id_and_logs_no_identifier()
    {
        List<string> log = [];
        string? prefill = null;
        var source = SimBriefPlugged.Played(() => prefill);
        var reader = new PlanReader(source, log.Add);
        async Task<PlanSummary> Next() => ((PlanAnswer.Got)await reader.ReadAsync(ReadReason.Start, Name, "a", default)).Plan;

        Assert.Equal("example-older", (await Next()).StaticId);
        await Next();
        prefill = "wp-mine";
        Assert.Equal("wp-mine", (await Next()).StaticId);
        Assert.Equal(3, source.Reads);
        Assert.All(log, line => Assert.DoesNotContain("example-pilot", line));
    }

    [Fact]
    public void Fetcher_address_with_an_id_is_escaped() => Assert.Equal(
        "?username=a%26b%20c&static_id=wp%261%3D2&json=v2&client=wayPoint-1.0.0",
        new Uri(FetchAddress.Of("a&b c", "wayPoint-1.0.0", "wp&1=2")).Query);

    [Fact]
    public void Fetcher_address_without_an_id_is_unchanged() => Assert.Equal(
        "https://www.simbrief.com/api/xml.fetcher.php?username=example-pilot&json=v2&client=wayPoint-1.0.0",
        new Uri(FetchAddress.Of(Name.Value, "wayPoint-1.0.0")).AbsoluteUri);

    private const string Mine = "wp-mine";
    private const string Unknown = """{"fetch":{"status":"Error: no flight plan has that id"}}""";

    private static HttpResponseMessage Reply(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body) };

    /// <summary>A reader over the real client: <paramref name="byId"/> answers the request with a static_id, <paramref name="latest"/> the other.</summary>
    private static (PlanReader Reader, Handler Handler) Reading(Func<HttpResponseMessage> byId, Func<HttpResponseMessage>? latest = null)
    {
        Handler handler = null!;
        handler = new Handler(_ => Task.FromResult(handler.Asked[^1].RequestUri!.Query.Contains("static_id=")
            ? byId() : latest?.Invoke() ?? Reply(HttpStatusCode.OK, Plans.Text("older.json"))));
        return (new PlanReader(SimBriefPlugged.Over(new HttpClient(handler), "1")), handler);
    }

    private static Task<PlanAnswer> ById(PlanReader reader, CancellationToken ct = default) =>
        reader.ReadAsync(ReadReason.MadeThePlan, Name, "a", ct, Mine);

    [Fact]
    public async Task Found_by_id_is_one_get()
    {
        var (reader, handler) = Reading(() => Reply(HttpStatusCode.OK, Plans.Text("matching.json", Mine)));
        Assert.Equal(Mine, Assert.IsType<PlanAnswer.Got>(await ById(reader)).Plan.StaticId);
        Assert.Contains($"static_id={Mine}", Assert.Single(handler.Asked).RequestUri!.Query);
    }

    [Fact]
    public async Task Not_found_by_id_reads_the_latest_once()
    {
        List<string> log = [];
        var (_, handler) = Reading(() => Reply(HttpStatusCode.BadRequest, Unknown));
        var reader = new PlanReader(SimBriefPlugged.Over(new HttpClient(handler), "1"), log.Add);
        Assert.Equal("example-older", Assert.IsType<PlanAnswer.Got>(await ById(reader)).Plan.StaticId);
        Assert.Equal(2, handler.Asked.Count);
        Assert.DoesNotContain("static_id", handler.Asked[1].RequestUri!.Query);
        Assert.Equal(["SimBrief read: MadeThePlan, " + Name.Masked, "No plan by wayPoint's id: the latest plan is read."], log);
        Assert.All(log, line => Assert.DoesNotContain(Mine, line));
    }

    [Theory]
    [InlineData("wp-other")]
    [InlineData("WP-MINE")]
    [InlineData(null)]
    public async Task An_answer_with_another_or_no_static_id_counts_as_not_found(string? answered)
    {
        var body = System.Text.Json.Nodes.JsonNode.Parse(Plans.Text("matching.json"))!.AsObject();
        if (answered is null) body["params"]!.AsObject().Remove("static_id");
        else body["params"]!["static_id"] = answered;
        var (reader, handler) = Reading(() => Reply(HttpStatusCode.OK, body.ToJsonString()));
        Assert.Equal("example-older", Assert.IsType<PlanAnswer.Got>(await ById(reader)).Plan.StaticId);
        Assert.Equal(2, handler.Asked.Count);
    }

    [Theory]
    [InlineData("500")]
    [InlineData("503")]
    [InlineData("404")]
    [InlineData("timeout")]
    [InlineData("network")]
    [InlineData("no plan")]
    public async Task A_server_error_timeout_or_no_plan_makes_no_second_request(string how)
    {
        var (reader, handler) = Reading(() => how switch
        {
            "timeout" => throw new TaskCanceledException(),
            "network" => throw new HttpRequestException(),
            "no plan" => Reply(HttpStatusCode.OK, "{}"),
            _ => Reply((HttpStatusCode)int.Parse(how), Unknown),
        });
        Assert.Equal("No answer from SimBrief.", (await ById(reader)).Problem(reader.Planner));
        Assert.Single(handler.Asked);
    }

    [Fact]
    public async Task An_unknown_user_by_id_makes_no_second_request()
    {
        var (reader, handler) = Reading(() => Reply(HttpStatusCode.BadRequest, Plans.Text("unknown-user.json")));
        var read = await ById(reader);
        Assert.IsType<PlanAnswer.UnknownPilot>(read);
        Assert.Equal("SimBrief doesn't know that name or pilot ID.", read.Problem("SimBrief"));
        Assert.Single(handler.Asked);
    }

    [Fact]
    public async Task The_claim_is_held_over_both_requests_and_then_released()
    {
        PlanReader reader = null!;
        List<Decision> during = [];
        HttpResponseMessage Claimed(HttpResponseMessage answer)
        {
            during.Add(reader.Claim(ReadReason.MadeThePlan, Waiting, At(0), "b"));
            return answer;
        }
        (reader, _) = Reading(() => Claimed(Reply(HttpStatusCode.BadRequest, Unknown)),
            () => Claimed(Reply(HttpStatusCode.OK, Plans.Text("older.json"))));
        reader.Claim(ReadReason.MadeThePlan, Waiting, At(0), "a");
        await ById(reader);
        Assert.Equal([new Decision.Busy(), new Decision.Busy()], during);
        Assert.False(reader.Holds("a"));

        using var cancel = new CancellationTokenSource();
        var (cancelled, handler) = Reading(() => { cancel.Cancel(); return Reply(HttpStatusCode.BadRequest, Unknown); });
        cancelled.Claim(ReadReason.MadeThePlan, Waiting, At(0), "a");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ById(cancelled, cancel.Token));
        Assert.Single(handler.Asked);
        Assert.False(cancelled.Holds("a"));
    }

    [Fact]
    public async Task The_fake_source_answers_by_id_and_not_for_another()
    {
        var source = SimBriefPlugged.Played(() => Mine);
        Assert.Equal(Mine, Assert.IsType<PlanAnswer.Got>(await source.ReadByIdAsync(Name, Mine, default)).Plan.StaticId);
        Assert.IsType<PlanAnswer.NotFound>(await source.ReadByIdAsync(Name, "wp-other", default));
        Assert.Equal((2, 2), (source.IdReads, source.Reads));
        // The script has not moved: the first latest read still gets its first file.
        Assert.Equal("example-older", Assert.IsType<PlanAnswer.Got>(await source.ReadLatestAsync(Name, default)).Plan.StaticId);
        Assert.Equal((2, 3), (source.IdReads, source.Reads));
        Assert.Equal(["matching.json", "unknown-id.json", "older.json"], source.Log);
    }
}
