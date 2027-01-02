using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Lock;
using WayPoint.Core.Recording;
using WayPoint.Core.Updates;

namespace WayPoint.Tests;

/// <summary>Who may show wayPoint in a frame: every answer says it, on both listeners.</summary>
public sealed class FramingHeaderTests
{
    private const string Itself = "frame-ancestors 'self'";
    /// <summary>The tablet's: the sim's pages too, and nothing loaded but from this PC's wayPoint.</summary>
    internal static string TabletPolicy(Uri at) => "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; "
        + $"connect-src 'self' ws://127.0.0.1:{at.Port}; base-uri 'none'; form-action 'none'; frame-ancestors 'self' coui:";
    private const string TheSim = "coui://html_ui";
    internal static readonly string Pin = Pins.NewPin();
    internal static string Page => Path.Combine(AppContext.BaseDirectory, "page");

    /// <summary>An updater that finds nothing and installs nothing.</summary>
    private sealed class NoUpdates : IUpdateSource, ILatestSource
    {
        public bool Installed => false;
        public Task<string?> FindAsync(CancellationToken ct) => Task.FromResult<string?>(null);
        public Task DownloadAsync(Action<bool> moved, CancellationToken ct) => Task.CompletedTask;
        public void Apply() { }
        public Task<ProgramBuild?> ReadAsync(CancellationToken ct) => Task.FromResult<ProgramBuild?>(null);
    }

    private sealed class NoPlace : IResetCopyPlace
    {
        public Task<string?> PickAsync() => Task.FromResult<string?>(null);
    }

    /// <summary>A host with every part the program has, so it has every route.</summary>
    internal static Task<Host> Whole(string? pin = null)
    {
        var pc = new InventedPc();
        var updater = new Updater(new NoUpdates(), new NoUpdates(), new(new Version(1, 0, 0), 1), () => false, TimeProvider.System, _ => { });
        var reset = new ResetService(new FolderReset(Path.Combine(Path.GetTempPath(), $"wp-nothing-to-reset-{Guid.NewGuid():N}")), new NoPlace(), () => null, () => { }, _ => { });
        return Host.Start(new QuietSource(), Page, pin: pin, apps: pc.Parts, starting: pc.Starting, quick: true,
            backup: folder => new StoreBackup(folder.Db, TimeProvider.System),
            parted: p => p with { Reset = reset, Updates = (updater, () => { }) });
    }

