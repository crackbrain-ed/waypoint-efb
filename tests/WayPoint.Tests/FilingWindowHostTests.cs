using WayPoint.Tests.Plugins;
using System.Text.Json;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A VATSIM that says what the test says, stamped with the run's time.</summary>
internal sealed class ScriptedVatsim(TimeProvider clock) : INetworkSource
{
    private const string Cid = "9000001";
    /// <summary>The member's filing made at this time; and their standing prefile.</summary>
    public Filing? Filed, Prefile, Connected;
    public bool Silent;
    /// <summary>The member is connected and no plan is there for them.</summary>
    public bool Planless;
    /// <summary>What <see cref="Connected"/> is connected as.</summary>
    public string Callsign = "XAMPLE1";
    /// <summary>The lists are whole, so a plan that is not there is missing.</summary>
    public bool Whole = true;
    /// <summary>What another pilot is connected as.</summary>
    public string? Other;

    public static Filing Plan(DateTimeOffset at, string route = "XAAAB XAAAC XAAAD XAAAE") =>
        new("XAMPLE1", "XEXA", "XEXB", "XEXC", "25000", "XTWN", route, at);

    public Task<NetworkRead<NetworkFeed>> ReadFeedAsync(MemberId? id, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (Silent) return Task.FromResult<NetworkRead<NetworkFeed>>(new NetworkRead<NetworkFeed>.NoAnswer(NoAnswerReason.Timeout));
        List<NetworkPilot> pilots = Connected is { } on ? [new(Cid, Callsign, "2000", null, on)] : Planless ? [new(Cid, Callsign, "2000", null, null)] : [];
        if (Other is { } other) pilots.Add(new("9000009", other, "2000", null, null));
        IReadOnlyList<NetworkPrefile> prefiles = Prefile is { } held ? [new(Cid, held)] : [];
        return Task.FromResult<NetworkRead<NetworkFeed>>(new NetworkRead<NetworkFeed>.Got(new(now, pilots, [], prefiles) { PlansWhole = Whole }, now));
    }

    public Task<NetworkRead<AtisList>> ReadAtisAsync(CancellationToken ct) =>
        Task.FromResult<NetworkRead<AtisList>>(new NetworkRead<AtisList>.Got(new([]), clock.GetUtcNow()));

    public Task<NetworkRead<FilingList>> ReadFilingsAsync(MemberId id, CancellationToken ct) =>
        Task.FromResult<NetworkRead<FilingList>>(new NetworkRead<FilingList>.Got(new(Filed is { } f ? [f] : []), clock.GetUtcNow()));
}

/// <summary>The whole path through the program with the scripted window: no browser.</summary>
public sealed class FilingWindowHostTests
{
    private sealed class Refusing(IFlightStore inner) : Wrapped(inner)
    {
        public bool Fail;
        public override void Save(FlightBatch batch)
        {
            if (Fail) throw new StoreException("store-unavailable", "no");
            base.Save(batch);
        }
    }

    internal sealed class Run : IAsyncDisposable
    {
        public required Host Host;
        public required ScriptedPages Pages;
        public required PumpedSource Source;
        public required ScriptedVatsim Vatsim;
        public string Id = "";
        /// <summary>The window's own clock, when the test gives one; else it is on <see cref="ScriptedPages.Clock"/>, moved by the waits here.</summary>
        public ManualClock? Clock;

        public static async Task<Run> Start(bool on = true, Func<TempFolder, IFlightStore>? store = null, TempFolder? folder = null,
            ManualClock? clock = null, WayPoint.Core.Plugins.PluginRegistry? plugins = null, string? member = null, WayPoint.App.HandParts? hand = null)
        {
            var source = new PumpedSource();
            source.Hand.Advance(Example().StartUtc - source.Hand.GetUtcNow());
            var pages = new ScriptedPages();
            var vatsim = new ScriptedVatsim(source.Hand);
            var host = await Host.Start(source, pages: pages, vatsim: vatsim, store: store, folder: folder, filingClock: clock, windows: pages.Clock, plugins: plugins, hand: hand);
            await VatsimRouteTests.SetUp(host, member ?? "9000001");
            if (on) await host.Setup("vatsim/window", new { on = true });
            await pages.ForgetChecks(host);
            return new() { Host = host, Pages = pages, Source = source, Vatsim = vatsim, Clock = clock };
        }

        /// <summary>Start and the plan read, up to the open filing ask.</summary>
        public async Task<string> Fly()
        {
            Id = (await Host.Ok("/api/flights", VatsimRouteTests.OnVatsim)).GetProperty("flight").GetProperty("id").GetString()!;
            // The first feed round is due at the Start. It is taken here, and the run's clock moves on a second, so the round
            // is older than the plan: only a round the test feeds after the plan lets the filing start. Otherwise the worker's
            // own round could fall at the plan's moment whenever a busy PC runs it, and start the filing before the test feeds.
            await Host.PollNetwork();
            // Answered, with a feed or with why there is none.
            await Host.Until(s => s.GetProperty("flight").GetProperty("network") is var network
                && (network.GetProperty("readAt").ValueKind == JsonValueKind.String || network.GetProperty("why").ValueKind == JsonValueKind.String));
            Source.Hand.Advance(TimeSpan.FromSeconds(1));
            return Id;
        }

        public async Task<JsonElement> Planned()
        {
            await Fly();
            await Host.Until(Calls.ReadIdle);
            await Host.PlanMade(Id);
            await Host.Ok($"/api/flights/{Id}/plan/read", new { reason = "made" });
            var planned = await Host.Until(s => s.GetProperty("flight").Ask("submitFiling") != "none");
            // SimBrief's window is over; what follows is the filing's.
            Assert.All(Pages.Windows, w => Assert.True(w.Closed));
            Pages.Forget();
            return planned;
        }

        /// <summary>A feed round at the next pace, on the run's own clock.</summary>
        public async Task Feed(int seconds = 31)
        {
            Source.Hand.Advance(TimeSpan.FromSeconds(seconds));
            await Host.PollNetwork();
        }

        public async Task<JsonElement> Ask(Func<JsonElement, bool> done)
        {
            JsonElement ask = default;
            if (!await Pages.Clock.Until(async () => done(ask = Filing(await Host.State())), 30)) Assert.Fail($"timed out: {ask}");
            return ask;
        }

