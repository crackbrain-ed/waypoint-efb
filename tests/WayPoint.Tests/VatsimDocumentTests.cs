using System.Net;
using WayPoint.Core.Network;
using WayPoint.Core.Setup;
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
    public void A_controllers_facility_is_read_where_the_feed_gives_one() =>
        Assert.Equal([null, null, null, null, 1], VatsimDocument.Feed(Text("connected"))!.Controllers.Select(c => c.Facility));

    [Theory]
    [InlineData("none", 0)]
    [InlineData("filed", 1)]
    [InlineData("filed-other-level", 1)]
    [InlineData("filed-duplicates", 3)]
    [InlineData("filed-older", 1)]
    public void Each_filing_fixture_is_read(string name, int count) =>
        Assert.Equal(count, VatsimDocument.Filings(Text(name))!.Filings.Count);

    [Theory]
    [InlineData("atis-both", 2)]
    [InlineData("atis-none", 0)]
    [InlineData("atis-no-plain-runway", 2)]
    public void Each_atis_fixture_is_read(string name, int count) => Assert.Equal(count, VatsimDocument.Atis(Text(name))!.Stations.Count);

    [Fact]
    public void An_id_may_be_text_and_a_broken_entry_is_dropped_not_the_document()
    {
        var feed = VatsimDocument.Feed("""
            {"general":{},"pilots":[7,{"cid":9000001},{"cid":"9000001","callsign":"XAMPLE1"}],
             "controllers":[{"callsign":"XEXA_TWR"}],"prefiles":[{"cid":9000001}]}
            """)!;
        var pilot = Assert.Single(feed.Pilots);
        Assert.Equal(("9000001", "XAMPLE1", (string?)null), (pilot.Cid, pilot.Callsign, pilot.AssignedTransponder));
        Assert.Null(pilot.Plan);
        Assert.Null(feed.UpdatedAt);
        Assert.Empty(feed.Controllers);
        Assert.Empty(feed.Prefiles);
    }

    [Fact]
    public void An_atis_list_may_be_wrapped_and_its_lines_are_joined()
    {
        var atis = VatsimDocument.Atis("""{"atis":[{"callsign":"XEXA_ATIS","atis_code":null,"text_atis":["ONE.","TWO."]},{}]}""")!;
        var station = Assert.Single(atis.Stations);
        Assert.Equal(("XEXA_ATIS", (string?)null, "ONE. TWO."), (station.Callsign, station.Letter, station.Text));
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

    private static (HttpVatsimSource Source, Stub Stub) Source(Func<Uri, CancellationToken, Task<HttpResponseMessage>> answer)
    {
        var stub = new Stub(answer);
        return (new HttpVatsimSource(new HttpClient(stub), "1.2"), stub);
    }

    private static NoAnswerReason Why<T>(VatsimRead<T> read) => Assert.IsType<VatsimRead<T>.NoAnswer>(read).Why;

    [Fact]
    public async Task The_addresses_are_vatsims_the_status_is_read_once_and_the_atis_stands_beside_the_feed()
    {
        var (source, stub) = Source((address, _) => Body(address.Host == "status.vatsim.net" ? Status
            : address.AbsolutePath.Contains("atis") || address.Host == "api.vatsim.net" ? "[]" : Text("feed-none")));
        Assert.Equal(NoAnswerReason.Unreachable, Why(await source.ReadAtisAsync(default)));
        Assert.IsType<VatsimRead<NetworkFeed>.Got>(await source.ReadFeedAsync(default));
        Assert.IsType<VatsimRead<NetworkFeed>.Got>(await source.ReadFeedAsync(default));
        Assert.IsType<VatsimRead<AtisList>.Got>(await source.ReadAtisAsync(default));
        Assert.IsType<VatsimRead<FilingList>.Got>(await source.ReadFilingsAsync(VatsimId.Parse("9000001")!, default));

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
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await source.ReadFeedAsync(default)));
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await source.ReadFeedAsync(default)));
        Assert.All(stub.Asked, a => Assert.Equal("status.vatsim.net", a.Address.Host));
        Assert.Equal(2, stub.Asked.Count);
    }

    [Fact]
    public async Task A_refusal_a_redirect_an_oversize_body_a_failure_and_a_silence_are_each_no_answer()
    {
        var id = VatsimId.Parse("9000001")!;
        Assert.Equal(NoAnswerReason.Refused, Why(await Source((_, _) => Body("", HttpStatusCode.Forbidden)).Source.ReadFilingsAsync(id, default)));
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Source((_, _) => Body("", HttpStatusCode.Found)).Source.ReadFilingsAsync(id, default)));
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Source((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[32 * 1024 * 1024 + 1]) };
            return Task.FromResult(response);
        }).Source.ReadFilingsAsync(id, default)));
        Assert.Equal(NoAnswerReason.Unreachable,
            Why(await Source((_, _) => throw new HttpRequestException("no route to 9000001")).Source.ReadFilingsAsync(id, default)));

        var silent = new HttpVatsimSource(new HttpClient(new Stub(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        })), "1.2") { Timeout = TimeSpan.FromMilliseconds(20) };
        Assert.Equal(NoAnswerReason.Timeout, Why(await silent.ReadFilingsAsync(id, default)));
    }

    [Fact]
    public void The_id_prints_masked() => Assert.DoesNotContain("9000001", $"{VatsimId.Parse("9000001")}");

    [Fact]
    public void A_history_page_takes_items_or_the_first_list_and_counts_every_row()
    {
        const string json = """{"other":[],"items":[{"id":7,"callsign":"XAMPLE1","start":"2026-01-02T18:00:00","end":"2026-01-02T19:30:00Z","server":"X"},5],"count":9}""";
        var page = VatsimDocument.HistoryPage(json)!;
        var at = new DateTimeOffset(2026, 1, 2, 18, 0, 0, TimeSpan.Zero);
        Assert.Equal((2, (int?)9, json.Length), (page.Rows, page.Total, page.Size));
        Assert.Equal(new HistoryEntry("7", "XAMPLE1", at, at.AddMinutes(90)), Assert.Single(page.Entries));
        Assert.Equal((0, (int?)null), (VatsimDocument.HistoryPage("""{"results":[]}""")!.Rows, VatsimDocument.HistoryPage("[]")!.Total));
        Assert.Null(VatsimDocument.HistoryPage("""{"history":{}}"""));
        Assert.Null(VatsimDocument.HistoryPage("<html>"));
    }

    [Fact]
    public void History_filings_keep_their_connection_and_stats_the_pilots_hours()
    {
        var filings = VatsimDocument.HistoryFilings("""[{"connection_id":7,"callsign":"XAMPLE1","dep":"XEXA","arr":"XEXB","filed":"2026-01-02T17:40:00"}]""")!;
        Assert.Equal(new HistoryFiling("7", "XAMPLE1", "XEXA", "XEXB", new DateTimeOffset(2026, 1, 2, 17, 40, 0, TimeSpan.Zero)),
            Assert.Single(filings.Filings));
        Assert.Equal(230.5, VatsimDocument.Stats("""{"pilot":230.5,"atc":4}""")!.PilotHours);
        Assert.Null(VatsimDocument.Stats("""{"atc":4}""")!.PilotHours);
        Assert.Null(VatsimDocument.Stats("[]"));
    }
}
