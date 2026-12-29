using System.Text.Json;
using System.Threading.Channels;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Closing;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Notifications;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;
using WayPoint.Core.Tracking;

namespace WayPoint.Tests.Net;
/// <summary>Each mode once: that it can be set, and what a core gets to see of it.</summary>
public sealed partial class WorldTests
{
    private const string Program =
        "missing: not found, NotRunning, NoFile, off | closed: found, NotRunning, Started, runs | running: found, Closed, Started, runs | admin: found, LeftOpen Refused, AlreadyRunning, runs | " +
        "two: found, LeftOpen StillOpen, AlreadyRunning, runs | otherPlace: found, LeftOpen OtherPlace, AlreadyRunning, runs | hung: found, LeftOpen StillOpen, AlreadyRunning, runs | " +
        "asks: found, LeftOpen Asking, AlreadyRunning, runs | version: no number, NotRunning, Started, runs | noStart: found, NotRunning, Started, off";

    /// <summary>What must stand before a state of the part can show.</summary>
    private static readonly Dictionary<string, string[]> Before = new()
    {
        ["plan"] = ["booking.open"], ["away"] = ["filing.filed", "progClient.running", "client.connected"], ["client"] = ["progClient.running"],
        ["pegasus"] = ["msfs.gate", "progTracker.running", "booking.open"], ["handling"] = ["msfs.gate", "loader.same"], ["loader"] = ["plan.new"], ["plugin"] = ["loader.same"],
        // With a sim the start comes on by itself.
        ["pegasus.startOff"] = ["progTracker.running", "booking.open"],
    };

    private static string[] Needs(string state) => Before.GetValueOrDefault(state, Before.GetValueOrDefault(state.Split('.')[0], []));

