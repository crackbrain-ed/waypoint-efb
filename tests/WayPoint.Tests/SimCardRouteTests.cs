using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using WayPoint.App;
using WayPoint.Core.Notifications;
using static WayPoint.Tests.FramingHeaderTests;

namespace WayPoint.Tests;

/// <summary>GET /tablet/cards: the question of the app in the sim, who is answered, and what is in the answer.</summary>
public sealed class SimCardRouteTests
{
    private const string Sim = "coui://html_ui", Ask = "/tablet/cards?v=1", Sender = "XEXA_APP", Words = "secretwords contact me";
    private const string Empty = """{"v":1,"cards":[]}""";

    /// <summary>The program's server with cards of its own, and a flight loaded.</summary>
    private sealed class Rig : IAsyncDisposable
    {
        public Host Host { get; private set; } = null!;
        public SimCards Cards { get; private set; } = null!;
        public WebServer.WebParts Parts { get; private set; } = null!;
        public ConcurrentQueue<string> Log { get; } = new();
        public ManualClock Clock { get; } = new();
        public bool Loaded = true;
        public Func<bool>? Fails;

        public static async Task<Rig> Start(string? pin = null)
        {
            var rig = new Rig();
            rig.Host = await Host.Start(new QuietSource(), pin: pin, parted: p => rig.Parts = p with
            {
                Cards = rig.Cards = new(() => rig.Fails?.Invoke() ?? rig.Loaded, () => !p.Pin.AnyUnlocked, rig.Clock), Log = rig.Log.Enqueue,
            });
            return rig;
        }

        /// <summary>The app has asked for as long as it must before it gets a card.</summary>
        public void Settle()
        {
            for (var n = 0; n < 10; n++)
            {
                Cards.Asked();
                Clock.Advance(TimeSpan.FromSeconds(1));
            }
        }

        public ValueTask DisposeAsync() => Host.DisposeAsync();
    }

    private static async Task<(HttpStatusCode Status, string Body, string? Allow)> Asked(HttpClient http, string? origin = Sim, string? site = null, string path = Ask, string method = "GET")
    {
        using var request = new HttpRequestMessage(new(method), path);
        if (origin is not null) request.Headers.TryAddWithoutValidation("Origin", origin);
        if (site is not null) request.Headers.TryAddWithoutValidation("Sec-Fetch-Site", site);
        using var answer = await http.SendAsync(request);
        return (answer.StatusCode, await answer.Content.ReadAsStringAsync(), answer.Headers.TryGetValues("Access-Control-Allow-Origin", out var allow) ? string.Join("|", allow) : null);
    }

    private static SimCard Message(string tag = "alert-1") => new(tag, ToastKind.AtcMessage, Sender, Words);

    [Fact]
    public async Task The_answer_word_for_word()
    {
        await using var rig = await Rig.Start();
        Assert.Equal((HttpStatusCode.OK, Empty, Sim), await Asked(rig.Host.Http));
        rig.Settle();
        rig.Cards.Show(new("t1", ToastKind.AtcAhead, "ATC ahead in about 5 min", "Example \"North\" · 124.000 <b>"));
        rig.Cards.Show(new("t2", ToastKind.WrongAltimeter, "Wrong altimeter setting", ""));
        var (status, body, _) = await Asked(rig.Host.Http);
        var id = rig.Cards.Asked()[0].Id;
        Assert.InRange(id, 1, 1L << 53);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("{\"v\":1,\"cards\":[{\"id\":" + id + ",\"look\":\"atcAhead\",\"title\":\"ATC ahead in about 5 min\",\"text\":\"Example \\\"North\\\" · 124.000 <b>\"},"
            + "{\"id\":" + (id + 1) + ",\"look\":\"wrongAltimeter\",\"title\":\"Wrong altimeter setting\",\"text\":\"\"}]}", body);
        // Asking twice takes nothing away.
        Assert.Equal(body, (await Asked(rig.Host.Http)).Body);
        rig.Loaded = false;
        Assert.Equal(Empty, (await Asked(rig.Host.Http)).Body);

        var (_, headers) = await Raw(rig.Host.Address, Ask, $"Origin: {Sim}\r\n");
        Assert.Equal(["Access-Control-Allow-Origin", "Cache-Control", "Content-Security-Policy", "Content-Type", "Date", "Server", "Transfer-Encoding"], headers.Keys.Order());
        Assert.Equal(("no-store", "application/json; charset=utf-8"), (headers["Cache-Control"], headers["Content-Type"]));
    }

