using System.Collections.Immutable;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Plugins.SimBrief;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>Making a plan through the planner's plugin (K21): the core decides whether, when and that it is once, whatever the plugin does.</summary>
public sealed class PlanningPluginTests
{
    /// <summary>A planner with a page of its own, that reads and presses as SimBrief's plugin does unless told otherwise.</summary>
    internal sealed class Makes(string id) : IPlugin, IPlanSource, IPlanningPage, IMakesPlans
    {
        private readonly SimBriefPlugin _as = new();
        public int Asked;
        public Func<string, Answer<PlanningLook>>? Reads;
        public Func<PlanningHandOver, IOpenForm, CancellationToken, Task<Answer<ActState>>>? Does;

        public PluginManifest Manifest { get; init; } = Declared(id);
        public PlanSourceFacts Facts { get; init; } = new() { Making = DoneBy.Page, Tags = true };
        public void Start(IPluginHost host) { }
        public Answer<PlanningLook> Read(string json) => Reads is { } reads ? reads(json) : Own(json);
        public Answer<PlanningLook> Own(string json) => ((IPlanningPage)_as).Read(json);
        public Task<Answer<ActState>> Press(PlanningHandOver flight, IOpenForm form, CancellationToken ct) => _as.MakeAsync(flight, form, ct);

        public Task<Answer<ActState>> MakeAsync(PlanningHandOver flight, IOpenForm form, CancellationToken ct)
        {
            Interlocked.Increment(ref Asked);
            return Does is { } does ? does(flight, form, ct) : Press(flight, form, ct);
        }
    }

    private static PluginManifest Declared(string id) => Manifested(id, PluginKind.Network, Capability.PageWindow, Capability.MakePlan) with
    {
        Sites = [new(id, $"Site {id}", TimeSpan.FromSeconds(1), 1000, 9000, $"opened {id}", "open it") { Use = SiteUse.Pages, Hosts = [$"{id}.example"] }],
        // SimBrief's own names for the fields, as its plugin does the reading here.
        Planning = new SimBriefPlugin().Manifest.Planning! with { Host = $"{id}.example", Path = "/plan", MadePath = "/made", Button = "Make" },
    };

    private static readonly FlightValues Flown = new(
        V("XEXA"), V("XEXB"), V("XTWN"), V("X-EXMP"), V("XMP"), V("123"), V("XMP123"), V("2026-01-10T09:05:00Z"), V("offline"));

    private static FlightValue V(string? v) => new(v, ValueSource.Pilot, null);

    private sealed class Told : IPlanJobTold
    {
        public readonly List<MakingStep> Steps = [];
        public int Asked, NoWindows, NoPages, Briefings, NotMade;
        public bool Switch = true;
        public Action? Asking;
        public readonly TaskCompletionSource WasAsked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public MakingAt At => Steps[^1].At;
        public void Step(MakingStep step) { lock (Steps) Steps.Add(step); }
        public bool SwitchedOn => Switch;
        public Task<bool> MayPressAsync()
        {
            Asked++;
            WasAsked.TrySetResult();
            Asking?.Invoke();
            return Task.FromResult(true);
        }
        public void NotPressed() => NotMade++;
        public void BriefingSeen() => Briefings++;
        public void NoWindow() => NoWindows++;
        public void NoPage() => NoPages++;
    }

    /// <summary>A window with the planner's page, scripted, on a clock the test moves.</summary>
    private sealed class Desk
    {
        public readonly ScriptedPages Pages = new();
        public readonly ManualClock Clock = new();
        public readonly Told Told = new();
        public readonly List<string> Log = [];
        public readonly PlanWindow Window;
        public readonly PluginRegistry Registry;

        public Desk(params Makes[] plugins)
        {
            var (registry, log) = Started(plugins);
            (Registry, PluginLog) = (registry, log);
            Window = new(Pages, Clock, job => new("Test", job.Address, new PageRules([new(job.Address.GetLeftPart(UriPartial.Authority))]), "", "/made", []),
                l => { lock (Log) Log.Add(l); });
        }

        public System.Collections.Concurrent.ConcurrentQueue<string> PluginLog { get; }
        public int Clicks => Pages.Windows.Sum(w => w.Clicks);

        public void Make(string planner, string? airframe = null, FlightValues? values = null)
        {
            var on = PlanMaking.Of(Registry, planner)!;
            var sent = on.Sent(values ?? Flown, "wp_1", airframe);
            Window.Make(new("f1", on.AddressOf(sent), sent, false, Told) { On = on });
        }

        public async Task Look(double seconds = 0.5)
        {
            Clock.Advance(TimeSpan.FromSeconds(seconds));
            await Window.LookAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }

        public async Task Looks(int times) { for (var i = 0; i < times; i++) await Look(); }

        /// <summary>Until the flight was asked for its yes; the look that asked goes on.</summary>
        public async Task<Task> UntilAsked()
        {
            for (var i = 0; i < 100; i++)
            {
                Clock.Advance(PlanWindow.Every);
                var look = Window.LookAsync();
                await Task.WhenAny(look, Told.WasAsked.Task).WaitAsync(TimeSpan.FromSeconds(30));
                if (Told.Asked > 0) return look;
            }
            throw new Xunit.Sdk.XunitException("never asked");
        }
    }

    // Risk 2, X21: the button pressed with the switch off, or twice.

    [Fact]
    public async Task A_plan_is_made_by_one_press_and_no_look_after_it_presses_again()
    {
        var plugin = new Makes("one");
        var desk = new Desk(plugin);
        desk.Make("one");
        await desk.Looks(60);
        Assert.Equal((1, 1, 1, MakingAt.Pressed), (desk.Clicks, desk.Told.Asked, plugin.Asked, desk.Told.At));
        desk.Pages.Window.Load(new("https://one.example/made/latest"));
        await desk.Look();
        Assert.Equal((1, 1), (desk.Told.Briefings, desk.Clicks));
    }