        public async Task Until(Func<bool> done) => Assert.True(await Pages.Clock.Until(() => Task.FromResult(done()), 30), "timed out");

        /// <summary>The windows had time for more than a whole press, and the worker its rounds.</summary>
        public async Task Quiet()
        {
            await Host.Rounds();
            await Host.Pass(10);
            await Host.Rounds();
        }

        public static JsonElement Filing(JsonElement state) => state.GetProperty("flight").GetProperty("asks").EnumerateArray()
            .Single(a => a.GetProperty("id").GetString() == "submitFiling");

        public async Task Send(Func<DateTimeOffset, SimSignal> signal)
        {
            Source.Hand.Advance(TimeSpan.FromSeconds(1));
            var sent = signal(Source.Hand.GetUtcNow());
            (await Source.Sink).TryWrite(sent);
            var until = DateTime.UtcNow + Hung;
            // A sample has to be in before anything else is asked of the worker.
            while (sent is SimSampled && !((await Host.State()).GetProperty("sim").GetProperty("lastSampleAt") is { ValueKind: JsonValueKind.String } at
                && at.GetDateTimeOffset() >= sent.At))
                Assert.True(DateTime.UtcNow < until, "the sample never arrived");
        }

        /// <summary>The sim connects and the aircraft stands at the origin, as the example flight begins.</summary>
        public async Task AtOrigin()
        {
            var signals = Example().Signals().ToList();
            foreach (var signal in signals.TakeWhile(s => s is not SimSampled)) await Send(at => signal with { At = at });
            var first = signals.OfType<SimSampled>().First();
            for (var i = 0; i < 6; i++) await Send(at => first with { At = at });
        }

        /// <summary>The example flight from its start until it leaves the stand.</summary>
        public async Task OffBlocks()
        {
            await AtOrigin();
            var samples = Example().Signals().OfType<SimSampled>().ToList();
            foreach (var sample in samples)
            {
                await Send(at => sample with { At = at });
                var stage = (await Host.State()).GetProperty("stage").GetProperty("id");
                if (stage.ValueKind == JsonValueKind.String && stage.GetString() != "prepare") return;
            }
            Assert.Fail("the flight never moved");
        }

        /// <summary>A plan read with another answer than the fake SimBrief's script gives.</summary>
        public async Task Read(Func<string, PlanAnswer.Got> read)
        {
            var id = (await Host.State()).GetProperty("flight").GetProperty("staticId").GetString()!;
            await Host.Command((s, now) =>
            {
                var (result, ticket) = s.PlanRead(Id, ReadReason.MadeThePlan);
                Assert.Equal(CommandResult.Ok, result);
                s.PlanArrived(ticket!, read(id), now);
                return true;
            });
        }

        public int Clicks => Pages.Windows.Sum(w => w.Clicks);

        /// <summary>The window's next look, on its own clock, awaited.</summary>
        public async Task Look()
        {
            Clock!.Advance(FilingWindow.Every);
            await Host.Filing.LookAsync();
        }

        /// <summary>Look after look until <paramref name="done"/>; the bound is a count of looks, not a time.</summary>
        public async Task LookUntil(Func<bool> done, int looks = 200)
        {
            for (var i = 0; !done(); i++)
            {
                Assert.True(i < looks, $"not done after {looks} looks");
                await Look();
            }
        }

        public FilingRecord? Record => Host.Command((s, _) => s.FilingRecordOf).GetAwaiter().GetResult();

        public ValueTask DisposeAsync() => Host.DisposeAsync();
    }

    private static string Line(JsonElement ask) => ask.GetProperty("line").GetString()!;
    private static bool Is(JsonElement ask, string state) => ask.GetProperty("state").GetString() == state;
    private static string? Window(JsonElement ask) => ask.TryGetProperty("window", out var w) ? w.GetString() : null;

    [Fact]
    public void Both_switches_are_on_in_a_new_and_in_an_older_settings_file()
    {
        Assert.True(SetupSettings.Empty is { FileForMe: true, ConnectForMe: true });
        using var folder = new TempFolder();
        File.WriteAllText(Path.Combine(folder.Path, "settings.json"),
            """{"stored":true,"finishedLater":false,"scenarios":["simbriefVatsim"],"tools":{},"simBriefSkipped":false}""");
        Assert.True(new JsonSettingsStore(folder.Path, _ => { }).Load() is { Stored: true, FileForMe: true, ConnectForMe: true });
    }

    [Fact]
    public async Task With_the_switch_off_there_is_no_window_and_the_ask_is_todays()
    {
        await using var run = await Run.Start(on: false);
        await run.Planned();
        await run.Feed();
        var ask = await run.Ask(a => Is(a, "current"));
        Assert.Null(Window(ask));
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open");
        Assert.Equal("my.vatsim.net", run.Host.Opener.Opened.Last().Host);
        Assert.Empty(run.Pages.Windows);
        Assert.Null(run.Host.FakeFiling.Origin);
    }

    [Fact]
    public async Task The_whole_way_presses_once_and_is_done_only_when_the_feed_shows_it()
    {
        await using var run = await Run.Start();
        await run.Planned();
        Assert.Empty(run.Pages.Windows);
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        var window = run.Pages.Window;
        Assert.Equal(("127.0.0.1", "/pilots/flightplan"), (window.Request.Start.Host, window.Request.Start.AbsolutePath));
        await run.Until(() => window.Clicks == 1);
        var ask = await run.Ask(a => Line(a).StartsWith("Sent. "));
        Assert.Equal(("current", "working"), (ask.GetProperty("state").GetString(), Window(ask)));
        Assert.False(ask.TryGetProperty("open", out _));
        Assert.NotNull(run.Record!.PressedAt);
        Assert.Equal(0, window.Fronts);

        run.Source.Hand.Advance(TimeSpan.FromSeconds(1));
        run.Vatsim.Filed = ScriptedVatsim.Plan(run.Source.Hand.GetUtcNow());
        await run.Feed();
        await run.Ask(a => Is(a, "seen"));
        await run.Until(() => window.Closed);
        Assert.Equal(1, window.Clicks);
        Assert.Single(run.Pages.Windows);
    }