    [Fact]
    public void Every_kind_that_can_be_a_card_has_its_word() =>
        Assert.Equal("needsYou countdown flightDone test atcMessage offNetwork wrongAltimeter away pilotMessage atcAhead atcOnline landing topOfDescent arrivalChanged standReady",
            string.Join(' ', Enum.GetValues<ToastKind>().Except([ToastKind.Update, ToastKind.Tray]).Select(k => CardDeck.Look(new("a", k, "", "")))));

    /// <summary>N2-R1 and N2-R2.</summary>
    [Theory]
    [InlineData("https://example.invalid", null)]
    [InlineData("https://example.invalid", "cross-site")]
    [InlineData("null", null)]
    [InlineData("null", "none")]
    [InlineData("*", null)]
    [InlineData("coui://html_ui/", null)]
    [InlineData("COUI://html_ui", null)]
    [InlineData("coui://html_ui.example.invalid", null)]
    [InlineData("coui://html_ui, https://example.invalid", null)]
    [InlineData("http://127.0.0.1:9317", "same-origin")]
    // A picture tag, a link, and a page asked without "cors".
    [InlineData(null, "cross-site")]
    [InlineData(null, "same-site")]
    [InlineData(null, "none")]
    [InlineData(null, null)]
    // The sim's Origin beside what only a browser sends.
    [InlineData(Sim, "cross-site")]
    [InlineData(Sim, "same-site")]
    [InlineData(Sim, "something")]
    [InlineData(Sim, "")]
    public async Task Whoever_is_not_the_sims_page_gets_no_card_and_does_not_count_as_the_app(string? origin, string? site)
    {
        await using var rig = await Rig.Start();
        rig.Cards.Show(Message());
        var (status, body, allow) = await Asked(rig.Host.Http, origin, site);
        Assert.Equal((HttpStatusCode.Forbidden, null), (status, allow));
        Assert.Equal("""{"error":{"code":"origin-refused","message":"This page is only served to this PC."}}""", body);
        Assert.False(rig.Cards.Alive);
        // The same, and the app.
        foreach (var asked in new[] { null, "same-origin", "none" }) Assert.Equal((HttpStatusCode.OK, Sim), await Asked(rig.Host.Http, site: asked) is var a ? (a.Status, a.Allow) : default);
        Assert.True(rig.Cards.Alive);
    }

    [Fact]
    public async Task Two_Origins_are_refused()
    {
        await using var rig = await Rig.Start();
        var (status, headers) = await Raw(rig.Host.Address, Ask, $"Origin: {Sim}\r\nOrigin: https://example.invalid\r\n");
        Assert.Equal(("HTTP/1.1 403 Forbidden", false, false), (status, headers.ContainsKey("Access-Control-Allow-Origin"), rig.Cards.Alive));
    }

    [Theory]
    [InlineData("/tablet/cards")]
    [InlineData("/tablet/cards?v=2")]
    [InlineData("/tablet/cards?v=")]
    [InlineData("/tablet/cards?v=1&v=2")]
    [InlineData("/tablet/cards?v=1&more=x")]
    public async Task Another_number_gets_an_empty_list_and_does_not_count_as_the_app(string path)
    {
        await using var rig = await Rig.Start();
        rig.Cards.Show(Message());
        Assert.Equal((HttpStatusCode.OK, Empty, Sim), await Asked(rig.Host.Http, path: path));
        Assert.False(rig.Cards.Alive);
    }

