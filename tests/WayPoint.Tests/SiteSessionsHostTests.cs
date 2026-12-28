using System.Net;
using System.Text.Json;
using WayPoint.Core.Lock;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>
/// SimBrief in the program: its filled page opens in wayPoint's own window, on the screen, after a press of the pilot's. With
/// "Use my browser instead" it opens in their browser, and no window does.
/// </summary>
public sealed class SiteSessionsHostTests
{
    private static string? SimBrief(JsonElement state) =>
        state.TryGetProperty("sessions", out var s) && s.TryGetProperty("simbrief", out var v) ? v.GetString() : null;

    private static JsonElement MakeAsk(JsonElement state) =>
        state.GetProperty("flight").GetProperty("asks").EnumerateArray().First(a => a.GetProperty("id").GetString() == "makePlan");

    [Fact]
    public async Task No_SimBrief_window_opens_without_a_Dispatch()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new QuietSource(), pages: pages);
        await host.SetUp();
        await host.Ok("/api/sessions/check");
        var (status, body) = await host.Post("/api/sessions/simbrief/sign-in", new { });
        Assert.Equal((HttpStatusCode.BadRequest, "unknown-site"), (status, body.Code()));
        Assert.Null(SimBrief(await host.State()));
        Assert.Empty(pages.Windows);
    }

    /// <summary>Sign in and Check sign-in in the VATSIM account: only where wayPoint files.</summary>
    [Fact]
    public async Task The_VATSIM_accounts_press_opens_its_sign_in_window()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new QuietSource(), pages: pages);
        await VatsimRouteTests.SetUp(host);
        var off = (await host.Post("/api/sessions/vatsim/sign-in", new { })).Item2;
        Assert.Equal(("filing-off", "Switch filing on in Flows first."), (off.Code(), off.GetProperty("error").GetProperty("message").GetString()));
        // With the whole plugin off the route refuses it, and so does the worker, where the switch was just turned: with the place that has it.
        Task Use(bool on) => Plugins.PluginSwitchHostTests.Use(host, "vatsim", on);
        await Use(false);
        Assert.Equal("not-in-use", (await host.Post("/api/sessions/vatsim/sign-in", new { })).Item2.Code());
        Assert.Equal(CommandResult.PluginOff, (await host.Worker.SignInAsync("vatsim")).Result);
        await Use(true);
        await host.Setup("vatsim/window", new { on = true });
        await host.Command((_, _) => true);
        Assert.DoesNotContain(pages.Windows, w => w.Fronts > 0);
        await host.Ok("/api/sessions/vatsim/sign-in");
        Assert.Contains(pages.Windows, w => w.Request.Start.AbsolutePath == "/pilots/flightplan" && !w.Closed && w.Fronts > 0);
        // Two names and nothing else: the address is wayPoint's own, never the caller's.
        var open = pages.Windows.Count;
        foreach (var other in new[] { "simbrief", "VATSIM", "0", "my.vatsim.net", "example.com", "https%3A%2F%2Fexample.com" })
            Assert.Equal("unknown-site", (await host.Post($"/api/sessions/{other}/sign-in", new { })).Item2.Code());
        Assert.Equal(open, pages.Windows.Count);
    }

    /// <summary>The airline's address is the one in memory: a settings file that is held, or damaged, is not even looked at.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_airline_s_press_opens_its_window_whatever_the_settings_file_does(bool held)
    {
        using var folder = new TempFolder();
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new QuietSource(), folder: folder, pages: pages);
        await host.SetUp();
        await host.Setup("airline", new { value = "https://airline.example" });
        await host.Command((_, _) => true);
        var file = Path.Combine(folder.Path, "replay", "settings.json");
        if (!held) File.WriteAllText(file, "{");
        var logged = host.Log.Count;
        using (var lockedOut = held ? new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null)
            await host.Ok("/api/sessions/vamsys/sign-in");
        var window = Assert.Single(pages.Windows);
        Assert.Equal(("/phoenix/flight-center/routes", 1), (window.Request.Start.AbsolutePath, window.Fronts));
        // Read, it would have been renamed, or said to be unreadable.
        if (!held) Assert.Equal("{", File.ReadAllText(file));
        Assert.DoesNotContain(host.Log.Skip(logged), l => l.Contains("settings file", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Dispatch_opens_SimBriefs_filled_page_in_the_window_and_nothing_in_the_browser()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new QuietSource(), pages: pages);
        await host.SetUp();
        var state = await host.Ok("/api/flights", Calls.Offline);
        var page = Assert.Single(pages.Windows).Request.Start;
        Assert.Equal("/options/custom", page.AbsolutePath);
        Assert.Contains("orig=XEXA", page.Query);
        Assert.Contains("dest=XEXB", page.Query);
        Assert.Contains("static_id=wp_", page.Query);
        Assert.Equal(1, pages.Window.Fronts);
        Assert.Empty(host.Opener.Opened);
        Assert.StartsWith("SimBrief is filled in.", MakeAsk(state).GetProperty("line").GetString());
        // Open SimBrief again: the same window comes forward.
        await host.Ok($"/api/flights/{state.GetProperty("flight").GetProperty("id").GetString()}/plan/open");
        Assert.Equal((1, 2, 1), (pages.Windows.Count, pages.Window.Fronts, pages.Window.Agains));
        Assert.Empty(host.Opener.Opened);
    }

    [Fact]
    public async Task Use_my_browser_instead_closes_the_window_opens_the_same_page_outside_and_is_remembered()
    {
        using var folder = new TempFolder();
        var pages = new ScriptedPages();
        await using (var host = await Host.Start(new QuietSource(), folder: folder, pages: pages))
        {
            await host.SetUp();
            await host.Ok("/api/flights", Calls.Offline);
            var address = pages.Window.Request.Start;
            // The notice's own choice, as the window tells it.
            pages.Window.Request.Browser!();
            var state = await host.Until(_ => host.Opener.Opened.Count == 1);
            Assert.Equal(address.Query, host.Opener.Opened[0].Query);
            Assert.True(pages.Window.Closed);
            Assert.StartsWith("SimBrief is open in your browser", MakeAsk(await host.State()).GetProperty("line").GetString());
            Assert.Equal(CommandResult.Ok, (await host.Cancel(state.GetProperty("flight").GetProperty("id").GetString()!)).Result);
        }
        var later = new ScriptedPages();
        await using var again = await Host.Start(new QuietSource(), folder: folder, pages: later);
        var next = await again.Ok("/api/flights", Calls.Offline);
        Assert.Empty(later.Windows);
        Assert.Single(again.Opener.Opened);
        // And from the flight's own button, with the switch back off, it works the same.
        await again.Cancel(next.GetProperty("flight").GetProperty("id").GetString()!);
        await again.Setup("simbrief/browser", new { on = false });
        var third = await again.Ok("/api/flights", Calls.Offline);
        Assert.Single(later.Windows);
        await again.Ok($"/api/flights/{third.GetProperty("flight").GetProperty("id").GetString()}/plan/browser");
        Assert.Equal(2, again.Opener.Opened.Count);
        Assert.True(later.Window.Closed);
    }

    [Fact]
    public async Task With_the_switch_off_the_window_opens_and_nothing_is_pressed()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new QuietSource(), pages: pages, windows: pages.Clock);
        await host.SetUp();
        await host.Setup("simbrief/make", new { on = false });
        var state = await host.Ok("/api/flights", Calls.Offline);
        Assert.StartsWith("SimBrief is filled in. Press Generate it in SimBrief, then Generate Flight there", MakeAsk(state).GetProperty("line").GetString());
        await host.Pass(10);
        await host.Rounds();
        Assert.Equal(0, pages.Window.Clicks);
        Assert.DoesNotContain(pages.Window.Commands, c => c.EndsWith('!'));
    }

    [Fact]
    public async Task Use_this_plan_takes_the_plan_already_made_and_never_opens_SimBrief()
    {
        await using var host = await Host.Start(new QuietSource(), pages: new ScriptedPages());
        await host.SetUp();
        await host.Ok("/api/plan/check");
        var plan = (await host.Until(s => s.TryGetProperty("offer", out var o) && o.TryGetProperty("plan", out var p)
            && p.ValueKind == JsonValueKind.Object)).GetProperty("offer").GetProperty("plan");
        await host.Ok("/api/flights", new { scenario = Tools.SimBriefOffline, from = plan.GetProperty("from").GetString(), to = plan.GetProperty("to").GetString(),
            registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00", planId = plan.GetProperty("id").GetString() });
        await host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
        Assert.Empty(host.Opener.Opened);
    }

    [Fact]
    public async Task A_locked_PC_refuses_the_check()
    {
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new QuietSource(), pages: pages);
        await host.SetUp();
        var pin = Pins.NewPin();
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(pin, null, null)).Result);
        host.Lock.LockAll();
        var (status, _) = await host.Post("/api/sessions/check", new { });
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Empty(pages.Windows);
    }
}
