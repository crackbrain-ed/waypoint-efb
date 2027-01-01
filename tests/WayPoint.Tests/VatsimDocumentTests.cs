using System.Net;
using WayPoint.Core.Events;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Plugins.Vatsim;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class VatsimDocumentTests
{
    private static string Folder => Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim");
    private static string Text(string name) => File.ReadAllText(Path.Combine(Folder, name + ".json"));

    [Theory]
    [InlineData("feed-none", 1, 0)]
    [InlineData("feed-filed", 1, 1)]
    [InlineData("connected", 2, 0, 5)]
    [InlineData("connected-no-plan", 2, 0)]
    [InlineData("connected-other-callsign", 2, 0)]
    [InlineData("disconnected", 1, 0)]
    [InlineData("taken", 2, 1)]
    public void Each_feed_fixture_is_read(string name, int pilots, int prefiles, int controllers = 4)
    {
        var feed = VatsimDocument.Feed(Text(name))!;
        Assert.Equal((pilots, prefiles, controllers), (feed.Pilots.Count, feed.Prefiles.Count, feed.Controllers.Count));
        Assert.Equal(At(0), feed.UpdatedAt);
    }

    [Fact]
    public void An_observer_and_a_station_without_a_frequency_control_nothing()
    {
        var feed = VatsimDocument.Feed("""
            {"general":{},"pilots":[],"prefiles":[],"controllers":[
             {"callsign":"XEXA_TWR","frequency":"120.500"},{"callsign":"XEXA_GND","frequency":"121.700","facility":3},
             {"callsign":"XEXA_CTR","frequency":"128.000","facility":0},{"callsign":"XEXB_CTR","frequency":"199.998","facility":6}]}
            """)!;
        Assert.Equal([true, true, false, false], feed.Controllers.Select(c => c.Controls));
        Assert.Equal([NetworkStationKind.Tower, NetworkStationKind.Ground, NetworkStationKind.Centre, NetworkStationKind.Centre], feed.Controllers.Select(c => c.Kind));
    }

    [Theory]
    [InlineData("none", 0)]
    [InlineData("filed", 1)]
    [InlineData("filed-other-level", 1)]
    [InlineData("filed-duplicates", 3)]
    [InlineData("filed-older", 1)]
    public void Each_filing_fixture_is_read(string name, int count) =>
        Assert.Equal(count, VatsimDocument.Filings(Text(name))!.Count);

    [Theory]
    [InlineData("atis-both", 2)]
    [InlineData("atis-none", 0)]
    [InlineData("atis-no-plain-runway", 2)]
    public void Each_atis_fixture_is_read(string name, int count) => Assert.Equal(count, VatsimDocument.Atis(Text(name))!.Count);

    [Fact]
    public void An_id_may_be_text_and_a_broken_entry_is_dropped_not_the_document()
    {
        var feed = VatsimDocument.Feed("""
            {"general":{},"pilots":[7,{"cid":9000001},{"cid":"9000001","callsign":"XAMPLE1"}],
             "controllers":[{"callsign":"XEXA_TWR"}],"prefiles":[{"cid":9000001}]}
            """)!;
        var pilot = Assert.Single(feed.Pilots);
        Assert.Equal(("9000001", "XAMPLE1", (string?)null), (pilot.Cid, pilot.Connection.Callsign, pilot.Connection.AssignedSquawk));
        Assert.Null(pilot.Connection.Plan);
        Assert.Null(feed.UpdatedAt);
        Assert.Empty(feed.Controllers);
        Assert.Empty(feed.Prefiles);
    }

    [Theory]
    [InlineData("[{\"cid\":9000009,\"callsign\":\"XOTHER9\"}]", "[{\"cid\":9000008,\"flight_plan\":{}}]", true)]
    [InlineData("[{\"cid\":9000009,\"callsign\":\"XOTHER9\"}]", "[]", false)]
    [InlineData("[{\"cid\":9000009,\"callsign\":\"XOTHER9\"}]", "null", false)]
    [InlineData("[{\"cid\":9000009,\"callsign\":\"XOTHER9\"}]", "[{\"cid\":9000008,\"flight_plan\":{}},{\"cid\":9000001}]", false)]
    [InlineData("[]", "[{\"cid\":9000008,\"flight_plan\":{}}]", false)]
    [InlineData("[{\"cid\":9000009,\"callsign\":\"XOTHER9\"},7]", "[{\"cid\":9000008,\"flight_plan\":{}}]", false)]
    public void A_plan_is_missing_only_from_lists_that_were_read_whole(string pilots, string prefiles, bool whole) =>
        Assert.Equal(whole, VatsimDocument.Feed($$"""{"general":{},"pilots":{{pilots}},"prefiles":{{prefiles}}}""")!.PlansWhole);

    /// <summary>Only the pilot's own leaves the plugin, and only a time that can be one.</summary>
    [Theory]
    [InlineData("\"2026-01-10T09:13:57.1234567Z\"", true)]
    [InlineData("\"2026-01-10T09:13:57.123456789Z\"", true)]
    [InlineData("\"2026-01-10T10:00:01Z\"", false)]
    [InlineData("\"0001-01-01T00:00:00Z\"", false)]
    [InlineData("\"soon\"", false)]
    [InlineData("null", false)]
    public void The_pilots_logon_is_told_when_it_can_be_one(string logon, bool told)
    {
        var feed = Plugins.VatsimPlugged.Feed($$"""
            {"general":{"update_timestamp":"2026-01-10T10:00:00Z"},"controllers":[],"prefiles":[],"pilots":[
             {"cid":9000001,"callsign":"XAMPLE1","logon_time":{{logon}}},{"cid":9000002,"callsign":"XOTHER9","logon_time":"2026-01-10T09:00:00Z"}]}
            """);
        Assert.Equal(told, feed.Pilots[0].Since is { Hour: 9, Minute: 13, Second: 57 });
        Assert.Equal(told, feed.Pilots[0].Since is not null);
        Assert.Equal(new NetworkPilot("", "XOTHER9", null, null, null), feed.Pilots[1]);
    }

    /// <summary>The connection before may still be listed: the later one is the pilot's, and without both times none is known.</summary>
    [Theory]
    [InlineData("\"2026-01-10T09:00:00Z\"", "\"2026-01-10T09:30:00Z\"", "2222", true)]
    [InlineData("\"2026-01-10T09:30:00Z\"", "\"2026-01-10T09:00:00Z\"", "1111", true)]
    [InlineData("null", "\"2026-01-10T09:30:00Z\"", "1111", false)]
    [InlineData("\"2026-01-10T09:00:00Z\"", "null", "1111", false)]
    public void Of_two_entries_of_the_pilot_the_later_connection_counts(string first, string second, string squawk, bool told)
    {
        var feed = Plugins.VatsimPlugged.Feed($$"""
            {"general":{"update_timestamp":"2026-01-10T10:00:00Z"},"controllers":[],"prefiles":[],"pilots":[
             {"cid":9000001,"callsign":"XAMPLE1","transponder":"1111","logon_time":{{first}}},{"cid":9000001,"callsign":"XAMPLE1","transponder":"2222","logon_time":{{second}}}]}
            """);
        var own = Assert.Single(feed.Pilots);
        Assert.Equal((squawk, told), (own.Transponder, own.Since is not null));
    }

    /// <summary>Who is online is taken as before; only that nobody else is can't be said.</summary>
    [Theory]
    [InlineData("""[{"callsign":"XEXA_TWR","frequency":"120.500","facility":4}]""", 1, true)]
    [InlineData("""[{"callsign":"XEXA_TWR","frequency":"120.500","facility":4},{"callsign":"XEXB_OBS","facility":0},{"frequency":"199.998"}]""", 1, true)]
    [InlineData("""[{"callsign":"XEXA_TWR","frequency":"120.500","facility":4},{"callsign":"XEXX_CTR","facility":6}]""", 1, false)]
    [InlineData("""[{"callsign":"XEXA_TWR","frequency":"120.500","facility":4},{"frequency":"128.000"}]""", 1, false)]
    [InlineData("""[7]""", 0, false)]
    [InlineData("""{}""", 0, false)]
    [InlineData("null", 0, false)]
    [InlineData(null, 0, false)]
    public void A_controller_that_can_t_be_read_leaves_no_area_where_nobody_is_online(string? controllers, int read, bool areas)
    {
        var feed = Plugins.VatsimPlugged.Feed($$"""{"general":{},"pilots":[]{{(controllers is null ? "" : $",\"controllers\":{controllers}")}},"prefiles":[]}""");
        Assert.Equal((read, read, PlacesTold.Known, areas), (feed.Controllers.Count, feed.Atc.Count, feed.Places, feed.Areas.Count > 0));
    }

    /// <summary>A plan filed without an alternate has none, also without the field, as in 1.0.12.</summary>
    [Theory]
    [InlineData("\"NAME\":\"XEXC\",", "XEXC")]
    [InlineData("\"NAME\":\"\",", "")]
    [InlineData("\"NAME\":null,", "")]
    [InlineData("", "")]
    public void A_filed_plan_without_an_alternate_says_so(string field, string alternate)
    {
        var filed = VatsimDocument.Filings($$"""[{"callsign":"XAMPLE1",{{field.Replace("NAME", "alt")}}"dep":"XEXA"}]""")!;
        Assert.Equal(alternate, Assert.Single(filed).Alternate);
        var feed = VatsimDocument.Feed($$"""
            {"general":{},"pilots":[{"cid":9000001,"callsign":"XAMPLE1","flight_plan":{ {{field.Replace("NAME", "alternate")}}"departure":"XEXA"} }],"controllers":[],"prefiles":[]}
            """)!;
        Assert.Equal(alternate, Assert.Single(feed.Pilots).Connection.Plan!.Alternate);
    }

    [Fact]
    public void An_atis_list_may_be_wrapped_and_its_lines_are_joined()
    {
        var atis = VatsimDocument.Atis("""{"atis":[{"callsign":"XEXA_ATIS","atis_code":null,"text_atis":["ONE.","TWO."]},{}]}""")!;
        var station = Assert.Single(atis);
        Assert.Equal(("XEXA_ATIS", (string?)null, "ONE. TWO."), (station.Station, station.Letter, station.Text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>busy</html>")]
    [InlineData("{}")]
    [InlineData("7")]
    public void What_is_not_the_document_reads_as_nothing(string text)
    {
        Assert.Null(VatsimDocument.Feed(text));
        Assert.Null(VatsimDocument.Atis(text));
        Assert.Null(VatsimDocument.Filings(text));
    }

    private sealed class Stub(Func<Uri, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public List<(Uri Address, string Agent)> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Asked.Add((request.RequestUri!, request.Headers.UserAgent.ToString()));
            return answer(request.RequestUri!, ct);
        }
    }

    private const string Status = """{"data":{"v3":["https://data.vatsim.net/v3/vatsim-data.json"]}}""";

    private static Task<HttpResponseMessage> Body(string text, HttpStatusCode code = HttpStatusCode.OK) =>
        Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(text) });

    private static (PluginNetwork Source, Stub Stub) Source(Func<Uri, CancellationToken, Task<HttpResponseMessage>> answer)
    {
        var stub = new Stub(answer);
        return (VatsimPlugged.Over(new HttpClient(stub)), stub);
    }

    private static NoAnswerReason Why<T>(NetworkRead<T> read) => Assert.IsType<NetworkRead<T>.NoAnswer>(read).Why;

    [Fact]
    public async Task The_addresses_are_vatsims_the_status_is_read_once_and_the_atis_stands_beside_the_feed()
    {
        var (source, stub) = Source((address, _) => Body(address.Host == "status.vatsim.net" ? Status
            : address.AbsolutePath.Contains("atis") || address.Host == "api.vatsim.net" ? "[]" : Text("feed-none")));
        // Nothing is asked while it is not known where.
        Assert.Equal(NoAnswerReason.Failed, Why(await source.ReadAtisAsync(default)));
        Assert.IsType<NetworkRead<NetworkFeed>.Got>(await source.ReadFeedAsync(null, default));
        Assert.IsType<NetworkRead<NetworkFeed>.Got>(await source.ReadFeedAsync(null, default));
        Assert.IsType<NetworkRead<AtisList>.Got>(await source.ReadAtisAsync(default));
        Assert.IsType<NetworkRead<FilingList>.Got>(await source.ReadFilingsAsync(MemberId.Parse("9000001")!, default));

        Assert.Equal(
        [
            "https://status.vatsim.net/status.json", "https://data.vatsim.net/v3/vatsim-data.json",
            // The feed asked for again at once is the same one: it is made anew every 15 seconds.
            "https://data.vatsim.net/v3/afv-atis-data.json",
            "https://api.vatsim.net/v2/members/9000001/flightplans",
        ], stub.Asked.Select(a => a.Address.ToString()));
        Assert.All(stub.Asked, a => Assert.Equal("wayPoint/1.2", a.Agent));
    }

    [Theory]
    [InlineData("""{"data":{"v3":["https://data.example.org/v3/vatsim-data.json"]}}""")]
    [InlineData("""{"data":{"v3":["http://data.vatsim.net/v3/vatsim-data.json"]}}""")]
    [InlineData("""{"data":{}}""")]
    public async Task A_feed_address_elsewhere_is_never_asked_and_discovery_is_tried_again(string status)
    {
        var (source, stub) = Source((_, _) => Body(status));
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await source.ReadFeedAsync(null, default)));
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await source.ReadFeedAsync(null, default)));
        Assert.All(stub.Asked, a => Assert.Equal("status.vatsim.net", a.Address.Host));
        Assert.Equal(2, stub.Asked.Count);
    }

    [Fact]
    public async Task A_refusal_a_redirect_an_oversize_body_a_failure_and_a_silence_are_each_no_answer()
    {
        var id = MemberId.Parse("9000001")!;
        Assert.Equal(NoAnswerReason.Refused, Why(await Source((_, _) => Body("", HttpStatusCode.Forbidden)).Source.ReadFilingsAsync(id, default)));
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Source((_, _) => Body("", HttpStatusCode.Found)).Source.ReadFilingsAsync(id, default)));
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Source((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[32 * 1024 * 1024 + 1]) };
            return Task.FromResult(response);
        }).Source.ReadFilingsAsync(id, default)));
        // Only the pilot's past is held to 2 MB.
        var long3 = "[" + new string(' ', 3 * 1024 * 1024) + "]";
        Assert.IsType<NetworkRead<FilingList>.Got>(await Source((_, _) => Body(long3)).Source.ReadFilingsAsync(id, default));
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Source((_, _) => Body(long3)).Source.ReadHistoryFilingsAsync(id, default)));
        Assert.Equal(NoAnswerReason.Unreachable,
            Why(await Source((_, _) => throw new HttpRequestException("no route to 9000001")).Source.ReadFilingsAsync(id, default)));

        var silent = VatsimPlugged.Over(new HttpClient(new Stub(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        })), sites: VatsimPlugged.Within(TimeSpan.FromMilliseconds(20)));
        Assert.Equal(NoAnswerReason.Timeout, Why(await silent.ReadFilingsAsync(id, default)));
    }

    /// <summary>Each reader, four times something odd: were it the plugin's fault, it would be off after the third.</summary>
    [Theory]
    [InlineData("""{"data":{"v3":["\ud800"]}}""", "")]
    [InlineData(Status, """{"pilots":[{"cid":"\ud800","callsign":"XAMPLE1"}],"general":{"update_timestamp":7}}""")]
    [InlineData(Status, """{"pilots":{"a":1e999},"data":[{"id":1,"name":"\ud800"}],"items":[{"id":"\ud800"}],"count":1e999}""")]
    [InlineData(Status, """[{"id":1e999,"callsign":"\ud800","name":"\ud800","dep":1e999}]""")]
    [InlineData(Status, """[[1e999],"\ud800",{"id":1,"name":"x","start_time":"9999-99-99","end_time":1e999}]""")]
    public async Task What_is_odd_in_an_answer_is_no_fault_that_switches_the_network_off(string status, string body)
    {
        var id = MemberId.Parse("9000001")!;
        var odd = true;
        var source = VatsimPlugged.Over(a => a.Host == "status.vatsim.net" ? odd ? status : Status : odd ? body : a.AbsolutePath.EndsWith("vatsim-data.json") ? Text("feed-none") : "[]");
        for (var i = 0; i < 4; i++)
        {
            NoAnswerReason? Odd<T>(NetworkRead<T> read) => (read as NetworkRead<T>.NoAnswer)?.Why;
            foreach (var why in new[]
            {
                Odd(await source.ReadFeedAsync(id, default)), Odd(await source.ReadFilingsAsync(id, default)), Odd(await source.ReadHistoryFilingsAsync(id, default)),
                Odd(await source.ReadStatsAsync(id, default)), Odd(await source.ReadHistoryAsync(id, 0, 100, default)), Odd(await source.ReadEventsAsync(default)),
            }) Assert.True(why is null or NoAnswerReason.BadAnswer, $"{why}");
        }
        odd = false;
        Assert.IsType<NetworkRead<NetworkFeed>.Got>(await source.ReadFeedAsync(id, default));
        Assert.IsType<NetworkRead<NetworkEventsRead>.Got>(await source.ReadEventsAsync(default));
        Assert.IsType<NetworkRead<FilingList>.Got>(await source.ReadFilingsAsync(id, default));
        Assert.Null(VatsimDocument.Stats("""{"pilot":1e999}""") is { Hours: { } hours } && double.IsFinite(hours) ? "a number" : null);
    }

    [Fact]
    public void The_id_prints_masked() => Assert.DoesNotContain("9000001", $"{MemberId.Parse("9000001")}");

    [Fact]
    public void A_history_page_takes_items_or_the_first_list_and_counts_every_row()
    {
        const string json = """{"other":[],"items":[{"id":7,"callsign":"XAMPLE1","start":"2026-01-02T18:00:00","end":"2026-01-02T19:30:00Z","server":"X"},5],"count":9}""";
        var page = VatsimDocument.HistoryPage(json)!;
        var at = new DateTimeOffset(2026, 1, 2, 18, 0, 0, TimeSpan.Zero);
        Assert.Equal((2, (int?)9, json.Length), (page.Rows, page.Total, page.Size));
        Assert.Equal(new NetworkFlight("7", "XAMPLE1", at, at.AddMinutes(90)), Assert.Single(page.Flights));
        Assert.Equal((0, (int?)null), (VatsimDocument.HistoryPage("""{"results":[]}""")!.Rows, VatsimDocument.HistoryPage("[]")!.Total));
        Assert.Null(VatsimDocument.HistoryPage("""{"history":{}}"""));
        Assert.Null(VatsimDocument.HistoryPage("<html>"));
    }

    [Fact]
    public void History_filings_keep_their_connection_and_stats_the_pilots_hours()
    {
        var filings = VatsimDocument.HistoryFilings("""[{"connection_id":7,"callsign":"XAMPLE1","dep":"XEXA","arr":"XEXB","filed":"2026-01-02T17:40:00"}]""")!;
        Assert.Equal(new PastFiling("7", "XAMPLE1", "XEXA", "XEXB", new DateTimeOffset(2026, 1, 2, 17, 40, 0, TimeSpan.Zero)),
            Assert.Single(filings.Filings));
        Assert.Equal(230.5, VatsimDocument.Stats("""{"pilot":230.5,"atc":4}""")!.Hours);
        Assert.Null(VatsimDocument.Stats("""{"atc":4}""")!.Hours);
        Assert.Null(VatsimDocument.Stats("[]"));
    }
}
