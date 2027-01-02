using WayPoint.Core.Booking;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Closing;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Network;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plans;
using WayPoint.Core.Replay;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;
using WayPoint.Core.NetworkClient;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

internal static class Calls
{
    public static async Task<(HttpStatusCode Status, JsonElement Body)> Post(this Host host, string path, object? body = null)
    {
        using var response = await host.Http.PostAsync(path, body is null ? null : JsonContent.Create(body));
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    public static async Task<JsonElement> Ok(this Host host, string path, object? body = null)
    {
        var (status, answer) = await host.Post(path, body);
        Assert.True(status == HttpStatusCode.OK, $"{path}: {answer}");
        return answer;
    }

    public static async Task<JsonElement> Until(this Host host, Func<JsonElement, bool> done, int seconds = 90)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            var state = await host.State();
            if (done(state)) return state;
            await Task.Delay(50);
        }
        throw new TimeoutException((await host.State()).ToString());
    }

    /// <summary>
    /// Waits for what is only there for a while in the flight: it stands at its next stand at the latest and goes on only once this
    /// was seen. What never comes fails here, and the flight does not go on.
    /// </summary>
    public static async Task<JsonElement> SeenBeforeGoingOn(this Host host, GatedSource source, string what, Func<JsonElement, bool> done, int seconds = 90)
    {
        JsonElement state;
        try { state = await host.Until(done, seconds); }
        catch (TimeoutException e) { throw new TimeoutException($"Not seen within {seconds} s, with the flight at {source.Clock.GetUtcNow():HH:mm:ss}: {what}. The program's last lines: {string.Join(" | ", host.Log.TakeLast(12))}. {e.Message}", e); }
        source.GoOn();
        return state;
    }

    public static string Code(this JsonElement body) => body.GetProperty("error").GetProperty("code").GetString()!;

    public static string Ask(this JsonElement flight, string id) => flight.GetProperty("asks").EnumerateArray()
        .Where(a => a.GetProperty("id").GetString() == id).Select(a => a.GetProperty("state").GetString()!).SingleOrDefault() ?? "none";

    /// <summary>Posts to setup as a page does: with the version of the setup it has just read.</summary>
    public static async Task<JsonElement> Setup(this Host host, string step, object body)
    {
        var sent = JsonSerializer.SerializeToNode(body)!;
        sent["version"] = (await host.Http.GetFromJsonAsync<JsonElement>("/api/setup")).GetProperty("version").GetString();
        return await host.Ok($"/api/setup/{step}", sent);
    }

    public static async Task SetUp(this Host host)
    {
        await host.Setup("scenarios", new { scenarios = new[] { "simbriefOffline", "justFly" } });
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "gsx", "any2gsx", "activeSky" } });
        await host.Setup("simbrief", new { value = "example-pilot", from = "firstRun" });
        await host.Setup("done", new { later = false });
        await host.Setup("vatsim/window", new { on = false });
        await host.Setup("vpilot/connect", new { on = false });
    }

    /// <summary>A flight without a plan: nothing holds its programs and apps.</summary>
    public static readonly object Free = new { scenario = "justFly", from = "XEXA" };

    public static readonly object Offline = new { scenario = "simbriefOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00" };

    public static bool ReadIdle(JsonElement s) =>
        s.GetProperty("flight").GetProperty("planRead").GetProperty("state").GetString() == "idle";

    public static List<string> Reasons(this Host host) => host.Log.Select(l => Regex.Match(l, "^SimBrief read: (\\w+)"))
        .Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();
}

public class FakeRunTests
{
    [Fact]
    public async Task Example_flight_with_the_fixture_plan_from_Start_to_Done()
    {
        // It stands at 10:01:50 until the test has seen the plan in the aircraft: that is told until the first engine runs, at 10:02:00.
        var source = new GatedSource(40, stands: [110]);
        await using var host = await Host.Start(source);
        await host.SetUp();
        Assert.Equal(["FirstRunProof"], host.Reasons());

        await host.Ok("/api/flights", Calls.Offline);
        var state = await host.Until(Calls.ReadIdle);
        var id = state.GetProperty("flight").GetProperty("id").GetString()!;

        await host.Until(s => s.GetProperty("flight").GetProperty("loading").GetProperty("any2Gsx").GetProperty("answering").GetBoolean());

        // Dispatch opened SimBrief in the browser, and nothing is read before the press.
        Assert.Equal(0, host.SimBrief.IdReads);
        await host.PlanMade(id);
        // Dispatch opened SimBrief in the browser; Open SimBrief again opens it once more.
        Assert.Equal(2, host.Opener.Opened.Count);
        Assert.Contains($"static_id={SimBriefAddress.StaticId(id)}", host.Opener.Opened[^1].Query);

        await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
        state = await host.Until(s => s.GetProperty("flight").GetProperty("plan").ValueKind != JsonValueKind.Null);
        Assert.Equal("seen", state.GetProperty("flight").Ask("makePlan"));

        // The replay loads the flight at once, which discards and re-holds it: the plan and the asks must stay.
        source.Release();
        // At 40x the replay is out of Prepare between two 5 s polls, so the test polls as it goes.
        state = await host.SeenBeforeGoingOn(source, "the aircraft at the origin and the plan current in it", s =>
        {
            host.PollLocal().GetAwaiter().GetResult();
            return s.GetProperty("flight").Ask("loadAtOrigin") == "seen"
                && s.GetProperty("flight").GetProperty("planRead").TryGetProperty("status", out var status)
                && status.GetProperty("state").GetString() == "current";
        });
        var flight = state.GetProperty("flight");
        Assert.Equal((id, "seen", "seen"), (flight.GetProperty("id").GetString()!, flight.Ask("makePlan"), flight.Ask("loadAtOrigin")));
        Assert.Equal(8, flight.GetProperty("plan").GetProperty("fixes").GetArrayLength());
        state = await host.Until(s => s.GetProperty("flight").GetProperty("loading").GetProperty("boarding").GetProperty("state").GetString() == "done");

        state = await host.Until(s => s.GetProperty("flight").GetProperty("status").GetString() == "completed"
            && s.GetProperty("recorder").GetProperty("state").GetString() == "idle", 150);
        Assert.Equal("XEXB", state.GetProperty("flight").GetProperty("start").GetProperty("to").GetString());
        Assert.NotEqual(JsonValueKind.Null, state.GetProperty("flight").GetProperty("place").ValueKind);

        var debrief = await host.Http.GetFromJsonAsync<JsonElement>($"/api/flights/{id}/debrief");
        var plan = debrief.GetProperty("plan");
        Assert.Equal(JsonValueKind.String, plan.GetProperty("times").GetProperty("offBlocks").ValueKind);
        Assert.Equal(44, plan.GetProperty("durations").GetProperty("blockMin").GetInt32());
        Assert.Equal(JsonValueKind.String, debrief.GetProperty("figures").GetProperty("onBlocksAt").ValueKind);
        await host.Ok($"/api/flights/{id}/done");

        // The Save of the name and the pilot's press, and nothing else.
        Assert.Equal(["FirstRunProof", "MadeThePlan"], host.Reasons());
        Assert.Equal((2, 1), (host.SimBrief.Requests, host.SimBrief.IdReads));
        Assert.DoesNotContain(host.Log, line => line.Contains("example-pilot") || line.Contains(SimBriefAddress.StaticId(id)));
    }