    /// <summary>After the flight's yes: before the plugin is asked, and while it has the press.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_switch_turned_off_at_the_last_moment_presses_nothing_and_the_press_is_the_pilots(bool atThePlugin)
    {
        var plugin = new Makes("one");
        var desk = new Desk(plugin);
        if (!atThePlugin) desk.Told.Asking = () => desk.Told.Switch = false;
        else plugin.Does = (flight, form, ct) => { desk.Told.Switch = false; return plugin.Press(flight, form, ct); };
        desk.Make("one");
        await desk.Looks(60);
        Assert.Equal((0, 1, atThePlugin ? 1 : 0, MakingAt.Yours), (desk.Clicks, desk.Told.Asked, plugin.Asked, desk.Told.At));
    }

    [Fact]
    public async Task Locked_away_while_the_plugin_has_the_press_nothing_is_pressed()
    {
        var plugin = new Makes("one");
        var desk = new Desk(plugin);
        plugin.Does = (flight, form, ct) => { desk.Pages.MayShow = () => false; return plugin.Press(flight, form, ct); };
        desk.Make("one");
        await desk.Looks(10);
        desk.Pages.MayShow = () => true;
        await desk.Looks(60);
        Assert.Equal((0, 1, MakingAt.NoAnswer), (desk.Clicks, plugin.Asked, desk.Told.At));
    }

    [Theory]
    [InlineData("throws", 0)]
    [InlineData("can't tell", 0)]
    [InlineData("says done", 0)]
    [InlineData("presses twice", 1)]
    [InlineData("two at once", 1)]
    [InlineData("presses and throws", 1)]
    [InlineData("presses and can't tell", 1)]
    public async Task Whatever_the_plugin_does_the_page_gets_one_press_at_most_and_it_is_never_asked_again(string mode, int clicks)
    {
        var plugin = new Makes("one");
        var second = new List<string?>();
        plugin.Does = async (flight, form, ct) =>
        {
            switch (mode)
            {
                case "throws": throw new InvalidOperationException("no");
                case "can't tell": return Answer.CantTell<ActState>("no");
                case "says done": return Answer.Of(ActState.Done);
                case "two at once":
                    return (await Task.WhenAll(Task.Run(() => plugin.Press(flight, form, ct), ct), Task.Run(() => plugin.Press(flight, form, ct), ct)))[0];
                default:
                    var said = await plugin.Press(flight, form, ct);
                    if (mode == "presses twice") second.Add((await form.PressAsync(ct)).CantTell);
                    if (mode == "presses and throws") throw new InvalidOperationException("no");
                    return mode == "presses and can't tell" ? Answer.CantTell<ActState>("no") : said;
            }
        };
        var desk = new Desk(plugin);
        desk.Make("one");
        await desk.Looks(60);
        Assert.Equal((clicks, 1, 1, 1 - clicks), (desk.Clicks, desk.Told.Asked, plugin.Asked, desk.Told.NotMade));
        Assert.Equal(clicks, desk.Pages.Window.Commands.Count(c => c == "press!"));
        // It is told as used, so nothing invites a second press of wayPoint's.
        if (clicks == 0) Assert.Equal(MakingAt.NoAnswer, desk.Told.At);
        else Assert.Contains(desk.Told.At, new[] { MakingAt.Pressed, MakingAt.NoAnswer });
        Assert.Equal(mode == "presses twice" ? 1 : 0, second.Count);
        Assert.All(second, s => Assert.Equal("the press is not wanted now", s));
    }

    /// <summary>The click went out and nobody said so: the plan may be there, so it is looked for and not made again.</summary>
    [Fact]
    public async Task A_press_without_an_answer_still_finds_the_plan_that_was_made()
    {
        var plugin = new Makes("one");
        plugin.Does = async (flight, form, ct) => { await plugin.Press(flight, form, ct); return Answer.CantTell<ActState>("no"); };
        var desk = new Desk(plugin);
        desk.Make("one");
        await desk.Looks(20);
        desk.Pages.Window.Load(new("https://one.example/made/latest"));
        await desk.Look();
        Assert.Equal((1, 1), (desk.Clicks, desk.Told.Briefings));
    }

    [Fact]
    public async Task A_plugin_that_hands_on_the_press_too_late_presses_nothing()
    {
        var wait = new TaskCompletionSource();
        var plugin = new Makes("one");
        plugin.Does = async (flight, form, ct) => { await wait.Task; return await plugin.Press(flight, form, ct); };
        var desk = new Desk(plugin);
        desk.Make("one");
        var look = await desk.UntilAsked();
        desk.Clock.Advance(PlanWindow.YesLasts + TimeSpan.FromSeconds(1));
        wait.SetResult();
        await look.WaitAsync(TimeSpan.FromSeconds(30));
        await desk.Looks(20);
        Assert.Equal((0, 1, MakingAt.NoAnswer), (desk.Clicks, plugin.Asked, desk.Told.At));
    }

    [Fact]
    public async Task A_form_kept_past_the_call_presses_nothing()
    {
        IOpenForm? kept = null;
        PlanningHandOver? had = null;
        var plugin = new Makes("one") { Does = (flight, form, _) => { (kept, had) = (form, flight); return Task.FromResult(Answer.CantTell<ActState>("later")); } };
        var desk = new Desk(plugin);
        desk.Make("one");
        await (await desk.UntilAsked()).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False((await plugin.Press(had!, kept!, default)).Known);
        Assert.Equal((0, MakingAt.NoAnswer), (desk.Clicks, desk.Told.At));
    }

    /// <summary>Taken back while the plugin has the press: given up before it is handed on, and not after.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_plan_taken_back_before_the_press_is_handed_on_is_given_up(bool handedOn)
    {
        TaskCompletionSource there = new(), wait = new();
        var plugin = new Makes("one");
        plugin.Does = async (flight, form, ct) =>
        {
            var early = handedOn ? await plugin.Press(flight, form, ct) : (Answer<ActState>?)null;
            there.SetResult();
            await wait.Task;
            return early ?? await plugin.Press(flight, form, ct);
        };
        var desk = new Desk(plugin);
        Assert.False(desk.Window.TakeBack());
        desk.Make("one");
        var look = await desk.UntilAsked();
        await there.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(!handedOn, desk.Window.TakeBack());
        wait.SetResult();
        await look.WaitAsync(TimeSpan.FromSeconds(30));
        await desk.Looks(20);
        Assert.Equal((handedOn ? 1 : 0, 1), (desk.Clicks, desk.Told.Asked));
    }

