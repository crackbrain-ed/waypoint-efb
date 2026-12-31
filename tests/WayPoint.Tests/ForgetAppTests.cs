using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>"Forget this app" (K2e, X38): what goes, what stays, and who may ask for it. Invented programs only.</summary>
public sealed class ForgetAppTests
{
    private const string Marker = "markerword";
    private const string ExamplePath = @"C:\ExampleApps\Example Tool\ExampleTool.exe";
    private static readonly string ExampleTool = AppScan.IdOf(ExamplePath);

    private static string Hash(InventedPc pc, string path = ExamplePath)
    {
        using var file = pc.Pc.Open(path);
        return file!.Sha256;
    }

    private static PilotApp Added(InventedPc pc, string id = "", string path = ExamplePath, string options = Marker, bool close = false) =>
        new(id == "" ? ExampleTool : id, "Example Tool", path, Hash(pc, path), true, AppMoment.OnStart, close, options);

    /// <summary>A data folder as a test host reads it, with these apps in the settings.</summary>
    private static TempFolder WithApps(PilotApp[] apps, IReadOnlyList<string>? order = null)
    {
        var folder = new TempFolder();
        new JsonSettingsStore(Path.Combine(folder.Path, "replay"), _ => { }).Save(SetupSettings.Empty with { Stored = true, Apps = apps, StartOrder = order });
        return folder;
    }

    private static string FileOf(TempFolder folder, string name = "settings.json") => Path.Combine(folder.Path, "replay", name);

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Post(Host host, string id, object change, string? version = null)
    {
        var sent = JsonSerializer.SerializeToNode(change)!;
        (sent["id"], sent["version"]) = (id, version ?? host.Setup.View().Version);
        return await host.Post("/api/setup/apps/app", sent);
    }

    private static async Task Forget(Host host, string id)
    {
        var (status, body) = await Post(host, id, new { forget = true });
        Assert.True(status == HttpStatusCode.OK, body.ToString());
    }

