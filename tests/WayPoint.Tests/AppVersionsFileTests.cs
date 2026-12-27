using System.Net;
using System.Net.Sockets;
using System.Text;
using WayPoint.Core.Apps;
using WayPoint.Core.Outside;
using WayPoint.Core.Updates;

namespace WayPoint.Tests;

/// <summary>The list of the apps' newest versions, read through the one limiter from a made-up GitHub and kept on disk.</summary>
public sealed class AppVersionsFileTests : IDisposable
{
    /// <summary>As the reader writes it, of the test clock's day. No wayPoint knows the second app.</summary>
    private const string Good = """
        {
          "made": "2026-01-10",
          "apps": {
            "vpilot": { "version": "3.12.1", "seen": [ { "version": "3.12.0", "day": "2025-12-02" }, { "version": "3.12.1", "day": "2026-01-05" } ] },
            "example-app": { "version": "9720", "seen": [ { "version": "9720", "day": "2026-01-10" } ] }
          }
        }

        """;

    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly List<string> _log = [];
    private readonly List<HttpRequestMessage> _asked = [];
    private readonly OutsideCalls _calls;
    private Func<string, HttpResponseMessage> _answer = _ => Body(Good);

    public AppVersionsFileTests() => _calls = new(Path.Combine(_folder.Path, OutsideCalls.FileName), _clock, _log.Add, OutsideLimits.Sites);
    public void Dispose() => _folder.Dispose();