    [Fact]
    public async Task The_window_stopped_while_the_plugin_has_the_press_presses_nothing_and_says_nothing()
    {
        TaskCompletionSource there = new(), wait = new();
        var plugin = new Makes("one");
        plugin.Does = async (flight, form, _) => { there.SetResult(); await wait.Task; return await plugin.Press(flight, form, default); };
        var desk = new Desk(plugin);
        desk.Make("one");
        var look = await desk.UntilAsked();
        await there.Task.WaitAsync(TimeSpan.FromSeconds(30));
        desk.Window.Stop();
        var said = desk.Told.Steps.Count;
        wait.SetResult();
        await look.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal((0, false, said), (desk.Clicks, desk.Window.Busy, desk.Told.Steps.Count));
    }

    /// <summary>The window goes, or the press is taken back, while the flight says yes: the plugin is not asked, and the flight hears that nothing went out.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_yes_that_comes_too_late_for_the_window_is_told_as_not_pressed(bool takenBack)
    {
        var plugin = new Makes("one");
        var desk = new Desk(plugin);
        desk.Told.Asking = () => { if (takenBack) desk.Window.TakeBack(); else desk.Window.Stop(); };
        desk.Make("one");
        await desk.Looks(20);
        Assert.Equal((0, 0, 1, 1), (desk.Clicks, plugin.Asked, desk.Told.Asked, desk.Told.NotMade));
    }

    /// <summary>The form is settled by when the page was read, not by how long the plugin took over it.</summary>
    [Fact]
    public async Task A_slow_reading_does_not_make_the_form_settled()
    {
        var plugin = new Makes("one");
        var desk = new Desk(plugin);
        int reads = 0, atTheYes = 0;
        plugin.Reads = json => { if (++reads == 2) desk.Clock.Advance(TimeSpan.FromSeconds(5)); return plugin.Own(json); };
        desk.Told.Asking = () => atTheYes = reads;
        desk.Make("one");
        await desk.Looks(60);
        Assert.True(atTheYes > 2, $"{atTheYes} reads");
        Assert.Equal((1, 1), (desk.Told.Asked, desk.Clicks));
    }

    [Theory]
    [InlineData("throws")]
    [InlineData("can't tell")]
    [InlineData("NaN")]
    [InlineData("no fields")]
    [InlineData("no airframes")]
    [InlineData("less than none")]
    public async Task A_page_the_plugin_cannot_read_is_never_pressed(string mode)
    {
        var good = new PlanningLook(true, false, false, 1, 1, ImmutableDictionary<string, string?>.Empty);
        var plugin = new Makes("one")
        {
            Reads = _ => mode switch
            {
                "throws" => throw new InvalidOperationException(), "can't tell" => Answer.CantTell<PlanningLook>("no"), "NaN" => Answer.Of(good with { Origin = double.NaN }),
                "no fields" => Answer.Of(good with { Fields = null! }), "no airframes" => Answer.Of(good with { Airframes = null! }), _ => Answer.Of(good with { Buttons = -1 }),
            },
        };
        var desk = new Desk(plugin);
        desk.Make("one");
        await desk.Looks(150);
        Assert.Equal((0, 0, 0, MakingAt.NoAnswer), (desk.Clicks, desk.Told.Asked, plugin.Asked, desk.Told.At));
    }

    [Fact]
    public void Without_a_window_for_the_job_the_flight_is_told_and_an_open_one_goes()
    {
        var on = PlanMaking.Of(Started([new Makes("one")]).Registry, "one")!;
        var (pages, told, open) = (new ScriptedPages(), new Told(), true);
        var window = new PlanWindow(pages, new ManualClock(), job => open ? new("Test", job.Address, new PageRules([new("https://one.example")]), "", "/made", []) : null);
        var sent = on.Sent(Flown, "wp_1");
        void Make() => window.Make(new("f1", on.AddressOf(sent), sent, false, told) { On = on });
        Make();
        open = false;
        Make();
        Assert.Equal((0, 1, true, false), (told.NoWindows, told.NoPages, Assert.Single(pages.Windows).Closed, window.Busy));
    }

    // K21.3: page, link or none.

    [Fact]
    public void How_a_plan_is_made_is_declared_and_without_it_there_is_nothing_to_open()
    {
        var one = Declared("one");
        PlanMaking? Of(Makes plugin, string id = "one") => PlanMaking.Of(Started([plugin]).Registry, id);
        Assert.Null(PlanMaking.Of(null, "one"));
        Assert.Null(Of(new("one"), "two"));
        Assert.Null(Of(new("one") { Facts = new() { Making = DoneBy.None } }));
        Assert.Null(Of(new("one") { Manifest = one with { Planning = null } }));
        Assert.Null(Of(new("one") { Manifest = one with { Name = "" } }));
        Assert.True(Of(new("one"))!.InWindow);
        // Only a link: the filled page opens in the pilot's browser.
        var link = Of(new("one") { Facts = new() { Making = DoneBy.Link } })!;
        Assert.False(link.InWindow);
        Assert.StartsWith("https://one.example/plan?orig=XEXA&dest=XEXB&", link.AddressOf(link.Sent(Flown, "wp_1")).AbsoluteUri);
        Assert.False(Of(new("one") { Manifest = one with { Planning = one.Planning! with { Script = null, Button = null, MadePath = null } } })!.InWindow);
    }

    /// <summary>The program's plugins with this planner in SimBrief's place.</summary>
    private static PluginRegistry InPlaceOfSimBrief(Func<IPlugin> planner) => PluginRegistry.Start([planner, .. WayPoint.Plugins.BuiltIn.All.Where(p => p() is not SimBriefPlugin)], _ => { },
        Services.HostParts(new FixtureLoopback("none", () => TimeSpan.Zero), PluginPc.Invented("none", _ => null), PluginOutside.Nothing, PluginPages.Nothing));