    [Fact]
    public async Task After_earlier_fake_flights_the_approach_flight_has_a_landing_score()
    {
        // Played at the pace the worker takes it: a replay at 600x floods its queue on a busy PC.
        var source = new PumpedSource();
        await using var host = await Host.Start(source, history: 3);
        await host.SetUp();
        await host.Ok("/api/flights", Calls.Offline);
        var id = (await host.State()).GetProperty("flight").GetProperty("id").GetString()!;
        var state = await host.Fly(source, Flown.Fixture("example-flight-approach.jsonl"), s => s.GetProperty("flight").GetProperty("status").GetString() == "completed"
            && s.GetProperty("recorder").GetProperty("state").GetString() == "idle");

        Assert.Contains("example-history-1", state.GetProperty("recent").GetRawText());
        var debrief = await host.Http.GetFromJsonAsync<JsonElement>($"/api/flights/{id}/debrief");
        Assert.Equal("scored", debrief.GetProperty("landing").GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, debrief.GetProperty("first").ValueKind);
        Assert.Equal(4, debrief.GetProperty("type").GetProperty("number").GetInt32());
    }

    [Fact]
    public async Task A_fake_run_reads_nothing_on_ticks()
    {
        var source = new GatedSource(60);
        await using var host = await Host.Start(source);
        await host.SetUp();
        await host.Ok("/api/flights", Calls.Offline);
        await host.Until(Calls.ReadIdle);
        source.Release();
        // 360 s of the flight, counted on its own clock: a wait on the PC's clock could end before the flight has begun.
        await host.Until(_ => host.Latest.Sim.LastSampleAt >= At(360));
        // The worker's rounds come on the PC's clock and may have been held up; these have been taken when they return.
        for (var i = 0; i < 6; i++) await host.Rounds();
        Assert.Equal(["FirstRunProof"], host.Reasons());
        Assert.Equal(1, host.SimBrief.Requests);
    }
}

