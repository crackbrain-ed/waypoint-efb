using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>An invented PC for the pilot's apps, with a watch and a clock the test sets.</summary>
internal sealed class InventedPc
{
    public FixedApps Pc { get; } = new(WayPoint.App.Services.KnownApps);
    public CountingWatch Programs { get; } = new();
    public ManualClock Clock { get; } = new();
    public AppsParts Parts => new(Pc, Pc, Pc, Pc, Pc, Pc, Pc, Programs, Clock);

    /// <summary>The run of a flight on the same clock. Active Sky runs, so it holds nothing.</summary>
    public StartingParts Starting
    {
        get
        {
            var watch = new SteppedWatch();
            watch.Set(ProgramId.ActiveSky, true);
            return new(watch, new NotingStarter(), Clock);
        }
    }

    public const string Volanta = @"C:\ExampleApps\Volanta\Volanta.exe";

    public InventedPc() => Programs.Set(ProgramId.Msfs2024, false);
}

public sealed class AppsHostTests
{
    private static async Task<JsonElement> Setup(Host host) => await host.Http.GetFromJsonAsync<JsonElement>("/api/setup");

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Change(Host host, string id, object change, string? version = null)
    {
        var sent = JsonSerializer.SerializeToNode(change)!;
        sent["id"] = id;
        sent["version"] = version ?? (await Setup(host)).GetProperty("version").GetString();
        return await host.Post("/api/setup/apps/app", sent);
    }

    private static async Task Scan(Host host) => await host.Ok("/api/setup/apps/scan", new { });

    private static JsonElement Row(JsonElement setup, string id) => setup.GetProperty("apps").GetProperty("groups").EnumerateArray()
        .SelectMany(g => g.GetProperty("apps").EnumerateArray()).Single(a => a.GetProperty("id").GetString() == id);

    private static async Task On(Host host, string id, string? moment = null)
    {
        var (status, body) = await Change(host, id, moment is null ? new { on = true } : new { on = true, moment });
        Assert.True(status == HttpStatusCode.OK, body.ToString());
    }

    private static List<JsonElement> Notices(JsonElement state) =>
        state.TryGetProperty("appNotices", out var n) ? n.EnumerateArray().ToList() : [];

    /// <summary>One look for the apps that start with wayPoint, and enough of the flight's run for its apps.</summary>
    private static async Task Turn(Host host, InventedPc pc)
    {
        await host.PollApps();
        await host.AppsAnswered();
        for (var i = 0; i < 3; i++)
        {
            pc.Clock.Advance(TimeSpan.FromSeconds(1));
            await host.PollStarting();
            await host.StartsAnswered();
        }
    }

    /// <summary>The example flight to its end: with a dispatched flight at the gate MSFS going closes nothing.</summary>
    internal static Task Fly(Host host, PumpedSource source) =>
        host.Fly(source, Example(), s => s.GetProperty("flight").GetProperty("status").GetString() == "completed");

    [Fact]
    public async Task Scan_switch_on_and_set_each_app_over_HTTP()
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        Assert.False((await Setup(host)).GetProperty("apps").GetProperty("scanned").GetBoolean());
        await Scan(host);
        var row = Row(await Setup(host), "volanta");
        Assert.Equal(("Volanta", false, "beforeSim", false, "notRunning"), (row.GetProperty("name").GetString(), row.GetProperty("on").GetBoolean(),
            row.GetProperty("moment").GetString(), row.GetProperty("close").GetBoolean(), row.GetProperty("state").GetString()));