    private static List<JsonElement> Rows(JsonElement setup) =>
        setup.GetProperty("apps").GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("apps").EnumerateArray()).ToList();

    private static async Task Turn(Host host, InventedPc pc)
    {
        for (var i = 0; i < 3; i++)
        {
            pc.Clock.Advance(TimeSpan.FromSeconds(1));
            await host.PollStarting();
            await host.StartsAnswered();
        }
    }

    // Risk 1, X38; K2e.1, K2e.4, K2e.6, K2e.8, K2e.11.
    [Fact]
    public async Task Nothing_wayPoint_keeps_holds_a_forgotten_apps_options_path_or_hash()
    {
        var pc = new InventedPc();
        var hash = Hash(pc);
        using var folder = WithApps([Added(pc)], ["activeSky", ExampleTool, "msfs2024", "vpilot", "pegasus"]);
        List<string> seen = [];
        await using (var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting))
        {
            await host.Ok("/api/setup/apps/scan", new { });
            pc.Pc.Picked = ExamplePath;
            await host.Ok("/api/apps/browse", new { });
            await host.Http.GetStringAsync("/api/apps/choices?from=installed");
            await host.Ok("/api/flights", Calls.Free);
            await Turn(host, pc);
            Assert.Equal([Marker], pc.Pc.Options);
            // Left by a save that was cut off, and by a file that broke earlier.
            File.Copy(FileOf(folder), FileOf(folder, "settings.json.tmp"));
            File.WriteAllText(FileOf(folder, "settings.unreadable.json"), File.ReadAllText(FileOf(folder))[..^5]);
            var logged = host.Log.Count;

            var (status, body) = await Post(host, ExampleTool, new { forget = true });
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Empty(host.Setup.Settings.Apps!);
            Assert.Equal(["activeSky", "msfs2024", "vpilot", "pegasus"], host.Setup.Settings.StartOrder!);
            // Its row is gone, and no list remembers its file until it is looked for again.
            Assert.DoesNotContain(ExampleTool, body.ToString());
            Assert.DoesNotContain(ExampleTool, await host.Http.GetStringAsync("/api/apps/choices?from=installed"));
            Assert.Equal((HttpStatusCode.BadRequest, "unknown-app"), await Post(host, ExampleTool, new { on = true }) is var (s, b) ? (s, b.Code()) : default);
            Assert.Equal(["An app you added was forgotten."], host.Log.Skip(logged));

            var state = await host.State();
            // The flight keeps the name, and that there were options.
            var flown = state.GetProperty("flight").GetProperty("starting").GetProperty("tools").EnumerateArray().Single(t => t.GetProperty("id").GetString() == ExampleTool);
            Assert.Equal(("Example Tool", true), (flown.GetProperty("name").GetString(), flown.GetProperty("hasOptions").GetBoolean()));
            seen.AddRange([body.ToString(), (await host.Http.GetStringAsync("/api/setup")), state.ToString(), string.Join("\n", host.Log)]);
        }
        await using (var again = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting))
            seen.AddRange([await again.Http.GetStringAsync("/api/setup"), (await again.State()).ToString(), string.Join("\n", again.Log)]);
        foreach (var gone in new[] { Marker, hash, "ExampleTool.exe" }) Assert.All(seen, text => Assert.DoesNotContain(gone, text, StringComparison.OrdinalIgnoreCase));

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        Assert.False(File.Exists(FileOf(folder, "settings.json.tmp")));
        Assert.False(File.Exists(FileOf(folder, "settings.unreadable.json")));
        var files = Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetFileName(f), f => Encoding.Latin1.GetString(File.ReadAllBytes(f)));
        Assert.Contains("settings.json", files.Keys);
        Assert.All(files, f => Assert.All(new[] { Marker, hash, "ExampleTool.exe" }, gone => Assert.DoesNotContain(gone, f.Value, StringComparison.OrdinalIgnoreCase)));
        // The id is in the flight file alone.
        Assert.All(files.Where(f => !f.Key.StartsWith("waypoint.sqlite", StringComparison.Ordinal)), f => Assert.DoesNotContain(ExampleTool, f.Value));
    }

    // Risk 2.
    [Fact]
    public async Task No_other_page_no_other_device_and_no_locked_wayPoint_forgets()
    {
        var pin = Pins.NewPin();
        var pc = new InventedPc();
        using var folder = WithApps([Added(pc)]);
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting, pin: pin);

        async Task Refused(HttpClient client, HttpStatusCode status, string code, Action<HttpRequestMessage>? change = null)
        {
            var before = File.ReadAllBytes(FileOf(folder));
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/setup/apps/app")
            {
                Content = JsonContent.Create(new { id = ExampleTool, forget = true, version = host.Setup.View().Version }),
            };
            change?.Invoke(request);
            using var answer = await client.SendAsync(request);
            Assert.Equal((status, code), (answer.StatusCode, (await answer.Content.ReadFromJsonAsync<JsonElement>()).Code()));
            Assert.Equal(before, File.ReadAllBytes(FileOf(folder)));
        }
        await Refused(host.Http, HttpStatusCode.Unauthorized, "locked");
        host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, pin));
        await host.Ok("/api/settings/phone", new { on = true });
        await Refused(host.Http, HttpStatusCode.Forbidden, "origin-refused", r =>
        {
            r.Headers.Remove("Origin");
            r.Headers.Add("Origin", "https://example.invalid");
        });
        await Refused(host.Http, HttpStatusCode.Forbidden, "host-refused", r => r.Headers.Host = "example.invalid");
        using var phone = host.PhoneClient();
        await Refused(phone, HttpStatusCode.Unauthorized, "locked");
        using var unlocked = await phone.PostAsJsonAsync("/api/lock/unlock", new { pin });
        phone.DefaultRequestHeaders.Add("X-WayPoint-Token", (await unlocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        await Refused(phone, HttpStatusCode.Forbidden, "pc-only");
        await Forget(host, ExampleTool);
    }

    // Risk 3; K2e.5.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_app_itself_is_not_touched_and_neither_closed_nor_started(bool startUnderWay)
    {
        var pc = new InventedPc();
        var tools = new Tooling();
        using var elsewhere = new TempFolder();
        var program = Path.Combine(elsewhere.Path, "invented.exe");
        File.WriteAllText(program, "an invented program");
        pc.Pc.Put(program, "an invented program");
        using var folder = WithApps([Added(pc, "x-invented", program, close: true)]);
        (byte[], DateTime, DateTime, int) Now() => (File.ReadAllBytes(program), File.GetLastWriteTimeUtc(program), File.GetCreationTimeUtc(program), Directory.GetFileSystemEntries(elsewhere.Path).Length);
        var before = Now();
        var source = new PumpedSource();
        await using var host = await Host.Start(source, folder: folder, apps: pc.Parts, starting: pc.Starting, closing: tools.Parts);
        using var reached = new SemaphoreSlim(0);
        using var go = new ManualResetEventSlim(!startUnderWay);
        // The start stands between its look at the settings and the start itself.
        // Longer than a request waits: a Forget held up by the start is seen.
        pc.Pc.BeforeOpen = () => { reached.Release(); go.Wait(2 * Hung); };
        await host.Ok("/api/flights", Calls.Free);
        for (var i = 0; i < 3; i++)
        {
            pc.Clock.Advance(TimeSpan.FromSeconds(1));
            await host.PollStarting();
        }
        Assert.True(await reached.WaitAsync(TimeSpan.FromSeconds(20)));
        if (!startUnderWay) await host.StartsAnswered();
        Assert.Equal(startUnderWay ? 0 : 1, pc.Pc.Started.Count);
        await Forget(host, "x-invented");
        go.Set();
        await host.StartsAnswered();
        await Turn(host, pc);
        Assert.Equal([program], pc.Pc.Started);

        await AppsHostTests.Fly(host, source);
        await ClosingHostTests.Gone(host, tools);
        await ClosingHostTests.Countdown(host, tools);
        Assert.Empty(pc.Pc.Asked);
        Assert.True(pc.Pc.Running([program])[program]);
        var after = Now();
        Assert.Equal(before.Item1, after.Item1);
        Assert.Equal((before.Item2, before.Item3, before.Item4), (after.Item2, after.Item3, after.Item4));
    }

    // Risk 4; K2e.2.
    [Fact]
    public async Task Only_the_one_asked_for_goes_and_only_one_the_pilot_added()
    {
        var pc = new InventedPc();
        PilotApp[] apps = [.. new[] { "one", "two", "three" }.Select(n =>
        {
            pc.Pc.Put($@"C:\ExampleApps\{n}.exe", n);
            return Added(pc, $"x-{n}", $@"C:\ExampleApps\{n}.exe", $"-{n}", n == "three");
        }), Added(pc, "volanta", InventedPc.Volanta, "")];
        using var folder = WithApps(apps, ["x-three", "activeSky", "x-two", "msfs2024", "x-one", "volanta", "vpilot", "pegasus"]);
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
        await host.Ok("/api/setup/apps/scan", new { });
        var before = File.ReadAllBytes(FileOf(folder));
        foreach (var (id, status, code) in new[]
        {
            ("gsx", HttpStatusCode.Conflict, "own-rules"), ("vpilot", HttpStatusCode.Conflict, "own-rules"),
            ("volanta", HttpStatusCode.BadRequest, "unknown-app"), ("discord", HttpStatusCode.BadRequest, "unknown-app"),
            // Found on the PC, never added; no app at all; and none named.
            (ExampleTool, HttpStatusCode.BadRequest, "unknown-app"), ("x-nothing", HttpStatusCode.BadRequest, "unknown-app"), ("", HttpStatusCode.BadRequest, "unknown-app"),
        })
        {
            var (said, body) = await Post(host, id, new { forget = true });
            Assert.Equal((id, status, code), (id, said, body.Code()));
        }
        Assert.Equal(before, File.ReadAllBytes(FileOf(folder)));

        var held = host.Setup.Settings;
        await Forget(host, "x-two");
        Assert.Equal(apps.Where(a => a.Id != "x-two"), host.Setup.Settings.Apps!);
        Assert.Equal(["x-three", "activeSky", "msfs2024", "x-one", "volanta", "vpilot", "pegasus"], host.Setup.Settings.StartOrder!);
        // Everything else of the settings is as it was.
        static string Rest(SetupSettings s) => JsonSerializer.Serialize(s with { Apps = null, StartOrder = null });
        Assert.Equal(Rest(held), Rest(host.Setup.Settings));
    }

    // Risks 5 and 6; K2e.3.
    [Fact]
    public async Task It_goes_alone_and_only_from_a_page_that_shows_the_setup_of_now()
    {
        var pc = new InventedPc();
        using var folder = WithApps([Added(pc)]);
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
        var before = File.ReadAllBytes(FileOf(folder));
        foreach (var with in new object[]
        {
            new { forget = true, options = "" }, new { forget = true, on = false }, new { forget = true, on = true },
            new { forget = true, moment = "simRuns" }, new { forget = true, close = false },
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await Post(host, ExampleTool, with)).Status);
        var (status, body) = await Post(host, ExampleTool, new { forget = true }, "old");
        Assert.Equal((HttpStatusCode.Conflict, "setup-changed"), (status, body.Code()));
        Assert.Equal(before, File.ReadAllBytes(FileOf(folder)));
        // The same press a second time finds nothing to forget.
        var shown = host.Setup.View().Version;
        Assert.Equal(HttpStatusCode.OK, (await Post(host, ExampleTool, new { forget = true }, shown)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(host, ExampleTool, new { forget = true }, shown)).Status);
    }

    // Risk 7; K2e.8.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Found_or_picked_again_it_is_a_new_app(bool picked)
    {
        var pc = new InventedPc();
        using var folder = WithApps([Added(pc, close: true)]);
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
        await Forget(host, ExampleTool);
        pc.Pc.Put(ExamplePath, "updated");
        if (picked)
        {
            pc.Pc.Picked = ExamplePath;
            await host.Ok("/api/apps/browse", new { });
        }
        else await host.Ok("/api/setup/apps/scan", new { });
        // Nothing of it is on, or kept, until the pilot adds it.
        Assert.Empty(host.Setup.Settings.Apps!);
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        Assert.Empty(pc.Pc.Started);

        var (status, body) = await Post(host, ExampleTool, new { on = true });
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        var row = Rows(body).Single(a => a.GetProperty("id").GetString() == ExampleTool);
        Assert.Equal(("", false), (row.GetProperty("options").GetString(), row.GetProperty("close").GetBoolean()));
        Assert.Equal(Hash(pc), Assert.Single(host.Setup.Settings.Apps!).Sha256);
    }

    [Fact]
    public async Task The_line_about_apps_left_open_no_longer_tells_of_a_forgotten_one()
    {
        var pc = new InventedPc();
        var tools = new Tooling();
        using var folder = WithApps([Added(pc, close: true)]);
        var source = new PumpedSource();
        await using var host = await Host.Start(source, folder: folder, apps: pc.Parts, starting: pc.Starting, closing: tools.Parts);
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        pc.Pc.KeepsOpen = true;
        await AppsHostTests.Fly(host, source);
        await ClosingHostTests.Gone(host, tools);
        await ClosingHostTests.Countdown(host, tools);
        Assert.Equal("Example Tool", Assert.Single((await host.State()).GetProperty("closing").GetProperty("tools").EnumerateArray()).GetProperty("name").GetString());
        await Forget(host, ExampleTool);
        await host.PollClosing();
        Assert.False((await host.State()).TryGetProperty("closing", out var closing) && closing.ValueKind != JsonValueKind.Null, closing.ToString());
    }

    // K2e.4: the file set aside, as it can look.
    [Theory]
    [InlineData("""{ "apps": [{ "path": "C:\\ExampleApps\\Example Tool\\ExampleTool.exe", """, true)]
    // Written by hand: with single backslashes, or slashes, it is no JSON.
    [InlineData("""{ "path": "C:\ExampleApps\Example Tool\exampletool.exe" }""", true)]
    [InlineData("""{ "path": "C:/ExampleApps/Example Tool/ExampleTool.exe" """, true)]
    [InlineData("""{ "sha256": "ABCDEF0123" """, true)]
    [InlineData("""{ "options": "--key \u0022a\u002Bb\u0022" """, true)]
    [InlineData("""{ "options": "--key \"a+b\"" """, true)]
    [InlineData("""{ "path": "C:\\ExampleApps\\Other\\Other.exe", "sha256": "99", "options": "" """, false)]
    [InlineData("", false)]
    public void The_file_set_aside_goes_only_if_it_holds_something_of_the_app(string aside, bool goes)
    {
        using var folder = new TempFolder();
        var store = new JsonSettingsStore(folder.Path, _ => { });
        var path = Path.Combine(folder.Path, "settings.unreadable.json");
        File.WriteAllText(path, aside);
        Assert.True(store.SaveWithout(SetupSettings.Empty, [new(ExampleTool, "Example Tool", ExamplePath, "abcdef0123", true, AppMoment.OnStart, false, "--key \"a+b\"")]));
        Assert.Equal(!goes, File.Exists(path));
        Assert.Equal(goes ? ["settings.json"] : new[] { "settings.json", "settings.unreadable.json" }, Directory.GetFiles(folder.Path).Select(Path.GetFileName).Order());
    }

    // It may be the pilot's only copy of their settings: a chance match does not cost them it.
    [Theory]
    [InlineData("-w", """{ "note": "two-way", "options": "-window" """, false)]
    [InlineData("a", """{ "name": "Example Air" """, false)]
    [InlineData("-", """{ "id": "x-1" """, false)]
    [InlineData("-w", """{ "options": "-w" """, true)]
    [InlineData("\"a\"", """{ "options": "\"a\"" """, true)]
    [InlineData("-abcd", """{ "options": "-abcde" """, false)]
    [InlineData("-abcde", """{ "options": "--first -abcde" """, true)]
    public void Short_options_count_only_as_a_whole_quoted_value(string options, string aside, bool goes)
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "settings.unreadable.json");
        File.WriteAllText(path, aside);
        Assert.True(new JsonSettingsStore(folder.Path, _ => { }).SaveWithout(SetupSettings.Empty,
            [new(ExampleTool, "Example Tool", ExamplePath, "abcdef0123", true, AppMoment.OnStart, false, options)]));
        Assert.Equal(!goes, File.Exists(path));
    }

    [Fact]
    public void An_app_without_options_takes_no_other_file_with_it_and_an_empty_folder_is_no_trouble()
    {
        using var folder = new TempFolder();
        var store = new JsonSettingsStore(folder.Path, _ => { });
        PilotApp app = new(ExampleTool, "Example Tool", ExamplePath, "abcdef0123", true, AppMoment.OnStart, false);
        Assert.True(store.SaveWithout(SetupSettings.Empty, [app]));
        File.WriteAllText(Path.Combine(folder.Path, "settings.unreadable.json"), "{ other");
        Assert.True(store.SaveWithout(SetupSettings.Empty, [app]));
        Assert.True(File.Exists(Path.Combine(folder.Path, "settings.unreadable.json")));
    }

    [Fact]
    public async Task A_file_set_aside_that_cant_be_deleted_refuses_the_whole()
    {
        var pc = new InventedPc();
        using var folder = WithApps([Added(pc)]);
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
        File.WriteAllText(FileOf(folder, "settings.unreadable.json"), Marker);
        var before = File.ReadAllBytes(FileOf(folder));
        using (File.Open(FileOf(folder, "settings.unreadable.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var (status, body) = await Post(host, ExampleTool, new { forget = true });
            Assert.Equal((HttpStatusCode.ServiceUnavailable, "settings-unavailable"), (status, body.Code()));
        }
        Assert.Equal(before, File.ReadAllBytes(FileOf(folder)));
        Assert.Equal(ExampleTool, Assert.Single(host.Setup.Settings.Apps!).Id);
        Assert.DoesNotContain(host.Log, l => l.Contains(Marker) || l.Contains("forgotten"));
        await Forget(host, ExampleTool);
        Assert.False(File.Exists(FileOf(folder, "settings.unreadable.json")));
    }
}