public class OpenSimBriefValuesTests
{
    private static async Task<Uri> Pressed(SimSample sample, bool online = false)
    {
        var source = new PumpedSource();
        source.Hand.Advance(Example().StartUtc - source.Hand.GetUtcNow());
        await using var host = await Host.Start(source);
        // The route tests' setup saves a VATSIM ID, so the address can be shown to be free of it; host.SetUp() saves none.
        await VatsimRouteTests.SetUp(host);
        await host.Setup("scenarios", new { scenarios = new[] { "simbriefOffline", "simbriefVatsim", "justFly" } });
        Assert.Equal("saved", (await host.State()).GetProperty("setup").GetProperty("vatsim").GetString());
        var sink = await source.Sink;
        var body = online
            ? new { scenario = "simbriefVatsim", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "", departureTime = "11:00" }
            : new { scenario = "simbriefOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "", departureTime = "11:00" };
        var id = (await host.Ok("/api/flights", body)).GetProperty("flight").GetProperty("id").GetString()!;
        var at = source.Hand.GetUtcNow();
        foreach (var signal in new SimSignal[] { new SimConnected(at, "MSFS 2024"), new SimFlightLoaded(at, false, true), new SimRunning(at, true), new SimSampled(at, sample) })
            sink.TryWrite(signal);
        // The pick makes type known at once; the sample is what is waited for.
        await host.Until(s => s.GetProperty("sim").GetProperty("flightLoaded").GetBoolean());
        await host.PlanMade(id);
        // The first is Dispatch's own, made before the sim said anything.
        Assert.Equal(2, host.Opener.Opened.Count);
        var opened = host.Opener.Opened[^1];
        // Neither identifier is ever in the address.
        Assert.DoesNotContain("example-pilot", opened.AbsoluteUri);
        Assert.DoesNotContain("userid", opened.AbsoluteUri);
        // The VATSIM ID, saved in this run, never goes into the address (I-7), offline or on the network.
        Assert.DoesNotContain(NetFacts.Cid, opened.AbsoluteUri);
        Assert.Contains(host.Log, line => line.StartsWith("Would open https://dispatch.simbrief.com"));
        return opened;
    }

    [Fact]
    public async Task With_the_aircraft_loaded_the_address_carries_its_values_and_nothing_is_opened_but_logged()
    {
        var sample = Example().Signals().OfType<SimSampled>().First().Sample;
        var opened = await Pressed(sample);
        Assert.Equal("?orig=XEXA&dest=XEXB&type=XTWN&reg=X-EXMP&airline=XMP&fltnum=123&callsign=XMP123&deph=11&depm=00&static_id=" + opened.Query.Split("static_id=")[1], opened.Query);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_saved_VATSIM_ID_is_not_in_the_address_offline_or_online(bool online)
    {
        var opened = await Pressed(Example().Signals().OfType<SimSampled>().First().Sample, online);
        Assert.DoesNotContain(NetFacts.Cid, opened.Query);
    }

    [Fact]
    public async Task With_a_registration_and_radio_name_that_cant_be_told_those_are_absent()
    {
        var opened = await Pressed(ExampleCantTell().Signals().OfType<SimSampled>().First().Sample);
        // The picked aircraft is passed on; the sim's airline and number are not, as they can't be tied to it.
        Assert.Contains("type=XTWN&reg=X-EXMP&deph=11&depm=00", opened.Query);
        Assert.DoesNotContain("fltnum=", opened.Query);
        Assert.DoesNotContain("airline=", opened.Query);
        Assert.DoesNotContain("callsign=", opened.Query);
    }
}

public class OpenSimBriefSimOffTests
{
    [Fact]
    public async Task With_the_sim_off_the_address_carries_the_pilots_choices()
    {
        await using var host = await Host.Start(new QuietSource());
        await host.SetUp();
        var body = new { scenario = "simbriefOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "XMP123", departureTime = "11:00" };
        var id = (await host.Ok("/api/flights", body)).GetProperty("flight").GetProperty("id").GetString()!;
        await host.PlanMade(id);
        // The first is Dispatch's own, made before the sim said anything.
        Assert.Equal(2, host.Opener.Opened.Count);
        var opened = host.Opener.Opened[^1];
        Assert.Equal("?orig=XEXA&dest=XEXB&type=XTWN&reg=X-EXMP&airline=XMP&fltnum=123&callsign=XMP123&deph=11&depm=00&static_id=" + opened.Query.Split("static_id=")[1], opened.Query);
    }
}

public class SetupRouteTests
{
    [Fact]
    public async Task Only_the_setup_answers_carry_the_identifier()
    {
        await using var host = await Host.Start(new QuietSource());
        await host.SetUp();
        var view = await host.Http.GetFromJsonAsync<JsonElement>("/api/setup");
        Assert.Equal("example-pilot", view.GetProperty("identifier").GetString());
        Assert.Equal("XEXA", view.GetProperty("proof").GetProperty("from").GetString());
        Assert.DoesNotContain("example-pilot", (await host.State()).GetRawText());
        using var socket = await host.Socket();
        Assert.DoesNotContain("example-pilot", (await Host.Read(socket)).GetRawText());
    }

    [Fact]
    public async Task A_save_reads_once_and_an_unreadable_answer_keeps_the_identifier()
    {
        await using var host = await Host.Start(new QuietSource());
        var view = await host.Setup("simbrief", new { value = "0000000", from = "connections" });
        Assert.Equal(["ConnectionsSave"], host.Reasons());
        Assert.Equal("saved", view.GetProperty("simbrief").GetString());
        Assert.Equal(1, host.SimBrief.Reads);
    }

    [Theory]
    [InlineData("/api/setup/scenarios", """{"scenarios":["cargo"]}""", 400, "unknown-scenario")]
    [InlineData("/api/setup/tools", """{"ticked":["notatool"]}""", 400, "unknown-tool")]
    [InlineData("/api/setup/closing", "{}", 400, "bad-request")]
    [InlineData("/api/setup/closing/tool", """{"id":"gsx"}""", 400, "bad-request")]
    [InlineData("/api/setup/closing/tool", """{"id":"msfs2024","close":true}""", 400, "unknown-tool")]
    [InlineData("/api/setup/closing", """{"on":true,"version":"old"}""", 409, "setup-changed")]
    [InlineData("/api/setup/briefing", "{}", 400, "bad-request")]
    [InlineData("/api/setup/briefing", """{"on":true,"version":"old"}""", 409, "setup-changed")]
    [InlineData("/api/setup/charts", "{}", 400, "bad-request")]
    [InlineData("/api/setup/charts", """{"on":false,"version":"old"}""", 409, "setup-changed")]
    [InlineData("/api/setup/window", "{}", 400, "bad-request")]
    [InlineData("/api/setup/window", """{"on":true,"version":"old"}""", 409, "setup-changed")]
    [InlineData("/api/setup/notifications/sound", "{}", 400, "bad-request")]
    [InlineData("/api/setup/notifications/sound", """{"on":false,"version":"old"}""", 409, "setup-changed")]
    [InlineData("/api/setup/notifications", """{"sound":false}""", 400, "bad-request")]
    [InlineData("/api/setup/pegasus", "{}", 400, "bad-request")]
    [InlineData("/api/setup/pegasus", """{"on":true,"version":"old"}""", 409, "setup-changed")]
    [InlineData("/api/setup/pegasus/submit", "{}", 400, "bad-request")]
    [InlineData("/api/setup/pegasus/submit", """{"on":true,"version":"old"}""", 409, "setup-changed")]
    [InlineData("/api/setup/simbrief", """{"value":"two words","from":"connections"}""", 400, "bad-identifier")]
    [InlineData("/api/setup/simbrief", """{"value":"x","from":"timer"}""", 400, "bad-identifier")]
    [InlineData("/api/flights", """{"scenario":"simbriefOffline","from":"XEXA","to":"XEXB"}""", 409, "setup-needed")]
    [InlineData("/api/flights/x/next", "{}", 409, "not-completed")]
    [InlineData("/api/flights/x/plan/open", "{}", 409, "not-plan-flight")]
    [InlineData("/api/flights/x/plan/read", """{"reason":"made"}""", 409, "not-plan-flight")]
    [InlineData("/api/flights/x/plan/read", """{"reason":"timer"}""", 409, "read-refused")]
    [InlineData("/api/flights/x/plan/use-airports", """{"requestId":"1","from":"XEXA","to":"XEXB"}""", 409, "not-plan-flight")]
    [InlineData("/api/setup/starting", "{}", 400, "bad-request")]
    [InlineData("/api/setup/starting/tool", """{"id":"gsx","start":true}""", 400, "unknown-tool")]
    [InlineData("/api/setup/starting/tool", """{"id":"any2gsx","start":false}""", 400, "unknown-tool")]
    [InlineData("/api/setup/starting/tool", """{"id":"C:\\Tools\\vPilot.exe","start":true}""", 400, "unknown-tool")]
    [InlineData("/api/setup/starting/tool", """{"id":"steam://rungameid/1","start":true}""", 400, "unknown-tool")]
    [InlineData("/api/setup/starting/tool", """{"id":"vpilot"}""", 400, "bad-request")]
    [InlineData("/api/setup/starting", """{"on":false,"version":"old"}""", 409, "setup-changed")]
    [InlineData("/api/flights/x/asks/startMsfs/done", "{}", 404, "no-ask")]
    [InlineData("/api/flights/x/asks/makePlan/skip", "{}", 404, "no-ask")]
    [InlineData("/api/flights/x/asks/other/done", "{}", 404, "no-ask")]
    public async Task A_refusal_has_its_status_and_changes_nothing(string path, string body, int status, string code)
    {
        await using var host = await Host.Start(new QuietSource());
        async Task<string> Now() => (await host.Http.GetFromJsonAsync<JsonElement>("/api/setup")).GetRawText()
            + (await host.State()).GetProperty("flight").GetRawText();
        var before = await Now();
        using var response = await host.Http.PostAsync(path, new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal((status, code), ((int)response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonElement>()).Code()));
        Assert.Equal(before, await Now());
        Assert.Equal(0, host.SimBrief.Reads);
    }

    [Fact]
    public async Task An_extra_member_such_as_a_path_changes_nothing_and_is_stored_nowhere()
    {
        await using var host = await Host.Start(new QuietSource());
        await host.Setup("tools", new { ticked = new[] { "vpilot" } });
        await host.Setup("starting/tool", new { id = "vpilot", start = true, path = @"C:\Somewhere\other.exe" });
        Assert.DoesNotContain("Somewhere", File.ReadAllText(Path.Combine(host.DataFolder, "replay", "settings.json")));
    }

    [Fact]
    public async Task Keep_on_top_is_off_until_switched_and_a_stale_write_leaves_the_file_as_it_was()
    {
        await using var host = await Host.Start(new QuietSource());
        var view = await host.Http.GetFromJsonAsync<JsonElement>("/api/setup");
        Assert.False(view.GetProperty("window").GetProperty("onTop").GetBoolean());
        var saved = await host.Setup("window", new { on = true });
        Assert.True(saved.GetProperty("window").GetProperty("onTop").GetBoolean());
        var again = await host.Http.GetFromJsonAsync<JsonElement>("/api/setup");
        Assert.True(again.GetProperty("window").GetProperty("onTop").GetBoolean());
        // The two switches of the window leave each other alone.
        Assert.True(again.GetProperty("window").GetProperty("keepAwake").GetBoolean());
        var asleep = (await host.Setup("window", new { keepAwake = false })).GetProperty("window");
        Assert.Equal((true, false), (asleep.GetProperty("onTop").GetBoolean(), asleep.GetProperty("keepAwake").GetBoolean()));

        var stays = (await host.Setup("window", new { closeToTray = false })).GetProperty("window");
        Assert.Equal((true, false, false), (stays.GetProperty("onTop").GetBoolean(), stays.GetProperty("keepAwake").GetBoolean(), stays.GetProperty("closeToTray").GetBoolean()));
        var starts = (await host.Setup("window", new { startWithWindows = true })).GetProperty("window");
        Assert.Equal((true, false), (starts.GetProperty("startWithWindows").GetBoolean(), starts.GetProperty("closeToTray").GetBoolean()));
        Assert.False((await host.Setup("notifications/sound", new { on = false })).GetProperty("notifications").GetProperty("sound").GetBoolean());

        var file = Path.Combine(host.DataFolder, "replay", "settings.json");
        var before = File.ReadAllText(file);
        using var refused = await host.Http.PostAsJsonAsync("/api/setup/window", new { on = false, version = view.GetProperty("version").GetString() });
        Assert.Equal((HttpStatusCode.Conflict, "setup-changed"), (refused.StatusCode, (await refused.Content.ReadFromJsonAsync<JsonElement>()).Code()));
        Assert.Equal(before, File.ReadAllText(file));
    }

    [Fact]
    public async Task The_setup_posts_are_guarded()
    {
        await using var host = await Host.Start(new QuietSource());
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/setup/done");
        request.Headers.Add("Origin", "http://example.com");
        using var response = await host.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}

public sealed class WiringTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Fake_wiring_uses_only_fixture_clients_and_the_recording_opener()
    {
        var options = AppOptions.Parse(["--sim", "fake", "--fixture", ExamplePath, "--data", _folder.Path]);
        var s = Services.Build(options, Example(), _ => { });
        Assert.Equal(
            [typeof(ReplaySimSource), typeof(FixturePlans), typeof(WayPoint.Core.Plugins.FixtureLoopback), typeof(FixedProgramDetector),
                typeof(ScriptedToolWatch), typeof(RecordingUrlOpener), typeof(JsonSettingsStore), typeof(PluginNetwork), typeof(AskConnector), typeof(FixtureAircraft), typeof(FixtureProgramLog),
                typeof(ScriptedToolWatch), typeof(ScriptedToolCloser),
                typeof(WebViewPageHost), typeof(WayPoint.Core.Plans.PlanWindow), typeof(FakePlanPage),
                typeof(ScriptedToolWatch), typeof(ScriptedToolStarter), typeof(ScriptedTracker), typeof(WayPoint.Core.Pages.SiteSessions), typeof(WayPoint.Core.Network.FilingWindow), typeof(ScriptedClient),
                typeof(WindowsHomeNetwork), typeof(WindowsFirewallCheck), typeof(WayPoint.Core.RealWorld.KeyedPluginSource), typeof(WayPoint.Core.RealWorld.FreePluginSource)],
            new object[] { s.Sim, s.Plans, s.Loopback, s.Detector, s.Watch, s.Opener, s.Settings, s.Networks("vatsim")!, s.Connector, s.Installed, s.Tracking[0].Log,
                s.ClosingWatch, s.Closer, s.Pages, s.HandOver, s.FakePage!, s.StartingWatch, s.Starter, s.TrackerWindow, s.Sessions, s.Filing, s.Client, s.Network, s.Firewall, s.KeyedFlights, s.FreeFlights }.Select(x => x.GetType()));
        Assert.True(s.Booking is BookingWindow && s.Lists is WayPoint.Core.Booking.Lists.AirlineListWindow && s.AirlineEvents is WayPoint.Core.Events.AirlineEventsWindow);
        Assert.NotNull(s.FakeNetwork);
        // Neither wayPoint's own version nor a project is asked for, and the list of the apps' versions is the example's own.
        Assert.True(s.Latest is null && s.AppProjects is null && s.AppVersions is WayPoint.Core.Apps.ExampleVersions);
        // One watch for all, so a started program is seen.
        Assert.Same(s.Watch, s.ClosingWatch);
        Assert.Same(s.Watch, s.StartingWatch);
        // The pilot's apps are invented too.
        Assert.All(new object[] { s.Apps.Sources, s.Apps.Files, s.Apps.Watch, s.Apps.Starter, s.Apps.Closer, s.Apps.Picker, s.Apps.Versions },
            x => Assert.IsType<WayPoint.Core.Apps.FixedApps>(x));
        Assert.Same(s.Watch, s.Apps.Programs);
        // The package for the sim's tablet is held in memory, and no window asks for a folder.
        var tablet = s.Tablet(() => null);
        Assert.All(new object[] { tablet.Package, tablet.Picker }, x => Assert.IsType<HeldTabletPackage>(x));
    }

    [Fact]
    public void Real_wiring_is_chosen_only_by_sim_real()
    {
        var s = Services.Build(AppOptions.Parse(["--sim", "real", "--data", _folder.Path]), null, _ => { });
        Assert.Equal(
            [typeof(SimLinkSource), typeof(PluginPlans), typeof(WayPoint.Core.Plugins.LocalLoopback), typeof(WindowsProgramDetector),
                typeof(ProcessWatch), typeof(ShellUrlOpener), typeof(JsonSettingsStore), typeof(PluginNetwork), typeof(AskConnector), typeof(CommunityAircraft), typeof(DailyLogFiles),
                typeof(ProcessWatch), typeof(WindowsToolCloser),
                typeof(WebViewPageHost), typeof(WayPoint.Core.Plans.PlanWindow), typeof(ProcessWatch), typeof(WindowsToolStarter), typeof(PluginTrackerWindow), typeof(WayPoint.Core.Pages.SiteSessions), typeof(WayPoint.Core.Network.FilingWindow), typeof(ClientPipe), typeof(CompanionFolder),
                typeof(WindowsHomeNetwork), typeof(WindowsFirewallCheck), typeof(WayPoint.Core.RealWorld.KeyedPluginSource), typeof(WayPoint.Core.RealWorld.FreePluginSource)],
            new object[] { s.Sim, s.Plans, s.Loopback, s.Detector, s.Watch, s.Opener, s.Settings, s.Networks("vatsim")!, s.Connector, s.Installed, s.Tracking[0].Log,
                s.ClosingWatch, s.Closer, s.Pages, s.HandOver, s.StartingWatch, s.Starter, s.TrackerWindow, s.Sessions, s.Filing, s.Client, s.PluginFolder!, s.Network, s.Firewall, s.KeyedFlights, s.FreeFlights }.Select(x => x.GetType()));
        Assert.Same(s.Networks("vatsim"), s.History);
        Assert.Null(s.FakeNetwork);
        Assert.IsType<WayPoint.Core.Updates.AppVersionsFile>(s.AppVersions);
        Assert.IsType<WayPoint.Core.Apps.ProjectReleases>(s.AppProjects);
        Assert.IsType<WindowsAppVersions>(s.Apps.Versions);
        // One process list for both.
        Assert.Same(s.Watch, s.ClosingWatch);
        Assert.Null(s.FakePage);
        var tablet = s.Tablet(() => null);
        Assert.Equal([typeof(TabletPackage), typeof(WindowsCommunityPicker)], new object[] { tablet.Package, tablet.Picker }.Select(x => x.GetType()));
        Assert.True(s.Booking is BookingWindow && s.Lists is WayPoint.Core.Booking.Lists.AirlineListWindow && s.AirlineEvents is WayPoint.Core.Events.AirlineEventsWindow);
        Assert.Null(s.FakeBooking);
        Assert.Equal(
            [typeof(WindowsAppSources), typeof(WindowsAppSources), typeof(ProcessWatch), typeof(WindowsToolStarter), typeof(WindowsToolCloser),
                typeof(WindowsAppPicker), typeof(ProcessWatch)],
            new object[] { s.Apps.Sources, s.Apps.Files, s.Apps.Watch, s.Apps.Starter, s.Apps.Closer, s.Apps.Picker, s.Apps.Programs }
                .Select(x => x.GetType()));
    }

    [Fact]
    public void The_window_is_named_in_one_file_and_knows_nothing_of_the_planner()
    {
        Only(@"Microsoft\.Web\.WebView2", "WebViewPageHost.cs", "DesktopWindow.cs");
        // Each window keeps its own browser profile, and neither is ever committed.
        var ignored = File.ReadAllText(Path.Combine(Root(), ".gitignore"));
        Assert.Contains(DesktopWindow.ProfileName + "/", ignored);
        Only(@"identity\.api\.navigraph\.com", "SimBriefAddress.cs", "Manifest.cs");
        var generic = Sources().Where(f => f.Name is "WebViewPageHost.cs" or "PageRules.cs" or "IPageWindowHost.cs").ToList();
        Assert.Equal(3, generic.Count);
        Assert.All(generic, f => Assert.DoesNotMatch("(?i)simbrief|navigraph", f.Text));
        Assert.Contains("window-profile/", File.ReadAllLines(Path.Combine(Root(), ".gitignore")));
        Assert.Equal("window-profile", WebViewPageHost.ProfileName);
    }

    [Theory]
    [InlineData("all-start")]
    [InlineData("already-running")]
    [InlineData("doesnt-come")]
    [InlineData("needs-admin")]
    [InlineData("sim-slow")]
    [InlineData("running")]
    public async Task Each_starting_script_is_read_by_the_fake_wiring(string name)
    {
        var options = AppOptions.Parse(["--sim", "fake", "--fixture", ExamplePath, "--data", _folder.Path, "--starting", name]);
        var s = Services.Build(options, Example(), _ => { });
        var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(ExamplePath))!, "starting", name + ".jsonl");
        Assert.True(File.Exists(path));
        var lines = File.ReadAllLines(path).Where(l => l.Length > 0).Select(l => JsonDocument.Parse(l).RootElement).ToList();
        var running = s.StartingWatch.Running([ProgramId.ActiveSky, ProgramId.Msfs2024, ProgramId.VPilot, ProgramId.Pegasus, ProgramId.Gsx]);
        foreach (var tool in new[] { ProgramId.ActiveSky, ProgramId.Msfs2024, ProgramId.VPilot, ProgramId.Pegasus })
            Assert.Equal(lines.Any(l => l.GetProperty("tool").GetString() == tool && l.TryGetProperty("running", out _)), running[tool]);
        Assert.Equal(running[ProgramId.Msfs2024], running[ProgramId.Gsx]);
        var needsAdmin = lines.Any(l => l.GetProperty("tool").GetString() == "vpilot" && l.TryGetProperty("needsAdmin", out _));
        Assert.Equal(needsAdmin ? StartResult.NeedsAdmin : StartResult.Started, await s.Starter.StartAsync(ProgramId.VPilot, default));
    }

    [Theory]
    [InlineData("real", "handled")]
    [InlineData("fake", "nonsense")]
    public void Pegasus_scripts_go_with_the_fake_source_and_a_known_name(string sim, string name) => Assert.Throws<OptionsException>(() =>
        AppOptions.Parse(["--sim", sim, "--fixture", ExamplePath, "--pegasus", name]));

    [Theory]
    [InlineData("other-booking")]
    [InlineData("no-sim")]
    [InlineData("no-flight-view")]
    [InlineData("listed")]
    [InlineData("beta")]
    [InlineData("pilot-first")]
    public void The_new_pegasus_scripts_are_known_names_with_their_files(string name)
    {
        AppOptions.Parse(["--sim", "fake", "--fixture", ExamplePath, "--pegasus", name]);
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(ExamplePath))!, "pegasus", name + ".jsonl")));
    }

    [Theory]
    [InlineData("real", "all-start")]
    [InlineData("fake", "nonsense")]
    public void Starting_goes_with_the_fake_source_and_a_known_name(string sim, string name) => Assert.Throws<OptionsException>(() =>
        AppOptions.Parse(["--sim", sim, "--fixture", ExamplePath, "--starting", name]));

    [Theory]
    [InlineData("real", "--vpilot-drop", "60")]
    [InlineData("real", "--drop-plan", "gone")]
    [InlineData("fake", "--drop-plan", "nonsense")]
    [InlineData("fake", "--vpilot-drop", "-1")]
    public void The_dropped_connection_goes_with_the_fake_source_and_a_known_name(string sim, string name, string value) => Assert.Throws<OptionsException>(() =>
        AppOptions.Parse(["--sim", sim, "--fixture", ExamplePath, name, value]));

    [Theory]
    [InlineData("kept", true, "XAAAB XAAAC XAAAD XAAAE")]
    [InlineData("gone", true, null)]
    [InlineData("other", true, "XAAAB XZZZZ XAAAE")]
    [InlineData("unreadable", false, null)]
    public async Task The_scripted_connection_drops_once_and_shows_the_plan_asked_for_after_the_reconnect(string plan, bool read, string? route)
    {
        var source = new PumpedSource();
        source.Hand.Advance(Example().StartUtc - source.Hand.GetUtcNow());
        var s = Services.Build(AppOptions.Parse(["--sim", "fake", "--fixture", ExamplePath, "--data", _folder.Path, "--vpilot-drop", "60", "--drop-plan", plan]),
            Example(), _ => { }, source);
        s.Settings.Save(Plans.Off with { ConnectForMe = true });
        s.NetworkStarted!(source.Hand.GetUtcNow());
        s.Client.Listen(true);
        source.Hand.Advance(TimeSpan.FromSeconds(50));
        async Task<NetworkRead<NetworkFeed>> Feed()
        {
            // A younger one is the feed read before it.
            source.Hand.Advance(TimeSpan.FromSeconds(15));
            return await s.Networks("vatsim")!.ReadFeedAsync(new("9000001"), default);
        }
        async Task<NetworkPilot?> Pilot() => (await Feed() as NetworkRead<NetworkFeed>.Got)?.Value.Pilots.FirstOrDefault(p => p.Cid == "9000001");

        var ask = new VPilotCommand(true, "XAMPLE1", "XTWN");
        await s.Client.SendAsync(ask, null, () => true, default);
        await VPilotHostTests.Until(() => Task.FromResult(s.Client.State is VPilotState.Connected));
        Assert.Equal("XAAAB XAAAC XAAAD XAAAE", (await Pilot())?.Plan?.Route);
        source.Hand.Advance(TimeSpan.FromSeconds(60));
        Assert.IsType<VPilotState.Disconnected>(s.Client.State);
        Assert.Null(await Pilot());
        await s.Client.SendAsync(ask, null, () => true, default);
        await VPilotHostTests.Until(() => Task.FromResult(s.Client.State is VPilotState.Connected));
        Assert.Equal(read, await Feed() is NetworkRead<NetworkFeed>.Got);
        if (read) Assert.Equal(route, (await Pilot())!.Plan?.Route);
        source.Hand.Advance(TimeSpan.FromSeconds(600));
        Assert.IsType<VPilotState.Connected>(s.Client.State);
    }

    /// <summary>A tool's picture is its maker's: it is read on the pilot's PC and never stored here.</summary>
    [Fact]
    public void No_picture_is_in_the_sources_or_fixtures()
    {
        string[] built = ["bin", "obj", "node_modules", "dist", "wwwroot"];
        var files = new[] { "src", Path.Combine("tests", "fixtures") }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Root(), folder), "*", SearchOption.AllDirectories))
            .Where(f => !Path.GetRelativePath(Root(), f).Split(Path.DirectorySeparatorChar).Any(built.Contains))
            .ToList();
        Assert.True(files.Count > 100, "the scan reaches the sources");
        string[] pictures = [".png", ".ico", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".svg"];
        // The pictures allowed are wayPoint's own diamond: the program, window and tray icon, and the page's home-screen icons.
        string[] own =
        [
            Path.Combine("src", "WayPoint.App", "wayPoint.ico"),
            Path.Combine("src", "web", "public", "icons", "waypoint-192.png"),
            Path.Combine("src", "web", "public", "icons", "waypoint-512.png"),
            Path.Combine("src", "web", "public", "icons", "waypoint-maskable-512.png"),
            Path.Combine("src", "web", "public", "icons", "apple-touch-icon.png"),
        ];
        Assert.All(own, f => Assert.True(File.Exists(Path.Combine(Root(), f)), $"{f} is the allowed mark and must exist"));
        // The skies the gallery puts behind the page: gradients and shapes written by hand, no picture inside, in no build.
        var gallery = Path.Combine("src", "web", "src", "ui", "gallery", "pictures");
        string[] skies = [.. new[] { "bright", "busy", "dark", "evening", "morning" }.Select(name => Path.Combine(gallery, name + ".svg"))];
        Assert.All(skies, f => Assert.DoesNotMatch("(?i)<image|<use|<foreignObject|href|url\\((?!#)|data:", File.ReadAllText(Path.Combine(Root(), f))));
        // What the gallery drew of wayPoint's own pages with example data, kept to compare the next drawing with: PNGs of that one folder.
        var shots = Path.Combine("src", "web", "gallery-shots") + Path.DirectorySeparatorChar;
        Assert.DoesNotContain(files, f => Path.GetRelativePath(Root(), f) is var at && pictures.Contains(Path.GetExtension(f).ToLowerInvariant())
            && !own.Contains(at) && !skies.Contains(at) && !(at.StartsWith(shots, StringComparison.Ordinal) && Path.GetExtension(f) == ".png"));
        Assert.DoesNotContain(files, f => Path.GetExtension(f) is ".json" or ".jsonl" or ".ts" or ".tsx" or ".css" or ".cs" or ".html"
            && File.ReadAllText(f).Contains(";base64,iVBOR"));
    }

    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        return root!.FullName;
    }

    private static List<(string Name, string Text)> Sources() =>
        Directory.EnumerateFiles(Path.Combine(Root(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Select(f => (Path.GetFileName(f), File.ReadAllText(f))).ToList();

    private static void Only(string pattern, params string[] files) => Assert.Empty(
        Sources().Where(s => !files.Contains(s.Name) && Regex.IsMatch(s.Text, pattern)).Select(s => s.Name));

    [Fact]
    public void Only_Services_constructs_the_real_clients() => Only(
        @"new (LocalLoopback|WindowsProgramDetector|ShellUrlOpener|ProcessWatch|SimLinkSource|RealHttp|CommunityAircraft|WindowsToolCloser|WebViewPageHost|WindowsToolStarter|WindowsSimStart|OwnWindows|WindowsAppSources|WindowsAppVersions|WindowsAppPicker|WindowsAppFront|ClientPipe|CompanionFolder|TabletPackage|WindowsCommunityPicker|WindowsHomeNetwork|WindowsFirewallCheck|WindowsElevatedClose)\b|\bPluginPc\.Local\b", "Services.cs");

    /// <summary>Behind the files of <see cref="PluginPc.Local"/>, which is the real PC's.</summary>
    [Fact]
    public void Only_the_host_reads_a_program_s_log() => Only(@"new DailyLogFiles\b", "PluginPc.cs");

    /// <summary>The look for the sim is the other place.</summary>
    [Fact]
    public void Only_two_places_open_the_registry_for_programs() => Only(@"new WindowsRegistry\b", "Services.cs", "WindowsProgramDetector.cs");

    /// <summary>Who watches for a crash is told of every wanted end, and the pilot's own exits ask first.</summary>
    [Theory]
    [InlineData("the dialog's Quit", @"CrashLine\.Watch\(log\.Write, \(\) => _splash\?\.End\(\), \(\) => _comeback\?\.Leave\(\)\);")]
    [InlineData("Windows' end", @"tray\.WindowsEnds = \(\) =>\s+\{\s+_comeback\?\.Leave\(\);")]
    [InlineData("the tray's Exit", @"new TrayIcon\(\(\) => window\?\.Open\(\), \(\) => exit\.Press\(\), log\.Write, pin\)")]
    [InlineData("a closed window", @"Exit = \(\) => exit\.Press\(kept: \(\) => window\?\.Open\(\)\)")]
    [InlineData("the apps that start with wayPoint", @"CameBack = options\.Back,")]
    public void An_end_and_a_start_after_a_crash_are_wired(string which, string wired) =>
        Assert.True(Regex.IsMatch(Sources().Single(s => s.Name == "Program.cs").Text, wired), which);

    [Fact]
    public void Only_the_tray_ends_the_program()
    {
        const string ends = @"Application\.Exit|ExitThread|Environment\.(Exit|FailFast)|StopApplication|PostQuitMessage";
        // CrashLine does what Windows Forms did itself on Quit in its crash dialog: the pilot's press, and nothing else there.
        Only(ends, "TrayIcon.cs", "CrashLine.cs");
        Assert.Equal(["Application.Exit", "Environment.Exit"], Regex.Matches(Sources().Single(s => s.Name == "CrashLine.cs").Text, ends).Select(m => m.Value));
        Assert.Single(Regex.Matches(Sources().Single(s => s.Name == "TrayIcon.cs").Text, ends));
        Only(@"Application\.Restart");
        // Exit, an update, a reset and Windows go one way, which first tells the run that watches for a crash.
        Assert.Matches(@"_comeback\?\.Leave\(\);\s+post\(TrayIcon\.End\);", Assert.Single(Sources(), s => s.Name == "Program.cs").Text);
        Only(@"TrayIcon\.End\b", "Program.cs");
        Assert.Single(Regex.Matches(Assert.Single(Sources(), s => s.Name == "Program.cs").Text, @"TrayIcon\.End\b"));
        // With a form the program would end when the form closes.
        // The one form with a loop is the splash: on a background thread of its own, which ends with it and holds no program open.
        Only(@"Application\.Run\((?!\))", "Splash.cs");
        var splash = Sources().Single(s => s.Name == "Splash.cs").Text;
        Assert.Equal(["Application.Run(form)"], Regex.Matches(splash, @"Application\.Run\([^)]*\)").Select(m => m.Value));
        Assert.Equal(["new Thread(splash.Run) { IsBackground = true"], Regex.Matches(splash, @"new Thread\([^,]*").Select(m => m.Value));
        Only(@"Application\.Run", "Program.cs", "Splash.cs");
        // The phone listener stops its own second app, and nothing else.
        Only(@"StopAsync", "Program.cs", "PhoneListener.cs");
    }

    [Fact]
    public void Nothing_starts_or_writes_programs()
    {
        // AppRestart starts wayPoint itself again after a reset.
        Only(@"Process\.Start", "ShellUrlOpener.cs", "TrayIcon.cs", "WindowsToolStarter.cs", "WindowsSimStart.cs", "AppRestart.cs", "WindowsElevatedClose.cs", "BackupService.cs", "Comeback.cs");
        Only(@"CreateProcess", "WindowsBehindStart.cs");
        // Both of them start this run's own file and nothing that is named or looked for.
        Assert.Equal(2, Regex.Matches(Sources().Single(s => s.Name == "Comeback.cs").Text, @"Process\.Start").Count);
        Assert.Equal(["new ProcessStartInfo(program!)", "new ProcessStartInfo(program)"], Regex.Matches(Sources().Single(s => s.Name == "Comeback.cs").Text, @"new ProcessStartInfo\([^)]*\)").Select(m => m.Value));
        Assert.Contains("Again(Environment.ProcessPath!, its)", Sources().Single(s => s.Name == "Comeback.cs").Text);
        // The backups: Windows' own Explorer on their folder, once in the file and nothing else.
        var backups = Sources().Single(s => s.Name == "BackupService.cs").Text;
        Assert.Single(Regex.Matches(backups, @"Process\.Start"));
        Assert.Equal([@"new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), ""explorer.exe""))"],
            Regex.Matches(backups, @"new ProcessStartInfo\([^;]*\)").Select(m => m.Value));
        // MSFS is started by Steam's address or the Store package's own id, in one file.
        Only(@"steam://|ActivateApplication", "WindowsSimStart.cs");
        // The airline is only ever the pilot's saved address. vAMSYS's own host is named in its plugin's declaration alone, for sign-in.
        Only(@"(?i)vamsys\.(io|com|net|app)", "Manifest.cs");
        Only(@"(?i)pegasus\.vamsys");
        // The log of the airline's tracker is only read.
        Assert.DoesNotMatch(@"File\.(Write|Append|Create|Delete|Move|Copy)|FileMode\.(Create|Append|Truncate|OpenOrCreate)|FileAccess\.(Write|ReadWrite)|Directory\.(Create|Delete|Move)",
            Sources().Single(s => s.Name == "ProgramLog.cs").Text);
        // Erase everything removes wayPoint's own app id, "Start with Windows" its own value, and nothing else.
        Only(@"DeleteSubKey|\.Kill\(", "WindowsToasts.cs");
        Only(@"DeleteValue", "WindowsStartEntry.cs");
        // The tablet's content policy names wayPoint's own live connection, and nothing else does.
        Only(@"ws://", "WebServer.cs");
        Assert.Equal(["ws://127.0.0.1:{port}"], Regex.Matches(Sources().Single(f => f.Name == "WebServer.cs").Text, @"ws://[^\s;""]*").Select(m => m.Value));
        // The two registry writes, for this user only: wayPoint's own app id for its notifications (name and diamond), and its one value in
        // Windows' start list.
        Only(@"CreateSubKey|SetValue\(", "WindowsToasts.cs", "WindowsStartEntry.cs");
        Only(@"CurrentVersion\\Run\b", "WindowsStartEntry.cs");
        Only(@"\bWindowsStartList\b", "WindowsStartEntry.cs", "Program.cs");
        Assert.Equal(3, Regex.Matches(Sources().Single(f => f.Name == "Program.cs").Text, @"\(\) => new WindowsStartList\(\)").Count);
        Assert.Equal(3, Regex.Matches(Sources().Single(f => f.Name == "Program.cs").Text, @"\bWindowsStartList\b").Count);
        var start = Sources().Single(f => f.Name == "WindowsStartEntry.cs").Text;
        Assert.Contains(@"private const string Key = @""Software\Microsoft\Windows\CurrentVersion\Run"", Name = ""wayPoint"";", start);
        Assert.Equal(["Registry.CurrentUser.OpenSubKey(Key, writable: false)", "Registry.CurrentUser.CreateSubKey(Key)", "Registry.CurrentUser.OpenSubKey(Key, writable: true)"],
            Regex.Matches(start, @"Registry\.\w+\.\w+\([^)]*\)").Select(m => m.Value));
        // No other way to a key: through a base key, a sub key or a second name of the class.
        Assert.Equal(["OpenSubKey", "CreateSubKey", "OpenSubKey"], Regex.Matches(start, @"\b(OpenSubKey|CreateSubKey|OpenBaseKey|OpenRemoteBaseKey)\b").Select(m => m.Value));
        Assert.Equal(3, Regex.Matches(start, @"\bRegistry\.").Count);
        Assert.Equal(["SetValue(Name, command, RegistryValueKind.String)", "DeleteValue(Name, throwOnMissingValue: false)"],
            Regex.Matches(start, @"(Set|Delete)Value\([^)]*\)").Select(m => m.Value));
        var toasts = Sources().Single(f => f.Name == "WindowsToasts.cs").Text;
        Assert.Equal([@"Registry.CurrentUser.CreateSubKey($@""Software\Classes\AppUserModelId\{AppId}"")"],
            Regex.Matches(toasts, @"Registry\.\w+\.CreateSubKey\([^;]*\)").Select(m => m.Value));
        // A tool is only ever asked to close, by one file: nothing is ended, typed into, raised or answered.
        Only(@"PostMessage|WM_CLOSE", "WindowsToolCloser.cs");
        // The windows of a process are listed in one place, shared by the closer and Pegasus.
        Only(@"EnumThreadWindows", "ToolProcess.cs");
        // The plugins' windows are read and pressed in one file, which only reads and presses a button.
        Only(@"System\.Windows\.Automation|AutomationElement|InvokePattern", "OwnWindows.cs");
        Assert.DoesNotMatch(@"RootElement|\.SetValue\(|SetFocus|TransformPattern|WindowPattern|SetForegroundWindow|ShowWindow|SetWindowPos|mouse_event",
            Sources().Single(s => s.Name == "OwnWindows.cs").Text);
        // A window comes up in three files: wayPoint's own, a program's on the pilot's press, and the tracker's for wayPoint's press, which never takes the front.
        Only(@"\bShowWindow(Async)?\(", "DesktopWindow.cs", "WindowsAppFront.cs", "WindowShown.cs");
        var shown = Sources().Single(s => s.Name == "WindowShown.cs").Text;
        Assert.Contains("ShowWindow(window, NoActivate)", shown);
        Assert.Contains("NoActivate = 4;", shown);
        Assert.Single(Regex.Matches(shown, "DllImport"));
        Only(@"WindowShown\.", "OwnWindows.cs");
        // The firewall is only read: no rule is added or removed, and no program is run for it.
        Assert.DoesNotMatch(@"\.Rules\.(Add|Remove)|Process\.Start|\.Rules\b.*=|FirewallEnabled\[[^\]]*\]\s*=",
            Sources().Single(f => f.Name == "WindowsFirewallCheck.cs").Text);
        Only(@"TerminateProcess|SendKeys|SendInput|SendMessage|keybd_event|EnumWindows");
        // Administrator rights are asked for in one file, for wayPoint's own helper, which asks a program to close and never forces it.
        Only(@"runas", "WindowsElevatedClose.cs");
        Only(@"taskkill");
        Only(@"/v1/(?!status)");
        Assert.Contains("class Any2GsxPlugin", Assert.Single(Sources(), s => s.Text.Contains("/v1/status")).Text);
        Only(@"(status|data|api)\.vatsim\.net", "Reading.cs");
        Only(@"my\.vatsim\.net", "Manifest.cs", "Reading.cs");
        // Flightradar24's official API in one file; no other host of theirs, no scraping. The free source in one file.
        Only(@"fr24api\.flightradar24\.com", "Fr24Plugin.cs");
        Only(@"(?i)(?<!fr24api\.)flightradar24\.com|data-live\.flightradar24|(?<![\w.])fr24\.com");
        Only(@"(//|api\.)[\w.]*adsb\.lol", "AdsbLolPlugin.cs");
        // That is its name too: the two manifests say it to the pilot.
        Only(@"adsb\.lol", "AdsbLolPlugin.cs", "Fr24Plugin.cs");
        // The pilot's apps: each new call in its one file.
        Only(@"vatsim-radar\.com", "Manifest.cs");
        // No picture of a program or a page is read any more.
        Only(@"GetFaviconAsync|ExtractAssociatedIcon|ExtractIconEx|SHGetFileInfo|IIconReader|IconService");
        Only(@"OpenFileDialog", "WindowsAppPicker.cs");
        Only(@"FolderBrowserDialog", "TabletService.cs");
        // The wish and the folder count on the PC they were made on: nobody reads them past that.
        Assert.DoesNotContain(Sources(), s => System.Text.RegularExpressions.Regex.IsMatch(s.Text, @"Settings\.(SimTablet|CommunityFolder)\b"));
        Assert.DoesNotMatch(@"File\.(Write|Append|Create|Delete|Move|Copy)|FileMode\.(Create|Append|Truncate|OpenOrCreate)|FileAccess\.(Write|ReadWrite)|Directory\.(Create|Delete|Move)",
            Sources().Single(f => f.Name == "WindowsAppSources.cs").Text);
        // The installed versions, risk K3-R1: files are opened for reading, others may write them meanwhile, and nothing is started.
        foreach (var file in new[] { "WindowsAppVersions.cs", "InstalledVersions.cs", "IAppVersions.cs" })
            Assert.DoesNotMatch(@"File\.(Write|Append|Create|Delete|Move|Copy|Open|Replace|Set)|StreamWriter|FileMode\.(?!Open\b)|FileAccess\.(?!Read\b)|FileShare\.(?!ReadWrite \| FileShare\.Delete|Delete)|Directory\.(Create|Delete|Move)|Process|DllImport|LibraryImport",
                Sources().Single(f => f.Name == file).Text);
        // vPilot's API is named in the one file of the plugin that uses it, and only the plugin's project references it.
        Only(@"RossCarlson", "Plugin.cs");
        Only(@"vPilot\.(Plugin|Core|dll|exe)|LocalApplicationData[^;\n]*vPilot");
        var naming = Directory.EnumerateFiles(Path.Combine(Root(), "src"), "*.csproj", SearchOption.AllDirectories)
            .Where(f => Regex.IsMatch(File.ReadAllText(f), "vPilot|RossCarlson", RegexOptions.IgnoreCase))
            .Select(f => Path.GetFileName(f)!).Order().ToArray();
        Assert.Equal(["WayPoint.App.csproj", "WayPoint.VPilotPlugin.csproj"], naming);
        // One pipe server, and the plugin is only ever its client.
        Only(@"NamedPipeServerStream", "ClientPipe.cs");
        Only(@"xml\.fetcher\.php|dispatch\.simbrief\.com/", "SimBriefAddress.cs", "ShellUrlOpener.cs", "Reading.cs");
        // Nothing is written into the sim. Package files are read in one file, never written.
        Only(@"SetDataOnSimObject|TransmitClientEvent|SetInputEvent|SetClientData|WriteClientData|MapClientEventToSimEvent|SetInputGroup|SetSystemState");
        // X8: one file speaks to it (by which calls, PluginVariableTests sees in the built program), and nothing runs calculator code or reaches a module that could.
        Only(@"Microsoft\.FlightSimulator", "SimConnectLink.cs");
        Only(@"(?i)calculator_?code|ClientDataDefinition|ClientDataName|RequestClientData|ExecuteAction");
        // The plugins are among what is looked at.
        Assert.Contains(Sources(), s => s.Text.Contains("namespace WayPoint.Plugins.Aircraft;"));
        Only(@"SimObjects|livery\.cfg|aircraft\.cfg", "PackageScan.cs");
        Only(@"InstalledPackagesPath", "SimUserConfig.cs");
        Only(@"UserCfg", "SimUserConfig.cs", "PackageScan.cs", "WindowsSimStart.cs", "TabletPackage.cs");
        // wayPoint's own packages go into the Community folder through one file, which knows no path of this PC by itself.
        Only(@"""Community""", "PackageScan.cs", "TabletPackage.cs");
        Assert.DoesNotMatch(@"SpecialFolder|GetEnvironmentVariable|Registry", Sources().Single(s => s.Name == "TabletPackage.cs").Text);
        Assert.DoesNotMatch(@"File\.(Write|Append|Create|Delete|Move|Copy)|FileMode\.(Create|Append|Truncate|OpenOrCreate)|FileAccess\.(Write|ReadWrite)|Directory\.(Create|Delete|Move)",
            Sources().Single(s => s.Name == "SimUserConfig.cs").Text);
        Assert.DoesNotMatch(@"File\.(Write|Append|Create|Delete|Move|Copy)|FileMode\.(Create|Append|Truncate|OpenOrCreate)|FileAccess\.(Write|ReadWrite)|Directory\.(Create|Delete|Move)",
            Sources().Single(s => s.Name == "PackageScan.cs").Text);
    }
}
