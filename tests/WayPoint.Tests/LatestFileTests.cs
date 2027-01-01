using System.Net;
using System.Text;
using WayPoint.Core.Outside;
using WayPoint.Core.Updates;

namespace WayPoint.Tests;

/// <summary>The published version, read through the one limiter from a made-up GitHub.</summary>
public sealed class LatestFileTests : IDisposable
{
    private const string Good = """{"version":"1.0.7","build":3}""";
    private const string Release = "https://github.com/crackbrain-ed/waypoint-efb/releases/download/v1.0.7/latest.json";
    private const string Stored = "https://release-assets.githubusercontent.com/example/latest.json?sig=example";

    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly List<string> _log = [];
    private readonly List<HttpRequestMessage> _asked = [];

    public void Dispose() => _folder.Dispose();

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
    }

    private LatestFile File(Func<string, HttpResponseMessage> answer, TimeProvider? clock = null)
    {
        var calls = new OutsideCalls(Path.Combine(_folder.Path, OutsideCalls.FileName), clock ?? _clock, _ => { }, OutsideLimits.Sites);
        return new(new HttpClient(new OutsideHandler(calls, clock ?? _clock, new Server(r => { _asked.Add(r); return answer(r.RequestUri!.AbsoluteUri); }))), "1.0.6", _log.Add);
    }

    private static HttpResponseMessage Body(string text) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(text)) };
    private static HttpResponseMessage To(string address) => new(HttpStatusCode.Found) { Headers = { Location = new Uri(address, UriKind.RelativeOrAbsolute) } };

    [Fact]
    public async Task GitHub_sends_the_read_on_to_the_release_and_to_its_store()
    {
        // The real clock: the gap between the steps is waited out.
        var latest = File(at => at == LatestFile.Address.AbsoluteUri ? To(new Uri(Release).AbsolutePath) : at == Release ? To(Stored) : Body(Good), TimeProvider.System);
        Assert.Equal(new ProgramBuild(new Version(1, 0, 7), 3), await latest.ReadAsync(default));
        Assert.Equal([LatestFile.Address.AbsoluteUri, Release, Stored], _asked.Select(r => r.RequestUri!.AbsoluteUri));
        // Nothing about the pilot or the PC goes along.
        Assert.All(_asked, r => Assert.Equal(("User-Agent", "wayPoint/1.0.6"), (Assert.Single(r.Headers).Key, r.Headers.UserAgent.ToString())));
    }

    [Theory]
    [InlineData("http://github.com/x")]
    [InlineData("https://github.com.example/x")]
    [InlineData("https://examplegithubusercontent.com/x")]
    [InlineData("https://github.com:8443/x")]
    [InlineData("https://someone@github.com/x")]
    [InlineData("https://example.com/latest.json")]
    [InlineData("http://127.0.0.1/latest.json")]
    [InlineData("file:///C:/x")]
    public async Task It_is_not_sent_on_to_anywhere_else(string elsewhere)
    {
        Assert.Null(await File(at => at == LatestFile.Address.AbsoluteUri ? To(elsewhere) : Body(Good)).ReadAsync(default));
        Assert.Single(_asked);
        Assert.DoesNotContain(_log, l => l.Contains("example") || l.Contains("github"));
    }

    [Fact]
    public async Task It_gives_up_when_it_is_sent_on_and_on()
    {
        var n = 0;
        Assert.Null(await File(_ => To($"https://github.com/{n++}"), new JumpClock()).ReadAsync(default));
        Assert.Equal(5, _asked.Count);
    }

    [Fact]
    public async Task No_cookie_is_kept_or_sent_back()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var asked = new List<string>();
        var server = Task.Run(async () =>
        {
            for (var i = 0; i < 2; i++)
            {
                using var socket = await listener.AcceptTcpClientAsync();
                await using var stream = socket.GetStream();
                var bytes = new byte[4096];
                asked.Add(Encoding.ASCII.GetString(bytes, 0, await stream.ReadAsync(bytes)));
                await stream.WriteAsync("HTTP/1.1 200 OK\r\nSet-Cookie: who=example; Path=/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
            }
        });
        using var http = LatestFile.Client(new OutsideCalls(null, _clock, _ => { }, OutsideLimits.Sites));
        for (var i = 0; i < 2; i++) (await http.GetAsync($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/")).Dispose();
        await server.WaitAsync(Support.Hung);
        Assert.All(asked, a => Assert.DoesNotContain("cookie", a, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Each wait is over at once.</summary>
    private sealed class JumpClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now += TimeSpan.FromSeconds(2);
    }

    [Fact]
    public async Task No_net_an_error_and_an_answer_too_long_are_no_answer()
    {
        Func<string, HttpResponseMessage>[] answers = [_ => throw new HttpRequestException("offline"), _ => new(HttpStatusCode.NotFound), _ => new(HttpStatusCode.InternalServerError),
            _ => Body(Good + new string(' ', LatestFile.MaxBytes))];
        foreach (var answer in answers)
        {
            Assert.Null(await File(answer).ReadAsync(default));
            _clock.Advance(TimeSpan.FromMinutes(2));
        }
        Assert.NotNull(await File(_ => Body(Good)).ReadAsync(default));
    }

    [Fact]
    public async Task An_answer_that_does_not_come_is_given_up()
    {
        var silent = new LatestFile(new HttpClient(new Never()), "1.0.6", _log.Add) { Timeout = TimeSpan.FromMilliseconds(50) };
        Assert.Null(await silent.ReadAsync(default));
        using var closed = new CancellationTokenSource(20);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new LatestFile(new HttpClient(new Never()), "1.0.6", _log.Add).ReadAsync(closed.Token));
    }

    private sealed class Never : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(System.Threading.Timeout.Infinite, ct);
            throw new InvalidOperationException();
        }
    }

    [Fact]
    public async Task The_limiter_lets_six_reads_an_hour_through_and_one_a_minute()
    {
        var latest = File(_ => Body(Good));
        Assert.NotNull(await latest.ReadAsync(default));
        Assert.Null(await latest.ReadAsync(default));
        for (var i = 1; i < 6; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            Assert.NotNull(await latest.ReadAsync(default));
        }
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(await latest.ReadAsync(default));
        Assert.Equal(6, _asked.Count);
    }

    [Theory]
    [InlineData(Good, "1.0.7", 3)]
    [InlineData("""{ "build": 9999, "version": "10.20.30" }""", "10.20.30", 9999)]
    [InlineData("""{"version":"1.0.6"}""", "1.0.6", 1)]
    public void The_file_is_a_version_and_a_build_which_is_1_when_left_out(string text, string version, int build) =>
        Assert.Equal(new ProgramBuild(Version.Parse(version), build), LatestFile.Parse(Encoding.UTF8.GetBytes(text)));

    [Theory]
    [InlineData("1.0.2203", "1.0.22", 3)]
    [InlineData("1.0.2210", "1.0.22", 10)]
    [InlineData("1.1.1", "1.1.1", 1)]
    [InlineData("1.1.101", "1.1.1", 1)]
    [InlineData("1.0.99999", "1.0.999", 99)]
    public void A_version_alone_from_100_on_is_a_package_number(string package, string version, int build) =>
        Assert.Equal(new ProgramBuild(Version.Parse(version), build), Package(package));

    [Fact]
    public void With_a_build_beside_it_a_version_is_what_it_says() =>
        Assert.Equal(new ProgramBuild(new(1, 0, 2203), 4), LatestFile.Parse("""{"version":"1.0.2203","build":4}"""u8.ToArray()));

    [Fact]
    public void Package_numbers_rise_with_each_build_and_each_version()
    {
        string[] packages = ["1.0.2203", "1.0.2204", "1.0.2210", "1.0.2299", "1.0.2301", "1.0.10001", "1.1.1"];
        for (var i = 1; i < packages.Length; i++) Assert.True(Package(packages[i])!.CompareTo(Package(packages[i - 1])) > 0, packages[i]);
    }

    private static ProgramBuild? Package(string number) => LatestFile.Parse(Encoding.UTF8.GetBytes($$"""{"version":"{{number}}"}"""));

    [Theory]
    [InlineData("""{"version":"1.0.2200"}""")]
    [InlineData("""{"version":"1.0.100"}""")]
    [InlineData("""{"version":"1.0.100001"}""")]
    [InlineData("")]
    [InlineData("<html></html>")]
    [InlineData("[]")]
    [InlineData("\"1.0.7\"")]
    [InlineData("{}")]
    [InlineData("""{"build":3}""")]
    [InlineData("""{"version":"1.0","build":3}""")]
    [InlineData("""{"version":"1.0.7.1","build":3}""")]
    [InlineData("""{"version":"v1.0.7","build":3}""")]
    [InlineData("""{"version":"1.0.7\n","build":3}""")]
    [InlineData("""{"version":"1.0.\u0667","build":3}""")]
    [InlineData("""{"version":"\ud800","build":3}""")]
    [InlineData("""{"version":"1.0.99999999999","build":3}""")]
    [InlineData("""{"version":107,"build":3}""")]
    [InlineData("""{"version":"1.0.7","build":0}""")]
    [InlineData("""{"version":"1.0.7","build":10000}""")]
    [InlineData("""{"version":"1.0.7","build":-1}""")]
    [InlineData("""{"version":"1.0.7","build":1.5}""")]
    [InlineData("""{"version":"1.0.7","build":"3"}""")]
    [InlineData("""{"version":"1.0.7","build":null}""")]
    [InlineData("""{"version":"1.0.7","build":3,"url":"https://example.com"}""")]
    [InlineData("""{"version":"1.0.7","version":"1.0.8"}""")]
    [InlineData("""{"Version":"1.0.7","build":3}""")]
    [InlineData("""{"version":"1.0.7","build":3} x""")]
    public void Anything_else_is_not_understood(string text) => Assert.Null(LatestFile.Parse(Encoding.UTF8.GetBytes(text)));
}
