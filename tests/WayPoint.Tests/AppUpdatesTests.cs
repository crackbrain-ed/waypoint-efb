using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Report;
using WayPoint.Core.Sim;
using WayPoint.Core.Updates;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What is told of newer versions of the pilot's apps, over the real routes, with an invented PC and an invented list.</summary>
public sealed class AppUpdatesTests
{
    private const string Vpilot = "vpilot", Toolkit = "simtoolkitpro", Traffic = "fsltl", Volanta = "volanta";
    private const string WithClient = "simbriefVatsim", Alone = "justFly";

    /// <summary>A list the test writes, as the file on the project's branch would be.</summary>
    private sealed class Written(TimeProvider time) : IAppVersionsSource
    {
        public Dictionary<string, (string Version, int DaysAgo)[]> Apps { get; } = [];
        public int Reads { get; private set; }
        /// <summary>How long ago the list was made.</summary>
        public int Age { get; set; }
        public DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

        public Task<ReadOnlyMemory<byte>?> ReadAsync(CancellationToken ct)
        {
            Reads++;
            return Task.FromResult<ReadOnlyMemory<byte>?>(JsonSerializer.SerializeToUtf8Bytes(new
            {
                made = $"{Today.AddDays(-Age):yyyy-MM-dd}",
                apps = Apps.ToDictionary(a => a.Key, a => new { version = a.Value[^1].Version, seen = a.Value.Select(s => new { version = s.Version, day = $"{Today.AddDays(-s.DaysAgo):yyyy-MM-dd}" }) }),
            }));
        }
    }

    private sealed class World : IAsyncDisposable
    {
        public InventedPc Pc { get; } = new();
        public ManualClock Clock { get; } = new();
        public Written Source { get; }
        public required Host Host { get; init; }
        public AppVersions List { get; private set; } = null!;
        public InstalledVersions Installed { get; private set; } = null!;
        public AppUpdatesService Service { get; private set; } = null!;
        public int TablesAsked;
        public string Told => Path.Combine(Host.DataFolder, VersionAnswers.FileName);

        public World() => Source = new(Clock);

        /// <param name="folder">Of an earlier run: its answers and its kept list are there.</param>
        /// <param name="bare">Nothing is read yet.</param>
        public static async Task<World> Start(TempFolder? folder = null, string? pin = null, bool bare = false, InventedPc? on = null)
        {
            var pc = on ?? new InventedPc();
            var world = new World { Host = await Host.Start(new QuietSource(), folder: folder, apps: pc.Parts, starting: pc.Starting, pin: pin) };
            var detector = new FixedProgramDetector();
            foreach (var (name, version) in new[] { ("SimToolkitPro", "1.1.0"), ("FSLTL Traffic Injector", "1.3.0") })
            {
                var path = $@"C:\ExampleApps\{name}\app.exe";
                pc.Pc.Put(path, name);
                pc.Pc.Listed.Add(new(name, path, ""));
                pc.Pc.Versions[path] = version;
            }
            pc.Pc.Versions[InventedPc.Volanta] = "1.2.3";
            pc.Pc.Versions[ExampleTool] = "4.5.6";
            foreach (var (tool, version) in new[] { (Vpilot, "3.12.1+0a1b2c"), ("any2gsx", "0.5.6"), ("activeSky", "2.0.19-12"), ("gsx", "5.0.0.7414") })
                pc.Pc.Versions[detector.Of(tool)] = version;
            world.Source.Apps[Vpilot] = [("3.12.2", 10)];
            world.Source.Apps[Toolkit] = [("1.2.0", 10)];
            world.Source.Apps[Traffic] = [("1.4.0", 10)];
            world.Source.Apps["any2gsx"] = [("0.5.6", 10)];
            world.Source.Apps["activeSky"] = [("9720", 10)];
            var (host, clock) = (world.Host, world.Clock);
            bool Flight() => host.Latest.Flight is not null;
            AppVersionWays Ways()
            {
                Interlocked.Increment(ref world.TablesAsked);
                return WayPoint.App.Services.AppVersionWays;
            }
            world.List = AppUpdatesService.ListOf(world.Source, host.Setup, host.Hub, host.DataFolder, clock, host.Log.Enqueue);
            world.Installed = new(pc.Pc, host.Apps!, Ways, Flight, clock, host.Log.Enqueue);
            world.Service = new(host.Apps!, host.Setup, host.Hub, world.List, world.Installed, Ways, host.DataFolder, clock, host.Log.Enqueue);
            if (bare) return world;
            await world.List.LookAsync(default);
            world.Installed.Start();
            clock.Advance(AppVersions.First);
            await Until(() => world.Installed.All.Count > 0);
            await Until(() => host.Latest.AppUpdates is not null);
            return world;
        }

        /// <summary>Another look for the list, which is due by then.</summary>
        public async Task Look()
        {
            Clock.Advance(AppVersions.Every);
            await List.LookAsync(default);
        }

