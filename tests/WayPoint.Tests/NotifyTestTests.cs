using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>Where the notifications appear, whether the sim can show a card now, and "Send a test". Nothing reaches Windows or a sim.</summary>
public sealed class NotifyTestTests
{
    private const string WherePath = "/api/setup/notifications/where", TestPath = "/api/setup/notifications/test", SimPath = "/api/setup/notifications/sim";

    private sealed class FakeToasts : IToastSender
    {
        public List<Toast> Shown { get; } = [];
        public bool Refuses, Breaks;
        public bool? Setting;
        public bool? Shows() => Setting;
        public bool Show(Toast toast)
        {
            if (Breaks) throw new InvalidOperationException("secretwords");
            if (!Refuses) lock (Shown) Shown.Add(toast);
            return !Refuses;
        }
        public void Hide(string tag) { }
    }

    /// <summary>The service as the program puts it together, always with wayPoint in front, and an app in the sim that asks when the clock says.</summary>
    private sealed class Rig
    {
        public ManualClock Clock { get; } = new();
        public FakeToasts Windows { get; } = new();
        public SimCards Cards { get; }
        public ToastService Service { get; }
        public List<string> Log { get; } = [];
        public NotificationSettings On = new();
        public bool Loaded = true, AppAsks = true;
        /// <summary>What the app was given, in the order it came.</summary>
        public List<CardView> Given { get; } = [];

        public Rig(NotifyWhere where = NotifyWhere.Automatic)
        {
            On = On with { Where = where };
            Cards = new(() => Loaded, () => false, Clock);
            var hub = new SnapshotHub();
            hub.Publish(JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots", "vatsim-connect.json")), Snapshot.Json)!);
            Service = new(hub, () => On, () => true, () => false, Log.Add, (_, _) => Task.CompletedTask, _ => { })
                { Sender = Windows, CardSender = Cards, Clock = Clock, CardPossible = _ => Cards.State is { Loaded: true, Settled: true } };
        }

        /// <summary>One second goes by, with the app's question in it.</summary>
        public void Second()
        {
            if (AppAsks) foreach (var card in Cards.Asked()) if (Given.All(g => g.Id != card.Id)) Given.Add(card);
            for (var n = 0; n < 10; n++) Clock.Advance(TimeSpan.FromMilliseconds(100));
        }

        public void Seconds(int count) { for (var n = 0; n < count; n++) Second(); }

        public async Task<(bool Windows, bool Sim)?> Press()
        {
            var test = Service.TestAsync();
            for (var n = 0; n < 200 && !test.IsCompleted; n++)
            {
                await Task.Delay(5);
                Second();
            }
            return await test is { } went ? (went.Windows, went.Sim) : null;
        }
    }

    [Fact]
    public void The_rule_of_the_test()
    {
        Place W = new(true, false), C = new(false, true), Both = new(true, true);
        foreach (var (where, without, with) in new[] { (NotifyWhere.Automatic, W, Both), (NotifyWhere.Windows, W, W), (NotifyWhere.Sim, W, C), (NotifyWhere.Both, W, Both) })
            Assert.Equal((where, without, with), (where, Places.OfTest(where, false), Places.OfTest(where, true)));
    }

    [Theory]
    [InlineData(NotifyWhere.Automatic, true, true)]
    [InlineData(NotifyWhere.Windows, true, false)]
    [InlineData(NotifyWhere.Sim, false, true)]
    [InlineData(NotifyWhere.Both, true, true)]
    public async Task With_a_card_possible_each_choice_goes_where_it_says_and_the_answer_is_what_was_sent(NotifyWhere where, bool windows, bool sim)
    {
        var rig = new Rig(where);
        rig.Seconds(11);
        Assert.Equal((windows, sim), await rig.Press());
        Assert.Equal((windows ? 1 : 0, sim ? 1 : 0), (rig.Windows.Shown.Count, rig.Given.Count));
        foreach (var toast in rig.Windows.Shown) Assert.Equal(("test", "Test from wayPoint", "This is how a notification looks here.", 0, false), (toast.Tag, toast.Title, toast.Body, toast.Buttons.Count, toast.Silent));
        foreach (var card in rig.Given) Assert.Equal(("test", "Test from wayPoint", "This is how a notification looks here."), (card.Look, card.Title, card.Text));
        // Windows is not told a second time, and the card goes after 10 seconds.
        rig.Service.Watch();
        Assert.Equal(sim ? 1 : 0, rig.Cards.Asked().Count);
        rig.Seconds(11);
        rig.Service.Watch();
        Assert.Empty(rig.Cards.Asked());
        Assert.Equal(windows ? 1 : 0, rig.Windows.Shown.Count);
    }