    private string Kept => Path.Combine(_folder.Path, AppVersionsFile.FileName);

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
    }

    private HttpClient Http() => new(new OutsideHandler(_calls, _clock, new Server(r => { _asked.Add(r); return _answer(r.RequestUri!.AbsoluteUri); })));
    private AppVersionsFile Source() => new(Http(), "1.0.16", _log.Add);
    private AppVersions Versions(Func<bool>? flight = null, Func<bool>? on = null, TimeProvider? clock = null) =>
        new(Source(), Kept, flight ?? (() => false), on ?? (() => true), clock ?? _clock, _log.Add);

    private static HttpResponseMessage Body(string text) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(text)) };
    private static AppVersionList? Parse(string text) => AppVersionsFile.Parse(Encoding.UTF8.GetBytes(text));
    private int Turns(string site) => _calls.Today().GetValueOrDefault(site);

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    private static string List(string app, string made = "2026-01-10") => $$"""{"made":"{{made}}","apps":{"vpilot":""" + app + "}}";
    private static string App(string version = "1.2", string? seen = null) => $$"""{"version":"{{version}}","seen":[{{seen ?? $$"""{"version":"{{version}}","day":"2026-01-05"}"""}}]}""";
    private static string Seen(int count, string day = "2026-01-05") => string.Join(',', Enumerable.Range(1, count).Select(i => $$"""{"version":"1.{{i}}","day":"{{day}}"}"""));

    [Fact]
    public void The_list_is_the_day_and_each_app_with_what_was_seen()
    {
        var list = Parse(Good)!;
        Assert.Equal(new DateOnly(2026, 1, 10), list.Made);
        Assert.Equal(["vpilot", "example-app"], list.Apps.Keys);
        Assert.Equal("3.12.1", list.Apps["vpilot"].Version);
        Assert.Equal([new("3.12.0", new(2025, 12, 2)), new("3.12.1", new(2026, 1, 5))], list.Apps["vpilot"].Seen);
        // The edges of what may stand there.
        Assert.Equal(10, Parse(List(App("1.10", Seen(10))))!.Apps["vpilot"].Seen.Count);
        Assert.NotNull(Parse(List(App("123456789.123456789.1234"))));
    }

    /// <summary>The list lacks most of the table and holds an app there is no way for: the one is compared, nobody asks for the other.</summary>
    [Fact]
    public void Only_an_app_of_the_table_is_compared_and_an_app_that_is_not_listed_says_nothing()
    {
        var (list, today) = (Parse(Good), new DateOnly(2026, 1, 10));
        var ways = WayPoint.App.Services.AppVersionWays;
        Assert.Null(ways.Find("example-app"));
        Assert.Equal(new VersionVerdict(VersionAnswer.Newer, "3.12.1"), VersionCompare.Judge(ways.Find("vpilot"), "3.12.0", list, today));
        Assert.All(ways.All.Where(w => w.Id != "vpilot"), w => Assert.Equal(VersionVerdict.CantTell, VersionCompare.Judge(w, "1.0.0", list, today)));
        // Kept, and says nothing, once it is older than 14 days.
        Assert.Equal(VersionAnswer.Newer, VersionCompare.Judge(ways.Find("vpilot"), "3.12.0", list, today.AddDays(14)).Answer);
        Assert.Equal(VersionVerdict.CantTell, VersionCompare.Judge(ways.Find("vpilot"), "3.12.0", list, today.AddDays(15)));
    }

    // K1-R1: a hostile or broken list does more than change a number.

    public static TheoryData<string, string> Misfits => new()
    {
        { "nothing", "" }, { "a page", "<html><script>x()</script></html>" }, { "null", "null" }, { "a list", "[]" }, { "no fields", "{}" },
        { "broken off", Good[..^12] }, { "text after it", Good + "x" }, { "a remark", "/* */" + Good },
        { "no made", """{"apps":{}}""" }, { "no apps", """{"made":"2026-01-10"}""" }, { "apps without an app", """{"made":"2026-01-10","apps":{}}""" },
        { "apps null", """{"made":"2026-01-10","apps":null}""" }, { "apps a list", """{"made":"2026-01-10","apps":[]}""" },
        { "a field more", """{"made":"2026-01-10","url":"https://example.com","apps":{"vpilot":""" + App() + "}}" },
        { "made twice", """{"made":"2026-01-10","made":"2026-01-10","apps":{"vpilot":""" + App() + "}}" },
        { "made twice, one of them escaped", """{"made":"2026-01-10","m\u0061de":"2026-01-10","apps":{"vpilot":""" + App() + "}}" },
        { "an app twice", """{"made":"2026-01-10","apps":{"vpilot":""" + App() + ""","vpilot":""" + App() + "}}" },
        { "made null", """{"made":null,"apps":{"vpilot":""" + App() + "}}" }, { "made a number", """{"made":20260110,"apps":{"vpilot":""" + App() + "}}" },
        { "made with a time", List(App(), "2026-01-10T10:00:00Z") }, { "no such day", List(App(), "2026-02-30") }, { "a day with a space", List(App(), " 2026-01-10") },
        { "an app null", List("null") }, { "an app a text", List("\"1.2\"") }, { "an app without seen", List("""{"version":"1.2"}""") },
        { "an app without version", List($$"""{"seen":[{{Seen(1)}}]}""") },
        { "an app with an address", List("""{"version":"1.1","url":"https://example.com/setup.exe","seen":[""" + Seen(1) + "]}") },
        { "an app with a name", List("""{"version":"1.1","seen":[""" + Seen(1) + """],"name":"Example App"}""") },
        { "version twice", List("""{"version":"1.1","version":"1.1","seen":[""" + Seen(1) + "]}") },
        { "version null", List("""{"version":null,"seen":[""" + Seen(1) + "]}") }, { "version a number", List("""{"version":1.1,"seen":[""" + Seen(1) + "]}") },
        { "a version of letters", List(App("1.2b")) }, { "a script as version", List(App("<script>x()</script>")) }, { "an address as version", List(App("https://example.com")) },
        { "a version of 25", List(App("1234567890.1234567890.123")) }, { "a long text", List(App(new string('1', 5000))) }, { "an empty version", List(App("")) },
        { "dots alone", List(App("...")) }, { "a line end", List(App("1.2\\n")) }, { "other digits", List(App("1.\\u0667")) }, { "half a letter", List(App("\\ud800")) },
        { "seen null", List("""{"version":"1.1","seen":null}""") }, { "seen an object", List("""{"version":"1.1","seen":{}}""") },
        { "seen empty", List(App("1.1", "")) }, { "seen of 11", List(App("1.11", Seen(11))) }, { "the last is not the version", List(App("1.3", Seen(2))) },
        { "an entry null", List(App("1.1", "null," + Seen(1))) }, { "an entry a text", List(App("1.1", "\"1.1\"")) },
        { "an entry without its day", List(App("1.1", """{"version":"1.1"}""")) }, { "an entry's day null", List(App("1.1", """{"version":"1.1","day":null}""")) },
        { "an entry with more", List(App("1.1", """{"version":"1.1","day":"2026-01-05","note":"x"}""")) },
        { "an entry's version null", List(App("1.1", """{"version":null,"day":"2026-01-05"},""" + Seen(1))) },
        { "a day twice", List(App("1.1", """{"version":"1.1","day":"2026-01-05","day":"2026-01-05"}""")) },
        { "a day after made", List(App("1.1", Seen(1, "2026-01-11"))) }, { "days that fall", List(App("1.1", """{"version":"1.0","day":"2026-01-06"},""" + Seen(1))) },
        { "an address as id", $$"""{"made":"2026-01-10","apps":{"https://example.com/x":""" + App() + "}}" }, { "no id", $$"""{"made":"2026-01-10","apps":{"":""" + App() + "}}" },
        { "a slip in an app that is not known", """{"made":"2026-01-10","apps":{"vpilot":""" + App() + ""","example-app":{"version":"1"}}}""" },
        { "deep", string.Concat(Enumerable.Repeat("{\"made\":", 2000)) }, { "too large", Good + new string(' ', AppVersionsFile.MaxBytes) }, { "1 MiB", new string('1', 1024 * 1024) },
    };

    [Theory]
    [MemberData(nameof(Misfits))]
    public async Task Anything_else_refuses_the_whole_list_and_the_one_before_stays(string what, string text)
    {
        Assert.True(Parse(text) is null, what);
        await using var versions = Versions();
        await versions.LookAsync(default);
        var before = versions.List;
        Assert.NotNull(before);
        _answer = _ => Body(text);
        _clock.Advance(AppVersions.Every);
        await versions.LookAsync(default);
        Assert.Equal(2, _asked.Count);
        Assert.Same(before, versions.List);
        Assert.Equal(Good, File.ReadAllText(Kept));
        // Nothing of the answer is told.
        Assert.Equal(["App versions: the list was not understood."], _log);
    }

    /// <summary>A body without a length and without an end. It breaks off by itself far behind the limit, so that a slip fails and does not hang.</summary>
    private sealed class Endless : Stream
    {
        public long Given;
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            if (Given > 20 * AppVersionsFile.MaxBytes) return 0;
            var now = Math.Min(buffer.Length, 1000);
            buffer[..now].Fill((byte)' ');
            Given += now;
            return now;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => new(Read(buffer.Span));
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => Task.FromResult(Read(buffer, offset, count));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Of_a_body_without_an_end_one_byte_more_than_a_list_may_have_is_read()
    {
        var body = new Endless();
        _answer = _ => new(HttpStatusCode.OK) { Content = new StreamContent(body) };
        var read = await Source().ReadAsync(default);
        Assert.Equal((AppVersionsFile.MaxBytes + 1, AppVersionsFile.MaxBytes + 1), (read!.Value.Length, (int)body.Given));
        Assert.Null(AppVersionsFile.Parse(read.Value));
    }

    // K1-R2: the read is led elsewhere.

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.PartialContent)]
    public async Task Any_answer_but_200_is_not_read_and_nothing_is_followed(HttpStatusCode status)
    {
        _answer = _ =>
        {
            var answer = Body(Good);
            answer.StatusCode = status;
            answer.Headers.Location = new("https://raw.githubusercontent.com/example/other.json");
            return answer;
        };
        Assert.Null(await Source().ReadAsync(default));
        Assert.Equal(AppVersionsFile.Address, Assert.Single(_asked).RequestUri);
        Assert.Equal([$"App versions: the list could not be read ({(int)status})."], _log);
    }

    [Fact]
    public void An_address_that_differs_in_one_character_is_not_the_list_s()
    {
        var address = AppVersionsFile.Address.AbsoluteUri;
        Assert.Equal(OutsideSite.AppVersions, OutsideLimits.Of(AppVersionsFile.Address));
        for (var i = 0; i < address.Length; i++)
            if (Uri.TryCreate(address[..i] + (address[i] == 'x' ? 'y' : 'x') + address[(i + 1)..], UriKind.Absolute, out var other))
                Assert.Contains(OutsideLimits.Of(other), new[] { null, OutsideSite.WayPointFile });
        foreach (var other in new[] { address + "?x=1", address + "/", address.ToUpperInvariant(), address.Replace("https", "http"), address.Replace(".com/", ".com:8443/") })
            Assert.NotEqual(OutsideSite.AppVersions, OutsideLimits.Of(new Uri(other)));
    }

    // K1-R3: the turns of the list and of wayPoint's own update.

    [Fact]
    public async Task The_list_and_wayPoint_s_own_update_never_use_up_each_other_s_turns()
    {
        var source = Source();
        for (var i = 0; i < 8; i++)
        {
            Assert.NotNull(await source.ReadAsync(default));
            _clock.Advance(TimeSpan.FromHours(1));
        }
        Assert.Null(await source.ReadAsync(default));
        Assert.Equal((8, 8, 0, 0), (_asked.Count, Turns(OutsideSite.AppVersions), Turns(OutsideSite.WayPoint), Turns(OutsideSite.WayPointFile)));

        _clock.Advance(TimeSpan.FromDays(1));
        _answer = at => at == LatestFile.Address.AbsoluteUri
            ? new(HttpStatusCode.Found) { Headers = { Location = new("https://release-assets.githubusercontent.com/example/latest.json") } } : Body("""{"version":"1.0.17"}""");
        Assert.NotNull(await new LatestFile(Http(), "1.0.16", _log.Add).ReadAsync(default));
        Assert.Equal((0, 1, 1), (Turns(OutsideSite.AppVersions), Turns(OutsideSite.WayPoint), Turns(OutsideSite.WayPointFile)));
    }

    // K1-R4: something about the PC goes out.

    [Fact]
    public async Task The_request_says_which_wayPoint_asks_and_nothing_more_whatever_was_read_before()
    {
        await using var versions = Versions();
        await versions.LookAsync(default);
        _answer = _ => Body(List(App()));
        _clock.Advance(AppVersions.Every);
        await versions.LookAsync(default);
        // Another PC, with a list of other apps on disk.
        await using var other = Versions();
        _clock.Advance(AppVersions.Every);
        await other.LookAsync(default);
        Assert.Equal(3, _asked.Count);
        Assert.All(_asked, r =>
        {
            Assert.Equal((HttpMethod.Get, AppVersionsFile.Address.AbsoluteUri, "", null), (r.Method, r.RequestUri!.AbsoluteUri, r.RequestUri.Query, r.Content));
            Assert.Equal(("User-Agent", "wayPoint/1.0.16"), (Assert.Single(r.Headers).Key, r.Headers.UserAgent.ToString()));
        });
    }

    /// <summary>The client itself, against this PC: it is sent on and given a cookie, and does neither.</summary>
    [Fact]
    public async Task Its_client_follows_nothing_and_keeps_no_cookie()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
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
                await stream.WriteAsync("HTTP/1.1 302 Found\r\nLocation: /elsewhere\r\nSet-Cookie: who=example; Path=/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
            }
        });
        using var http = AppVersionsFile.Client(_calls);
        for (var i = 0; i < 2; i++)
        {
            using var answer = await http.GetAsync($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/list");
            Assert.Equal(HttpStatusCode.Found, answer.StatusCode);
        }
        await server.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.All(asked, a => Assert.StartsWith("GET /list ", a));
        Assert.All(asked, a => Assert.DoesNotContain("cookie", a, StringComparison.OrdinalIgnoreCase));
    }

    // K1-R5: a look during a flight, or with the switch off.

    [Fact]
    public async Task The_look_comes_60_s_after_the_start_then_every_6_h_and_waits_for_the_flight_and_the_switch()
    {
        var (flight, on, at) = (true, true, 0);
        await using var versions = Versions(() => flight, () => on);
        // One step of the loop, and the next wait has begun.
        async Task After(TimeSpan time)
        {
            await Until(() => _clock.Delays.Count == at + 1);
            Assert.Equal(TimeSpan.FromMinutes(1), _clock.Delays[at++]);
            _clock.Advance(time);
            await Until(() => _clock.Delays.Count == at + 1);
        }
        versions.Start();
        await After(AppVersions.First);
        Assert.Equal((0, 0), (_asked.Count, Turns(OutsideSite.AppVersions)));
        flight = false;
        await After(AppVersions.Again);
        Assert.Equal(1, _asked.Count);
        await After(AppVersions.Every - TimeSpan.FromMinutes(1));
        Assert.Equal(1, _asked.Count);
        await After(AppVersions.Again);
        Assert.Equal(2, _asked.Count);
        // Off: nothing is asked, however long, and the list stays. On again: a minute later.
        on = false;
        await After(AppVersions.Every);
        Assert.Equal((2, 2), (_asked.Count, Turns(OutsideSite.AppVersions)));
        Assert.NotNull(versions.List);
        on = true;
        await After(AppVersions.Again);
        Assert.Equal(3, _asked.Count);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task On_the_fake_sim_nothing_is_read_not_even_from_disk()
    {
        File.WriteAllText(Kept, Good);
        await using var versions = new AppVersions(null, Kept, () => false, () => true, _clock, _log.Add);
        versions.Start();
        await versions.LookAsync(default);
        Assert.Null(versions.List);
        Assert.Equal((0, 0), (_clock.TimersCreated, _log.Count));
    }

    // K1-R6: a damaged file on disk stops the start.

    [Fact]
    public async Task The_last_list_is_known_at_the_next_start()
    {
        await using (var first = Versions()) await first.LookAsync(default);
        Assert.Equal([AppVersionsFile.FileName, OutsideCalls.FileName], Directory.GetFiles(_folder.Path).Select(Path.GetFileName).Order());
        await using var next = Versions();
        next.Start();
        await Until(() => next.List is not null);
        Assert.Equal("3.12.1", next.List!.Apps["vpilot"].Version);
        Assert.Single(_asked);
        Assert.Empty(_log);
    }

    [Theory]
    [InlineData("missing", null)]
    [InlineData("empty", "App versions: the kept list was not understood.")]
    [InlineData("broken", "App versions: the kept list was not understood.")]
    [InlineData("huge", "App versions: the kept list was not understood.")]
    [InlineData("a folder", "App versions: the kept list could not be read (UnauthorizedAccessException).")]
    [InlineData("held", "App versions: the kept list could not be read (IOException).")]
    public async Task A_file_that_can_not_be_used_is_no_list_and_the_start_goes_on(string how, string? told)
    {
        if (how == "a folder") Directory.CreateDirectory(Kept);
        else if (how != "missing") File.WriteAllText(Kept, how switch { "empty" => "", "broken" => Good[..60], "huge" => Good + new string(' ', 5_000_000), _ => Good });
        using (var held = how == "held" ? new FileStream(Kept, FileMode.Open, FileAccess.Read, FileShare.None) : null)
        {
            await using var versions = Versions();
            versions.Start();
            // The first wait begins when the kept list was looked at.
            await Until(() => _clock.Delays.Count == 1);
            Assert.Null(versions.List);
            Assert.Equal(told is null ? [] : [told], _log);
            // The next look brings one, whether or not it can be kept.
            await versions.LookAsync(default);
            Assert.NotNull(versions.List);
        }
        if (how is not ("a folder" or "held")) Assert.Equal(Good, File.ReadAllText(Kept));
        else Assert.StartsWith("App versions: the list was not kept (", _log[^1]);
    }

    /// <summary>The log is held here, and the read of a broken file with it: neither making it nor its start waits for that.</summary>
    [Fact]
    public async Task The_start_does_not_wait_for_the_kept_list()
    {
        File.WriteAllText(Kept, "broken");
        using var held = new ManualResetEventSlim();
        var told = new System.Collections.Concurrent.ConcurrentQueue<string>();
        await using var versions = new AppVersions(Source(), Kept, () => false, () => true, _clock, l => { held.Wait(TimeSpan.FromSeconds(5)); told.Enqueue(l); });
        versions.Start();
        Assert.Empty(told);
        held.Set();
        await Until(() => told.Count == 1);
    }

    // K1-R7: a wrong PC clock.

    private sealed class ZoneClock(DateTimeOffset now, double hours) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("example", TimeSpan.FromHours(hours), "example", "example");
    }

    /// <summary>The list is of 10 January. An hour before and after midnight in UTC, where the local day is another one in one of the zones.</summary>
    [Theory]
    [InlineData(-2, false)]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(2, true)]
    [InlineData(400, true)]
    public async Task A_list_is_refused_only_when_it_is_of_more_than_a_day_ahead_in_UTC(int daysOff, bool taken)
    {
        foreach (var zone in new double[] { -11, 0, 13 })
            foreach (var hour in new[] { 0.5, 23.5 })
            {
                var clock = new ZoneClock(new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero).AddDays(daysOff).AddHours(hour), zone);
                File.Delete(Kept);
                _log.Clear();
                await using (var versions = Versions(clock: clock))
                {
                    await versions.LookAsync(default);
                    Assert.Equal(taken, versions.List is not null);
                    Assert.Equal(taken, File.Exists(Kept));
                    Assert.Equal(taken ? [] : ["App versions: the list was made on a later day than today and is not used."], _log);
                }
                // The kept one is held to the same.
                File.WriteAllText(Kept, Good);
                await using var next = Versions(clock: clock);
                next.Start();
                await Until(() => taken ? next.List is not null : _log.Count == 2);
                Assert.Equal(taken, next.List is not null);
                _clock.Advance(TimeSpan.FromHours(4));
            }
    }

    // What a look that fails leaves in the log.

    /// <summary>Until the list first exists its address answers 404: one line at each look, and nothing the pilot sees.</summary>
    [Fact]
    public async Task A_look_that_fails_says_one_line_and_waits_6_h()
    {
        await using var versions = Versions();
        async Task<string> Look(Func<string, HttpResponseMessage> answer)
        {
            _answer = answer;
            _log.Clear();
            var asked = _asked.Count;
            for (var i = 0; i < 360; i++)
            {
                await versions.LookAsync(default);
                _clock.Advance(AppVersions.Again);
            }
            Assert.True(_asked.Count <= asked + 1);
            Assert.Null(versions.List);
            Assert.False(File.Exists(Kept));
            return Assert.Single(_log);
        }
        Assert.Equal("App versions: the list could not be read (404).", await Look(_ => new(HttpStatusCode.NotFound)));
        Assert.Equal("App versions: the list could not be read (500).", await Look(_ => new(HttpStatusCode.InternalServerError)));
        Assert.Equal("App versions: the list could not be read (HttpRequestException).", await Look(_ => throw new HttpRequestException("example.com is not there")));
        Assert.Equal("App versions: the look failed (InvalidOperationException).", await Look(_ => throw new InvalidOperationException("example")));
        // The gate's own line, when GitHub asks to wait and while it holds the next one back.
        Assert.StartsWith("AppVersions: answered 429, held until", await Look(_ => new(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new(TimeSpan.FromHours(7)) } }));
        Assert.StartsWith("AppVersions: not asked, the next turn is at", await Look(_ => Body(Good)));
        Assert.Equal(5, _asked.Count);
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
    public async Task An_answer_that_does_not_come_is_given_up_and_closing_wayPoint_does_not_wait_for_it()
    {
        Assert.Null(await new AppVersionsFile(new HttpClient(new Never()), "1.0.16", _log.Add) { Timeout = TimeSpan.FromMilliseconds(50) }.ReadAsync(default));
        Assert.Equal("App versions: the list could not be read (TaskCanceledException).", Assert.Single(_log));
        var versions = new AppVersions(new AppVersionsFile(new HttpClient(new Never()), "1.0.16", _log.Add), Kept, () => false, () => true, _clock, _log.Add);
        versions.Start();
        await Until(() => _clock.Delays.Count == 1);
        _clock.Advance(AppVersions.First);
        await versions.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(_log);
    }
}