    internal static async Task<HttpClient> Phone(Host host, string? pin = null)
    {
        using var on = new HttpRequestMessage(HttpMethod.Post, "/api/settings/phone") { Content = JsonContent.Create(new { on = true }) };
        on.Headers.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, pin ?? Pin));
        using var answer = await host.Http.SendAsync(on);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        return host.PhoneClient();
    }

    internal static async Task Unlock(HttpClient phone)
    {
        using var answer = await phone.PostAsJsonAsync("/api/lock/unlock", new { pin = Pin });
        var token = (await answer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        phone.DefaultRequestHeaders.Add("X-WayPoint-Token", token);
        // The socket's address reads the cookie, not the header.
        phone.DefaultRequestHeaders.Add("Cookie", $"wp_device={token}");
    }

    internal static string[] Values(HttpResponseMessage answer, string name) => answer.Headers.TryGetValues(name, out var values) ? values.ToArray() : [];
    private static bool Strict(HttpResponseMessage answer) =>
        Values(answer, "Content-Security-Policy") is [Itself] && Values(answer, "X-Frame-Options") is ["SAMEORIGIN"];
    internal static bool ForTheTablet(HttpResponseMessage answer) =>
        Values(answer, "Content-Security-Policy") is [var policy] && policy == TabletPolicy(answer.RequestMessage!.RequestUri!) && Values(answer, "X-Frame-Options") is [];

    /// <summary>Each route with its method, the one that locks last: it ends the session the others need.</summary>
    internal static List<(string Method, string Path)> Routes(Host host) =>
        host.Routes().SelectMany(r => r.Methods.DefaultIfEmpty("GET").Select(m => (m, Regex.Replace(r.Pattern, @"\{[^}]+\}", "x"))))
            .OrderBy(r => r.Item2 == "/api/lock/now").ToList();

    /// <summary>The lock's own state, the unlocking, and the small app's two questions.</summary>
    private const int Open = 4;

    /// <summary>Calls every route. Gives those without the two headers, or the tablet's one on the PC, and how many the lock refused.</summary>
    private static async Task<(List<string> Without, int Locked)> CallAll(HttpClient client, List<(string Method, string Path)> routes, bool pc = false)
    {
        var without = new List<string>();
        var locked = 0;
        foreach (var (method, path) in routes)
        {
            using var request = new HttpRequestMessage(new(method), path);
            if (method == "POST") request.Content = JsonContent.Create(new { });
            using var answer = await client.SendAsync(request);
            if (answer.StatusCode == HttpStatusCode.Unauthorized) locked++;
            if (!(pc && path is "/tablet/here" or "/tablet/cards" ? ForTheTablet(answer) : Strict(answer))) without.Add($"{method} {path} {(int)answer.StatusCode}");
        }
        return (without, locked);
    }

    [Fact]
    public async Task The_host_of_these_tests_has_every_route_of_the_program()
    {
        await using var host = await Whole();
        var written = Directory.GetFiles(Path.Combine(BuildOutputTests.Root(), "src", "WayPoint.App"), "*.cs")
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"\bapp\.Map(?:Get|Post)?\(\s*""([^""]+)""").Select(m => m.Groups[1].Value)).Distinct().ToList();
        Assert.True(written.Count > 80);
        Assert.Equal([], written.Except(host.Routes().Select(r => r.Pattern)));
    }

    [Fact]
    public async Task Every_route_on_the_PC_says_who_may_frame_it_open_and_locked()
    {
        await using (var open = await Whole())
        {
            var (without, locked) = await CallAll(open.Http, Routes(open), pc: true);
            Assert.Equal([], without);
            Assert.Equal(0, locked);
        }
        await using var shut = await Whole(Pin);
        var routes = Routes(shut);
        var (missing, refused) = await CallAll(shut.Http, routes, pc: true);
        Assert.Equal([], missing);
        Assert.Equal(routes.Count - Open, refused);
    }

    [Fact]
    public async Task Every_route_on_the_phones_listener_says_who_may_frame_it_locked_and_open()
    {
        await using var host = await Whole(Pin);
        using var phone = await Phone(host);
        var routes = Routes(host);
        var (without, locked) = await CallAll(phone, routes);
        Assert.Equal([], without);
        Assert.Equal(routes.Count - Open, locked);
        await Unlock(phone);
        (without, locked) = await CallAll(phone, routes);
        Assert.Equal([], without);
        Assert.Equal(0, locked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Every_kind_of_answer_says_who_may_frame_it(bool onPhone)
    {
        await using var host = await Whole(Pin);
        using var phone = await Phone(host);
        var client = onPhone ? phone : host.Http;
        async Task<HttpResponseMessage> Is(HttpStatusCode status, HttpMethod method, string path, Action<HttpRequestMessage>? change = null)
        {
            using var request = new HttpRequestMessage(method, path);
            change?.Invoke(request);
            var answer = await client.SendAsync(request);
            Assert.True(status == answer.StatusCode && Strict(answer), $"{method} {path}: {answer}");
            return answer;
        }

        using var start = await Is(HttpStatusCode.OK, HttpMethod.Get, "/");
        var script = Regex.Match(await start.Content.ReadAsStringAsync(), "src=\"(/assets/[^\"]+)\"").Groups[1].Value;
        using var file = await Is(HttpStatusCode.OK, HttpMethod.Get, script);
        (await Is(HttpStatusCode.OK, HttpMethod.Head, script)).Dispose();
        (await Is(HttpStatusCode.NotModified, HttpMethod.Get, script, r => r.Headers.IfNoneMatch.Add(file.Headers.ETag!))).Dispose();
        (await Is(HttpStatusCode.PartialContent, HttpMethod.Get, script, r => r.Headers.Range = new(0, 9))).Dispose();
        (await Is(HttpStatusCode.Forbidden, HttpMethod.Get, "/", r => r.Headers.Host = "example.invalid")).Dispose();
        (await Is(HttpStatusCode.Forbidden, HttpMethod.Post, "/api/lock/unlock", r =>
        {
            r.Headers.Remove("Origin");
            r.Headers.Add("Origin", "https://example.invalid");
        })).Dispose();
        (await Is(HttpStatusCode.Unauthorized, HttpMethod.Get, "/api/state")).Dispose();

        if (onPhone) await Unlock(phone);
        else
        {
            var token = await LockHostTests.Unlock(host, Pin);
            host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", token);
            host.Http.DefaultRequestHeaders.Add("Sec-WebSocket-Protocol", $"waypoint, {token}");
        }
        (await Is(onPhone ? HttpStatusCode.Forbidden : HttpStatusCode.OK, HttpMethod.Get, "/api/reset")).Dispose();
        (await Is(HttpStatusCode.NotFound, HttpMethod.Get, "/nothing-here")).Dispose();
        (await Is(HttpStatusCode.MethodNotAllowed, HttpMethod.Get, "/api/plan/check")).Dispose();
        (await Is(HttpStatusCode.BadRequest, HttpMethod.Post, "/api/history/bring-in", r => r.Content = new StringContent("{", Encoding.UTF8, "application/json"))).Dispose();
        (await Is(HttpStatusCode.BadRequest, HttpMethod.Get, "/ws")).Dispose();
        (await Is(HttpStatusCode.OK, HttpMethod.Get, "/api/state")).Dispose();
    }

    /// <summary>One call as it goes over the line: HttpClient would tidy the address first.</summary>
    internal static async Task<(string Status, Dictionary<string, string> Headers)> Raw(Uri at, string target, string more = "", string method = "GET")
    {
        using var client = new TcpClient();
        await client.ConnectAsync(at.Host, at.Port);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"{method} {target} HTTP/1.1\r\nHost: {at.Authority}\r\n{more}\r\n"));
        using var late = new CancellationTokenSource(Support.Hung);
        var text = new StringBuilder();
        var one = new byte[1];
        while (!text.ToString().EndsWith("\r\n\r\n") && await stream.ReadAsync(one, late.Token) == 1) text.Append((char)one[0]);
        var lines = text.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        // A header sent twice throws here.
        return (lines[0], lines.Skip(1).Select(l => l.Split(": ", 2)).ToDictionary(l => l[0], l => l.ElementAtOrDefault(1) ?? "", StringComparer.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_route_that_throws_answers_as_before_and_says_who_may_frame_it(bool onPhone)
    {
        // The report's log can't be read: nothing catches that.
        await using var host = await Host.Start(new QuietSource(), pin: Pin,
            parted: p => p with { Report = p.Report! with { Log = () => throw new InvalidOperationException("example") } });
        using var phone = await Phone(host);
        if (onPhone) await Unlock(phone);
        var at = onPhone ? phone.BaseAddress! : host.Address;
        var token = $"X-WayPoint-Token: {(onPhone ? phone.DefaultRequestHeaders.GetValues("X-WayPoint-Token").Single() : await LockHostTests.Unlock(host, Pin))}\r\n";

        void Same(string status, string[] headers, (string Status, Dictionary<string, string> Headers) answer)
        {
            Assert.Equal($"HTTP/1.1 {status}", answer.Status);
            Assert.Equal(headers, answer.Headers.Keys.Except(["Content-Security-Policy", "X-Frame-Options"], StringComparer.OrdinalIgnoreCase).Order());
            Assert.Equal("0", answer.Headers["Content-Length"]);
            Assert.Equal((Itself, "SAMEORIGIN"), (answer.Headers.GetValueOrDefault("Content-Security-Policy"), answer.Headers.GetValueOrDefault("X-Frame-Options")));
        }
        Same("500 Internal Server Error", ["Content-Length", "Date", "Server"], await Raw(at, "/api/report/facts?kind=problem", token));
        // A body over the server's limit: the server's own status, and it closes the connection.
        Same("413 Payload Too Large", ["Connection", "Content-Length", "Date", "Server"], await Raw(at, "/api/setup/tools",
            $"{token}Origin: http://{at.Authority}\r\nContent-Type: application/json\r\nContent-Length: 40000000\r\n", "POST"));
    }

    [Theory]
    [InlineData("/tablet", true)]
    [InlineData("/tablet/", true)]
    [InlineData("/tablet/?v=1", true)]
    [InlineData("/tablet/index.html", true)]
    [InlineData("/tablet/assets/no-such_file-1.js", true)]
    [InlineData("/", false)]
    [InlineData("/tabletx", false)]
    [InlineData("/tablet-package/", false)]
    [InlineData("/tablet.", false)]
    [InlineData("/tablet;x/", false)]
    [InlineData("/Tablet/", false)]
    [InlineData("/TABLET/index.html", false)]
    [InlineData("/x/tablet/", false)]
    [InlineData("/api/state?at=/tablet/", false)]
    [InlineData("/tablet/..", false)]
    [InlineData("/tablet/../index.html", false)]
    [InlineData("/tablet/../tablet/", false)]
    [InlineData("/x/../tablet/", false)]
    [InlineData("/tablet/./", false)]
    [InlineData("/tablet/%2e%2e/index.html", false)]
    [InlineData("/tablet/..%2findex.html", false)]
    [InlineData("/tablet/..%5cindex.html", false)]
    [InlineData(@"/tablet/..\index.html", false)]
    [InlineData(@"/tablet\", false)]
    [InlineData("/tablet%2f", false)]
    [InlineData("/%74ablet/", false)]
    [InlineData("//tablet/", false)]
    [InlineData("/tablet//", false)]
    public async Task Only_the_tablets_own_address_may_be_framed_by_the_sim_and_only_on_the_PC(string target, bool tablet)
    {
        await using var host = await Host.Start(new QuietSource(), Page, pin: Pin);
        using var phone = await Phone(host);
        var (status, headers) = await Raw(host.Address, target);
        Assert.DoesNotContain(" 500 ", status);
        Assert.Equal((tablet ? TabletPolicy(host.Address) : Itself, tablet ? null : "SAMEORIGIN"),
            (headers.GetValueOrDefault("Content-Security-Policy"), headers.GetValueOrDefault("X-Frame-Options")));
        (_, headers) = await Raw(phone.BaseAddress!, target);
        Assert.Equal((Itself, "SAMEORIGIN"), (headers.GetValueOrDefault("Content-Security-Policy"), headers.GetValueOrDefault("X-Frame-Options")));
    }

    [Fact]
    public async Task The_sims_pages_may_not_call_the_program_or_read_its_answers()
    {
        await using var host = await Whole(Pin);
        using var phone = await Phone(host);
        await Unlock(phone);
        host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, Pin));
        phone.DefaultRequestHeaders.Remove("Origin");
        // Nothing but a POST changes anything.
        Assert.All(host.Routes(), r => Assert.All(r.Methods, m => Assert.Contains(m, new[] { "GET", "POST" })));
        var changing = Routes(host).Where(r => r.Method == "POST").ToList();
        Assert.True(changing.Count > 60);
        foreach (var client in new[] { host.Http, phone })
        {
            foreach (var (_, path) in changing)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { }) };
                request.Headers.Add("Origin", TheSim);
                using var answer = await client.SendAsync(request);
                Assert.Equal((path, HttpStatusCode.Forbidden, "origin-refused"),
                    (path, answer.StatusCode, (await answer.Content.ReadFromJsonAsync<JsonElement>()).Code()));
                Assert.DoesNotContain(answer.Headers, h => h.Key.StartsWith("Access-Control", StringComparison.OrdinalIgnoreCase));
            }
            foreach (var path in new[] { "/api/state", "/tablet/" })
                foreach (var method in new[] { HttpMethod.Get, HttpMethod.Options })
                {
                    using var read = new HttpRequestMessage(method, path);
                    read.Headers.Add("Origin", TheSim);
                    using var told = await client.SendAsync(read);
                    Assert.DoesNotContain(told.Headers, h => h.Key.StartsWith("Access-Control", StringComparison.OrdinalIgnoreCase));
                }
        }
        await Assert.ThrowsAsync<WebSocketException>(() => host.Socket(TheSim));
        await Assert.ThrowsAsync<WebSocketException>(() => host.PhoneSocket(origin: TheSim));
    }
}
