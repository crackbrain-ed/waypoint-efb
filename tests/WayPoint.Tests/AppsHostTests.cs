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
    public FixedApps Pc { get; } = new();
    public CountingWatch Programs { get; } = new();
    public ManualClock Clock { get; } = new();
    public AppsParts Parts => new(Pc, Pc, Pc, Pc, Pc, Pc, Programs, Clock);

    /// <summary>The run of a flight on the same clock. Active Sky runs, so it holds nothing.</summary>
    public StartingParts Starting
    {
        get
        {
            var watch = new SteppedWatch();
            watch.Set(ToolId.ActiveSky, true);
            return new(watch, new NotingStarter(), Clock);
        }
    }

    public const string Volanta = @"C:\ExampleApps\Volanta\Volanta.exe";

    public InventedPc() => Programs.Set(ToolId.Msfs2024, false);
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
            new[] { "/api/apps/browse", "/api/apps/choices", "/api/apps/notices/{key}", "/api/setup/apps/app", "/api/setup/apps/scan", "/api/setup/flows/swap",
                "/api/setup/flows/move", "/api/setup/flows/suggested", "/api/setup/window", "/api/setup/fr24", "/api/setup/fr24/remove", "/api/settings/lock-after", "/api/settings/phone", "/api/settings/phone/sign-out", "/api/settings/pin", "/api/settings/pin/remove" }
                .Order().ToList(),
            host.PcOnlyRoutes().Order().ToList());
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

        await host.Ok($"/api/apps/notices/{key}", new { start = true });
        await host.AppsAnswered();
        await host.Command((_, _) => true);
        Assert.Equal([InventedPc.Volanta], pc.Pc.Started);
        Assert.Empty(Notices(await host.State()));
        var (status, body) = await host.Post($"/api/apps/notices/{key}", new { start = true });
        Assert.Equal((HttpStatusCode.Conflict, "notice-over"), (status, body.Code()));
        string hash;
        using (var file = pc.Pc.Open(InventedPc.Volanta)) hash = file!.Sha256;
        Assert.Contains(hash, File.ReadAllText(Path.Combine(folder.Path, "replay", "settings.json")));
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

    [Fact]
    public async Task MSFS_is_started_only_after_the_app_that_starts_before_it()
    {
        var pc = new InventedPc();
        var clock = new ManualClock();
        var starter = new NotingStarter();
        var watch = new SteppedWatch();
        // Active Sky runs already, so MSFS is next in the start order.
        foreach (var tool in Tools.Programs) watch.Set(tool, tool == ToolId.ActiveSky);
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
        for (var i = 0; i < 6 && !starter.Asked.Contains(ToolId.Msfs2024); i++)
        {
            await Starting();
            if (pc.Pc.Started.Count == 0) Assert.DoesNotContain(ToolId.Msfs2024, starter.Asked);
        }
        Assert.Equal([InventedPc.Volanta], pc.Pc.Started);
        Assert.Contains(ToolId.Msfs2024, starter.Asked);
    }

    [Fact]
    public async Task Only_what_was_started_is_closed_and_one_the_pilot_started_again_is_left_open()
    {
        var pc = new InventedPc();
        var tools = new Tooling();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting, closing: tools.Parts);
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
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting, closing: tools.Parts);
        await host.SetUp();
        await Scan(host);
        await On(host, "volanta");
        await Change(host, "volanta", new { close = true });
        await host.Ok("/api/flights", Calls.Free);
        await Turn(host, pc);
        pc.Pc.End(InventedPc.Volanta);
        pc.Pc.Run(InventedPc.Volanta);
        await ClosingHostTests.Gone(host, tools);
        await ClosingHostTests.Countdown(host, tools);
        Assert.Empty(pc.Pc.Asked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Every_app_wayPoint_started_is_asked_to_close_also_behind_one_that_already_ended(bool firstEnded)
    {
        const string discord = @"C:\ExampleApps\Discord\Discord.exe";
        var pc = new InventedPc();
        var tools = new Tooling();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting, closing: tools.Parts);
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

        await ClosingHostTests.Gone(host, tools);
        await ClosingHostTests.Countdown(host, tools);
        Assert.Equal(firstEnded ? [discord] : new[] { discord, InventedPc.Volanta }, pc.Pc.Asked.Select(r => r.Path).Order());
        // Nothing stays "closing".
        var shown = (await host.State()).TryGetProperty("closing", out var view) && view.ValueKind != JsonValueKind.Null;
        Assert.False(shown, view.ToString());
    }
}