    /// <summary>No flight, no app, one that began just now, one that fell silent: Windows has it and no card comes later.</summary>
    [Theory]
    [InlineData("noFlight")]
    [InlineData("noApp")]
    [InlineData("justBegan")]
    [InlineData("silentForLong")]
    [InlineData("silentJustNow")]
    [InlineData("landedOut")]
    public async Task Without_a_card_every_choice_is_Windows_and_the_answer_says_so(string how)
    {
        foreach (var where in Enum.GetValues<NotifyWhere>())
        {
            var rig = new Rig(where) { AppAsks = how != "noApp", Loaded = how != "noFlight" };
            rig.Seconds(how == "justBegan" ? 5 : 15);
            // Its last question was under 5 seconds ago, so a card still counts as possible: only the wait can tell.
            if (how is "silentJustNow" or "silentForLong") rig.AppAsks = false;
            if (how == "silentForLong") rig.Seconds(6);
            if (how == "silentJustNow") Assert.True(rig.Cards.State.Settled);
            if (how == "landedOut") rig.Loaded = false;
            Assert.Equal((how, where, (true, false)), (how, where, await rig.Press()));
            Assert.Equal((how, where, 1), (how, where, rig.Windows.Shown.Count));
            // The app is back, or the flight is there: the test is told already.
            (rig.AppAsks, rig.Loaded) = (true, true);
            rig.Seconds(12);
            rig.Service.Watch();
            Assert.Empty(rig.Given);
            Assert.Single(rig.Windows.Shown);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_Windows_refuses_was_not_sent_there(bool breaks)
    {
        var rig = new Rig(NotifyWhere.Both);
        (rig.Windows.Refuses, rig.Windows.Breaks) = (true, breaks);
        Assert.Equal((false, false), await rig.Press());
        rig.Seconds(12);
        Assert.Equal((false, true), await rig.Press());
        Assert.DoesNotContain(rig.Log, l => l.Contains("secretwords"));
    }

    [Fact]
    public async Task With_Sound_off_the_test_is_silent_in_Windows()
    {
        var rig = new Rig { On = new(Sound: false) };
        await rig.Press();
        Assert.True(Assert.Single(rig.Windows.Shown).Silent);
    }

    /// <summary>Three red cards are up: the test has no room and takes none of them away, and Windows gets it.</summary>
    [Fact]
    public async Task Red_cards_stay_when_a_test_comes()
    {
        var rig = new Rig(NotifyWhere.Sim);
        rig.Seconds(11);
        foreach (var tag in new[] { "a", "b", "c" }) rig.Cards.Show(new(tag, ToastKind.WrongAltimeter, tag, "") { InWindows = true });
        rig.Second();
        Assert.Equal((true, false), await rig.Press());
        Assert.Equal(["a", "b", "c"], rig.Cards.Asked().Select(c => c.Title));
        Assert.Single(rig.Windows.Shown);
    }

    /// <summary>N4-R3.</summary>
    [Fact]
    public async Task Risk_3_ten_presses_in_a_second_give_one_notification()
    {
        var rig = new Rig(NotifyWhere.Both);
        rig.Seconds(11);
        var presses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => rig.Press()));
        Assert.Equal((true, true), Assert.Single(presses, p => p is not null));
        Assert.Equal((1, 1), (rig.Windows.Shown.Count, rig.Given.Count));
        rig.Seconds(5);
        Assert.NotNull(await rig.Press());
        Assert.Equal(2, rig.Windows.Shown.Count);
    }