    /// <summary>N2-R3.</summary>
    [Fact]
    public async Task Another_device_gets_no_card()
    {
        await using var rig = await Rig.Start(Pin);
        using var phone = await Phone(rig.Host);
        await Unlock(phone);
        rig.Cards.Show(Message());
        phone.DefaultRequestHeaders.Remove("Origin");
        Assert.Equal((HttpStatusCode.NotFound, "", null), await Asked(phone));
        Assert.False(rig.Cards.Alive);
        rig.Settle();
        // The PC's listener takes only loopback, so the route itself is called as from an address elsewhere.
        await using var web = WebServer.Build(new AppOptions { Port = 0 }, rig.Parts);
        var route = ((IEndpointRouteBuilder)web).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == "/tablet/cards");
        foreach (var (from, status) in new[] { ("192.0.2.7", 403), ("::ffff:192.0.2.7", 403), ("127.0.0.1", 200) })
        {
            var context = new DefaultHttpContext { RequestServices = web.Services };
            context.Connection.RemoteIpAddress = IPAddress.Parse(from);
            context.Request.Headers.Origin = Sim;
            context.Request.QueryString = new("?v=1");
            context.Response.Body = new MemoryStream();
            await route.RequestDelegate!(context);
            var body = Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
            Assert.Equal((from, status, status == 200), (from, context.Response.StatusCode, body.Contains(Sender)));
        }
    }

    /// <summary>N2-R4.</summary>
    [Fact]
    public async Task Locked_the_answer_has_the_number_of_messages_and_no_callsign_and_no_word()
    {
        await using var rig = await Rig.Start(Pin);
        var token = await LockHostTests.Unlock(rig.Host, Pin);
        rig.Settle();
        rig.Cards.Show(Message());
        rig.Cards.Show(Message("alert-2") with { Kind = ToastKind.PilotMessage });
        // Unlocked on one screen: the full text, as Windows has it.
        var open = (await Asked(rig.Host.Http)).Body;
        Assert.Contains(Words, open);
        Assert.Contains("\"look\":\"pilotMessage\"", open);
        using (var lockNow = new HttpRequestMessage(HttpMethod.Post, "/api/lock/now"))
        {
            lockNow.Headers.Add("X-WayPoint-Token", token);
            (await rig.Host.Http.SendAsync(lockNow)).Dispose();
        }
        // Before the next snapshot has taken the card away.
        Assert.Equal(Empty, (await Asked(rig.Host.Http)).Body);
        rig.Cards.Show(new(ToastRules.LockedMessages, ToastKind.AtcMessage, "3 messages are waiting", "Unlock wayPoint to read them."));
        var body = (await Asked(rig.Host.Http)).Body;
        Assert.Contains("\"title\":\"3 messages are waiting\"", body);
        Assert.DoesNotContain(Sender, body);
        Assert.DoesNotContain("secretwords", body);
    }

    /// <summary>N2-R5.</summary>
    [Fact]
    public async Task A_failing_question_leaves_its_pattern_in_the_log_and_no_word()
    {
        await using var rig = await Rig.Start();
        rig.Settle();
        rig.Cards.Show(Message());
        Assert.Contains(Sender, (await Asked(rig.Host.Http)).Body);
        Assert.Empty(rig.Log);
        rig.Fails = () => throw new InvalidOperationException($"{Sender} {Words}");
        var (status, body, allow) = await Asked(rig.Host.Http);
        Assert.Equal((HttpStatusCode.InternalServerError, "", null), (status, body, allow));
        Assert.Matches("^Route failed: GET /tablet/cards: InvalidOperationException in [A-Za-z_]+\\.$", Assert.Single(rig.Log));
        Assert.DoesNotContain(rig.Log.Concat(rig.Host.Log), l => l.Contains(Sender) || l.Contains("secretwords") || l.Contains("v=1"));
    }

    /// <summary>N2-R6. The longest words there can be, in the characters that take the most room.</summary>
    [Theory]
    [InlineData("\u6f22")]
    [InlineData("\U0001F600")]
    [InlineData("\u0001")]
    [InlineData("\u0001\U0001F600")]
    public async Task After_a_flood_the_answer_is_three_cards_and_under_3_KB(string character)
    {
        var words = string.Concat(Enumerable.Repeat(character, 500));
        await using var rig = await Rig.Start();
        rig.Settle();
        for (var n = 0; n < 500; n++) rig.Cards.Show(new($"a{n}", ToastKind.ArrivalChanged, words, words));
        var body = (await Asked(rig.Host.Http)).Body;
        Assert.Equal(3, rig.Cards.Asked().Count);
        Assert.InRange(Encoding.UTF8.GetByteCount(body), 1000, 3000);
    }

    /// <summary>N2-R7.</summary>
    [Fact]
    public async Task Only_GET_is_answered_and_it_changes_nothing()
    {
        await using var rig = await Rig.Start();
        rig.Cards.Show(Message());
        foreach (var method in new[] { "POST", "PUT", "DELETE", "PATCH", "OPTIONS", "HEAD" })
        {
            var (status, body, allow) = await Asked(rig.Host.Http, method: method);
            Assert.True(status is HttpStatusCode.MethodNotAllowed or HttpStatusCode.Forbidden, $"{method}: {status}");
            Assert.Null(allow);
            Assert.DoesNotContain(Sender, body);
        }
        Assert.False(rig.Cards.Alive);
        rig.Settle();
        var state = SnapshotHub.Bytes(rig.Host.Hub.Latest);
        for (var n = 0; n < 5; n++) await Asked(rig.Host.Http);
        Assert.Equal(state, SnapshotHub.Bytes(rig.Host.Hub.Latest));
        Assert.Contains(Sender, (await Asked(rig.Host.Http)).Body);
    }
}