        public async Task<JsonElement> Setup() => await Host.Http.GetFromJsonAsync<JsonElement>("/api/setup");
        public async Task<JsonElement> Row(string id) => RowOf(await Setup(), id);
        public async Task<(string? Version, string? Verdict, string? Newest)> Said(string id)
        {
            var row = await Row(id);
            return (Text(row, "version"), Text(row, "verdict"), Text(row, "newest"));
        }

        /// <summary>The switch in Settings.</summary>
        public async Task<JsonElement> Tell(bool on) => (await Host.Setup("app-versions", new { on })).GetProperty("appVersions");

        public async Task SwitchOn(string id) => await Host.Setup("apps/app", new { id, on = true });

        /// <summary>The names the line on Fly has for this flow, by what the snapshot says.</summary>
        public async Task<string[]> Line(string scenario) =>
            (await Host.State()).TryGetProperty("appUpdates", out var told) ? LineOf(told, scenario) : [];

        public async ValueTask DisposeAsync()
        {
            await List.DisposeAsync();
            await Installed.DisposeAsync();
            await Service.DisposeAsync();
            await Host.DisposeAsync();
        }
    }

    private sealed class FixedProgramDetector
    {
        private readonly WayPoint.Core.Setup.FixedProgramDetector _inner = new(Support.Programs);
        public string Of(string tool) => _inner.Executable(tool) ?? $@"C:\ExampleTools\{tool}.exe";
    }

    private const string ExampleTool = @"C:\ExampleApps\Example Tool\ExampleTool.exe";

    private static string? Text(JsonElement of, string field) => of.TryGetProperty(field, out var value) ? value.ToString() : null;

    private static JsonElement RowOf(JsonElement setup, string id) => setup.GetProperty("apps").GetProperty("groups").EnumerateArray()
        .SelectMany(g => g.GetProperty("apps").EnumerateArray()).Single(a => a.GetProperty("id").GetString() == id);