    [Theory]
    [InlineData("XAAAB XAAAC XAAAD XAAAE", "matches")]
    [InlineData("XAAAB XAAAF", "differs")]
    public async Task A_filing_already_made_closes_the_ask_and_opens_nothing(string route, string check)
    {
        await using var run = await Run.Start();
        run.Vatsim.Filed = ScriptedVatsim.Plan(Example().StartUtc.AddSeconds(45), route);
        await run.Planned();
        await run.Feed();
        await run.Ask(a => Is(a, "seen"));
        await run.Feed();
        var state = await run.Host.State();
        Assert.Equal(check, state.GetProperty("flight").GetProperty("checks").EnumerateArray()
            .Single(c => c.GetProperty("id").GetString() == "filing").GetProperty("state").GetString());
        Assert.Empty(run.Pages.Windows);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, "1003")]
    [InlineData(true, "1003")]
    public async Task A_plan_already_standing_for_the_airports_is_left_and_the_button_shows_a_window_that_only_looks(bool connected, string? offBlock)
    {
        await using var run = await Run.Start();
        var older = ScriptedVatsim.Plan(Example().StartUtc.AddHours(-2)) with { OffBlock = offBlock };
        if (connected) (run.Vatsim.Connected, run.Vatsim.Filed) = (older, older);
        else run.Vatsim.Prefile = older;
        await run.Planned();
        await run.Feed();
        if (offBlock is not null)
        {
            // Nothing differs and nothing is untold: it is this plan's filing.
            await run.Ask(a => Is(a, "seen"));
            await run.Quiet();
            Assert.Empty(run.Pages.Windows);
            Assert.Null(run.Record!.PressedAt);
            return;
        }
        var ask = await run.Ask(a => Line(a).Contains("already shows"));
        Assert.Equal(("stopped", "Look at the form"), (Window(ask), ask.GetProperty("open").GetString()));
        // Nothing differs and the pilot files nothing by hand yet: no values.
        Assert.False(Filing(await run.Host.State()).TryGetProperty("copy", out _));
        Assert.Empty(run.Pages.Windows);
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open");
        Assert.Equal(["callsign", "type", "departure", "destination", "alternate", "level", "off block", "route"],
            Filing(await run.Host.State()).GetProperty("copy").EnumerateArray().Select(c => c.GetProperty("name").GetString()!));

        static System.Text.Json.JsonElement Filing(System.Text.Json.JsonElement state) =>
            state.GetProperty("flight").GetProperty("network").GetProperty("filing");
        var window = Assert.Single(run.Pages.Windows);
        Assert.Equal(1, window.Fronts);
        // The pilot's from here on: the plan no longer standing changes nothing.
        (run.Vatsim.Connected, run.Vatsim.Prefile) = (null, null);
        await run.Feed();
        await run.Quiet();
        Assert.Empty(window.Commands);
        Assert.Null(run.Record!.PressedAt);
    }

    [Fact]
    public async Task Signed_out_asks_for_a_sign_in_shows_the_window_and_goes_on()
    {
        await using var run = await Run.Start();
        await run.Planned();
        run.Pages.Shown["route"] = null;
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        var window = run.Pages.Window;
        window.SignIn = true;
        var ask = await run.Ask(a => Window(a) == "waiting");
        Assert.Equal("Sign in to VATSIM", ask.GetProperty("open").GetString());
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open");
        Assert.Equal((1, 1), (window.Fronts, window.Agains));
        // Expired before the press: nothing was sent, so the press that follows opens no other window.
        window.Request.Answered!(419);
        window.SignIn = false;
        window.Shown.Clear();
        window.Load(window.Address);
        await run.Until(() => window.Clicks == 1);
        await run.Quiet();
        Assert.Equal(1, window.Hides);
        Assert.Single(run.Pages.Windows);
    }

    [Fact]
    public async Task A_difference_on_the_page_stops_and_nothing_read_there_reaches_the_log()
    {
        await using var run = await Run.Start();
        run.Pages.Shown["route"] = "XMARKER99";
        await run.Planned();
        await run.Feed();
        var ask = await run.Ask(a => Window(a) == "stopped");
        Assert.Contains("XMARKER99", Line(ask));
        Assert.Contains("XAMPL1A", Line(ask));
        Assert.Equal(0, run.Pages.Window.Clicks);
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open");
        Assert.Equal(1, run.Pages.Window.Fronts);
        Assert.DoesNotContain(run.Host.Log, l => l.Contains("XMARKER99"));
    }

    private sealed class NotTold(bool may = false) : IFilingJobTold
    {
        public FilingAt? At;
        public int Asked;
        public void Step(FilingStep step) => At = step.At;
        public Task<bool> MayPressAsync()
        {
            Asked++;
            return Task.FromResult(may);
        }
        public bool SwitchedOn => true;
        public void NoWindow() { }
    }

    // With the press used the job's address has no values: the held window, whose address has them, is never opened afresh.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task A_held_window_is_opened_afresh_only_for_a_job_at_its_own_address(bool pressed, int again)
    {
        var (pages, clock) = (new ScriptedPages(), new ManualClock());
        var address = new Uri("https://my.vatsim.net/pilots/flightplan?raw=" + Uri.EscapeDataString("(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA1003\n-N0420F250 XAAAB DCT XAAAC\n-XEXB0035 XEXC\n-0)"));
        var place = new WayPoint.Core.Plugins.PluginPages(null, () => VatsimForm.Plugins);
        var window = new FilingWindow(pages, clock, job => place.Filing(VatsimForm.On, job.Address));
        FilingJob Job(bool look) => new("f", "p", look && pressed ? new UriBuilder(address) { Query = "" }.Uri : address, look ? null : VatsimForm.Text(address), look, new NotTold()) { On = VatsimForm.On };
        window.File(Job(look: false));
        pages.Window.SignIn = true;
        await window.LookAsync();
        window.File(Job(look: true));
        Assert.Equal((1, 1, again), (pages.Windows.Count, pages.Window.Fronts, pages.Window.Agains));
        window.Stop();
    }

    [Fact]
    public async Task A_form_that_was_on_the_screen_and_is_opened_again_is_not_filed_by_wayPoint()
    {
        var (pages, clock, told) = (new ScriptedPages(), new ManualClock(), new NotTold(may: true));
        var address = new Uri("https://my.vatsim.net/pilots/flightplan?raw=" + Uri.EscapeDataString("(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA1003\n-N0420F250 XAAAB DCT XAAAC\n-XEXB0035 XEXC\n-0)"));
        var place = new WayPoint.Core.Plugins.PluginPages(null, () => VatsimForm.Plugins);
        var window = new FilingWindow(pages, clock, job => place.Filing(VatsimForm.On, job.Address));
        void File() => window.File(new("f", "p", address, VatsimForm.Text(address), false, told) { On = VatsimForm.On });
        async Task Looks(int looks)
        {
            for (var i = 0; i < looks; i++)
            {
                clock.Advance(FilingWindow.Every);
                await window.LookAsync();
            }
        }
        File();
        pages.Window.SignIn = true;
        await Looks(1);
        File();
        pages.Window.SignIn = false;
        pages.Window.Load(address);
        await Looks(1);
        pages.Window.Load(address);
        await Looks(10);
        Assert.Equal((1, 0, 0), (pages.Window.Fronts, pages.Window.Clicks, told.Asked));
        Assert.Equal(FilingAt.CantTell, told.At);
        window.Stop();
    }

    // The flight has the press as used and nothing went to the page: the button leaves an error there, and nothing is pressed after it.
    [Fact]
    public async Task A_window_whose_press_was_never_sent_is_opened_afresh_and_can_not_press()
    {
        var (pages, clock, told) = (new ScriptedPages(), new ManualClock(), new NotTold(may: false));
        var address = new Uri("https://my.vatsim.net/pilots/flightplan?raw=" + Uri.EscapeDataString("(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA1003\n-N0420F250 XAAAB DCT XAAAC\n-XEXB0035 XEXC\n-0)"));
        var place = new WayPoint.Core.Plugins.PluginPages(null, () => VatsimForm.Plugins);
        var window = new FilingWindow(pages, clock, job => place.Filing(VatsimForm.On, job.Address));
        window.File(new("f", "p", address, VatsimForm.Text(address), false, told) { On = VatsimForm.On });
        async Task Looks()
        {
            for (var i = 0; i < 10; i++)
            {
                clock.Advance(FilingWindow.Every);
                await window.LookAsync();
            }
        }
        await Looks();
        Assert.Equal(1, told.Asked);
        window.File(new("f", "p", new UriBuilder(address) { Query = "" }.Uri, null, true, new NotTold()) { On = VatsimForm.On });
        Assert.Equal((1, 1), (pages.Windows.Count, pages.Window.Agains));
        pages.Window.Load(address);
        await Looks();
        Assert.Equal((1, 0), (told.Asked, pages.Window.Clicks));
        window.Stop();
    }

    // The page after the press may be an error, on which the window that pressed opens nothing again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task After_the_press_the_button_opens_a_window_that_can_not_press_and_has_none_of_the_plans_values(bool sameAddress)
    {
        var (pages, clock, told) = (new ScriptedPages(), new ManualClock(), new NotTold(may: true));
        var address = new Uri("https://my.vatsim.net/pilots/flightplan?raw=" + Uri.EscapeDataString("(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA1003\n-N0420F250 XAAAB DCT XAAAC\n-XEXB0035 XEXC\n-0)"));
        var place = new WayPoint.Core.Plugins.PluginPages(null, () => VatsimForm.Plugins);
        var window = new FilingWindow(pages, clock, job => place.Filing(VatsimForm.On, job.Address));
        var look = new FilingJob("f", "p", sameAddress ? address : new UriBuilder(address) { Query = "" }.Uri, null, true, new NotTold()) { On = VatsimForm.On };
        window.File(new("f", "p", address, VatsimForm.Text(address), false, told) { On = VatsimForm.On });
        var first = pages.Window;
        async Task Looks(TimeSpan time)
        {
            for (var t = TimeSpan.Zero; t < time; t += FilingWindow.Every)
            {
                clock.Advance(FilingWindow.Every);
                await window.LookAsync();
            }
        }
        await Looks(new FilingLimits().Settled + TimeSpan.FromSeconds(1));
        Assert.Equal((1, FilingAt.Pressed), (first.Clicks, told.At));
        // The press may still be on its way: its window stays.
        window.File(look);
        Assert.Equal((1, false, 0), (pages.Windows.Count, first.Closed, first.Fronts));
        // Expired within wayPoint's own limit on the site: the window stays, and none is opened.
        pages.Limit = new(OutsideWhy.Count, clock.GetUtcNow().AddMinutes(5), TimeSpan.FromMinutes(5), "Invented limit.");
        first.Request.Answered!(419);
        await Looks(TimeSpan.FromSeconds(1));
        Assert.Equal((1, false), (pages.Windows.Count, first.Closed));
        pages.Limit = null;
        await Looks(new FilingLimits().Confirm);
        Assert.Equal(FilingAt.CantTell, told.At);
        // With no turn at the site the window there is stays.
        pages.Limit = new(OutsideWhy.Count, clock.GetUtcNow().AddMinutes(5), TimeSpan.FromMinutes(5), "Invented limit.");
        window.File(look);
        Assert.Equal((1, false, 1), (pages.Windows.Count, first.Closed, first.Fronts));
        pages.Limit = null;
        window.File(look);
        var second = pages.Window;
        Assert.Equal((2, true, 1, ""), (pages.Windows.Count, first.Closed, second.Fronts, second.Request.Start.Query));
        Assert.Equal("function () { return null; }", second.Request.Script);
        await Looks(new FilingLimits().Settled + TimeSpan.FromSeconds(1));
        Assert.Empty(second.Commands);
        // From then on it is a window as any other.
        window.File(look);
        Assert.Equal((2, 2), (pages.Windows.Count, second.Fronts));
        window.Stop();
    }

    /// <summary>The one value that differs is there as data, both sides, so the page need not read the sentence.</summary>
    [Fact]
    public async Task The_value_that_differs_is_told_with_both_sides()
    {
        await using var run = await Run.Start();
        run.Pages.Shown["level"] = "24000";
        await run.Planned();
        await run.Feed();
        var ask = await run.Ask(a => Window(a) == "stopped");
        var differs = ask.GetProperty("differs");
        Assert.Equal("wayPoint did not file: the level is not the same.", differs.GetProperty("said").GetString());
        Assert.Equal(("Your plan", "The VATSIM form", "24000"), (differs.GetProperty("here").GetProperty("name").GetString(),
            differs.GetProperty("there").GetProperty("name").GetString(), differs.GetProperty("there").GetProperty("value").GetString()));
        Assert.Contains(differs.GetProperty("here").GetProperty("value").GetString()!, Line(ask));
    }

    [Fact]
    public async Task No_press_that_reads_again_comes_between_a_filing_at_work()
    {
        // The window's clock stands while the presses are made, so the filing is at work for all of them, however slow the PC.
        await using var run = await Run.Start(clock: new ManualClock());
        await run.Planned();
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        Assert.True(run.Host.Filing.Busy);
        await ReadAgainTests.Refused(run.Host, "filing-busy", vamsys: "setup-needed");
        Assert.False(Assert.Single(run.Pages.Windows).Closed);
        await run.LookUntil(() => run.Pages.Window.Clicks == 1);
    }

    [Fact]
    public async Task At_its_own_limit_wayPoint_waits_and_then_files_by_itself()
    {
        await using var run = await Run.Start();
        await run.Planned();
        var until = run.Source.Hand.GetUtcNow().AddMinutes(5);
        run.Pages.Limit = new(OutsideWhy.Count, until, TimeSpan.FromMinutes(5), "Invented limit.");
        await run.Feed();
        var ask = await run.Ask(a => Window(a) == "limited");
        Assert.False(ask.TryGetProperty("open", out _));
        var told = ask.GetProperty("until").GetDateTimeOffset();
        Assert.True(told >= until && told - until < TimeSpan.FromMinutes(1) && told.Second == 0);
        Assert.Equal("Invented limit. Then wayPoint files by itself.", Line(ask));
        run.Pages.Limit = null;
        await run.Feed(120);
        Assert.Empty(run.Pages.Windows);
        await run.Feed(181);
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        await run.Until(() => run.Pages.Window.Clicks == 1);
    }

    [Fact]
    public async Task A_pilot_who_files_during_the_limit_is_not_followed_by_a_filing_of_wayPoints()
    {
        await using var run = await Run.Start();
        await run.Planned();
        run.Pages.Limit = new(OutsideWhy.Count, run.Source.Hand.GetUtcNow().AddMinutes(5), TimeSpan.FromMinutes(5), "Invented limit.");
        await run.Feed();
        await run.Ask(a => Window(a) == "limited");
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open", new { site = true });
        var ask = await run.Ask(a => Window(a) == "stopped");
        Assert.DoesNotContain("by itself", Line(ask));
        run.Pages.Limit = null;
        await run.Feed(400);
        await run.Feed();
        await run.Quiet();
        Assert.Empty(run.Pages.Windows);
    }

    [Fact]
    public async Task A_filing_made_meanwhile_closes_the_window_without_a_press()
    {
        await using var run = await Run.Start();
        await run.Planned();
        run.Pages.Shown["route"] = "XAAAF";
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        run.Source.Hand.Advance(TimeSpan.FromSeconds(1));
        run.Vatsim.Filed = ScriptedVatsim.Plan(run.Source.Hand.GetUtcNow());
        await run.Feed();
        await run.Ask(a => Is(a, "seen"));
        await run.Until(() => run.Pages.Window.Closed);
        Assert.Equal(0, run.Pages.Window.Clicks);
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("flight")]
    [InlineData("stale")]
    [InlineData("standing")]
    [InlineData("flight before online")]
    public async Task A_press_is_refused_once_it_no_longer_fits(string what)
    {
        await using var run = await Run.Start();
        await run.Planned();
        await run.Feed();
        await run.Ask(a => Window(a) == "working");
        var planId = run.Record!.PlanId;
        var older = ScriptedVatsim.Plan(Example().StartUtc.AddHours(-2));
        if (what == "standing") run.Vatsim.Prefile = older;
        if (what == "flight before online") run.Vatsim.Connected = older with { Departure = "XEXB", Arrival = "XEXA" };
        if (what is "standing" or "flight before online") await run.Feed();
        if (what == "stale") run.Source.Hand.Advance(TimeSpan.FromMinutes(5));
        var may = await run.Host.Command((s, now) =>
            s.MayFile(what == "flight" ? "other" : run.Id, what == "plan" ? "other" : planId, now));
        Assert.False(may);
        Assert.Null(run.Record!.PressedAt);
    }

    [Fact]
    public async Task A_save_that_fails_means_no_click_and_none_later()
    {
        Refusing? failing = null;
        // The window looks only when the test moves its clock: the store fails before the first look, so before any press.
        await using var run = await Run.Start(store: f => failing = new Refusing(FlightStore.Open(f.Db)), clock: new ManualClock());
        await run.Planned();
        await run.Feed();
        await run.Ask(a => Window(a) == "working");
        var planId = run.Record!.PlanId;
        failing!.Fail = true;
        Assert.False(await run.Host.Command((s, now) => s.MayFile(run.Id, planId, now)));
        var ask = await run.Ask(a => Line(a).Contains("can't save"));
        Assert.Equal("stopped", Window(ask));
        Assert.False(await run.Host.Command((s, now) => s.MayFile(run.Id, planId, now)));
        // Past the settling time, look by look, each awaited: nothing is pressed.
        for (var i = 0; i < (new FilingLimits().Settled + TimeSpan.FromSeconds(2)) / FilingWindow.Every; i++) await run.Look();
        Assert.All(run.Pages.Windows, w => Assert.Equal(0, w.Clicks));
    }

    /// <summary>The form was pressed, its page has expired, and the site asks for the sign-in when it is opened again.</summary>
    private static async Task<ScriptedWindow> Expired(Run run)
    {
        await run.Until(() => run.Pages.Windows.Count == 1 && run.Pages.Window.Clicks == 1);
        var pressed = run.Pages.Window;
        pressed.Request.Answered!(419);
        await run.Until(() => run.Pages.Windows.Count == 2);
        var again = run.Pages.Window;
        again.SignIn = true;
        Assert.Equal((true, ""), (pressed.Closed, again.Request.Start.Query));
        Assert.Equal("Sign in to VATSIM", Words(await run.Ask(a => Window(a) == "waiting")));
        return again;
    }

    [Fact]
    public async Task A_page_that_expired_after_the_press_asks_for_the_sign_in_and_nothing_is_pressed_again()
    {
        await using var run = await Run.Start();
        await run.Planned();
        await run.Feed();
        var again = await Expired(run);
        // The pilot's press shows the window that waits, however often.
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open");
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open");
        Assert.Equal((2, 2), (run.Pages.Windows.Count, again.Fronts));
        // Signed in, the site leads to the form with the plan's values.
        again.SignIn = false;
        again.Load(run.Pages.Windows[0].Request.Start);
        await run.Ask(a => Window(a) != "waiting");
        await run.Quiet();
        Assert.Equal((1, 2, 0), (run.Clicks, run.Pages.Windows.Count, again.Clicks));
        run.Vatsim.Filed = ScriptedVatsim.Plan(run.Source.Hand.GetUtcNow());
        await run.Feed();
        await run.Ask(a => Is(a, "seen"));
        await run.Until(() => again.Closed);
    }

    [Fact]
    public async Task A_filing_the_network_shows_ends_the_question_to_sign_in()
    {
        await using var run = await Run.Start();
        await run.Planned();
        await run.Feed();
        var again = await Expired(run);
        run.Source.Hand.Advance(TimeSpan.FromSeconds(1));
        run.Vatsim.Filed = ScriptedVatsim.Plan(run.Source.Hand.GetUtcNow());
        await run.Feed();
        await run.Ask(a => Is(a, "seen"));
        await run.Until(() => again.Closed);
        Assert.Equal(1, run.Clicks);
    }

    [Fact]
    public async Task Cancelling_at_the_sign_in_after_the_press_closes_its_window_and_opens_no_other()
    {
        await using var run = await Run.Start();
        await run.Planned();
        await run.Feed();
        var again = await Expired(run);
        await run.Host.Ok($"/api/flights/{run.Id}/cancel");
        await run.Until(() => again.Closed);
        again.Request.Answered!(419);
        await run.Quiet();
        Assert.Equal((2, 1), (run.Pages.Windows.Count, run.Clicks));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_pressed_flight_is_kept_over_a_restart_and_never_pressed_again(bool expired)
    {
        using var folder = new TempFolder();
        string id;
        await using (var run = await Run.Start(folder: folder))
        {
            await run.Planned();
            await run.Feed();
            await run.Until(() => run.Pages.Windows.Count == 1 && run.Pages.Window.Clicks == 1);
            if (expired) await Expired(run);
            id = run.Id;
        }
        await using var again = await Run.Start(folder: folder);
        again.Id = id;
        var state = await again.Host.State();
        Assert.Equal(id, state.GetProperty("flight").GetProperty("id").GetString());
        var ask = Run.Filing(state);
        Assert.Equal("wayPoint doesn't know if the plan was filed. Look on myVATSIM first.", Line(ask));
        Assert.False(state.GetProperty("flight").GetProperty("network").GetProperty("filing").TryGetProperty("copy", out _));
        await again.Feed();
        await again.Host.Ok($"/api/flights/{id}/filing/open");
        var window = Assert.Single(again.Pages.Windows);
        // Without the values, so nothing invites a second filing.
        Assert.Equal("", window.Request.Start.Query);
        await again.Quiet();
        Assert.Empty(window.Commands);
    }

    [Fact]
    public async Task Without_a_feed_the_check_says_it_cannot_read_and_goes_on_when_it_can()
    {
        await using var run = await Run.Start();
        run.Vatsim.Silent = true;
        await run.Planned();
        await run.Feed();
        await run.Feed(61);
        var ask = await run.Ask(a => Line(a).StartsWith("wayPoint did not file: VATSIM's data was not read. "));
        Assert.Equal("stopped", Window(ask));
        Assert.Empty(run.Pages.Windows);
        run.Vatsim.Silent = false;
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
    }

    [Theory]
    [InlineData("XOTHER9", "XEXB")]
    [InlineData("XAMPLE1", "XEXB")]
    [InlineData("XAMPLE1", null)]
    public async Task While_the_callsign_before_is_online_nothing_is_filed_and_a_fresh_feed_without_it_goes_on(string callsign, string? from)
    {
        await using var run = await Run.Start();
        // The flight before went the other way.
        run.Vatsim.Connected = ScriptedVatsim.Plan(run.Source.Hand.GetUtcNow()) with { Departure = from, Arrival = "XEXA" };
        run.Vatsim.Callsign = callsign;
        await run.Planned();
        await run.Feed();
        var ask = await run.Ask(a => Line(a) == $"You are still connected as {callsign}. Disconnect in vPilot: wayPoint files after that.");
        Assert.Equal(("waiting", null), (Window(ask), Words(ask)));
        // No fresh feed is no proof that the pilot is off.
        run.Vatsim.Silent = true;
        await run.Feed(61);
        await run.Quiet();
        Assert.Empty(run.Pages.Windows);
        (run.Vatsim.Silent, run.Vatsim.Connected) = (false, null);
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
    }

    private static string? Words(JsonElement ask) => ask.TryGetProperty("open", out var w) ? w.GetString() : null;

    /// <summary>A second VATSIM ID, so that changing it stops the job and leaves the flight fileable.</summary>
    private const string OtherId = "9000002";

    [Theory]
    [InlineData("switch")]
    [InlineData("id")]
    public async Task A_job_wayPoint_stops_before_the_press_leaves_a_button_and_presses_nothing(string what)
    {
        await using var run = await Run.Start();
        await run.Planned();
        run.Pages.Shown["route"] = null;
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        await run.Ask(a => Window(a) == "working");
        var window = run.Pages.Window;
        // Signed out: the job waits, so the stop comes before any press.
        window.SignIn = true;
        await run.Ask(a => Window(a) == "waiting");
        if (what == "switch")
        {
            await run.Host.Setup("vatsim/window", new { on = false });
            // The jobs are looked at after the session's next piece of work.
            await run.Host.Command((_, _) => true);
            await run.Until(() => window.Closed);
            await run.Host.Setup("vatsim/window", new { on = true });
            // Switching on checks the sign-in in a window of its own.
            await run.Pages.ForgetChecks(run.Host);
        }
        else await run.Host.Setup("vatsim", new { value = OtherId });
        await run.Until(() => window.Closed);
        var ask = await run.Ask(a => Window(a) == "stopped");
        Assert.Equal("wayPoint did not file: myVATSIM's page was closed. File it on the form.", Line(ask));
        Assert.Equal("Look at the form", Words(ask));
        var before = run.Pages.Windows.Count;
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open");
        await run.Until(() => run.Pages.Windows.Count == before + 1);
        await run.Quiet();
        Assert.Equal(0, window.Clicks);
        Assert.All(run.Pages.Windows, w => Assert.Equal(0, w.Clicks));
        Assert.Null(run.Record!.PressedAt);
    }

    [Theory]
    [InlineData("switch")]
    [InlineData("id")]
    public async Task A_job_wayPoint_stops_after_the_press_says_it_cannot_tell(string what)
    {
        await using var run = await Run.Start();
        await run.Planned();
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1 && run.Pages.Window.Clicks == 1);
        await run.Ask(a => Line(a).StartsWith("Sent. "));
        var window = run.Pages.Window;
        if (what == "switch")
        {
            await run.Host.Setup("vatsim/window", new { on = false });
            // The jobs are looked at after the session's next piece of work.
            await run.Host.Command((_, _) => true);
            await run.Until(() => window.Closed);
            await run.Host.Setup("vatsim/window", new { on = true });
            // Switching on checks the sign-in in a window of its own.
            await run.Pages.ForgetChecks(run.Host);
        }
        else await run.Host.Setup("vatsim", new { value = OtherId });
        await run.Until(() => window.Closed);
        var ask = await run.Ask(a => Window(a) == "stopped");
        Assert.Equal("wayPoint doesn't know if the plan was filed. Look on myVATSIM first.", Line(ask));
        Assert.Equal("Look at myVATSIM", Words(ask));
        var before = run.Pages.Windows.Count;
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open");
        await run.Until(() => run.Pages.Windows.Count == before + 1);
        Assert.Equal("", run.Pages.Window.Request.Start.Query);
        await run.Quiet();
        Assert.Equal(1, window.Clicks);
        Assert.Equal(0, run.Pages.Window.Clicks);
    }

    /// <summary>A job that holds its window at the sign-in, before any press.</summary>
    private static async Task<ScriptedWindow> Held(Run run)
    {
        run.Pages.Shown["route"] = null;
        await run.Feed();
        await run.Until(() => run.Pages.Windows.Count == 1);
        var window = run.Pages.Window;
        window.SignIn = true;
        await run.Ask(a => Window(a) == "waiting");
        return window;
    }

    /// <summary>The page is signed in and shows the link's values: a job still running presses now.</summary>
    private static async Task SignInDone(Run run, ScriptedWindow window)
    {
        window.Shown.Clear();
        window.SignIn = false;
        window.Load(window.Address);
        await run.Quiet();
    }

    [Fact]
    public async Task Leaving_the_stand_meanwhile_means_no_press()
    {
        await using var run = await Run.Start();
        await run.Planned();
        var window = await Held(run);
        await run.OffBlocks();
        await SignInDone(run, window);
        Assert.Equal(0, run.Clicks);
        Assert.Null(run.Record!.PressedAt);
    }

    [Fact]
    public async Task Cancelling_the_flight_closes_the_window_without_a_press()
    {
        await using var run = await Run.Start();
        await run.Planned();
        var window = await Held(run);
        await run.Host.Ok($"/api/flights/{run.Id}/cancel");
        await run.Until(() => window.Closed);
        await SignInDone(run, window);
        Assert.Equal(0, run.Clicks);
        Assert.Single(run.Pages.Windows);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_second_plan_is_never_filed_by_itself(bool pressed)
    {
        var clock = new ManualClock();
        await using var run = await Run.Start(clock: clock);
        await run.Planned();
        // The window looks only when the clock moves: advance until the thing waited for is there.
        async Task Looks(Func<Task<bool>> done)
        {
            var until = DateTime.UtcNow + Hung;
            while (!await done())
            {
                Assert.True(DateTime.UtcNow < until, "timed out");
                clock.Advance(FilingWindow.Every);
                await run.Host.Filing.LookAsync();
            }
        }
        ScriptedWindow window;
        if (pressed)
        {
            await run.Feed();
            await Looks(() => Task.FromResult(run.Pages.Windows.Count == 1 && run.Clicks == 1));
            window = run.Pages.Window;
        }
        else
        {
            run.Pages.Shown["route"] = null;
            await run.Feed();
            await Looks(() => Task.FromResult(run.Pages.Windows.Count == 1));
            window = run.Pages.Window;
            window.SignIn = true;
            await Looks(async () => Window(Run.Filing(await run.Host.State())) == "waiting");
        }
        var first = run.Record!.PlanId;
        // The second plan is made 12 minutes into the flight.
        await run.Feed(900);
        await run.Read(id => Plans.Read("made-again.json", id));
        // The picked plan stays, and the newer one is shown beside it.
        Assert.Equal("900000004", (await run.Host.Until(s => s.GetProperty("flight").TryGetProperty("planRead", out var read)
            && read.TryGetProperty("latest", out var latest) && latest.TryGetProperty("requestId", out var id) && id.GetString() == "900000004"))
            .GetProperty("flight").GetProperty("planRead").GetProperty("latest").GetProperty("requestId").GetString());
        if (!pressed)
        {
            // Plan replaced while the window is held: the press is refused.
            window.Shown.Clear();
            window.SignIn = false;
            window.Load(window.Address);
            await Looks(async () => Line(Run.Filing(await run.Host.State())) == "wayPoint did not file: the flight or its plan changed. Look on myVATSIM first. File your plan on the form only if none is there.");
        }
        await run.Feed();
        // Past the settling time, with the look awaited: nothing more is pressed.
        clock.Advance(new FilingLimits().Settled + TimeSpan.FromSeconds(1));
        await run.Host.Filing.LookAsync();
        Assert.Equal(pressed ? 1 : 0, run.Clicks);
        Assert.Single(run.Pages.Windows);
        Assert.Equal(first, run.Record!.PlanId);
    }

    [Fact]
    public async Task One_press_over_a_page_reload_an_aircraft_load_the_button_and_a_resume()
    {
        await using var run = await Run.Start();
        await run.Planned();
        await run.AtOrigin();
        await run.Feed();
        await run.Until(() => run.Clicks == 1);
        var window = run.Pages.Window;

        window.Load(window.Address);
        await run.Quiet();
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open");
        await run.Send(at => new SimFlightLoaded(at, false, false));
        await run.AtOrigin();
        await run.Feed();
        await run.Quiet();
        Assert.Equal(1, run.Clicks);

        await run.OffBlocks();
        await run.Send(at => new SimClosed(at));
        var question = (await run.Host.Until(s => s.GetProperty("flight").GetProperty("interruption").ValueKind != JsonValueKind.Null))
            .GetProperty("flight").GetProperty("interruption");
        await run.Host.Ok($"/api/flights/{run.Id}/resume", question);
        await run.AtOrigin();
        await run.Feed();
        await run.Quiet();
        Assert.Equal(1, run.Clicks);
        Assert.NotNull(run.Record!.PressedAt);
    }

    [Fact]
    public async Task A_feed_that_stays_silent_after_the_press_ends_in_cannot_tell()
    {
        var clock = new ManualClock();
        await using var run = await Run.Start(clock: clock);
        await run.Planned();
        await run.Feed();
        async Task Looks(TimeSpan each, Func<bool> done)
        {
            var until = DateTime.UtcNow + Hung;
            while (!done())
            {
                Assert.True(DateTime.UtcNow < until, "timed out");
                clock.Advance(each);
                await Task.Delay(20);
            }
        }
        await Looks(FilingWindow.Every, () => run.Pages.Windows.Count == 1 && run.Clicks == 1);
        run.Vatsim.Silent = true;
        await run.Feed();
        await Looks(TimeSpan.FromMinutes(1), () => run.Host.Log.Contains("VATSIM filing window: cant tell")
            || run.Host.Log.Contains("VATSIM filing window: can't tell"));
        var ask = await run.Ask(a => Line(a) == "wayPoint doesn't know if the plan was filed. Look on myVATSIM first.");
        Assert.Equal(("current", "stopped"), (ask.GetProperty("state").GetString(), Window(ask)));
        Assert.Equal(1, run.Clicks);
    }

    [Theory]
    [InlineData("https://my.vatsim.net/", "https://my.vatsim.example/", "wayPoint did not file: the plan has no filing text it can read.")]
    [InlineData("XEXB0035+XEXC", "XEXD0035+XEXC", "wayPoint did not file: the link has ")]
    public async Task A_link_to_another_host_or_with_another_text_opens_no_window(string was, string is_, string line)
    {
        await using var run = await Run.Start();
        await run.Fly();
        await run.Host.Until(Calls.ReadIdle);
        await run.Read(id =>
        {
            var raw = Plans.Text("matching.json", id);
            var changed = raw.Replace(was, is_).Replace(was.Replace("/", "\\/"), is_.Replace("/", "\\/"));
            Assert.NotEqual(raw, changed);
            return new(SimBriefPlugged.Plan(changed), changed);
        });
        await run.Feed();
        var ask = await run.Ask(a => Line(a).StartsWith(line));
        Assert.Equal("stopped", Window(ask));
        await run.Quiet();
        Assert.DoesNotContain(run.Pages.Windows, w => w.Request.Title.Contains("VATSIM"));
    }

    [Fact]
    public async Task Without_a_runtime_a_pressed_flight_gets_the_page_without_the_values()
    {
        using var folder = new TempFolder();
        string id;
        await using (var run = await Run.Start(folder: folder))
        {
            await run.Planned();
            await run.Feed();
            await run.Until(() => run.Clicks == 1);
            id = run.Id;
        }
        await using var again = await Run.Start(folder: folder);
        again.Pages.Unavailable = true;
        await again.Host.Ok($"/api/flights/{id}/filing/open");
        await again.Until(() => again.Host.Opener.Opened.Any(u => u.AbsolutePath == "/pilots/flightplan"));
        Assert.Equal("", again.Host.Opener.Opened.Last().Query);
    }

    [Fact]
    public async Task A_locked_PC_gets_nothing_the_filing_says()
    {
        await using var run = await Run.Start();
        run.Pages.Shown["route"] = "XMARKER99";
        await run.Planned();
        await run.Feed();
        await run.Ask(a => Window(a) == "stopped");
        var pin = Pins.NewPin();
        Assert.Equal(PinResult.Ok, (await run.Host.Lock.SetAsync(pin, null, null)).Result);
        string[] secrets = ["XMARKER99", "wayPoint did not file", "XAMPL1A"];
        // Control: every value is really in what an unlocked caller gets.
        var visible = await LockHostTests.Visible(run.Host, await LockHostTests.Unlock(run.Host, pin), "/api/state");
        foreach (var secret in secrets) Assert.Contains(secret, visible);
        run.Host.Lock.LockAll();
        var expired = await LockHostTests.Unlock(run.Host, pin);
        run.Host.LockClock.Advance(TimeSpan.FromMinutes(16));
        await LockHostTests.RefusedEverywhere(run.Host, run.Id, expired, secrets);
        Assert.Equal(0, run.Pages.Window.Fronts);
    }

    [Fact]
    public async Task An_offline_flight_never_opens_it()
    {
        await using var run = await Run.Start();
        await run.Host.Setup("scenarios", new { scenarios = new[] { "simbriefOffline", "justFly" } });
        await run.Pages.ForgetChecks(run.Host);
        await run.Host.Ok("/api/flights", Calls.Offline);
        await run.Feed();
        await run.Quiet();
        Assert.DoesNotContain(run.Pages.Windows, w => w.Request.Title.Contains("VATSIM"));
    }
}