    /// <summary>By part, each of its modes with what a core gets to see of it.</summary>
    private static readonly Dictionary<string, string> Seen = new()
    {
        ["airline"] =
            "in: /phoenix/flight-center/routes, list | out: sign-in | expired: sign-in | check: check | limited: limited | changed: /phoenix/flight-center/routes, no list | down: nothing | " +
            "choose: /select, no list | other: /phoenix/flight-center/routes, no list, changed",
        ["auto"] = "on: True | off: False",
        ["away"] = "covered: goes on XAAAB XAAAC XAAAD XAAAE, covered | planGone: goes on no plan | planChanged: goes on XAAAB XZZZZ XAAAE",
        ["booking"] = "none: none, 3 | open: open, 1 XEXB | two: open, 1 XEXB+XEXD | gone: none, 3 | flown: open, 1 XEXB flown | pressed: none, 3 | changed: open, 1 XEXD",
        ["client"] =
            "none: None, NoAnswer, None | old: Old, NoAnswer, Old | disconnected: Disconnected, Taken, WPT101 | connected: WPT101, AlreadyConnected, WPT101 | " +
            "connectedOther: WPT100, AlreadyConnected, WPT100 | observer: WPT1_OBS watches, AlreadyConnected, WPT1_OBS watches | taken: Disconnected, Taken, WPT101 | " +
            "silent: Disconnected, Taken, Disconnected | refuses: Disconnected, SimNotReady, Disconnected | dropped: Disconnected, Taken, WPT101",
        ["closeTools"] = "on: True | off: False",
        ["connect"] = "on: True | off: False",
        ["file"] = "on: True | off: False",
        ["filing"] =
            "none: 0, feed False | filed: 2 at 25000 of 09:58, feed True | differs: 2 at 24000 of 09:58, feed True | earlier: 2 at 25000 of 09:10, feed True | old: 2 at 25000 of 05:00, feed False | " +
            "pressed: 0, feed False | stillConnected: 2 at 25000 of 09:58, feed True | foreign: 2 at 25000 of 10:00, feed False",
        ["flight"] = "interrupted: off, 1 at -35/-25.0, 300 kt in the air x Example Twinjet, told Connected load runs True Closed",
        ["handle"] = "on: True True | noSubmit: True False | off: False False",
        ["handling"] =
            "called: 1/4/0/1 , 1/4/0/1 , 1/5/10/1 , 1/6/120/1  | boarding: 1/5/2/1 , 1/5/60/1 , 1/6/120/1 , 1/1/120/1  | refuelling: 5/1/0/1 3050, 5/1/0/1 4500, 1/1/0/1 6000, 1/1/0/1 6000 | " +
            "done: 6/6/120/1 , 1/6/120/1 , 1/1/120/1 , 1/1/120/1  | waits: 1/1/0/1 , 1/1/0/1 , 1/1/0/1 , 1/1/0/1  | pushback: 3/3/120/4 , 3/3/120/4 , 3/3/120/4 , 3/3/120/5  | " +
            "deboarding: 1/1/0/1 , 1/1/0/1 , 1/1/0/1 , 1/1/0/1 ",
        ["ids"] = "given:  | noPlanner: no planner | noMember: no member | noAirline: no airline",
        ["internet"] = "on: 200, page | off: no internet, nothing",
        ["loader"] = "none: no answer | same: plan 900000011 | other: plan 900000001",
        ["makePlan"] = "on: True False | browser: True True | off: False False",
        ["msfs"] =
            "closed: off, 0, told  | menu: up, 45 at -0/90.0, 0 kt x Example Twinjet, told Connected load menu runs True | " +
            "loading: up, 29 at -35/-25.0, 0 kt x Example Twinjet, told Connected load menu runs False pause 8 pause 0 pause 8 load pause 0 runs True | " +
            "gate: up, 45 at -35/-25.0, 0 kt x Example Twinjet, told Connected load runs True | moving: up, 45 at -35/-25.0, 15 kt x Example Twinjet, told Connected load runs True | " +
            "flight: up, 45 at -35/-25.0, 300 kt in the air x Example Twinjet, told Connected load runs True | parked: up, 45 at -35/-21.0, 0 kt x Example Twinjet, told Connected load runs True | " +
            "paused: up, 45 at -35/-25.0, 0 kt x Example Twinjet, told Connected load runs True pause 8 | hung: up, 0, told Connected load | " +
            "slew: up, 45 at -35/-25.0, 0 kt slew x Example Twinjet, told Connected load runs True | fast: up, 45 at -35/-25.0, 0 kt x4 Example Twinjet, told Connected load runs True | " +
            "reloaded: up, 29 at -35/-25.0, 0 kt x Example Twinjet, told Connected load runs True pause 8 pause 0 pause 8 load pause 0 | " +
            "setBack: up, 45 at -35/-25.0, 0 kt x Example Twinjet, told Connected load runs True load | otherType: up, 45 at -35/-25.0, 0 kt x Example Heavy, told Connected load runs True | " +
            "otherAirport: up, 45 at -34/-23.0, 0 kt x Example Twinjet, told Connected load runs True",
        ["network"] = "in: 1 button, feed goes on | out: sign-in | expired: sign-in | check: check | limited: limited | changed: 0 button, feed goes on | down: nothing | stale: 1 button, feed stands",
        ["page"] = "old: 0.9.0, None | locked: 1.0.0, Held",
        ["path"] = "planned: 2886 readings | returned: 3272 readings | rejected: 3272 readings | otherRunway: 3272 readings | lowLevelOff: 3272 readings | late: 3272 readings | intersection: 3272 readings",
        ["pc"] = "steady: 0 h, ran 0 h | slept: 3 h, ran 0 h | clockJumped: -2 h, ran 0 h",
        ["pegasus"] =
            "noWindow: TrayOnly None Unknown , 0, 0 | cantRead: CantRead None Unknown , 0, 0 | notice: Open Notice Continue Unknown Continue Enabled+Forward Enabled, 0, 0 | " +
            "notSignedIn: Open Other Unknown , 0, 0 | noBookings: Open Flights Refresh Unknown Refresh Enabled, 0, 0 | listed: Open Flights Refresh Unknown Refresh Enabled, 0, 0 | " +
            "pilot: Open Opened Next Same Next Enabled, 0, 0 | booking: Open Start Start Same Start Enabled, 0, 0 | startOff: Open Start Start Same Start Disabled, 0, 0 | " +
            "tracking: Open Other Same Complete Disabled, 1 open, 0 | trackingOther: Open Other Differs Complete Disabled, 1 open, 0 | endOff: Open Other Same Complete Disabled, 1 open, 0 | " +
            "end: Open Other Same Complete Enabled, 1 open, 0 | report: Open Other Same Submit Enabled ready, 1 open, 0 | reportComment: Open Other Same Submit Enabled, 1 open, 0 | " +
            "sent: Open Other Same Submit Enabled ready, 1, 1 | sendFails: Open Other Same Submit Enabled ready, 1 open, 0 | question: Open Other Same Complete Disabled asks, 1 open, 0 | " +
            "cancelled: Open Flights Refresh Unknown Refresh Enabled, 1, 0 | unknown: Open Other Forward Unknown Forward Enabled, 0, 0 | kept: Open Other Same Complete Disabled asks, 1 open, 0 | " +
            "lost: Open Flights Refresh Unknown Refresh Enabled, 1, 0",
        ["place"] = "there: XEXA | elsewhere: XEXD | asked: XEXA",
        ["plan"] =
            "none: 400 | other: 1 of 10:00, vamsys-900001 to XEXD, then 1 | old: 1 of 18:00, example-older to XEXB, then 1 | new: 1 of 10:00, vamsys-900001 to XEXB, then 1 | " +
            "unproven: 1 of 10:00, vamsys-900777 to XEXB, then 1 | linked: 1 of 10:00, vamsys-900777 to XEXB, linked, then 1 | late: 1 of 18:00, example-older to XEXB, then 2 | " +
            "newer: 2 of 10:00, vamsys-900001 to XEXD, then 2 | down: no answer | keptUnread: 400",
        ["planner"] = "in: 1 button | out: sign-in | expired: sign-in | check: check | limited: limited | changed: 0 button | down: nothing",
        ["plugin"] = "off: plan 0 | hangs: never",
        ["progOther"] =
            "missing: not found, app Missing, NotRunning, NoFile, off | closed: found, app Started, NotRunning, Started, runs | running: found, app Started, Closed, Started, runs | " +
            "admin: found, app NeedsAdmin, LeftOpen Refused, AlreadyRunning, runs | two: found, app Started, LeftOpen StillOpen, AlreadyRunning, runs | " +
            "otherPlace: found, app Started, LeftOpen OtherPlace, AlreadyRunning, runs | hung: found, app Started, LeftOpen StillOpen, AlreadyRunning, runs | " +
            "asks: found, app Started, LeftOpen Asking, AlreadyRunning, runs | version: no number, app Started, NotRunning, Started, runs | noStart: found, app Started, NotRunning, Started, off | " +
            "fileChanged: found, app Changed, NotRunning, Started, runs | withSim: found, app StartedBySim, NotRunning, Started, runs",
        ["progTracker"] = Program, ["progClient"] = Program,
        ["scenario"] = "airlineOnline: vamsysVatsim | airlineOffline: vamsysOffline | ownRoute: simbriefVatsim | ownRouteOffline: simbriefOffline | justFly: justFly",
        ["startTools"] = "on: True | off: False",
        ["store"] = "fine: False, 0, copies 0 | fails: True, 0, copies 0 | damaged: damaged, 0 | settingsDamaged: False, 1, copies 0 | pressesUnread: False, 1, copies 0 | restored: False, 0, copies 1",
        ["waypoint"] = "fresh: no update, no file | updated: no update, version -1 | updateReady: 99.0.0, no file",
        ["weather"] = "read: 200 [ | unread: 200 <html>no data</html>",
    };