    private static string[] LineOf(JsonElement told, string scenario)
    {
        var newer = told.GetProperty("apps").EnumerateArray().Where(a => !a.GetProperty("told").GetBoolean()).Select(a => a.GetProperty("id").GetString()).ToHashSet();
        return [.. told.GetProperty("flows").GetProperty(scenario).EnumerateArray().Select(i => i.GetString()!).Where(newer.Contains)];
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 1000 && !done(); i++) await Task.Delay(5);
        Assert.True(done());
    }

    [Fact]
    public async Task Each_row_says_what_was_judged_and_no_more()
    {
        await using var world = await World.Start();
        Assert.Equal(("3.12.1", "newer", "3.12.2"), await world.Said(Vpilot));
        Assert.Equal(("0.5.6", "same", null), await world.Said("any2gsx"));
        // One that does not fit its pattern, and one of no table: only the second is not listed.
        Assert.Equal(("2.0.19-12", "cantTell", null), await world.Said("activeSky"));
        Assert.Equal(("1.2.3", "cantTell", null), await world.Said(Volanta));
        // Its program carries another number than the app itself.
        Assert.Equal((null, null, null), await world.Said("gsx"));
        var setup = await world.Setup();
        Assert.Equal(["True", null, "True", null], new[] { Vpilot, Volanta, "activeSky", "gsx" }.Select(id => Text(RowOf(setup, id), "listed")));
        Assert.Equal([null, "showsIt"], new[] { Vpilot, "any2gsx" }.Select(id => Text(RowOf(setup, id), "saysItself")));
        Assert.Equal("https://vpilot.rosscarlson.dev/Download", Text(RowOf(setup, Vpilot), "page"));
        Assert.Null(Text(RowOf(setup, Volanta), "page"));

        var told = (await world.Host.State()).GetProperty("appUpdates").GetProperty("apps").EnumerateArray().Single(a => a.GetProperty("id").GetString() == Vpilot);
        Assert.Equal(("vPilot", "3.12.1", "3.12.2", false), (Text(told, "name"), Text(told, "installed"), Text(told, "newest"), told.GetProperty("told").GetBoolean()));
    }

    [Fact]
    public async Task An_app_added_by_hand_is_shown_and_never_compared()
    {
        await using var world = await World.Start();
        var id = (await world.Host.Http.GetFromJsonAsync<JsonElement>("/api/apps/choices?from=installed")).GetProperty("apps").EnumerateArray()
            .Single(a => a.GetProperty("name").GetString() == "Example Tool").GetProperty("id").GetString()!;
        world.Source.Apps[id] = [("9.0.0", 10)];
        await world.SwitchOn(id);
        await world.Look();
        await Until(() => world.Installed.All.ContainsKey(id));
        Assert.Equal(("4.5.6", "cantTell", null), await world.Said(id));
        Assert.DoesNotContain(id, world.Host.Latest.AppUpdates!.Apps.Select(a => a.Id));
        Assert.Contains(id, world.Host.Latest.AppUpdates.Flows[Alone]);
    }

    /// <summary>The row, and the line on Fly, name the two numbers that were compared.</summary>
    [Fact]
    public async Task An_app_of_which_one_part_counts_shows_that_part_beside_the_listed_one()
    {
        await using var world = await World.Start();
        ((FixedApps)world.Host.Apps.Parts.Versions).Versions[new FixedProgramDetector().Of("activeSky")] = "1.0.9700.1";
        ((FixedApps)world.Host.Apps.Parts.Versions).Put(new FixedProgramDetector().Of("activeSky"), "another file");
        world.Clock.Advance(AppVersions.Again);
        await Until(() => world.Host.Latest.AppUpdates!.Apps.Any(a => a.Id == "activeSky"));
        Assert.Equal(("9700", "newer", "9720"), await world.Said("activeSky"));
        var told = world.Host.Latest.AppUpdates!.Apps.Single(a => a.Id == "activeSky");
        Assert.Equal(("9700", "9720"), (told.Installed, told.Newest));
    }

    /// <summary>Risk P2-R4: "can't tell" is said only of an app that could be compared and whose own version is the reason.</summary>
    [Fact]
    public async Task Only_an_app_that_could_be_compared_is_marked_as_unread()
    {
        await using var world = await World.Start();
        async Task<string?> Unread(string id) => Text(await world.Row(id), "unread");
        Assert.Equal(new string?[] { "True", null, null, null, null }, new[] { await Unread("activeSky"), await Unread("any2gsx"), await Unread(Vpilot), await Unread(Volanta), await Unread("gsx") });
        // The pilot is ahead of the list: its version is read, and nothing is said.
        world.Source.Apps[Vpilot] = [("3.11.0", 10)];
        await world.Look();
        Assert.Equal(("3.12.1", "cantTell", null), await world.Said(Vpilot));
        Assert.Null(await Unread(Vpilot));
        // Nothing is said with the switch off.
        await world.Tell(false);
        Assert.Null(await Unread("activeSky"));
    }

    /// <summary>Nothing is said of what was not read, the table is not made, and the kept list comes later than the first snapshot.</summary>
    [Fact]
    public async Task Before_the_first_look_nothing_is_said_and_no_table_is_made()
    {
        using var folder = new TempFolder();
        await using (await World.Start(folder)) { }
        await using var world = await World.Start(folder, bare: true);
        await world.Host.Ok("/api/setup/apps/scan", new { });
        world.List.Start();
        await Until(() => world.List.List is not null);
        Assert.Equal((null, null, null), await world.Said(Vpilot));
        Assert.Null(Text(await world.Row(Vpilot), "listed"));
        Assert.Null(world.Host.Latest.AppUpdates);
        Assert.Equal(0, world.TablesAsked);

        world.Installed.Start();
        world.Clock.Advance(AppVersions.First);
        await Until(() => world.Host.Latest.AppUpdates is not null);
        Assert.Equal("newer", (await world.Said(Vpilot)).Verdict);
    }

    [Fact]
    public async Task The_kept_list_a_new_list_and_a_new_reading_each_change_the_line()
    {
        using var folder = new TempFolder();
        await using (await World.Start(folder)) { }
        await using var world = await World.Start(folder, bare: true);
        // The readings first: the kept list alone brings the line then.
        world.Installed.Start();
        world.Clock.Advance(AppVersions.First);
        await Until(() => world.Installed.All.Count > 0);
        Assert.Null(world.Host.Latest.AppUpdates);
        world.List.Start();
        await Until(() => world.Host.Latest.AppUpdates is not null);

        world.Source.Apps[Vpilot] = [("3.12.2", 10), ("3.13.0", 0)];
        await world.Look();
        Assert.Equal("3.13.0", world.Host.Latest.AppUpdates!.Apps.Single(a => a.Id == Vpilot).Newest);

        // The pilot put it in: the notice goes by itself.
        ((FixedApps)world.Host.Apps.Parts.Versions).Versions[new FixedProgramDetector().Of(Vpilot)] = "3.13.0";
        ((FixedApps)world.Host.Apps.Parts.Versions).Put(new FixedProgramDetector().Of(Vpilot), "another file");
        world.Clock.Advance(AppVersions.Again);
        await Until(() => world.Host.Latest.AppUpdates!.Apps.All(a => a.Id != Vpilot));
        Assert.Equal("same", (await world.Said(Vpilot)).Verdict);
    }

    [Fact]
    public async Task A_day_that_begins_ends_the_wait_and_the_list_grows_old_without_a_restart()
    {
        await using var world = await World.Start();
        world.Source.Apps.Clear();
        world.Source.Apps[Vpilot] = [("3.12.2", 0)];
        await world.Look();
        Assert.Null(world.Host.Latest.AppUpdates);
        world.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(Vpilot, Assert.Single(world.Host.Latest.AppUpdates!.Apps).Id);
        world.Clock.Advance(TimeSpan.FromDays(AppVersions.OldAfterDays - 1));
        Assert.NotNull(world.Host.Latest.AppUpdates);
        world.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Null(world.Host.Latest.AppUpdates);
    }

    [Fact]
    public async Task What_changes_nothing_sends_nothing()
    {
        await using var world = await World.Start();
        var before = world.Host.Latest.AppUpdates;
        await world.Look();
        world.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Same(before, world.Host.Latest.AppUpdates);
    }

    [Fact]
    public async Task A_flow_has_what_it_starts_and_what_comes_with_the_sim()
    {
        await using var world = await World.Start();
        await world.Host.SetUp();
        await world.Host.Setup("tools", new { ticked = new[] { "msfs2024", "gsx", "any2gsx", "activeSky", "vpilot" } });
        await world.SwitchOn(Toolkit);
        await world.SwitchOn(Traffic);
        await world.Host.Setup("apps/app", new { id = Traffic, moment = "withWayPoint" });
        await world.SwitchOn(Volanta);
        await world.Host.Setup("apps/app", new { id = Volanta, on = false });
        await world.Host.Setup("starting/tool", new { id = "activeSky", start = false });
        var flows = world.Host.Latest.AppUpdates!.Flows;
        Assert.Equal(Support.Programs.Scenarios.Ids.Order(), flows.Keys.Order());
        // The order is the flow's: with wayPoint, before MSFS, MSFS and what comes with it, after it. Found and off is not of it.
        Assert.Equal([Traffic, Toolkit, "msfs2024", "gsx", "any2gsx", Vpilot], flows[WithClient]);
        Assert.Equal([Traffic, Toolkit, "msfs2024"], flows[Alone]);
        Assert.Equal([Traffic, Toolkit, Vpilot], await world.Line(WithClient));
        // Off, it still has its word on its row.
        await world.Host.Setup("apps/app", new { id = Toolkit, on = false });
        Assert.Equal([Traffic], await world.Line(Alone));
        Assert.Equal("newer", (await world.Said(Toolkit)).Verdict);
    }

    /// <summary>The uninstall list still names it, so it has a version and a newer one.</summary>
    [Fact]
    public async Task An_app_whose_program_is_gone_is_of_no_flow_until_it_is_back()
    {
        const string id = "fsuipc7", path = @"C:\ExampleApps\FSUIPC7\FSUIPC7.exe";
        var pc = new InventedPc();
        pc.Pc.Put(path, "FSUIPC7");
        pc.Pc.Listed.Add(new("FSUIPC7", path, ""));
        pc.Pc.Records.Add(new("FSUIPC7 v7.5.10", null, null, "v7.5.10"));
        await using var world = await World.Start(on: pc);
        world.Source.Apps[id] = [("7.5.11", 10)];
        await world.SwitchOn(id);
        await world.Look();
        Assert.Equal([id], await world.Line(Alone));

        pc.Pc.Remove(path);
        world.Clock.Advance(AppVersions.Again);
        await Until(() => world.Installed.Gone.Contains(id));
        await Until(() => !world.Host.Latest.AppUpdates!.Flows[Alone].Contains(id));
        Assert.Empty(await world.Line(Alone));
        Assert.Equal("7.5.10", (await world.Said(id)).Version);

        pc.Pc.Put(path, "FSUIPC7");
        world.Clock.Advance(AppVersions.Again);
        await Until(() => world.Host.Latest.AppUpdates!.Flows[Alone].Contains(id));
    }

    // K4-R1: a phone learns a path or a page, or anybody gets a way to open an address.

    [Fact]
    public async Task A_phone_gets_no_page_and_no_path_and_may_not_leave_a_version_out()
    {
        var pin = Pins.NewPin();
        await using var world = await World.Start(pin: pin);
        var host = world.Host;
        async Task<(HttpStatusCode Status, string Body)> Ask(HttpClient at, string token, string path, object? body = null)
        {
            using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, path) { Content = body is null ? null : JsonContent.Create(body) };
            request.Headers.Add("X-WayPoint-Token", token);
            using var answer = await at.SendAsync(request);
            return (answer.StatusCode, await answer.Content.ReadAsStringAsync());
        }
        var here = await LockHostTests.Unlock(host, pin);
        Assert.Equal(HttpStatusCode.OK, (await Ask(host.Http, here, "/api/settings/phone", new { on = true })).Status);
        using var phone = host.PhoneClient();
        var unlocked = await phone.PostAsJsonAsync("/api/lock/unlock", new { pin });
        var device = (await unlocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;

        Assert.NotNull(Text(RowOf(JsonDocument.Parse((await Ask(host.Http, here, "/api/setup")).Body).RootElement, Vpilot), "page"));
        var (_, setup) = await Ask(phone, device, "/api/setup");
        var row = RowOf(JsonDocument.Parse(setup).RootElement, Vpilot);
        Assert.Equal(("newer", "3.12.2", null), (Text(row, "verdict"), Text(row, "newest"), Text(row, "page")));
        var (_, state) = await Ask(phone, device, "/api/state");
        Assert.Contains("appUpdates", state);
        foreach (var said in new[] { setup, state })
        {
            Assert.DoesNotContain("\"page\"", said);
            foreach (var place in new[] { "ExampleTools", "ExampleApps", ".exe", "rosscarlson", "fsuipc.com" }) Assert.DoesNotContain(place, said);
        }

        var (refused, why) = await Ask(phone, device, "/api/apps/updates/skip", new { id = Vpilot });
        Assert.Equal(HttpStatusCode.Forbidden, refused);
        Assert.Contains("Changes to your apps are made on the PC.", why);
        Assert.Contains(world.Host.Latest.AppUpdates!.Apps, a => a.Id == Vpilot);
        // "Not now" is a phone's too.
        Assert.Equal(HttpStatusCode.OK, (await Ask(phone, device, "/api/apps/updates/later", new { scenario = WithClient })).Status);
    }

    [Fact]
    public async Task The_routes_take_a_known_flow_or_a_found_app_and_no_address()
    {
        await using var world = await World.Start();
        foreach (var id in new[] { "nothing", "https://example.org/app", InventedPc.Volanta, "3.12.2", "" })
        {
            var (status, body) = await world.Host.Post("/api/apps/updates/skip", new { id });
            Assert.Equal((HttpStatusCode.BadRequest, "unknown-app"), (status, body.Code()));
            (status, body) = await world.Host.Post("/api/apps/updates/later", new { scenario = id });
            Assert.Equal((HttpStatusCode.BadRequest, "unknown-scenario"), (status, body.Code()));
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await world.Host.Post("/api/apps/updates/skip", new { })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await world.Host.Post("/api/apps/updates/later", new { })).Status);
        // What is sent beside them changes nothing: a version and an address are never taken.
        await world.Host.Ok("/api/apps/updates/skip", new { id = Vpilot, version = "9.9.9", page = "https://example.org/app" });
        Assert.DoesNotContain("example.org", await File.ReadAllTextAsync(world.Told));
        Assert.DoesNotContain("9.9.9", await File.ReadAllTextAsync(world.Told));
        Assert.Empty(world.Host.Opener.Opened);
    }

    // K4-R2: something is said during a flight or with the switch off.

    [Fact]
    public async Task Nothing_is_said_during_a_flight_and_after_it_all_of_it_again()
    {
        await using var world = await World.Start();
        var id = (await world.Host.Ok("/api/flights", Calls.Free)).GetProperty("flight").GetProperty("id").GetString()!;
        await Silent(world);
        // Also what changes meanwhile says nothing.
        world.Source.Apps[Vpilot] = [("3.12.2", 10), ("3.13.0", 4)];
        await world.Host.Setup("window", new { on = true });
        await world.Host.Command((s, now) => true);
        await Silent(world);
        await world.Host.Ok($"/api/flights/{id}/cancel");
        await Until(() => world.Host.Latest.Flight is null);
        Assert.Equal("newer", (await world.Said(Vpilot)).Verdict);
        Assert.NotNull(world.Host.Latest.AppUpdates);
    }

    [Fact]
    public async Task With_the_switch_off_the_installed_version_stands_alone()
    {
        await using var world = await World.Start();
        Assert.False((await world.Tell(false)).GetProperty("on").GetBoolean());
        // The save itself does it: nothing is waited for.
        Assert.Null(world.Host.Latest.AppUpdates);
        await Silent(world);
        Assert.True((await world.Tell(true)).GetProperty("on").GetBoolean());
        Assert.NotNull(world.Host.Latest.AppUpdates);
        Assert.Equal("newer", (await world.Said(Vpilot)).Verdict);
    }

    // K5-R1: off does not stop the call.

    [Fact]
    public async Task With_the_switch_off_nothing_is_fetched_and_on_again_the_next_look_does()
    {
        await using var world = await World.Start();
        Assert.Equal(1, world.Source.Reads);
        await world.Tell(false);
        for (var i = 0; i < 3; i++) await world.Look();
        Assert.Equal(1, world.Source.Reads);
        // A new version of the list is none of what is told either.
        await Silent(world);
        await world.Tell(true);
        await world.List.LookAsync(default);
        Assert.Equal(2, world.Source.Reads);
    }

    /// <summary>The pilot may have it off: nothing goes out on a guess.</summary>
    [Fact]
    public async Task While_the_settings_can_t_be_read_nothing_is_fetched()
    {
        using var folder = new TempFolder();
        // It is there, and Windows gives it to nobody.
        Directory.CreateDirectory(Path.Combine(folder.Path, "settings.json"));
        var setup = new SetupService(new WayPoint.Core.Setup.JsonSettingsStore(folder.Path, _ => { }), null!, new WayPoint.Core.Setup.FixedProgramDetector(Support.Programs));
        var source = new Written(new ManualClock());
        await using var list = AppUpdatesService.ListOf(source, setup, new SnapshotHub(), folder.Path, new ManualClock(), _ => { });
        await list.LookAsync(default);
        Assert.Equal((false, false, 0), (setup.Loaded, setup.TellsVersions, source.Reads));
    }

    [Fact]
    public async Task Settings_tell_the_day_of_the_list_and_when_it_is_too_old()
    {
        await using var world = await World.Start(bare: true);
        async Task<(bool On, string? Made, string? TooOld)> Now()
        {
            var now = (await world.Setup()).GetProperty("appVersions");
            return (now.GetProperty("on").GetBoolean(), Text(now, "made"), Text(now, "tooOld"));
        }
        Assert.Equal((true, null, null), await Now());
        world.Source.Age = AppVersions.OldAfterDays;
        world.Source.Apps.Clear();
        world.Source.Apps[Vpilot] = [("3.12.2", 20)];
        await world.List.LookAsync(default);
        var made = $"{world.Source.Today.AddDays(-AppVersions.OldAfterDays):yyyy-MM-dd}";
        Assert.Equal((true, made, null), await Now());
        world.Clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal((true, made, "True"), await Now());
        // The list stays while the switch is off.
        await world.Tell(false);
        Assert.Equal((false, made, "True"), await Now());
    }

    private static async Task Silent(World world)
    {
        Assert.False((await world.Host.State()).TryGetProperty("appUpdates", out _));
        var rows = (await world.Setup()).GetProperty("apps").GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("apps").EnumerateArray()).ToList();
        Assert.True(rows.Count > 5);
        Assert.All(rows, r => Assert.Equal((null, null), (Text(r, "verdict"), Text(r, "newest"))));
        Assert.Equal("3.12.1", Text(rows.Single(r => Text(r, "id") == Vpilot), "version"));
    }

    // K4-R3: the start chain waits for a version.

    [Fact]
    public async Task Dispatch_starts_the_same_in_the_same_order_with_a_newer_app()
    {
        async Task<List<string>> Started(bool newer)
        {
            var pc = new InventedPc();
            await using var world = await World.Start(bare: !newer, on: pc);
            await world.Host.SetUp();
            await world.Host.Ok("/api/setup/apps/scan", new { });
            await world.SwitchOn(Toolkit);
            await world.SwitchOn(Volanta);
            await world.Host.Setup("apps/app", new { id = Volanta, moment = "beforeSim" });
            Assert.Equal(newer ? "newer" : null, (await world.Said(Toolkit)).Verdict);
            await world.Host.Ok("/api/flights", Calls.Free);
            for (var i = 0; i < 6; i++)
            {
                pc.Clock.Advance(TimeSpan.FromSeconds(1));
                await world.Host.PollStarting();
                await world.Host.StartsAnswered();
            }
            return [.. pc.Pc.Started];
        }
        var without = await Started(newer: false);
        Assert.NotEmpty(without);
        Assert.Equal(without, await Started(newer: true));
    }

    [Fact]
    public void No_part_of_the_run_reads_what_is_out()
    {
        var src = Path.Combine(BuildOutputTests.Root(), "src");
        var run = Directory.EnumerateFiles(Path.Combine(src, "WayPoint.App"), "SessionWorker*.cs")
            .Concat(new[] { "Starting", "Session", "Plans" }.SelectMany(f => Directory.EnumerateFiles(Path.Combine(src, "WayPoint.Core", f), "*.cs", SearchOption.AllDirectories)))
            .Append(Path.Combine(src, "WayPoint.Core", "Apps", "AppStarts.cs")).Where(f => Path.GetFileName(f) != "Snapshot.cs").ToList();
        Assert.True(run.Count > 20);
        Assert.All(run, f => Assert.DoesNotMatch(@"AppUpdates|AppVersions|InstalledVersions|VersionAnswers", File.ReadAllText(f)));
    }

    // K4-R4: a damaged file of the answers stops the page or brings every notice back.

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"skip":{"vpilot":null}}""")]
    [InlineData("""{"skip":{"vpilot":{}}}""")]
    [InlineData("""{"skip":{"vpilot":"<script>","simtoolkitpro":"a beta"}}""")]
    [InlineData("large")]
    public async Task A_damaged_file_of_the_answers_counts_as_empty_and_is_written_anew(string content)
    {
        using var folder = new TempFolder();
        await using var world = await World.Start(folder, bare: true);
        File.WriteAllText(world.Told, content == "large" ? $$$"""{"skip":{"vpilot":"{{{new string('9', 100_000)}}}"}}""" : content);
        await world.List.LookAsync(default);
        world.Installed.Start();
        world.Clock.Advance(AppVersions.First);
        await Until(() => world.Host.Latest.AppUpdates is not null);
        Assert.Equal("newer", (await world.Said(Vpilot)).Verdict);
        Assert.All(world.Host.Latest.AppUpdates!.Apps, a => Assert.False(a.Told));
        await world.Host.Ok("/api/apps/updates/skip", new { id = Vpilot });
        Assert.Equal("3.12.2", JsonDocument.Parse(await File.ReadAllTextAsync(world.Told)).RootElement.GetProperty("skip").GetProperty(Vpilot).GetString());
    }

    [Fact]
    public async Task Answers_that_can_not_be_read_now_are_not_lost_with_the_next_one()
    {
        using var folder = new TempFolder();
        await using (var before = await World.Start(folder)) await before.Host.Ok("/api/apps/updates/skip", new { id = Vpilot });
        await using var world = await World.Start(folder, bare: true);
        var kept = await File.ReadAllTextAsync(world.Told);
        using (new FileStream(world.Told, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await world.List.LookAsync(default);
            world.Installed.Start();
            world.Clock.Advance(AppVersions.First);
            await Until(() => world.Host.Latest.AppUpdates is not null);
            await world.Host.Ok("/api/apps/updates/skip", new { id = Toolkit });
            Assert.Equal("leftOut", (await world.Said(Toolkit)).Verdict);
        }
        Assert.Equal(kept, await File.ReadAllTextAsync(world.Told));
        // Within a minute both hold, and both are kept.
        world.Clock.Advance(AppVersions.Again);
        Assert.Equal([Traffic], world.Host.Latest.AppUpdates!.Apps.Select(a => a.Id));
        Assert.Equal("leftOut", (await world.Said(Vpilot)).Verdict);
        var skip = JsonDocument.Parse(await File.ReadAllTextAsync(world.Told)).RootElement.GetProperty("skip");
        Assert.Equal(("3.12.2", "1.2.0"), (skip.GetProperty(Vpilot).GetString(), skip.GetProperty(Toolkit).GetString()));
        Assert.Single(world.Host.Log, l => l.StartsWith("App versions: your answers could not be read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_answer_that_can_not_be_kept_holds_for_this_run()
    {
        await using var world = await World.Start();
        Directory.CreateDirectory(world.Told);
        await world.Host.Ok("/api/apps/updates/skip", new { id = Vpilot });
        Assert.Equal("leftOut", (await world.Said(Vpilot)).Verdict);
        Assert.Contains(world.Host.Log, l => l.StartsWith("App versions: your answer was not kept", StringComparison.Ordinal));
    }

    // K4-R5: "Not this version" for one app hides another.

    [Fact]
    public async Task Leaving_one_version_out_leaves_the_others_and_ends_with_a_higher_one()
    {
        await using var world = await World.Start();
        var answer = await world.Host.Ok("/api/apps/updates/skip", new { id = Vpilot });
        var row = RowOf(answer, Vpilot);
        Assert.Equal(("leftOut", "3.12.2"), (Text(row, "verdict"), Text(row, "newest")));
        Assert.Equal("newer", Text(RowOf(answer, Toolkit), "verdict"));
        Assert.Equal("newer", Text(RowOf(answer, Traffic), "verdict"));
        Assert.Equal([Traffic, Toolkit], world.Host.Latest.AppUpdates!.Apps.Select(a => a.Id).Order());

        // A higher one waits its days like any other, and is told then.
        world.Source.Apps[Vpilot] = [("3.12.2", 10), ("3.13.0", 0)];
        await world.Look();
        Assert.Equal("leftOut", (await world.Said(Vpilot)).Verdict);
        world.Source.Apps[Vpilot] = [("3.12.2", 10), ("3.13.0", 1)];
        await world.Look();
        Assert.Equal(("3.12.1", "newer", "3.13.0"), await world.Said(Vpilot));
    }

    // K4-R6: "Not now" silences apps the pilot never saw, or a dismissed line comes back before the next start.

    [Fact]
    public async Task Not_now_is_for_the_apps_of_that_flow_alone_until_the_next_start()
    {
        using var folder = new TempFolder();
        await using (var world = await World.Start(folder))
        {
            await world.Host.SetUp();
            await world.Host.Setup("tools", new { ticked = new[] { "msfs2024", "gsx", "any2gsx", "activeSky", "vpilot" } });
            await world.SwitchOn(Toolkit);
            Assert.Equal([Toolkit], await world.Line(Alone));
            Assert.Equal([Toolkit, Vpilot], await world.Line(WithClient));

            var answer = await world.Host.Ok("/api/apps/updates/later", new { scenario = Alone });
            Assert.Empty(LineOf(answer.GetProperty("appUpdates"), Alone));
            Assert.Equal([Vpilot], await world.Line(WithClient));
            // The one in no flow was not in the line either, and the rows keep their word.
            Assert.False(world.Host.Latest.AppUpdates!.Apps.Single(a => a.Id == Traffic).Told);
            Assert.Equal("newer", (await world.Said(Toolkit)).Verdict);

            await world.Host.Ok("/api/apps/updates/skip", new { id = Toolkit });
            Assert.Equal([Vpilot], await world.Line(WithClient));
            await world.Host.Ok("/api/apps/updates/later", new { scenario = WithClient });
            Assert.Empty(await world.Line(WithClient));
            // Only "Not this version" is kept.
            Assert.Equal("""{"skip":{"simtoolkitpro":"1.2.0"}}""", await File.ReadAllTextAsync(world.Told));
            // A "Not now" in the file says nothing.
            File.WriteAllText(world.Told, """{"later":{"vpilot":"3.12.2"},"skip":{"simtoolkitpro":"1.2.0"}}""");
        }
        // The line is there again, and "Not this version" still holds.
        await using var next = await World.Start(folder);
        Assert.Empty(await next.Line(Alone));
        Assert.Equal([Vpilot], await next.Line(WithClient));
        Assert.Equal("leftOut", (await next.Said(Toolkit)).Verdict);

        // In one run a newer one is told again; one that is taken back to the version of the answer is not.
        await next.Host.Ok("/api/apps/updates/later", new { scenario = WithClient });
        Assert.Empty(await next.Line(WithClient));
        next.Source.Apps[Vpilot] = [("3.12.2", 10), ("3.13.0", 4)];
        await next.Look();
        Assert.Equal([Vpilot], await next.Line(WithClient));
        await next.Host.Ok("/api/apps/updates/later", new { scenario = WithClient });
        next.Source.Apps[Vpilot] = [("3.12.2", 10)];
        await next.Look();
        Assert.Empty(await next.Line(WithClient));
    }

    // K4-R7: the pilot's apps reach a public issue through a report.

    [Fact]
    public async Task Neither_the_log_nor_a_report_says_which_apps_there_are()
    {
        await using var world = await World.Start();
        var own = (await world.Host.Http.GetFromJsonAsync<JsonElement>("/api/apps/choices?from=installed")).GetProperty("apps").EnumerateArray()
            .Single(a => a.GetProperty("name").GetString() == "Example Tool").GetProperty("id").GetString()!;
        await world.SwitchOn(own);
        await world.SwitchOn(Toolkit);
        await world.Look();
        await Until(() => world.Installed.All.ContainsKey(own));
        Assert.True(world.Host.Latest.AppUpdates!.Apps.Count >= 3);
        await world.Host.Ok("/api/apps/updates/later", new { scenario = Alone });
        await world.Host.Ok("/api/apps/updates/skip", new { id = Traffic });
        // The lines of what goes wrong as well.
        File.Delete(world.Told);
        Directory.CreateDirectory(world.Told);
        await world.Host.Ok("/api/apps/updates/skip", new { id = Toolkit });

        // The report takes the log as it stands on disk: here all of it, as entries of a run.
        var log = string.Join('\n', world.Host.Log);
        Assert.Contains("App versions: ", log);
        var facts = ReportFacts.From(world.Host.Latest, "1.0.0", true, new(10, 0, 1), true, LastRun.Parse(string.Join('\n', world.Host.Log.Select(l => $"2026-01-10T10:00:00Z {l}"))).Entries,
            Support.Programs, WayPoint.App.Services.ReportWords);
        var report = string.Join('\n', facts.Select(f => $"{f.Id} {f.Name} {f.Text}")) + await world.Host.Http.GetStringAsync("/api/report/facts?kind=problem");
        foreach (var said in new[] { log, report })
            foreach (var word in new[] { own, "Example Tool", "4.5.6", Toolkit, "SimToolkitPro", "1.1.0", "1.2.0", Traffic, "FSLTL", "1.4.0", "3.12.1", "3.12.2", "leftOut", "newer" })
                Assert.DoesNotContain(word, said, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The example mode, put together as the program does: an app has a newer version there, and nothing is fetched.</summary>
    [Fact]
    public async Task The_example_mode_has_a_newer_app()
    {
        using var folder = new TempFolder();
        var options = new AppOptions { Port = 0, Sim = SimSourceKind.Replay, Fixture = ExamplePath, Data = folder.Path };
        var services = WayPoint.App.Services.Build(options, Example(), _ => { }, new QuietSource(), pages: new ScriptedPages());
        Assert.IsType<ExampleVersions>(services.AppVersions);
        Assert.Null(services.Outside);
        var list = AppVersionsFile.Parse((await services.AppVersions.ReadAsync(default))!.Value)!;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        VersionAnswer Said(string id)
        {
            var way = WayPoint.App.Services.AppVersionWays.Find(id)!;
            var versions = services.Apps.Versions;
            return VersionCompare.Judge(way, versions.Read(way, versions.Find(way, services.Detector.Executable(id)!)!), list, today).Answer;
        }
        Assert.Equal((VersionAnswer.Newer, VersionAnswer.Same, VersionAnswer.CantTell), (Said(Vpilot), Said("any2gsx"), Said("activeSky")));
    }
}