        await On(host, "volanta");
        var (_, after) = await Change(host, "volanta", new { moment = "simRuns", close = true });
        row = Row(after, "volanta");
        Assert.Equal((true, "simRuns", true), (row.GetProperty("on").GetBoolean(), row.GetProperty("moment").GetString(), row.GetProperty("close").GetBoolean()));
        // The answer of another setup route still carries them.
        var other = await host.Setup("window", new { on = true });
        Assert.True(Row(other, "volanta").GetProperty("on").GetBoolean());
    }

    [Fact]
    public async Task A_path_as_id_is_refused_and_nothing_is_saved()
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        await Scan(host);
        foreach (var id in new[] { InventedPc.Volanta, "nothing", "simbrief" })
        {
            var (status, body) = await Change(host, id, new { on = true });
            Assert.Equal((HttpStatusCode.BadRequest, "unknown-app"), (status, body.Code()));
        }
        Assert.DoesNotContain("\"apps\":[{", File.Exists(Path.Combine(host.DataFolder, "replay", "settings.json"))
            ? File.ReadAllText(Path.Combine(host.DataFolder, "replay", "settings.json")).Replace(" ", "").Replace("\r", "").Replace("\n", "") : "");
    }

    [Fact]
    public async Task A_path_in_the_body_is_ignored()
    {
        var pc = new InventedPc();
        pc.Pc.Put(@"C:\ExampleApps\other.exe", "other");
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        await host.SetUp();
        await Scan(host);
        await Change(host, "volanta", new { on = true, path = @"C:\ExampleApps\other.exe" });
        await Turn(host, pc);
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        Assert.Equal([InventedPc.Volanta], pc.Pc.Started);
    }

    [Theory]
    [InlineData("vpilot")]
    [InlineData("activeSky")]
    [InlineData("msfs2024")]
    public async Task A_known_tool_is_refused_as_an_added_app(string id)
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        var (status, body) = await Change(host, id, new { on = true });
        Assert.Equal((HttpStatusCode.Conflict, "own-rules"), (status, body.Code()));
    }

    [Fact]
    public async Task A_known_tool_is_not_started_by_the_new_code()
    {
        var pc = new InventedPc();
        var folder = new TempFolder();
        var tool = @"C:\ExampleApps\vPilot\vPilot.exe";
        pc.Pc.Put(tool, "v");
        using (folder)
        {
            string hash;
            using (var file = pc.Pc.Open(tool)) hash = file!.Sha256;
            new JsonSettingsStore(Path.Combine(folder.Path, "replay"), _ => { }).Save(SetupSettings.Empty with
            {
                Apps = [new("vpilot", "vPilot", tool, hash, true, AppMoment.WithWayPoint, false),
                    new("x-1", "Other", tool, hash, true, AppMoment.WithWayPoint, false)],
            });
            await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
            await Turn(host, pc);
            Assert.Empty(pc.Pc.Started);
        }
    }

    /// <summary>After a crash wayPoint is there again by itself: an app the pilot closed since stays closed.</summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task An_app_that_starts_with_wayPoint_is_not_started_by_one_that_came_back(bool cameBack, int started)
    {
        var pc = new InventedPc();
        using var folder = WithApps(new PilotApp("volanta", "Volanta", InventedPc.Volanta, Hash(pc, InventedPc.Volanta), true, AppMoment.WithWayPoint, false));
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting, cameBack: cameBack);
        await Turn(host, pc);
        Assert.Equal(started, pc.Pc.Started.Count);
    }

    [Fact]
    public async Task An_old_version_is_refused()
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        await Scan(host);
        var (status, body) = await Change(host, "volanta", new { on = true }, "old");
        Assert.Equal((HttpStatusCode.Conflict, "setup-changed"), (status, body.Code()));
        Assert.False(Row(await Setup(host), "volanta").GetProperty("on").GetBoolean());
    }

    [Fact]
    public async Task Every_route_that_changes_the_PC_is_for_this_PC_only()
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        Assert.Equal(
            new[] { "/api/plugins/{id}/settings", "/api/apps/browse", "/api/apps/choices", "/api/apps/notices/{key}", "/api/apps/updates/skip", "/api/hand", "/api/flights/{id}/booking/back", "/api/setup/apps/app", "/api/setup/apps/project", "/api/setup/apps/scan", "/api/setup/flows/swap",
                "/api/setup/flows/move", "/api/setup/flows/suggested", "/api/setup/window", "/api/setup/closing/administrator", "/api/setup/app-versions", "/api/setup/left-off/seen", "/api/setup/notifications/sound", "/api/setup/notifications/where", "/api/setup/notifications/test", "/api/setup/notifications/sim", "/api/setup/name", "/api/setup/fr24", "/api/setup/fr24/remove", "/api/settings/lock-after", "/api/settings/phone", "/api/settings/phone/sign-out", "/api/settings/pin", "/api/settings/pin/remove", "/api/pc/open", "/tablet/cards", "/tablet/here",
                "/api/tablet", "/api/tablet/add", "/api/tablet/remove", "/api/tablet/folder" }
                .Order().ToList(),
            host.PcOnlyRoutes().Order().ToList());
    }

    [Fact]
    public async Task An_app_that_runs_as_administrator_says_so_and_only_while_it_runs()
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        await Scan(host);
        await On(host, "volanta");
        pc.Pc.Administrators.Add(InventedPc.Volanta);
        async Task<bool> Says() => Row(await Setup(host), "volanta").TryGetProperty("administrator", out var is_) && is_.GetBoolean();
        Assert.False(await Says());
        pc.Pc.Run(InventedPc.Volanta);
        Assert.True(await Says());
        pc.Pc.Administrators.Clear();
        Assert.False(await Says());
    }

    [Fact]
    public async Task A_program_of_wayPoints_own_that_runs_as_administrator_says_so_too()
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        pc.Pc.Administrators.Add(new FixedProgramDetector(Support.Programs).Executable(ProgramId.ActiveSky)!);
        async Task<bool> Says() => Row(await Setup(host), "activeSky").TryGetProperty("administrator", out var is_) && is_.GetBoolean();
        pc.Programs.Set(ProgramId.ActiveSky, false);
        Assert.False(await Says());
        pc.Programs.Set(ProgramId.ActiveSky, true);
        Assert.True(await Says());
        pc.Pc.Administrators.Clear();
        Assert.False(await Says());
    }

    [Fact]
    public async Task Swapping_the_weather_program_switches_one_on_and_the_others_off_in_one_write()
    {
        var pc = new InventedPc();
        const string atmos = @"C:\ExampleApps\REX\Atmos.exe";
        pc.Pc.Put(atmos, "REX Atmos");
        pc.Pc.Listed.Add(new("REX Atmos", atmos, ""));
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        await Scan(host);
        async Task<(HttpStatusCode Status, JsonElement Body)> Swap(string to, string? version = null) => await host.Post("/api/setup/flows/swap",
            new { to, version = version ?? (await Setup(host)).GetProperty("version").GetString() });
        List<string?> Weather(JsonElement setup) => setup.GetProperty("flows").GetProperty("justFly").EnumerateArray()
            .Select(l => l.GetProperty("id").GetString()).Where(id => id is "activeSky" or "rex-atmos").ToList();

        var (status, body) = await Swap("rex-atmos");
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        Assert.True(Row(body, "rex-atmos").GetProperty("on").GetBoolean());
        // Active Sky keeps its line, so the swap back is one press.
        Assert.Equal(["activeSky", "rex-atmos"], Weather(body));

        (_, body) = await Swap("activeSky");
        Assert.False(Row(body, "rex-atmos").GetProperty("on").GetBoolean());
        Assert.Equal(["activeSky"], Weather(body));

        (status, body) = await Swap("volanta");
        Assert.Equal((HttpStatusCode.BadRequest, "unknown-app"), (status, body.Code()));
        (status, body) = await Swap("none", "stale");
        Assert.Equal((HttpStatusCode.Conflict, "setup-changed"), (status, body.Code()));
    }

    [Theory]
    [InlineData("192.0.2.10", false)]
    [InlineData(null, false)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    public void Only_a_connection_from_this_PC_passes_the_filter(string? address, bool passes)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = address is null ? null : IPAddress.Parse(address);
        Assert.Equal(passes, WebServer.FromThisPc(context));
    }

    [Fact]
    public void A_loopback_connection_on_the_phone_listener_is_a_device()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.Items[WebServer.WhereItem] = WebServer.Where.Device;
        Assert.False(WebServer.FromThisPc(context));
    }

    [Fact]
    public async Task The_filter_answers_another_device_with_403_and_never_runs_the_route()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
        var ran = false;
        var answer = await WebServer.OnThisPc(new DefaultEndpointFilterInvocationContext(context), _ =>
        {
            ran = true;
            return ValueTask.FromResult<object?>(null);
        });
        Assert.False(ran);
        Assert.Equal(403, Assert.IsAssignableFrom<IStatusCodeHttpResult>(answer).StatusCode);
        var value = Assert.IsAssignableFrom<IValueHttpResult>(answer).Value;
        Assert.Contains("pc-only", JsonSerializer.Serialize(value));
    }

    [Fact]
    public async Task The_sim_starts_it_itself_wins_over_running()
    {
        var pc = new InventedPc();
        pc.Pc.SimList = $"""<?xml version="1.0"?><SimBase.Document><Launch.Addon><Name>V</Name><Path>{InventedPc.Volanta}</Path></Launch.Addon></SimBase.Document>""";
        pc.Pc.Run(InventedPc.Volanta);
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        await Scan(host);
        Assert.Equal("startedBySim", Row(await Setup(host), "volanta").GetProperty("state").GetString());
        await On(host, "volanta", "withWayPoint");
    }

    [Fact]
    public async Task A_running_app_is_left_alone_and_an_unreadable_exe_xml_starts_nothing_and_says_so()
    {
        var pc = new InventedPc();
        pc.Pc.Run(InventedPc.Volanta);
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        await host.SetUp();
        await Scan(host);
        await On(host, "volanta");
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        Assert.Empty(pc.Pc.Started);
        Assert.Empty(Notices(await host.State()));

        pc.Pc.End(InventedPc.Volanta);
        pc.Pc.SimListUnreadable = true;
        var id = (await host.State()).GetProperty("flight").GetProperty("id").GetString();
        await host.Ok($"/api/flights/{id}/cancel");
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        Assert.Empty(pc.Pc.Started);
        var notice = Assert.Single(Notices(await host.State()));
        Assert.Equal(("failed", "cantTell"), (notice.GetProperty("kind").GetString(), notice.GetProperty("why").GetString()));
    }

    [Fact]
    public async Task A_changed_file_asks_first_without_a_flight_and_Start_keeps_it()
    {
        var pc = new InventedPc();
        using var folder = new TempFolder();
        await using (var first = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting))
        {
            await Scan(first);
            await On(first, "volanta", "withWayPoint");
        }
        pc.Pc.Put(InventedPc.Volanta, "updated");
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
        await Turn(host, pc);
        var notice = Assert.Single(Notices(await host.State()));
        Assert.Equal(("volanta", "Volanta", "changed"),
            (notice.GetProperty("id").GetString(), notice.GetProperty("name").GetString(), notice.GetProperty("kind").GetString()));
        Assert.Empty(pc.Pc.Started);

        var key = notice.GetProperty("key").GetString();
        // Changed again after the question: it asks again.
        pc.Pc.Put(InventedPc.Volanta, "updated twice");
        await host.Ok($"/api/apps/notices/{key}", new { start = true });
        await host.AppsAnswered();
        Assert.Empty(pc.Pc.Started);
        key = Assert.Single(Notices(await host.State())).GetProperty("key").GetString();

        // Its version is read again once the pilot approved the file, and not before.
        var looked = 0;
        host.Apps!.Looked += () => looked++;
        await host.Ok($"/api/apps/notices/{key}", new { start = true });
        await host.AppsAnswered();
        await host.Command((_, _) => true);
        Assert.Equal(1, looked);
        Assert.Equal([InventedPc.Volanta], pc.Pc.Started);
        Assert.Empty(pc.Pc.Behind);
        Assert.Empty(Notices(await host.State()));
        var (status, body) = await host.Post($"/api/apps/notices/{key}", new { start = true });
        Assert.Equal((HttpStatusCode.Conflict, "notice-over"), (status, body.Code()));
        string hash;
        using (var file = pc.Pc.Open(InventedPc.Volanta)) hash = file!.Sha256;
        Assert.Contains(hash, File.ReadAllText(Path.Combine(folder.Path, "replay", "settings.json")));
    }

    [Theory]
    [InlineData("again")]
    [InlineData("runs")]
    [InlineData("changed")]
    [InlineData("no")]
    public async Task Try_again_after_a_prompt_that_was_not_accepted_starts_once_and_never_beside_one_that_runs(string then)
    {
        var pc = new InventedPc();
        using var folder = new TempFolder();
        await using (var first = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting))
        {
            await Scan(first);
            await On(first, "volanta", "withWayPoint");
        }
        pc.Pc.Answer = WayPoint.Core.Apps.AppStartResult.NeedsAdmin;
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
        await Turn(host, pc);
        var notice = Assert.Single(Notices(await host.State()));
        Assert.Equal(("failed", "needsAdmin"), (notice.GetProperty("kind").GetString(), notice.GetProperty("why").GetString()));
        Assert.Single(pc.Pc.Started);

        pc.Pc.Answer = WayPoint.Core.Apps.AppStartResult.Started;
        if (then == "runs") pc.Pc.Run(InventedPc.Volanta);
        if (then == "changed") pc.Pc.Put(InventedPc.Volanta, "updated");
        var url = $"/api/apps/notices/{notice.GetProperty("key").GetString()}";
        await host.Ok(url, new { start = then != "no" });
        // The second of two presses is refused.
        Assert.Equal(HttpStatusCode.Conflict, (await host.Post(url, new { start = true })).Status);
        await host.AppsAnswered();
        await host.Command((_, _) => true);
        await Turn(host, pc);
        Assert.Equal(then == "again" ? 2 : 1, pc.Pc.Started.Count);
        // The start with wayPoint leaves the front to the sim, the pilot's press does not.
        Assert.Single(pc.Pc.Behind);
        var left = Notices(await host.State());
        if (then == "changed") Assert.Equal("changed", Assert.Single(left).GetProperty("kind").GetString());
        else Assert.Empty(left);
    }

    [Fact]
    public async Task A_failed_save_starts_nothing()
    {
        var pc = new InventedPc();
        using var folder = new TempFolder();
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
        await host.SetUp();
        await Scan(host);
        await On(host, "volanta");
        pc.Pc.Put(InventedPc.Volanta, "updated");
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        var key = Assert.Single(Notices(await host.State())).GetProperty("key").GetString();
        // A folder in the way of the temporary file: the save fails.
        Directory.CreateDirectory(Path.Combine(folder.Path, "replay", "settings.json.tmp"));
        await host.Ok($"/api/apps/notices/{key}", new { start = true });
        await host.AppsAnswered();
        await host.Command((_, _) => true);
        Assert.Empty(pc.Pc.Started);
        Assert.Equal("changed", Assert.Single(Notices(await host.State())).GetProperty("kind").GetString());
    }

    [Fact]
    public async Task No_path_reaches_a_view_a_snapshot_or_the_log()
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        await host.SetUp();
        await Scan(host);
        await On(host, "volanta", "withWayPoint");
        await On(host, "discord");
        pc.Pc.Remove(@"C:\ExampleApps\Discord\Discord.exe");
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        var seen = (await Setup(host)).ToString() + (await host.State()).ToString()
            + (await host.Http.GetStringAsync("/api/apps/choices?from=installed")) + string.Join("\n", host.Log);
        Assert.Contains("Volanta", seen);
        Assert.DoesNotContain("ExampleApps", seen);
    }

    private const string ExamplePath = @"C:\ExampleApps\Example Tool\ExampleTool.exe";
    private static readonly string ExampleTool = AppScan.IdOf(ExamplePath);

    internal static string Hash(InventedPc pc, string path)
    {
        using var file = pc.Pc.Open(path);
        return file!.Sha256;
    }

    internal static TempFolder WithApps(params PilotApp[] apps)
    {
        var folder = new TempFolder();
        new JsonSettingsStore(Path.Combine(folder.Path, "replay"), _ => { }).Save(SetupSettings.Empty with { Apps = apps });
        return folder;
    }

    [Fact]
    public async Task Start_options_are_for_an_added_app_alone_and_stay_through_off_and_on_and_a_changed_file()
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        await host.SetUp();
        await Scan(host);
        await On(host, ExampleTool);
        Assert.Equal("", Row(await Setup(host), ExampleTool).GetProperty("options").GetString());
        var (status, body) = await Change(host, ExampleTool, new { options = "  FlightSimulator2024.exe  " });
        Assert.Equal((HttpStatusCode.OK, "FlightSimulator2024.exe"), (status, Row(body, ExampleTool).GetProperty("options").GetString()));
        await Change(host, ExampleTool, new { on = false });
        await Change(host, ExampleTool, new { on = true });

        // A known app and a tool have none, and nothing is saved for them.
        await On(host, "volanta");
        (status, body) = await Change(host, "volanta", new { options = "a" });
        Assert.Equal((HttpStatusCode.BadRequest, "no-options"), (status, body.Code()));
        (status, body) = await Change(host, "vpilot", new { options = "a" });
        Assert.Equal((HttpStatusCode.Conflict, "own-rules"), (status, body.Code()));
        Assert.False(Row(await Setup(host), "volanta").TryGetProperty("options", out _));

        // Saving options approves no file: the changed one is asked about first.
        pc.Pc.Put(ExamplePath, "updated");
        await Change(host, ExampleTool, new { options = "-second" });
        await Change(host, "volanta", new { on = false });
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        Assert.Empty(pc.Pc.Started);
        var notice = Assert.Single(Notices(await host.State()));
        Assert.Equal("changed", notice.GetProperty("kind").GetString());
        await host.Ok($"/api/apps/notices/{notice.GetProperty("key").GetString()}", new { start = true });
        await host.AppsAnswered();
        await host.Command((_, _) => true);
        Assert.Equal((ExamplePath, "-second"), (Assert.Single(pc.Pc.Started), Assert.Single(pc.Pc.Options)));
        (_, body) = await Change(host, ExampleTool, new { options = "   " });
        Assert.Equal("", Row(body, ExampleTool).GetProperty("options").GetString());
    }

    [Fact]
    public async Task Start_options_that_are_too_long_or_not_one_line_are_refused_without_being_quoted()
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        await Scan(host);
        await On(host, ExampleTool);
        await Change(host, ExampleTool, new { options = new string('k', 200) });
        foreach (var bad in new[] { new string('b', 201), "a\nb", "a\rb", "a\tb", "a\0b", "a\u2028b", "a\n" })
        {
            var (status, body) = await Change(host, ExampleTool, new { options = bad });
            Assert.Equal((HttpStatusCode.BadRequest, "bad-options", "Start options can have up to 200 characters, on one line."),
                (status, body.Code(), body.GetProperty("error").GetProperty("message").GetString()));
        }
        Assert.Equal(new string('k', 200), Row(await Setup(host), ExampleTool).GetProperty("options").GetString());
    }

    [Fact]
    public async Task Options_in_a_settings_file_changed_by_hand_are_checked_again_before_the_start()
    {
        var pc = new InventedPc();
        const string fine = @"C:\ExampleApps\fine.exe", tooLong = @"C:\ExampleApps\long.exe", broken = @"C:\ExampleApps\broken.exe", tool = @"C:\ExampleApps\vPilot\vPilot.exe";
        foreach (var path in new[] { fine, tooLong, broken, tool }) pc.Pc.Put(path, path);
        PilotApp App(string id, string path, string options) => new(id, id, path, Hash(pc, path), true, AppMoment.WithWayPoint, false, options);
        using var folder = WithApps(App("x-long", tooLong, new string('a', 5000)), App("x-broken", broken, "a\nb"),
            App("volanta", InventedPc.Volanta, "-known"), App("vpilot", tool, "-tool"), App("x-fine", fine, "-fine"));
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
        await Turn(host, pc);
        // The known one starts without them, the tool by its own rules alone, and the two refused ones not at all.
        Assert.Equal([(fine, "-fine"), (InventedPc.Volanta, "")], pc.Pc.Started.Zip(pc.Pc.Options).Order());
        Assert.Equal([("x-broken", "badOptions"), ("x-long", "badOptions")],
            Notices(await host.State()).Select(n => (n.GetProperty("id").GetString()!, n.GetProperty("why").GetString()!)).Order());
        Assert.Equal("x-fine", Row(await Setup(host), "x-fine").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Options_refused_at_a_flights_start_are_said_by_their_rule()
    {
        var pc = new InventedPc();
        using var folder = WithApps(new PilotApp(ExampleTool, "Example Tool", ExamplePath, Hash(pc, ExamplePath), true, AppMoment.OnStart, false, "marker\nword"));
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
        await host.SetUp();
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        Assert.Empty(pc.Pc.Started);
        var state = await host.State();
        var row = state.GetProperty("flight").GetProperty("starting").GetProperty("tools").EnumerateArray().Single(t => t.GetProperty("id").GetString() == ExampleTool);
        Assert.Equal(("didntStart", "badOptions"), (row.GetProperty("state").GetString(), row.GetProperty("why").GetString()));
        Assert.Equal("badOptions", Assert.Single(Notices(state)).GetProperty("why").GetString());
        Assert.DoesNotContain("marker", state.ToString());
    }

    [Fact]
    public async Task An_app_whose_saved_options_reached_its_start_has_done_its_work_after_a_restart()
    {
        var pc = new InventedPc();
        using var folder = new TempFolder();
        static JsonElement Run(JsonElement state) => state.GetProperty("flight").GetProperty("starting");
        static JsonElement Tool(JsonElement state) => Run(state).GetProperty("tools").EnumerateArray().Single(t => t.GetProperty("id").GetString() == ExampleTool);
        await using (var first = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting))
        {
            await first.SetUp();
            await Scan(first);
            await On(first, ExampleTool, "beforeSim");
            await Change(first, ExampleTool, new { options = "FlightSimulator2024.exe" });
            await first.Ok("/api/flights", Calls.Free);
            await Turn(first, pc);
            Assert.Equal("running", Tool(await first.State()).GetProperty("state").GetString());
        }
        pc.Pc.End(ExamplePath);
        var watch = new SteppedWatch();
        foreach (var tool in Support.Programs.All) watch.Set(tool, true);
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: new(watch, new NotingStarter(), pc.Clock));
        for (var i = 0; i < 3; i++) await Turn(host, pc);
        var state = await host.State();
        Assert.Equal(("running", true), (Tool(state).GetProperty("state").GetString(), Tool(state).TryGetProperty("hasOptions", out var has) && has.GetBoolean()));
        Assert.DoesNotContain(ExampleTool, Run(state).GetProperty("missing").ToString());
        Assert.Equal([ExamplePath], pc.Pc.Started);
    }

    [Fact]
    public async Task The_options_stand_nowhere_but_in_the_setup_answer_on_the_PC()
    {
        const string marker = "markerword";
        var pin = WayPoint.Tests.Pins.NewPin();
        var pc = new InventedPc();
        using var folder = new TempFolder();
        string seen;
        await using (var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting, pin: pin))
        {
            var token = await LockHostTests.Unlock(host, pin);
            host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", token);
            await host.SetUp();
            await Scan(host);
            await On(host, ExampleTool);
            await Change(host, ExampleTool, new { options = marker });
            Assert.Contains(marker, (await Setup(host)).ToString());
            seen = (await Change(host, ExampleTool, new { options = marker + "\n" })).Body.ToString();
            await host.Ok("/api/flights", Calls.Free);
            await Turn(host, pc);
            Assert.Equal([marker], pc.Pc.Options);
            pc.Pc.Answer = AppStartResult.Refused;
            seen += (await host.State()).ToString() + await host.Http.GetStringAsync("/api/apps/choices?from=installed");

            await host.Ok("/api/settings/phone", new { on = true });
            using var phone = host.PhoneClient();
            using var unlocked = await phone.PostAsJsonAsync("/api/lock/unlock", new { pin });
            phone.DefaultRequestHeaders.Add("X-WayPoint-Token", (await unlocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
            var device = await phone.GetStringAsync("/api/setup");
            Assert.Contains("Example Tool", device);
            seen += device + await phone.GetStringAsync("/api/state");
            seen += string.Join("\n", host.Log);
        }
        Assert.Contains(ExampleTool, seen);
        Assert.DoesNotContain(marker, seen);
        // Every file wayPoint wrote, the flight's among them, but the settings.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var holding = Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories)
            .Where(f => System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(f)).Contains(marker)).Select(Path.GetFileName);
        Assert.Equal(["settings.json"], holding);
    }

    [Fact]
    public async Task No_other_page_and_no_other_device_sets_the_options()
    {
        var pin = WayPoint.Tests.Pins.NewPin();
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting, pin: pin);
        var token = await LockHostTests.Unlock(host, pin);
        host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", token);
        await Scan(host);
        await On(host, ExampleTool);
        await Change(host, ExampleTool, new { options = "kept" });
        await host.Ok("/api/settings/phone", new { on = true });
        using var phone = host.PhoneClient();

        async Task Refused(HttpClient client, HttpStatusCode status, string code, Action<HttpRequestMessage>? change = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/setup/apps/app")
            {
                Content = JsonContent.Create(new { id = ExampleTool, options = "other", version = host.Setup.View().Version }),
            };
            change?.Invoke(request);
            using var answer = await client.SendAsync(request);
            Assert.Equal((status, code), (answer.StatusCode, (await answer.Content.ReadFromJsonAsync<JsonElement>()).Code()));
            Assert.Equal("kept", Assert.Single(host.Setup.Settings.Apps!).Options);
        }
        await Refused(host.Http, HttpStatusCode.Forbidden, "origin-refused", r =>
        {
            r.Headers.Remove("Origin");
            r.Headers.Add("Origin", "https://example.invalid");
        });
        await Refused(host.Http, HttpStatusCode.Forbidden, "host-refused", r => r.Headers.Host = "example.invalid");
        await Refused(phone, HttpStatusCode.Unauthorized, "locked");
        using var unlocked = await phone.PostAsJsonAsync("/api/lock/unlock", new { pin });
        phone.DefaultRequestHeaders.Add("X-WayPoint-Token", (await unlocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        await Refused(phone, HttpStatusCode.Forbidden, "pc-only");
    }

    private const string Pro = @"C:\ExampleApps\SimAppPro\SimAppPro.exe", Pro2 = @"C:\ExampleApps\SimAppPro2\SimAppPro2.exe";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SimAppPro_running_neither_shows_nor_stops_SimAppPro2_and_both_on_both_start(bool running)
    {
        var pc = new InventedPc();
        foreach (var (name, path) in new[] { ("SimAppPro", Pro), ("SimAppPro2", Pro2) })
        {
            pc.Pc.Put(path, name);
            pc.Pc.Listed.Add(new(name, path, ""));
        }
        if (running) pc.Pc.Run(Pro);
        using var folder = new TempFolder();
        await using (var first = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting))
        {
            await Scan(first);
            var setup = await Setup(first);
            Assert.Equal((running ? "running" : "notRunning", "notRunning"), (Row(setup, "simapppro").GetProperty("state").GetString(), Row(setup, "simapppro2").GetProperty("state").GetString()));
            await Turn(first, pc);
            Assert.Empty(pc.Pc.Started);
            await On(first, "simapppro");
            await On(first, "simapppro2");
        }
        await using (var second = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting))
            await Turn(second, pc);
        Assert.Equal(running ? [Pro2] : [Pro, Pro2], pc.Pc.Started.Order());
    }

    [Fact]
    public async Task SimAppPro2_added_by_hand_before_keeps_its_one_row()
    {
        var pc = new InventedPc();
        pc.Pc.Put(Pro2, "two");
        pc.Pc.Listed.Add(new("SimAppPro2", Pro2, ""));
        var own = AppScan.IdOf(Pro2);
        using var folder = WithApps(new PilotApp(own, "SimAppPro2", Pro2, Hash(pc, Pro2), true, AppMoment.OnStart, true));
        await using var host = await Host.Start(folder: folder, apps: pc.Parts, starting: pc.Starting);
        await Scan(host);
        var row = Assert.Single((await Setup(host)).GetProperty("apps").GetProperty("groups").EnumerateArray()
            .SelectMany(g => g.GetProperty("apps").EnumerateArray()), a => a.GetProperty("name").GetString() == "SimAppPro2");
        Assert.Equal((own, true, true), (row.GetProperty("id").GetString(), row.GetProperty("on").GetBoolean(), row.GetProperty("close").GetBoolean()));
        // "Add your own" names the same one, so it can't be added twice.
        var choices = await host.Http.GetFromJsonAsync<JsonElement>("/api/apps/choices?from=installed");
        Assert.Equal(own, Assert.Single(choices.GetProperty("apps").EnumerateArray(), a => a.GetProperty("name").GetString() == "SimAppPro2").GetProperty("id").GetString());
    }

    [Fact]
    public async Task MSFS_is_started_only_after_the_app_that_starts_before_it()
    {
        var pc = new InventedPc();
        var clock = new ManualClock();
        var starter = new NotingStarter();
        var watch = new SteppedWatch();
        // Active Sky runs already, so MSFS is next in the start order.
        foreach (var tool in Support.Programs.All) watch.Set(tool, tool == ProgramId.ActiveSky);
        await using var host = await Host.Start(apps: pc.Parts, starting: new StartingParts(watch, starter, clock));
        await host.SetUp();
        await Scan(host);
        await On(host, "volanta", "beforeSim");
        await host.Ok("/api/flights", Calls.Free);

        async Task Starting()
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            await host.PollStarting();
            await host.StartsAnswered();
        }
        for (var i = 0; i < 6 && !starter.Asked.Contains(ProgramId.Msfs2024); i++)
        {
            await Starting();
            if (pc.Pc.Started.Count == 0) Assert.DoesNotContain(ProgramId.Msfs2024, starter.Asked);
        }
        Assert.Equal([InventedPc.Volanta], pc.Pc.Started);
        Assert.Contains(ProgramId.Msfs2024, starter.Asked);
    }

    [Fact]
    public async Task The_flights_run_starts_apps_behind_the_sim_and_Start_the_rest_only_changes_that_for_its_own()
    {
        const string discord = @"C:\ExampleApps\Discord\Discord.exe";
        var pc = new InventedPc();
        // MSFS can't be started, so the run stops there.
        var starting = pc.Starting with { Starter = new NotingStarter { Answer = _ => WayPoint.Core.Starting.StartResult.Refused } };
        await using var host = await Host.Start(apps: pc.Parts, starting: starting);
        await host.SetUp();
        await Scan(host);
        await On(host, "volanta", "onStart");
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        await Turn(host, pc);
        Assert.Equal([InventedPc.Volanta], pc.Pc.Started);
        Assert.Equal(pc.Pc.Started, pc.Pc.Behind);

        await On(host, "discord", "onStart");
        var id = (await host.State()).GetProperty("flight").GetProperty("id").GetString();
        await host.Ok($"/api/flights/{id}/starting/rest");
        await Turn(host, pc);
        await Turn(host, pc);
        Assert.Equal([InventedPc.Volanta, discord], pc.Pc.Started);
        Assert.Equal([InventedPc.Volanta], pc.Pc.Behind);
    }

    [Fact]
    public async Task Only_what_was_started_is_closed_and_one_the_pilot_started_again_is_left_open()
    {
        var pc = new InventedPc();
        var tools = new Tooling();
        var source = new PumpedSource();
        await using var host = await Host.Start(source, apps: pc.Parts, starting: pc.Starting, closing: tools.Parts);
        await host.SetUp();
        await Scan(host);
        await On(host, "volanta");
        await On(host, "discord");
        await Change(host, "volanta", new { close = true });
        await Change(host, "discord", new { close = true });
        pc.Pc.Run(@"C:\ExampleApps\Discord\Discord.exe");
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        Assert.Equal([InventedPc.Volanta], pc.Pc.Started);

        await Fly(host, source);
        await ClosingHostTests.Gone(host, tools);
        var view = (await host.State()).GetProperty("closing");
        Assert.Equal("countdown", view.GetProperty("state").GetString());
        pc.Pc.KeepsOpen = true;
        await ClosingHostTests.Countdown(host, tools);
        var left = Assert.Single((await host.State()).GetProperty("closing").GetProperty("tools").EnumerateArray());
        Assert.Equal(("volanta", "Volanta", "leftOpen"),
            (left.GetProperty("id").GetString(), left.GetProperty("name").GetString(), left.GetProperty("state").GetString()));
        Assert.Equal(InventedPc.Volanta, Assert.Single(pc.Pc.Asked).Path);
    }

    [Fact]
    public async Task An_app_the_pilot_started_again_is_left_open()
    {
        var pc = new InventedPc();
        var tools = new Tooling();
        var source = new PumpedSource();
        await using var host = await Host.Start(source, apps: pc.Parts, starting: pc.Starting, closing: tools.Parts);
        await host.SetUp();
        await Scan(host);
        await On(host, "volanta");
        await Change(host, "volanta", new { close = true });
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        pc.Pc.End(InventedPc.Volanta);
        pc.Pc.Run(InventedPc.Volanta);
        await Fly(host, source);
        await ClosingHostTests.Gone(host, tools);
        await ClosingHostTests.Countdown(host, tools);
        Assert.Empty(pc.Pc.Asked);
    }

    /// <summary>Once the flight is put away an update may restart wayPoint while MSFS still runs.</summary>
    [Theory]
    [InlineData(false, true), InlineData(true, true), InlineData(false, false), InlineData(true, false)]
    public async Task What_wayPoint_started_is_closed_after_a_restart_too_and_another_program_with_its_number_is_not(bool another, bool done)
    {
        using var folder = new TempFolder();
        var (pc, tools, source) = (new InventedPc(), new Tooling(), new PumpedSource());
        await using (var host = await Host.Start(source, folder: folder, apps: pc.Parts, starting: pc.Starting, closing: tools.Parts))
        {
            await host.SetUp();
            await Scan(host);
            await On(host, "volanta");
            await Change(host, "volanta", new { close = true });
            var id = (await host.Ok("/api/flights", Calls.Free)).GetProperty("flight").GetProperty("id").GetString();
            await Turn(host, pc);
            await Fly(host, source);
            if (done) await host.Ok($"/api/flights/{id}/done");
            for (var i = 0; i < 500 && !(done || host.Latest.Flight!.AllOver); i++) await Task.Delay(10);
            await host.PollClosing();
            // The sim still runs, and an update need not wait for it.
            Assert.False(host.Latest.FlightOpen);
        }
        if (another)
        {
            pc.Pc.End(InventedPc.Volanta);
            pc.Pc.Run(InventedPc.Volanta, number: 1001);
        }
        PumpedSource later = new();
        later.Hand.Advance(source.Hand.GetUtcNow() - later.Hand.GetUtcNow());
        await using var again = await Host.Start(later, folder: folder, apps: pc.Parts, starting: pc.Starting, closing: tools.Parts);
        await ClosingHostTests.Gone(again, tools);
        await ClosingHostTests.Countdown(again, tools);
        Assert.Equal(another ? [] : [new AppRun(1001, 1001, InventedPc.Volanta)], pc.Pc.Asked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Every_app_wayPoint_started_is_asked_to_close_also_behind_one_that_already_ended(bool firstEnded)
    {
        const string discord = @"C:\ExampleApps\Discord\Discord.exe";
        var pc = new InventedPc();
        var tools = new Tooling();
        var source = new PumpedSource();
        await using var host = await Host.Start(source, apps: pc.Parts, starting: pc.Starting, closing: tools.Parts);
        await host.SetUp();
        await Scan(host);
        foreach (var id in new[] { "volanta", "discord" })
        {
            await On(host, id, "onStart");
            await Change(host, id, new { close = true });
        }
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        Assert.Equal(2, pc.Pc.Started.Count);
        // The first in the stored list.
        if (firstEnded) pc.Pc.End(InventedPc.Volanta);

        await Fly(host, source);
        await ClosingHostTests.Gone(host, tools);
        await ClosingHostTests.Countdown(host, tools);
        Assert.Equal(firstEnded ? [discord] : new[] { discord, InventedPc.Volanta }, pc.Pc.Asked.Select(r => r.Path).Order());
        // Nothing stays "closing".
        var shown = (await host.State()).TryGetProperty("closing", out var view) && view.ValueKind != JsonValueKind.Null;
        Assert.False(shown, view.ToString());
    }
}
