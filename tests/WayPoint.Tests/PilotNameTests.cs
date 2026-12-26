using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Reset;
using WayPoint.Core.Setup;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

/// <summary>What wayPoint calls the pilot: kept on this PC, told to wayPoint's own window alone.</summary>
public sealed class PilotNameTests : IDisposable
{
    /// <summary>Invented, and in no other text of the program.</summary>
    private const string Marker = "MarkerCaptain";
    private const string Route = "/api/setup/name";

    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private JsonSettingsStore Store(Action<string>? log = null) => new(_folder.Path, log ?? (_ => { }));
    private string SettingsFile => Path.Combine(_folder.Path, "settings.json");

    private static async Task<(HttpStatusCode Status, string Body)> Ask(HttpClient client, HttpMethod method, string path, object? body = null, string? token = null, bool window = false)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Add("X-WayPoint-Token", token);
        if (window) request.Headers.Add("User-Agent", DesktopWindow.UserAgent);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var answer = await client.SendAsync(request);
        return (answer.StatusCode, await answer.Content.ReadAsStringAsync());
    }

    private static string Code(string body) => JsonNode.Parse(body)!["error"]!["code"]!.GetValue<string>();
    private static string Version(Host host) => host.Setup.View().Version;

    /// <summary>As wayPoint's own window saves it.</summary>
    private static Task<(HttpStatusCode Status, string Body)> Save(Host host, string name, string? token = null, string? version = null) =>
        Ask(host.Http, HttpMethod.Post, Route, new { name, version = version ?? Version(host) }, token, window: true);

    [Fact]
    public async Task The_window_saves_it_trimmed_reads_it_back_and_clears_it_and_the_log_says_only_that()
    {
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        await using var host = await Host.Start(new QuietSource(), folder: _folder, parted: p => p with { Log = log.Enqueue });
        async Task<JsonObject> Read() => JsonNode.Parse((await Ask(host.Http, HttpMethod.Get, "/api/setup", window: true)).Body)!.AsObject();
        var before = await Read();
        Assert.True(before.ContainsKey("callMe") && before["callMe"] is null);

        var (status, body) = await Save(host, $"  {Marker} ");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(Marker, JsonNode.Parse(body)!["callMe"]!.GetValue<string>());
        Assert.Equal(Marker, (await Read())["callMe"]!.GetValue<string>());

        (status, body) = await Save(host, "  ");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Null(JsonNode.Parse(body)!["callMe"]);
        Assert.Null(host.Setup.Settings.CallMe);
        Assert.Equal(["Setup: name set.", "Setup: name cleared."], log);
        Assert.All(host.Log, line => Assert.DoesNotContain(Marker, line));
    }

    /// <summary>Risk 1: a phone, the sim's tablet and a browser get neither the field nor the text, and may not set it.</summary>
    [Fact]
    public async Task No_device_is_told_the_name_or_may_set_it()
    {
        var (host, pc, phone, device) = await PhoneHostTests.Open();
        await using var _ = host;
        using var __ = phone;
        Assert.Equal(HttpStatusCode.OK, (await Save(host, Marker, pc)).Status);
        Assert.Contains(Marker, (await Ask(host.Http, HttpMethod.Get, "/api/setup", token: pc, window: true)).Body);

        // A phone that says it is the window is a phone still. The tablet in the sim and a browser ask from this PC.
        foreach (var (client, token, window) in new[] { (phone, device, false), (phone, device, true), (host.Http, pc, false) })
        {
            List<string> told = [];
            foreach (var path in new[] { "/api/setup", "/api/state", "/api/plugins?with=page", "/api/lock", "/api/report/facts?kind=problem" })
            {
                var (status, body) = await Ask(client, HttpMethod.Get, path, token: token, window: window);
                Assert.Equal(HttpStatusCode.OK, status);
                told.Add(body);
            }
            // The answer to a write is the setup too.
            var saved = await Ask(client, HttpMethod.Post, "/api/setup/charts", new { on = true, version = Version(host) }, token, window);
            Assert.Equal(HttpStatusCode.OK, saved.Status);
            Assert.NotNull(JsonNode.Parse(saved.Body)!["version"]);
            told.Add(saved.Body);
            Assert.All(told, text => Assert.False(text.Contains(Marker) || text.Contains("callMe"), text));

            var refused = await Ask(client, HttpMethod.Post, Route, new { name = "Captain", version = Version(host) }, token, window);
            Assert.Equal((HttpStatusCode.Forbidden, "pc-only"), (refused.Status, Code(refused.Body)));
            Assert.Equal(Marker, host.Setup.Settings.CallMe);
        }

        // A locked phone.
        var locked = await Ask(phone, HttpMethod.Get, "/api/setup");
        Assert.Equal(HttpStatusCode.Unauthorized, locked.Status);
        Assert.DoesNotContain(Marker, locked.Body + (await Ask(phone, HttpMethod.Get, "/api/lock")).Body);

        // Every message of the socket, of the phone's and of the PC's own.
        using var onPhone = await host.PhoneSocket(device);
        using var onPc = new ClientWebSocket();
        onPc.Options.AddSubProtocol("waypoint");
        onPc.Options.AddSubProtocol(pc);
        await onPc.ConnectAsync(new Uri($"ws://{host.Address.Authority}/ws"), CancellationToken.None);
        async Task Heard(string? name)
        {
            foreach (var socket in new[] { onPhone, onPc })
            {
                var text = (await Host.Read(socket)).GetRawText();
                Assert.False(text.Contains(Marker) || text.Contains("callMe") || (name is not null && text.Contains(name)), text);
            }
        }
        await Heard(null);
        Assert.Equal(HttpStatusCode.OK, (await Save(host, "MarkerTwo", pc)).Status);
        await Heard("MarkerTwo");
    }

    /// <summary>Risks 2 and 4: a flight on which wayPoint files, connects and reports by itself. The name is in the settings file and nowhere else.</summary>
    [Fact]
    public async Task A_whole_flight_leaves_the_name_in_no_log_report_flight_file_or_request()
    {
        var hands = new PinnedHands("handled");
        await using var run = await PinnedRun.Start(PinnedRun.Everything with
        {
            HandleTracker = true, SubmitReport = true, FileForMe = true, ConnectForMe = true, BackUp = true,
        }, hands: hands);
        await run.Setup("name", new { name = Marker });
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        List<string> states = [];
        await PinnedFlightTests.Fly(run, Tools.VamsysVatsim, Support.Example(), until: 3000, pilot: false, each: async second =>
        {
            if (second % 60 == 0) states.Add((await run.State()).ToJsonString());
        });
        Assert.Equal(Marker, (await run.Get("/api/setup"))["callMe"]!.GetValue<string>());

        var report = (await run.Get("/api/report/facts?kind=problem")).ToJsonString();
        Assert.Contains("0.0.0", report);
        Assert.Contains("Setup: name set.", run.Log);
        void Nowhere(string what, IEnumerable<string> texts)
        {
            var all = texts.ToList();
            Assert.True(all.Count > 0, what);
            Assert.All(all, text => Assert.False(text.Contains(Marker, StringComparison.OrdinalIgnoreCase), $"{what}: {text}"));
        }
        Nowhere("the state", states);
        Nowhere("the log", run.Log);
        Nowhere("the report", [report]);
        Nowhere("the flight", [JsonSerializer.Serialize(await run.Stored())]);
        Nowhere("the debrief", [(await run.Get($"/api/flights/{run.FlightId}/debrief")).ToJsonString()]);

        Nowhere("the requests", run.Outside.Sent);
        Nowhere("the filing", hands.Pages.Windows.SelectMany(In));
        Assert.True(hands.Pages.Windows.Sum(w => w.Clicks) > 0, "It filed.");
        Nowhere("the client", hands.VPilot.Sent.Select(c => $"{c}"));
        Assert.Contains(TrackerStep.Submit, hands.Pegasus.Presses);

        // Every file, by its bytes: the settings file has it, no other does, and none is called by it.
        string[] with = [.. Directory.EnumerateFiles(run.Folder, "*", SearchOption.AllDirectories).Where(Holds).Select(f => Path.GetFileName(f)!)];
        Assert.Equal(["settings.json"], with);
        Assert.Contains(Directory.EnumerateFiles(run.Folder, "*", SearchOption.AllDirectories), f => f.Contains(StoreBackupFolder));
        Nowhere("the file names", Directory.EnumerateFileSystemEntries(run.Folder, "*", SearchOption.AllDirectories));
    }

    private const string StoreBackupFolder = WayPoint.Core.Recording.StoreBackup.FolderName;

    private static IEnumerable<string> In(ScriptedWindow window) =>
        [.. window.Sent, $"{window.Request.Start} {window.Address} {window.Request.Title}", .. window.Fields.Select(f => $"{f.Key}={f.Value}")];

    private static bool Holds(string file)
    {
        // The flight file is open while the program runs.
        using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var into = new MemoryStream();
        from.CopyTo(into);
        var bytes = into.ToArray().AsSpan();
        return bytes.IndexOf(Encoding.UTF8.GetBytes(Marker)) >= 0 || bytes.IndexOf(Encoding.Unicode.GetBytes(Marker)) >= 0;
    }

    /// <summary>Risk 4, for the airline's page and the planner's.</summary>
    [Theory]
    [InlineData("vamsysOffline")]
    [InlineData("simbriefOffline")]
    public async Task A_booking_and_a_plan_are_made_without_the_name(string scenario)
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Setup("airline/window", new { on = true });
        await host.Setup("simbrief/make", new { on = true });
        Assert.Equal(HttpStatusCode.OK, (await Save(host, Marker)).Status);
        await pages.ForgetChecks(host);
        await host.Ok("/api/flights", new { scenario, from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00" });
        var until = DateTime.UtcNow.AddSeconds(20);
        while (!pages.Windows.Any(w => w.Sent.Count > 0))
        {
            Assert.True(DateTime.UtcNow < until, "No page was worked on.");
            await Task.Delay(20);
        }
        Assert.All(pages.Windows.SelectMany(In).Concat(host.Opener.Opened.Select(o => $"{o}")).Concat(host.Log), text => Assert.DoesNotContain(Marker, text));
    }

    /// <summary>Risk 3.</summary>
    [Theory]
    [InlineData("Cap<tain")]
    [InlineData("Cap>tain")]
    [InlineData("Cap&tain")]
    [InlineData("Cap\"tain")]
    [InlineData("Cap`tain")]
    [InlineData("Cap\ntain")]
    [InlineData("Cap\rtain")]
    [InlineData("Cap\ttain")]
    [InlineData("Cap\0tain")]
    [InlineData("Cap\u007Ftain")]
    [InlineData("Cap\u0085tain")]
    [InlineData("Cap\u2028tain")]
    [InlineData("Cap\u2029tain")]
    [InlineData("Cap\u202Etain")]
    [InlineData("Cap\uFEFFtain")]
    [InlineData("\u200C\u200D")]
    [InlineData("CaptainCaptainCaptain")]
    public async Task What_can_not_be_a_name_is_refused_with_words_and_nothing_is_changed(string typed)
    {
        await using var host = await Host.Start(new QuietSource());
        Assert.Equal(HttpStatusCode.OK, (await Save(host, "Captain")).Status);
        var version = Version(host);
        var (status, body) = await Save(host, typed);
        Assert.Equal((HttpStatusCode.BadRequest, "bad-name"), (status, Code(body)));
        Assert.Equal("A name has at most 20 letters, and none of < > & \" `. Nothing was changed.", JsonNode.Parse(body)!["error"]!["message"]!.GetValue<string>());
        Assert.Equal(("Captain", version), (host.Setup.Settings.CallMe, Version(host)));
        // The same in a file changed by hand: no name, and the rest stands.
        Assert.Null(PilotName.Clean(typed));
    }

    [Theory]
    [InlineData("  Captain  ", "Captain")]
    [InlineData("CaptainCaptainCaptai", "CaptainCaptainCaptai")]
    [InlineData("O'Captain-Käptn 2", "O'Captain-Käptn 2")]
    [InlineData("机长", "机长")]
    // Twenty signs, each of two chars.
    [InlineData("🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫", "🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫🛫")]
    [InlineData(" \n ", "")]
    public void What_is_kept_is_what_was_typed_without_the_space_around_it(string typed, string kept) => Assert.Equal(kept, PilotName.Parse(typed));

    [Fact]
    public void Half_a_sign_is_none() => Assert.Null(PilotName.Parse("Cap" + (char)0xD83D));

    [Theory]
    [InlineData("""{"version":"x"}""")]
    [InlineData("""{"name":null,"version":"x"}""")]
    [InlineData("""{"name":7,"version":"x"}""")]
    [InlineData("not json")]
    public async Task A_body_without_a_name_changes_nothing(string sent)
    {
        await using var host = await Host.Start(new QuietSource());
        await Save(host, "Captain");
        using var request = new HttpRequestMessage(HttpMethod.Post, Route) { Content = new StringContent(sent, Encoding.UTF8, "application/json") };
        request.Headers.Add("User-Agent", DesktopWindow.UserAgent);
        using var answer = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Equal("Captain", host.Setup.Settings.CallMe);
    }

    /// <summary>Risk 5.</summary>
    [Fact]
    public void A_file_from_before_opens_with_every_other_value_and_one_changed_by_hand_names_nobody()
    {
        const string before = """{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{"gsx":true},"keepOnTop":true,"defaults":4""";
        File.WriteAllText(SettingsFile, before + "}");
        var read = Store().Load()!;
        Assert.Null(read.CallMe);
        Assert.Equal((true, true, "justFly", true), (read.Stored, read.KeepOnTop, read.Scenarios.Single(), read.Tools["gsx"]));
        // Saved again without a name, the file says nothing of one.
        Assert.True(Store().Save(read));
        Assert.DoesNotContain("callMe", File.ReadAllText(SettingsFile));

        Assert.True(Store().Save(read with { CallMe = "Käptn" }));
        Assert.Equal("Käptn", Store().Load()!.CallMe);

        File.WriteAllText(SettingsFile, before + ""","callMe":"<b>Captain</b>"}""");
        List<string> log = [];
        read = Store(log.Add).Load()!;
        Assert.Equal((null, true, true), (read.CallMe, read.Stored, read.KeepOnTop));
        Assert.Empty(log);
    }

    /// <summary>Risk 6.</summary>
    [Fact]
    public async Task A_window_that_showed_an_older_setup_is_refused()
    {
        await using var host = await Host.Start(new QuietSource());
        var shown = Version(host);
        Assert.Equal(HttpStatusCode.OK, (await Save(host, "Captain", version: shown)).Status);
        foreach (var name in new[] { "Käptn", "" })
        {
            var (status, body) = await Save(host, name, version: shown);
            Assert.Equal((HttpStatusCode.Conflict, "setup-changed"), (status, Code(body)));
        }
        Assert.Equal("Captain", host.Setup.Settings.CallMe);
    }

    [Theory]
    [InlineData(ResetKind.Settings)]
    [InlineData(ResetKind.Everything)]
    public void A_reset_clears_it_with_the_other_settings(ResetKind kind)
    {
        Assert.True(Store().Save(Plans.Setup with { CallMe = "Captain" }));
        new FolderReset(_folder.Path).Run(kind);
        Assert.Null(Store().Load()!.CallMe);
        Assert.False(File.Exists(SettingsFile));
    }
}