    [Fact]
    public async Task With_a_planner_that_takes_no_flight_nothing_opens_and_the_ask_is_the_pilots()
    {
        // The settings and the flight still know the planner by this id (K24).
        var planner = new Makes("simbrief") { Facts = new ExamplePlanner().Facts, Manifest = new SimBriefPlugin().Manifest with { Name = "Example Planner", Planning = null } };
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, plugins: InPlaceOfSimBrief(() => planner));
        await VatsimRouteTests.SetUp(host);
        await host.Setup("simbrief/make", new { on = true });
        await pages.ForgetChecks(host);
        var flight = (await host.Ok("/api/flights", VatsimRouteTests.OnVatsim)).GetProperty("flight");
        var ask = flight.GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan");
        Assert.Equal(("current", "Generate the plan", "Make the plan in Example Planner for this flight, then come back and press I've generated it."),
            (ask.GetProperty("state").GetString(), ask.GetProperty("title").GetString(), ask.GetProperty("line").GetString()));
        await host.Post($"/api/flights/{flight.GetProperty("id").GetString()}/plan/open");
        Assert.Empty(pages.Windows);
        Assert.Empty(host.Opener.Opened);
    }

    /// <summary>The program with a planner whose press waits at the plugin until it is let go.</summary>
    private sealed class Held : IAsyncDisposable
    {
        private readonly TaskCompletionSource _there = new(TaskCreationOptions.RunContinuationsAsynchronously), _wait = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly ScriptedPages Pages = new();
        public readonly Makes Plugin = new("simbrief") { Manifest = new SimBriefPlugin().Manifest };
        public Host Host = null!;
        public string Id = "";
        public ScriptedWindow Window = null!;

        private readonly PumpedSource _sim = new();
        private bool _simRuns;

        /// <param name="flight">What Start is pressed with; the example on VATSIM without it.</param>
        /// <param name="sim">What the sim has loaded by then.</param>
        public static async Task<Held> Start(object? flight = null, Loaded? sim = null)
        {
            var held = new Held();
            held.Plugin.Does = async (flight, form, _) => { held._there.TrySetResult(); await held._wait.Task; return await held.Plugin.Press(flight, form, default); };
            held.Host = await Host.Start(held._sim, pages: held.Pages, plugins: InPlaceOfSimBrief(() => held.Plugin), windows: held.Pages.Clock);
            await VatsimRouteTests.SetUp(held.Host);
            await held.Host.Setup("simbrief/make", new { on = true });
            await held.Pages.ForgetChecks(held.Host);
            if (sim is not null) await held.Sim(sim);
            held.Id = (await held.Host.Ok("/api/flights", flight ?? VatsimRouteTests.OnVatsim)).GetProperty("flight").GetProperty("id").GetString()!;
            held.Window = Assert.Single(held.Pages.Windows);
            return held;
        }

        public async Task AtThePlugin()
        {
            for (var i = 0; !_there.Task.IsCompleted; i++)
            {
                Assert.True(i < 200, "the plugin was never asked");
                Pages.Clock.Advance(PlanWindow.Every);
                await Task.WhenAny(Host.HandOver.LookAsync(), _there.Task).WaitAsync(TimeSpan.FromSeconds(30));
            }
        }

        public async Task LetGo()
        {
            _wait.TrySetResult();
            await Looks(1);
        }

        public async Task Looks(int times)
        {
            for (var i = 0; i < times; i++)
            {
                await Host.HandOver.LookAsync().WaitAsync(TimeSpan.FromSeconds(30));
                await Host.Command((_, _) => true);
                Pages.Clock.Advance(PlanWindow.Every);
            }
        }

        public async Task<(string? Line, string? Open)> Ask()
        {
            var ask = (await Host.State()).GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan");
            return (ask.GetProperty("line").GetString(), ask.TryGetProperty("open", out var open) ? open.GetString() : null);
        }

        /// <summary>One sample of the sim's, standing still.</summary>
        public async Task Sim(Loaded has)
        {
            var sink = await _sim.Sink;
            _sim.Hand.Advance(TimeSpan.FromSeconds(1));
            var at = _sim.Hand.GetUtcNow();
            if (!_simRuns)
            {
                sink.TryWrite(new Core.Sim.SimConnected(at, "MSFS 2024"));
                sink.TryWrite(new Core.Sim.SimRunning(at, true));
                _simRuns = true;
            }
            sink.TryWrite(new Core.Sim.SimSampled(at, Support.Ground() with
            {
                AtcModel = "ATCCOM.AC_MODEL_XTWN.0.text", AtcType = "EXAMPLE", AtcId = has.Registration, AtcAirline = has.Airline, AtcFlightNumber = has.Number,
            }));
            await Host.SampleIn(at);
        }

        /// <summary>The flight without what was picked on Start, so that the sim's values are its own; its form is filled in anew with them. No Start of the program's leaves it out.</summary>
        public async Task Unpicked()
        {
            await Host.Command((s, _) =>
            {
                const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                ((Core.Recording.StoredFlight)typeof(FlightSession).GetField("_flight", any)!.GetValue(s)!).State.Pick = null;
                typeof(FlightSession).GetMethod("SyncValues", any)!.Invoke(s, null);
                return true;
            });
            await Host.Ok($"/api/flights/{Id}/plan/open");
            Window = Pages.Window;
        }

        /// <summary>One value of the flight becomes another, as a piece of the session's work. No route of the program does it while a flight is open.</summary>
        public Task Change(string what) => Host.Command((s, _) =>
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var flight = (Core.Recording.StoredFlight)typeof(FlightSession).GetField("_flight", any)!.GetValue(s)!;
            var pick = flight.State.Pick!;
            switch (what)
            {
                case "from": flight.Start = flight.Start! with { From = "XEXC" }; break;
                case "to": flight.Start = flight.Start! with { To = "XEXD" }; break;
                case "aircraft": flight.State.Pick = pick with { AircraftType = "XONE" }; break;
                case "airframe": flight.State.Pick = pick with { Airframe = "1000_2000" }; break;
                case "registration": flight.State.Pick = pick with { Registration = "X-EXMQ" }; break;
                case "callsign": flight.State.Pick = pick with { Callsign = "XMP999" }; break;
                case "time": flight.State.Pick = pick with { DepartureTime = pick.DepartureTime.AddMinutes(5) }; break;
                default: throw new ArgumentException(what);
            }
            typeof(FlightSession).GetMethod("SyncValues", any)!.Invoke(s, null);
            return true;
        });

        public async ValueTask DisposeAsync()
        {
            _wait.TrySetResult();
            await Host.DisposeAsync();
        }
    }

    /// <summary>In the program: while the plugin sits on the press the session answers, and what the pilot takes back is not pressed.</summary>
    [Fact]
    public async Task A_plugin_that_hangs_holds_no_command_of_the_pilots()
    {
        await using var held = await Held.Start();
        await held.AtThePlugin();
        Assert.Equal(CommandResult.Ok, (await held.Host.Worker.SkipAskAsync(held.Id, AskId.MakePlan).WaitAsync(TimeSpan.FromSeconds(5))).Result);
        Assert.True(held.Window.Closed);
        await held.LetGo();
        Assert.Equal((0, 1), (held.Window.Clicks, held.Plugin.Asked));
    }

    /// <summary>Between the flight's yes and the press the flight is judged again: a form with another flight's values is not sent.</summary>
    [Theory]
    [InlineData("from")]
    [InlineData("to")]
    [InlineData("aircraft")]
    [InlineData("airframe")]
    [InlineData("registration")]
    [InlineData("callsign")]
    [InlineData("time")]
    [InlineData("id")]
    public async Task A_yes_for_what_the_flight_no_longer_is_is_taken_back_and_the_page_says_so(string what)
    {
        await using var held = await Held.Start();
        await held.AtThePlugin();
        if (what == "id") await held.Host.Setup("simbrief", new { value = "example-other", from = "connections" });
        else await held.Change(what);
        await held.Host.Command((_, _) => true);
        Assert.True(held.Window.Closed);
        await held.LetGo();
        Assert.Equal((0, 1), (held.Window.Clicks, held.Plugin.Asked));
        Assert.Equal(("This flight or your SimBrief ID changed after wayPoint filled in the form, so it did not press Generate Flight. Press Fill in SimBrief: wayPoint fills in its form with this flight.", "Fill in SimBrief"),
            await held.Ask());
        // Filled in anew, and the one yes is used: the press is the pilot's.
        await held.Host.Ok($"/api/flights/{held.Id}/plan/open");
        await held.Looks(40);
        Assert.Equal((2, 0, 1), (held.Pages.Windows.Count, held.Pages.Windows.Sum(w => w.Clicks), held.Plugin.Asked));
        if (what != "id") Assert.NotEqual(held.Window.Address, held.Pages.Window.Address);
        Assert.StartsWith("SimBrief is filled in. Press Generate it in SimBrief", (await held.Ask()).Line);
    }

    [Theory]
    [InlineData("picked")]
    [InlineData("skipped")]
    [InlineData("cancelled")]
    [InlineData("browser")]
    [InlineData("no id")]
    public async Task A_yes_nobody_waits_for_any_more_presses_nothing(string what)
    {
        await using var held = await Held.Start();
        await held.AtThePlugin();
        switch (what)
        {
            case "picked":
                held.Host.Opener.PlanMade(held.Host.HandOver.Making!);
                await held.Host.Ok($"/api/flights/{held.Id}/plan/read", new { reason = "made" });
                await held.Host.Until(s => s.GetProperty("flight").GetProperty("plan").ValueKind != System.Text.Json.JsonValueKind.Null);
                break;
            case "skipped": await held.Host.Worker.SkipAskAsync(held.Id, AskId.MakePlan); break;
            case "cancelled": await held.Host.Worker.CancelAsync(held.Id); break;
            case "browser": await held.Host.Setup("simbrief/browser", new { on = true }); break;
            default: await held.Host.Setup("simbrief/skip", new { }); break;
        }
        Assert.True(held.Window.Closed);
        await held.LetGo();
        Assert.Equal((0, 1), (held.Window.Clicks, held.Plugin.Asked));
        // Nothing was pressed, so nothing says so.
        if (what == "browser") Assert.StartsWith("SimBrief is open in your browser", (await held.Ask()).Line);
    }

    /// <summary>What the sim says of the aircraft loaded in it.</summary>
    private sealed record Loaded(string? Registration, string? Airline, string? Number);

    private static readonly Loaded X = new("X-EXMP", "XMP", "123"), Y = new("Y-OTHR", "ABC", "9"), Nothing = new("", "", "");
    private static readonly object NoCallsign = new { scenario = "simbriefVatsim", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", callsign = "", departureTime = "11:00" };

    /// <summary>The pilot changed nothing: a value the form went without is there now, or one of the sim's is not said for a moment.</summary>
    [Theory]
    [InlineData("the picked aircraft loads", false)]
    [InlineData("the picked aircraft loads", true)]
    [InlineData("one sample without a number", false)]
    [InlineData("one sample without a number", true)]
    [InlineData("one sample without anything", false)]
    [InlineData("one sample without anything", true)]
    [InlineData("no pick, one sample without a registration", false)]
    [InlineData("no pick, one sample without a registration", true)]
    [InlineData("no pick, one sample without a registration, and it is back", true)]
    public async Task What_the_sim_adds_or_leaves_out_does_not_take_the_press_back(string what, bool afterTheYes)
    {
        var loads = what == "the picked aircraft loads";
        await using var held = await Held.Start(NoCallsign, loads ? Y : X);
        if (what.StartsWith("no pick")) await held.Unpicked();
        // The form is one that this would change.
        Assert.Equal(!loads, held.Window.Address.Query.Contains("callsign=XMP123"));
        if (afterTheYes) await held.AtThePlugin();
        await held.Sim(loads ? X : what.EndsWith("number") ? X with { Number = "" } : what.EndsWith("anything") ? Nothing : X with { Registration = "" });
        if (what.EndsWith("back")) await held.Sim(X);
        Assert.False(held.Window.Closed);
        if (!afterTheYes) await held.AtThePlugin();
        await held.LetGo();
        Assert.Equal((1, 1, false), (held.Window.Clicks, held.Plugin.Asked, held.Window.Closed));
        Assert.StartsWith("wayPoint pressed Generate Flight and waits", (await held.Ask()).Line);
    }

    [Theory]
    [InlineData("another number", false)]
    [InlineData("another number", true)]
    [InlineData("no pick, another registration", false)]
    [InlineData("no pick, another registration", true)]
    [InlineData("no pick, another registration after a sample without one", true)]
    public async Task What_the_sim_says_otherwise_than_the_form_takes_the_press_back(string what, bool afterTheYes)
    {
        await using var held = await Held.Start(NoCallsign, X);
        if (what.StartsWith("no pick")) await held.Unpicked();
        Assert.Contains("reg=X-EXMP", held.Window.Address.Query);
        if (afterTheYes) await held.AtThePlugin();
        if (what.EndsWith("without one")) await held.Sim(X with { Registration = "" });
        Assert.False(held.Window.Closed);
        await held.Sim(what == "another number" ? X with { Number = "124" } : X with { Registration = "Y-OTHR" });
        if (afterTheYes) await held.LetGo();
        else await held.Looks(40);
        Assert.Equal((0, afterTheYes ? 1 : 0, true), (held.Window.Clicks, held.Plugin.Asked, held.Window.Closed));
        Assert.StartsWith("This flight or your SimBrief ID changed", (await held.Ask()).Line);
    }

    [Theory]
    [InlineData(null, null, null, null, true)]
    [InlineData("XMP1", ValueSource.Sim, "XMP1", ValueSource.Sim, true)]
    [InlineData("XMP1", ValueSource.Sim, "XMP1", ValueSource.Pilot, true)]
    [InlineData(null, null, "XMP1", ValueSource.Sim, true)]
    [InlineData(null, null, "XMP1", ValueSource.Pilot, false)]
    [InlineData(null, null, "XMP1", ValueSource.Booking, false)]
    [InlineData("XMP1", ValueSource.Sim, null, null, true)]
    [InlineData("XMP1", ValueSource.Pilot, null, null, false)]
    [InlineData("XMP1", ValueSource.Booking, null, null, false)]
    [InlineData("XMP1", ValueSource.Sim, "XMP2", ValueSource.Sim, false)]
    [InlineData("XMP1", ValueSource.Pilot, "XMP2", ValueSource.Sim, false)]
    public void A_form_holds_the_flight_unless_a_value_is_another_or_the_pilot_or_the_booking_changed_it(string? was, ValueSource? wasBy, string? now, ValueSource? nowBy, bool holds)
    {
        static IReadOnlyList<PlanField> Sent(string? value, ValueSource? by) => SimBriefPlugged.Making.Sent(Flown with { Callsign = new(value, by, value is null ? "notRead" : null) }, "wp_1");
        Assert.Equal(holds, PlanMaking.StillHolds(Sent(was, wasBy), Sent(now, nowBy)));
    }

    /// <summary>The yes is in the file and the page got no press: known for certain, so nothing says that wayPoint pressed.</summary>
    [Theory]
    [InlineData("too late")]
    [InlineData("throws")]
    [InlineData("can't tell")]
    [InlineData("locked away")]
    [InlineData("closed")]
    public async Task A_press_that_never_went_to_the_page_is_not_said_to_be_made(string what)
    {
        await using var held = await Held.Start();
        if (what == "throws") held.Plugin.Does = (_, _, _) => throw new InvalidOperationException();
        if (what == "can't tell") held.Plugin.Does = (_, _, _) => Task.FromResult(Answer.CantTell<ActState>("no"));
        if (what is "throws" or "can't tell") await held.Looks(20);
        else await held.AtThePlugin();
        if (what == "too late") held.Pages.Clock.Advance(PlanWindow.YesLasts + TimeSpan.FromSeconds(1));
        if (what == "locked away") held.Pages.MayShow = () => false;
        if (what != "closed")
        {
            await held.LetGo();
            held.Pages.MayShow = () => true;
            await held.Looks(2);
            Assert.Equal("SimBrief has not answered in time. Press Look at SimBrief: make the plan there if it is missing, then press I've generated it.", (await held.Ask()).Line);
        }
        held.Window.Request.Hidden!();
        await held.LetGo();
        Assert.Equal((0, 1), (held.Window.Clicks, held.Plugin.Asked));
        Assert.Equal("SimBrief's page is closed. Press Open SimBrief again to go on, or I've generated it if the plan is made.", (await held.Ask()).Line);
        // The one yes is used all the same: the press is the pilot's.
        await held.Host.Ok($"/api/flights/{held.Id}/plan/open");
        await held.Looks(40);
        Assert.Equal((0, 1), (held.Pages.Windows.Sum(w => w.Clicks), held.Plugin.Asked));
        Assert.StartsWith("SimBrief is filled in. Press Generate it in SimBrief", (await held.Ask()).Line);
    }

    [Fact]
    public async Task A_yes_whose_flight_stays_as_it_was_goes_out_once()
    {
        await using var held = await Held.Start();
        await held.AtThePlugin();
        await held.Host.Worker.ClearMessagesAsync(held.Id);
        await held.Host.Command((_, _) => true);
        await held.LetGo();
        // What changes after the press is not taken back: it is out.
        await held.Change("time");
        await held.Looks(20);
        Assert.Equal((1, 1, false), (held.Window.Clicks, held.Plugin.Asked, held.Window.Closed));
        Assert.StartsWith("wayPoint pressed Generate Flight and waits", (await held.Ask()).Line);
    }

    /// <summary>Changed before the yes: the form's values are old, and the yes is not given. Nothing was allowed, so the next window makes the press.</summary>
    [Theory]
    [InlineData("to")]
    [InlineData("callsign")]
    [InlineData("id")]
    public async Task A_form_filled_in_before_the_change_gets_no_yes_and_the_new_one_does(string what)
    {
        await using var held = await Held.Start();
        if (what == "id") await held.Host.Setup("simbrief", new { value = "example-other", from = "connections" });
        else await held.Change(what);
        await held.Looks(40);
        Assert.Equal((0, 0, true), (held.Window.Clicks, held.Plugin.Asked, held.Window.Closed));
        Assert.StartsWith("This flight or your SimBrief ID changed", (await held.Ask()).Line);
        await held.Host.Ok($"/api/flights/{held.Id}/plan/open");
        await held.AtThePlugin();
        await held.LetGo();
        await held.Looks(20);
        Assert.Equal((0, 1, 1), (held.Window.Clicks, held.Pages.Window.Clicks, held.Plugin.Asked));
    }

    /// <summary>The reading is switched off for its faults after the press: the window stays for the pilot, and closed it says the same.</summary>
    [Fact]
    public async Task With_the_plugin_off_after_the_press_the_ask_says_that_it_was_pressed_once()
    {
        await using var held = await Held.Start();
        await held.AtThePlugin();
        await held.LetGo();
        Assert.Equal(1, held.Window.Clicks);
        held.Plugin.Reads = _ => throw new InvalidOperationException();
        await held.Looks(150);
        Assert.Equal("SimBrief has not answered in time. Press Look at SimBrief: make the plan there if it is missing, then press I've generated it. wayPoint pressed it once for this Dispatch and does not press again.",
            (await held.Ask()).Line);
        await held.Host.Setup("simbrief/browser", new { on = true });
        Assert.True(held.Window.Closed);
        Assert.StartsWith("The plan may already be in SimBrief: look there first", (await held.Ask()).Line);
        Assert.Empty(held.Host.Opener.Opened);
        Assert.Single(held.Pages.Windows);
        // The page's "Open SimBrief again" opens it, on the pilot's press alone.
        await held.Host.Ok($"/api/flights/{held.Id}/plan/open");
        Assert.Single(held.Host.Opener.Opened);
        Assert.Equal(1, held.Window.Clicks);
    }

    // Risk 1, X16: the flight's values run as script in the page.

    [Theory]
    [InlineData("X\"});document.forms[0].submit();({\"")]
    [InlineData("</script><script>alert(1)</script>")]
    [InlineData("\u2028'`${1}\\")]
    [InlineData("press\",\"origin\":9,\"x\":\"")]
    public async Task What_the_pilot_typed_goes_to_the_page_as_a_value_and_as_the_core_sent_it(string typed)
    {
        var values = Flown with { Registration = V(typed), Callsign = V(typed) };
        var desk = new Desk(new Makes("one"));
        desk.Make("one", values: values);
        await desk.Looks(60);
        // The page compares each value it is given with the one it has, and has it whole.
        Assert.Equal((typed, typed, 1), (desk.Pages.Window.Fields["reg"], desk.Pages.Window.Fields["callsign"], desk.Clicks));
        var on = SimBriefPlugged.Making;
        var sent = on.Sent(values, "wp_1");
        var shown = sent.ToDictionary(f => f.Name, f => f.Sent);
        Assert.Equal(PlanPageScript.Press(shown, 1.5), PlanMaking.Press(1.5, shown));
        // In the address too, and the script is the same whoever flies.
        var address = on.AddressOf(sent);
        Assert.Equal(typed, Uri.UnescapeDataString(address.Query.Split("&reg=")[1].Split('&')[0]));
        Assert.Equal(SimBriefPlugged.Script, SimBriefPlugged.Place(new("f1", address, sent, false, new Told()) { On = on })!.Script);
        Assert.Equal(PlanPageScript.Look(sent.Select(f => f.Name)), PlanMaking.Look(sent));
    }

    [Fact]
    public void The_script_is_a_file_built_into_the_plugin_and_clicks_in_one_place()
    {
        using var text = new StreamReader(typeof(SimBriefPlugin).Assembly.GetManifestResourceStream("WayPoint.Plugins.SimBrief.planning.js")!);
        var script = text.ReadToEnd();
        Assert.Equal("function (command) {\n" + PageSigns.Robot + PageSigns.SignIn + script + "\n}", SimBriefPlugged.Script);
        Assert.Single(Regex.Matches(script, @"\.click\("));
        Assert.DoesNotMatch(@"dispatchEvent|\.submit\(|cookie|localStorage|sessionStorage|fetch\(|XMLHttp|\beval\b|new Function|innerHTML|\.value\s*=[^=]", script);
        // It is the core's own of 1.0.12 to the letter; only where the signs stand in it differs.
        static string Bare(string s) => Regex.Replace(s.Replace(PageSigns.Robot, "").Replace(PageSigns.SignIn, ""), @"\s+", " ").Trim();
        Assert.Equal(Bare(PlanPageScript.Source), Bare(SimBriefPlugged.Script));
    }

    /// <summary>What a page said is read as the core read it, whatever its shape.</summary>
    [Fact]
    public void A_look_is_read_as_before()
    {
        const string good = """{"ready":true,"signIn":false,"robot":false,"origin":1.5,"buttons":1,"fields":{"orig":"XEXA","dest":null,"other":"x"},"airframes":[{"value":"1000_2000","text":"Example"}]}""";
        var longest = JsonNode.Parse(good)!;
        longest["fields"]!["reg"] = new string('a', 60);
        List<string> all = [good, longest.ToJsonString(), good.Replace("XEXA", "A\\nB"), "", "null", "[]", "1", "{", "{}", good.Replace("\"XEXA\"", "7"), good.Replace("\"Example\"", "7")];
        foreach (var name in new[] { "ready", "signIn", "robot", "origin", "buttons", "fields", "airframes" })
            foreach (var value in new[] { null, "1.5", "\"1\"", "true" })
            {
                var page = JsonNode.Parse(good)!.AsObject();
                page.Remove(name);
                var json = page.ToJsonString();
                all.Add(value is null ? json : json[..^1] + $",\"{name}\":{value}}}");
            }
        foreach (var json in all)
        {
            var (was, now) = (PlanPageScript.Parse(json), SimBriefPlugged.Read(json));
            Assert.Equal(was is null, now is null);
            if (was is null) continue;
            Assert.Equal(was with { Fields = now!.Fields, Airframes = now.Airframes }, now);
            Assert.All(SimBriefAddress.Names, f => Assert.Equal(was.Fields.GetValueOrDefault(f), now.Fields.GetValueOrDefault(f)));
            Assert.Equal(was.Airframes, now.Airframes);
        }
    }

    // The page's hosts.

    [Fact]
    public void The_page_opens_on_the_planners_own_hosts_alone()
    {
        var registry = Started([new Makes("one"), new Makes("two")]).Registry;
        var on = SimBriefPlugged.Making;
        static PlanPlace? Place(PlanMaking by, string address) => SimBriefPlugged.Place(new("f1", new(address), [], false, new Told()) { On = by });
        var place = Place(on, "https://dispatch.simbrief.com/options/custom?orig=XEXA")!;
        Assert.Equal(("SimBrief · wayPoint", "/briefing"), (place.Title, place.Made));
        Assert.Equal([SimBriefAddress.SignInHost], place.SignInHosts);
        Assert.All(SimBriefAddress.Origins, o => Assert.Equal(PageVerdict.Load, place.Rules.Page(o, clicked: false)));
        Assert.NotEqual(PageVerdict.Load, place.Rules.Page(new("https://one.example/plan"), clicked: false));
        foreach (var address in new[] { "https://one.example/plan", "http://dispatch.simbrief.com/options/custom", "https://dispatch.simbrief.com:8443/options/custom", "https://x@dispatch.simbrief.com/options/custom" })
            Assert.Null(Place(on, address));
        // A planner that is not in use has no window.
        Assert.Null(Place(PlanMaking.Of(registry, "one")!, "https://dispatch.simbrief.com/options/custom"));

        Assert.True(ShellUrlOpener.Allowed(new("https://two.example/plan?orig=XEXA"), null, registry));
        Assert.False(ShellUrlOpener.Allowed(new("https://two.example/other"), null, registry));
        Assert.False(ShellUrlOpener.Allowed(new("https://three.example/plan"), null, registry));
    }

    [Fact]
    public void A_planning_page_that_is_not_in_order_leaves_the_plugin_out()
    {
        var one = Declared("one");
        Assert.Null(ManifestCheck.Refuse(one));
        var good = one.Planning!;
        PluginPlanning[] refused =
        [
            good with { Host = "two.example" }, good with { Host = null! }, good with { Path = "plan" }, good with { Path = "/plan?a=b" }, good with { Path = "/../plan" },
            good with { Fields = null! }, good with { Fields = [] }, good with { Fields = good.Fields.RemoveAt(0) }, good with { Fields = good.Fields.Add(new("more", PlanningValue.Tag)) },
            good with { Fields = good.Fields.SetItem(9, new("orig", PlanningValue.Tag)) }, good with { Fields = good.Fields.SetItem(0, new("orig&dest", PlanningValue.From)) },
            good with { Fields = good.Fields.SetItem(2, new("type", (PlanningValue)99)) }, good with { Fields = good.Fields.RemoveAll(f => f.Holds == PlanningValue.DepartsHour) },
            good with { Script = "../planning" }, good with { Script = "return 1;" }, good with { Script = null }, good with { Button = null }, good with { Button = "a\nb" },
            good with { MadePath = null }, good with { MadePath = "made" }, good with { MadePath = "/plan" },
        ];
        Assert.All(refused, p => Assert.Equal("it declares a planning page that is not valid", ManifestCheck.Refuse(one with { Planning = p })));
        Assert.Equal("it declares a planning page that is not valid", ManifestCheck.Refuse(one with { Capabilities = [Capability.PageWindow] }));
    }

    // X33, X37: the flight's own planner alone, with what its page takes and nothing else.

    [Theory]
    [InlineData(null)]
    [InlineData("1000_2000")]
    public async Task Only_the_flights_planner_is_asked_and_it_gets_what_its_page_holds(string? airframe)
    {
        PlanningHandOver? had = null;
        var page = Declared("two").Planning!;
        // Its page has no field for the registration and the callsign.
        page = page with { Fields = page.Fields.RemoveAll(f => f.Holds is PlanningValue.Registration or PlanningValue.Callsign) };
        Makes one = new("one"), two = new("two") { Manifest = Declared("two") with { Planning = page } };
        two.Does = (flight, form, ct) => { had = flight; return two.Press(flight, form, ct); };
        var desk = new Desk(one, two);
        desk.Make("two", airframe);
        Assert.DoesNotContain("X-EXMP", desk.Pages.Window.Address.AbsoluteUri);
        await desk.Looks(60);
        Assert.Equal((0, 1, 1), (one.Asked, two.Asked, desk.Clicks));
        Assert.All(desk.Pages.Windows, w => Assert.Equal(("two", "two.example"), (w.Request.Plugin, w.Request.Start.Host)));
        Assert.Equal(new("XEXA", "XEXB", airframe is null ? "XTWN" : null, null, airframe, null, "XMP", "123", "09", "05", "wp_1"), had);
    }

    // What the log says.

    [Fact]
    public async Task No_line_has_the_flights_values_or_the_plugins_own_words()
    {
        const string marker = "XMARKER";
        foreach (var mode in new[] { "throws", "can't tell", "presses" })
        {
            var plugin = new Makes("one");
            plugin.Does = (flight, form, ct) => mode switch
            {
                "throws" => throw new InvalidOperationException(marker), "can't tell" => Task.FromResult(Answer.CantTell<ActState>(marker)), _ => plugin.Press(flight, form, ct),
            };
            var desk = new Desk(plugin);
            desk.Make("one");
            await desk.Looks(60);
            Assert.NotEmpty(desk.Log);
            Assert.All(desk.Log.Concat(desk.PluginLog), l => Assert.All(new[] { marker, "XMP123", "X-EXMP", "XEXA", "wp_1" }, v => Assert.DoesNotContain(v, l)));
            Assert.All(desk.Told.Steps, s => Assert.DoesNotContain(marker, s.ToString()));
        }
    }
}