    // Tablet, sim runs, flight loaded, app asks, long enough.
    [Theory]
    [InlineData("added", true, true, true, true, "Ready")]
    [InlineData("added", null, true, true, true, "Ready")]
    [InlineData("off", true, true, true, true, "Ready")]
    [InlineData("added", true, true, true, false, "Settling")]
    [InlineData("added", true, false, true, true, "NoFlight")]
    [InlineData("added", true, false, false, false, "NoFlight")]
    [InlineData("added", true, true, false, false, "Silent")]
    [InlineData("added", false, true, true, true, "NotRunning")]
    [InlineData("added", false, false, false, false, "NotRunning")]
    [InlineData("added", null, false, false, false, "CantTell")]
    [InlineData("off", true, true, false, false, "Add")]
    [InlineData("off", false, false, false, false, "Add")]
    [InlineData("someLeft", false, false, false, false, "Add")]
    [InlineData("adds", true, false, false, false, "Adds")]
    [InlineData("adds", null, false, false, false, "Adds")]
    [InlineData("adds", false, false, false, false, "NotRunning")]
    [InlineData("updates", true, true, false, false, "Updates")]
    [InlineData("updates", false, false, false, false, "NotRunning")]
    [InlineData("removes", true, true, false, false, "Missing")]
    [InlineData("notFound", false, false, false, false, "Missing")]
    [InlineData("foreign", true, false, false, false, "Missing")]
    [InlineData("failed", true, false, false, false, "CantTell")]
    [InlineData("failed", null, true, false, false, "CantTell")]
    [InlineData("failed", false, false, false, false, "NotRunning")]
    [InlineData("failed", true, true, true, true, "Ready")]
    [InlineData("leftOut", null, false, false, false, "Missing")]
    public void How_the_sim_stands_from_its_facts(string tablet, bool? running, bool loaded, bool alive, bool settled, string state) =>
        Assert.Equal(state, SimPlaces.Of(tablet, running, loaded, alive, settled).ToString());

    /// <summary>Whatever else is known: ready is said exactly when a card would be shown, and never of a sim that is closed.</summary>
    [Fact]
    public void Ready_is_never_said_of_a_card_that_is_not_possible()
    {
        foreach (var tablet in new[] { "off", "adds", "updates", "removes", "added", "notFound", "foreign", "failed", "someLeft", "leftOut" })
            foreach (var running in new bool?[] { true, false, null })
                foreach (var n in Enumerable.Range(0, 8))
                {
                    var (loaded, alive, settled) = ((n & 1) != 0, (n & 2) != 0, (n & 4) != 0);
                    Assert.Equal(running != false && loaded && alive && settled, SimPlaces.Of(tablet, running, loaded, alive, settled) == SimPlace.Ready);
                }
    }

    private static Task<Host> Start(string? pin = null, Func<Task<NotifyTested?>?>? test = null, SimCards? cards = null, Func<bool?>? running = null, Func<bool?>? shows = null) =>
        Host.Start(new QuietSource(), pin: pin, parted: p =>
        {
            var held = new HeldTabletPackage();
            held.Apply(true);
            return p with { NotifyTest = test, WindowsShows = shows, Cards = cards, Tablet = new(new(held, running ?? (() => true), held), p.Setup!, _ => { }) };
        });

    private static async Task<string?> State(Host host) => (await host.Http.GetFromJsonAsync<JsonElement>(SimPath)).GetProperty("state").GetString();

    [Fact]
    public async Task The_line_follows_the_app_in_the_sim()
    {
        var clock = new ManualClock();
        var loaded = false;
        bool? running = false;
        var cards = new SimCards(() => loaded, () => false, clock);
        await using var host = await Start(cards: cards, running: () => running);
        Assert.Equal("notRunning", await State(host));
        running = null;
        Assert.Equal("cantTell", await State(host));
        running = true;
        Assert.Equal("noFlight", await State(host));
        loaded = true;
        Assert.Equal("silent", await State(host));
        for (var n = 0; n < 10; n++)
        {
            cards.Asked();
            Assert.Equal((n, "settling"), (n, await State(host)));
            clock.Advance(TimeSpan.FromSeconds(1));
        }
        cards.Asked();
        Assert.Equal("ready", await State(host));
        clock.Advance(TimeSpan.FromSeconds(5.1));
        Assert.Equal("silent", await State(host));
        cards.Asked();
        Assert.Equal("settling", await State(host));
    }

    [Theory]
    [InlineData("windows", NotifyWhere.Windows)]
    [InlineData("sim", NotifyWhere.Sim)]
    [InlineData("both", NotifyWhere.Both)]
    [InlineData("automatic", NotifyWhere.Automatic)]
    public async Task Each_choice_is_saved_through_the_route_and_read_again_after_a_restart(string word, NotifyWhere where)
    {
        using var folder = new TempFolder();
        await using (var host = await Host.Start(new QuietSource(), folder: folder))
        {
            await host.Setup("notifications/sound", new { on = false });
            await host.Setup("notifications/where", new { where = word == "both" ? "sim" : "both" });
            var said = await host.Setup("notifications/where", new { where = word });
            Assert.Equal(word, said.GetProperty("notifications").GetProperty("where").GetString());
            // The other switches leave it alone.
            await host.Setup("notifications", new { needsYou = false });
        }
        await using var again = await Host.Start(new QuietSource(), folder: folder);
        Assert.Equal(new NotificationSettings(NeedsYou: false, Sound: false, Where: where), again.Setup.Settings.Notifications);
    }