    public static TheoryData<string> Parts => [.. World.Table.Parts.Where(p => p.States.Any(World.Makes)).Select(p => p.Id)];

    [Theory]
    [MemberData(nameof(Parts))]
    public async Task Each_mode_can_be_set_and_shows(string part)
    {
        List<string> seen = [];
        foreach (var state in World.Table.Parts.Single(p => p.Id == part).States.Where(World.Makes))
        {
            With(Needs(state.Key));
            (_heard, _stop) = (Channel.CreateUnbounded<SimSignal>(), new());
            _ = _core.Sim.RunAsync(_heard.Writer, _stop.Token);
            _world.Set(state.Key);
            Assert.Equal(state.Id, _world.At(part));
            seen.Add($"{state.Id}: {await Shows(part)}");
        }
        Assert.Equal(Seen[part], string.Join(" | ", seen));
    }

    private Channel<SimSignal> _heard = null!;
    private CancellationTokenSource _stop = null!;

    private async Task<string> Shows(string part)
    {
        var (w, s) = (_world, _world.Pc.Settings);
        switch (part)
        {
            case "booking":
                var list = VamsysPages.List((await (await Ready(Routes)).AskAsync(AirlineCommand.List, false))!.Json!, AirlineStand.Routes)!;
                return $"{(list.BookingOpen == true ? "open" : "none")}, {list.Rows.Count} {string.Join('+', w.Airline.Open.Select(b => $"{b.To}{(b.Flown ? " flown" : "")}"))}".TrimEnd();
            case "place": return $"{(await SeeBox(await Ready(Routes, VamsysPages.Jumpseat))).Menu}";
            case "plan":
                w.Pass(1);
                var plan = await Try(PlanAt);
                return plan.StartsWith("200", StringComparison.Ordinal) ? $"{w.Truth.Plans.Count} of {Of(plan, "params", "time_generated")[11..16]}, {Of(plan, "params", "static_id")} to {Of(plan, "destination", "icao_code")}{(w.Airline.Open[^1].Plan is null ? "" : ", linked")}, then {Then()}" : First(plan);
            case "filing":
                var (taken, feed) = (JsonDocument.Parse((await Ask("https://api.vatsim.net/v2/members/9000001/flightplans")).Body).RootElement, await Try(FeedAt));
                return $"{taken.GetArrayLength()}{(taken.GetArrayLength() > 0 ? $" at {taken[0].GetProperty("altitude")} of {taken[0].GetProperty("filed").GetString()![11..16]}" : "")}, feed {feed[4..].Contains("\"cid\":9000001", StringComparison.Ordinal)}";
            case "airline" or "planner" or "network":
                var window = await Ready(part == "airline" ? Routes : part == "planner" ? Planning : Filing);
                var answer = await window.AskAsync(Looks, false);
                var look = Read(answer);
                if (answer is null) return "limited";
                if (answer.Check) return "check";
                if (answer.Json is null) return "nothing";
                var site = part == "airline" ? Read(await window.AskAsync(AirlineCommand.List, false)) : look;
                return SignIn(look) ? "sign-in" : part == "airline" ? $"{answer.Address.AbsolutePath}, {(site.GetProperty("listRead").GetBoolean() ? "list" : "no list")}{(site.GetProperty("changed").GetBoolean() ? ", changed" : "")}" : $"{look.GetProperty("buttons")} button{(part == "network" ? $", feed {await Later()}" : "")}";
            case "progTracker" or "progClient" or "progOther":
                var (tool, app) = (part == "progTracker" ? "pegasus" : part == "progClient" ? "vpilot" : "gsx", ProgramStand.ExampleTool);
                var found = _core.Programs.Detect().Single(t => t.Id == tool);
                var known = $"{(!found.Found ? "not found" : found.Version == "no-number" ? "no number" : "found")}{(part == "progOther" ? $", app {(await _core.Programs.StartAsync(app, "", default)).Result}" : "")}";
                var (close, start) = (await _core.Programs.CloseAsync(tool, null, default), await _core.Programs.StartAsync(tool, default));
                w.Pass(3);
                return $"{known}, {close.Result}{(close.Why is { } why ? $" {why}" : "")}, {start}, {(w.Programs.Runs(tool) ? "runs" : "off")}";
            case "pegasus":
                w.Pass(4);
                var page = await See();
                return $"{page.Reach} {page.Page} {page.Step} {page.Line} {string.Join('+', page.Buttons.Where(b => b.Value != ControlState.Missing).Select(b => $"{b.Key} {b.Value}").Order())}{(page.AsksPilot ? " asks" : "")}{(page.ReportReady ? " ready" : "")}, {w.Truth.Trackings.Count}{(w.Tracker.Open is null ? "" : " open")}, {w.Truth.Reports.Count}".Replace("  ", " ");
            case "loader" or "plugin":
                var status = _core.Loader.For(null!).GetAsync("/v1/status", default);
                return (!status.IsCompleted ? "never" : status.Result.Is(out var told) ? $"plan {JsonDocument.Parse(told).RootElement.GetProperty("ofpId")}" : "no answer") + (s.PluginsOff is null ? "" : ", off");
            case "handling":
                return string.Join(", ", new[] { 1, 29, 45, 60 }.Select(t => { w.Pass(t); return $"{string.Join('/', w.Sim.Last!.Sample.Declared.Values)} {w.Sim.Last.Sample.FuelKg}"; }));
            case "msfs" or "flight":
                w.Pass(45);
                await _stop.CancelAsync();
                var last = w.Sim.Last?.Sample;
                return $"{(w.Sim.Up ? "up" : "off")}, {w.Truth.Readings.Count}{(last is null ? "" : $" at {last.Latitude:0}/{last.Longitude:0.0}, {last.GroundSpeedKt:0} kt{(last.OnGround == true ? "" : " in the air")}{(last.Slew == true ? " slew" : "")} x{last.SimRate} {last.AircraftTitle}")}, told {string.Join(' ', Told(_heard.Reader).Where(h => h is not SimSampled).Select(h => h switch { SimPaused p => $"pause {p.Flags}", SimRunning r => $"runs {r.Running}", SimFlightLoaded l => $"load{(l.IsMainMenu ? " menu" : "")}", _ => h.GetType().Name[3..] }))}";
            case "path": return $"{w.Sim.Path().OfType<SimSampled>().Count()} readings";
            case "client":
                var before = w.Client.State;
                _core.Client.Listen(true);
                var said = await _core.Client.SendAsync(new(true, ClientStand.Callsign, "XTWN"), null, () => true, default);
                w.Pass(3);
                return $"{Name(before)}, {said}, {Name(w.Client.State)}";
            case "away": return await Later();
            case "weather": return First(await Try("https://aviationweather.gov/api/data/taf"));
            case "internet": return $"{First(await Try(FeedAt))}, {((await (await Ready(Routes)).AskAsync(Looks, false))!.Json is null ? "nothing" : "page")}";
            case "waypoint": return $"{await _core.Pc.FindAsync(default) ?? "no update"}, {(File.Exists(w.Pc.Folder.Db) ? $"version -{FlightStore.NewestVersion - Db<long>("PRAGMA user_version")}" : "no file")}";
            case "store": return Store();
            case "pc": return $"{(w.Now - Support.Example().StartUtc).TotalHours:0} h, ran {w.Ran.TotalHours:0} h";
            case "page": return $"{w.Pc.Page}, {w.Pc.Pins.Load().State}";
            case "scenario": return w.Pc.Scenario;
            case "ids": return $"{(s.Planner is null ? "no planner " : "")}{(s.Member is null ? "no member " : "")}{(s.Airline is null ? "no airline" : "")}".Trim();
            case "makePlan": return $"{s.MakePlan} {s.PlanInBrowser}";
            case "handle": return $"{s.HandleTracker} {s.SubmitReport}";
            default: return $"{part switch { "auto" => s.BookForMe, "file" => s.FileForMe, "connect" => s.ConnectForMe, "startTools" => s.StartTools, _ => s.CloseTools }}";
        }

        static string First(string said) => said.Split('{', '\n')[0].Trim();
        int Then() { w.Pass(20); return w.Truth.Plans.Count; }
        static string Name(ClientState state) => state is ClientState.Connected c ? $"{c.Callsign}{(c.Type is null ? " watches" : "")}" : state.GetType().Name;
        static string Of(string body, string of, string field) => JsonDocument.Parse(body[4..]).RootElement.GetProperty(of).GetProperty(field).GetString()!;
        // Whom the feed has, with which plan, and who else is there, a minute on.
        async Task<string> Later()
        {
            var then = w.Now;
            w.Pass(60);
            var body = await Try(FeedAt);
            if (!body.StartsWith("200", StringComparison.Ordinal)) return First(body);
            var root = JsonDocument.Parse(body[4..]).RootElement;
            var plans = root.GetProperty("pilots").EnumerateArray().Where(p => p.GetProperty("cid").GetInt32() == 9000001).Select(p => p.GetProperty("flight_plan") is { ValueKind: JsonValueKind.Object } f ? $" {f.GetProperty("route")}" : " no plan");
            return $"{(root.GetProperty("general").GetProperty("update_timestamp").GetDateTimeOffset() > then ? "goes on" : "stands")}{string.Concat(plans)}{(body.Contains("SUEO_FSS", StringComparison.Ordinal) ? ", covered" : "")}";
        }
    }

    [Fact]
    public void A_plan_that_was_kept_can_be_no_plan_any_more()
    {
        FlightStore.Open(_world.Pc.Folder.Db).Dispose();
        Db<object>("PRAGMA foreign_keys = OFF; INSERT INTO plans VALUES ('flight-1', '900000002', NULL, 0, 0, '{}')");
        _world.Set("plan.keptUnread");
        Assert.Equal("not a file of wayPoint", Db<string>("SELECT raw_json FROM plans"));
    }

    private string Store()
    {
        List<string> log = [];
        var pc = _world.Pc;
        // Each file is made by its own reader if it is not there, and told of if it can not be read.
        _ = new JsonSettingsStore(pc.Folder.Path, log.Add).Load();
        _ = new BookingPressFile(pc.Folder.Path, log.Add).Note;
        try
        {
            using var file = FlightStore.Open(pc.Folder.Db);
            return $"{((FailsOnce)pc.Store(file)).Fail}, {log.Count}, copies {new StoreBackup(pc.Folder.Db, _world.Clock).List().Count}";
        }
        catch (StoreException) { return $"damaged, {log.Count}"; }
    }

    private T? Db<T>(string sql)
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_world.Pc.Folder.Db};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return (T?)command.ExecuteScalar();
    }

    private async Task<string> Try(string address)
    {
        try { return await Ask(address) is var (status, body) ? $"{status} {body}" : ""; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return e is HttpRequestException ? "no internet" : "no answer"; }
    }
}