    [Fact]
    public async Task A_place_wayPoint_does_not_know_and_an_old_version_change_nothing()
    {
        await using var host = await Start();
        await host.Setup("notifications/where", new { where = "sim" });
        foreach (var body in new object[] { new { where = "moon" }, new { where = "" }, new { where = "1" }, new { where = 1 }, new { }, new { where = (string?)null } })
            Assert.Equal((HttpStatusCode.BadRequest, "bad-request"), await host.Post(WherePath, body) is var (status, said) ? (status, said.Code()) : default);
        Assert.Equal((HttpStatusCode.Conflict, "setup-changed"), await host.Post(WherePath, new { where = "windows", version = "old" }) is var (late, old) ? (late, old.Code()) : default);
        Assert.Equal(NotifyWhere.Sim, host.Setup.Settings.Notifications!.Where);
    }

    [Fact]
    public async Task The_answer_of_the_test_says_where_it_went_or_why_not()
    {
        Func<Task<NotifyTested?>?> now = () => null;
        await using var host = await Start(test: () => now());
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "test-not-sent"), await host.Post(TestPath) is var (s1, b1) ? (s1, b1.Code()) : default);
        now = () => Task.FromResult<NotifyTested?>(null);
        Assert.Equal((HttpStatusCode.Conflict, "test-too-soon"), await host.Post(TestPath) is var (s2, b2) ? (s2, b2.Code()) : default);
        now = () => Task.FromResult<NotifyTested?>(new(false, false));
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "test-not-sent"), await host.Post(TestPath) is var (s3, b3) ? (s3, b3.Code()) : default);
        now = () => Task.FromResult<NotifyTested?>(new(true, false));
        Assert.Equal("""{"windows":true,"sim":false,"windowsOff":false}""", (await host.Post(TestPath)).Body.GetRawText());
        now = () => Task.FromResult<NotifyTested?>(new(false, false, true));
        var (off, why) = await host.Post(TestPath);
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "windows-off"), (off, why.Code()));
        Assert.Contains("Windows doesn't show wayPoint's notifications. Turn them on in Windows Settings, System, Notifications.", why.GetProperty("error").GetProperty("message").GetString());
    }

    /// <summary>Switched off in Windows' own settings, nothing was sent to Windows. Not readable is no reason to say so.</summary>
    [Fact]
    public async Task With_Windows_settings_off_no_answer_says_Windows_showed_it()
    {
        foreach (var (where, sim) in new[] { (NotifyWhere.Windows, false), (NotifyWhere.Automatic, true), (NotifyWhere.Both, true) })
        {
            var rig = new Rig(where);
            rig.Windows.Setting = false;
            rig.Seconds(11);
            var going = rig.Service.TestAsync();
            for (var n = 0; n < 200 && !going.IsCompleted; n++) { await Task.Delay(5); rig.Second(); }
            Assert.Equal((where, new NotifyTested(false, sim, true)), (where, await going));
            Assert.Empty(rig.Windows.Shown);
        }
        // Only for MSFS: what Windows would do is not asked.
        var only = new Rig(NotifyWhere.Sim);
        only.Windows.Setting = false;
        only.Seconds(11);
        Assert.Equal((false, true), await only.Press());
        foreach (var can in new bool?[] { true, null })
        {
            var rig = new Rig(NotifyWhere.Windows);
            rig.Windows.Setting = can;
            Assert.Equal(new NotifyTested(true, false), await rig.Service.TestAsync());
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(null, false)]
    [InlineData(false, true)]
    public async Task The_status_says_that_Windows_hides_them_only_when_it_was_read(bool? shows, bool off)
    {
        await using var host = await Start(shows: () => shows);
        Assert.Equal(off, (await host.Http.GetFromJsonAsync<JsonElement>(SimPath)).GetProperty("windowsOff").GetBoolean());
    }

    /// <summary>N4-R1.</summary>
    [Fact]
    public async Task Risk_1_no_web_page_no_other_device_and_nobody_at_a_locked_PC_changes_the_place_or_sends_a_test()
    {
        var (pin, sent) = (Pins.NewPin(), 0);
        await using var host = await Start(pin, () => { sent++; return Task.FromResult<NotifyTested?>(new(true, false)); });
        var routes = host.Routes().Where(r => r.Pattern is WherePath or TestPath).ToList();
        Assert.Equal(2, routes.Count);
        Assert.All(routes, r => Assert.Equal(["POST"], r.Methods));

        async Task Refused(HttpClient client, HttpStatusCode status, string code, Action<HttpRequestMessage>? change = null)
        {
            foreach (var path in new[] { WherePath, TestPath })
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { where = "both", version = host.Setup.Version }) };
                change?.Invoke(request);
                using var answer = await client.SendAsync(request);
                Assert.Equal((path, status, code), (path, answer.StatusCode, (await answer.Content.ReadFromJsonAsync<JsonElement>()).Code()));
            }
            Assert.Equal((0, NotifyWhere.Automatic), (sent, (host.Setup.Settings.Notifications ?? new()).Where));
        }
        await Refused(host.Http, HttpStatusCode.Unauthorized, "locked");
        using (var look = await host.Http.GetAsync(SimPath)) Assert.Equal(HttpStatusCode.Unauthorized, look.StatusCode);
        host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, pin));
        foreach (var origin in new[] { "https://example.invalid", "coui://html_ui", "null" })
            await Refused(host.Http, HttpStatusCode.Forbidden, "origin-refused", r => r.Headers.Add("Origin", origin));
        await Refused(host.Http, HttpStatusCode.Forbidden, "host-refused", r => r.Headers.Host = "example.invalid");
        await host.Ok("/api/settings/phone", new { on = true });
        using var phone = host.PhoneClient();
        await Refused(phone, HttpStatusCode.Unauthorized, "locked");
        using var unlocked = await phone.PostAsJsonAsync("/api/lock/unlock", new { pin });
        phone.DefaultRequestHeaders.Add("X-WayPoint-Token", (await unlocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        await Refused(phone, HttpStatusCode.Forbidden, "pc-only");
        using var line = await phone.GetAsync(SimPath);
        Assert.Equal(HttpStatusCode.Forbidden, line.StatusCode);
        // The PC itself, unlocked.
        await host.Ok(TestPath);
        Assert.Equal(1, sent);
    }

    /// <summary>N4-R2: through the route, into the real deck, with words in every place a request has.</summary>
    [Fact]
    public async Task Risk_2_no_word_of_the_request_reaches_the_test()
    {
        var rig = new Rig(NotifyWhere.Both);
        rig.Seconds(11);
        await using var host = await Start(test: rig.Service.TestAsync, cards: rig.Cards);
        var press = host.Post(TestPath + "?title=secretwords&text=secretwords", new { title = "secretwords", text = "secretwords", body = "secretwords", tag = "secretwords", where = "windows" });
        for (var n = 0; n < 1000 && !press.IsCompleted; n++)
        {
            await Task.Delay(5);
            if (rig.Windows.Shown.Count > 0) rig.Second();
        }
        var (status, answer) = await press;
        Assert.Equal((HttpStatusCode.OK, """{"windows":true,"sim":true,"windowsOff":false}"""), (status, answer.GetRawText()));
        var (toast, card) = (Assert.Single(rig.Windows.Shown), Assert.Single(rig.Given));
        Assert.Equal(("Test from wayPoint", "This is how a notification looks here.", "Test from wayPoint", "This is how a notification looks here."), (toast.Title, toast.Body, card.Title, card.Text));
    }

    /// <summary>N4-R4.</summary>
    [Fact]
    public async Task Risk_4_no_answer_names_a_path_or_a_user()
    {
        await using var host = await Start(test: () => Task.FromResult<NotifyTested?>(new(true, true)));
        Assert.Equal("""{"state":"noFlight","windowsOff":false}""", await host.Http.GetStringAsync(SimPath));
        Assert.Equal("""{"windows":true,"sim":true,"windowsOff":false}""", (await host.Post(TestPath)).Body.GetRawText());
        foreach (var state in Enum.GetNames<SimPlace>()) Assert.Matches("^[A-Za-z]+$", state);
        var (_, refused) = await host.Post(WherePath, new { where = @"D:\Pilots\example" });
        Assert.DoesNotContain("example", refused.GetRawText());
    }
}
