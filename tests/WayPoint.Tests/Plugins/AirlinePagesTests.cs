using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Events;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Plugins;
using WayPoint.Plugins.Vamsys;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K22: the airline's lists and events are read by its plugin, in windows the core opens, and the core checks every value.</summary>
public sealed class AirlinePagesTests
{
    private const string Saved = "airline.example";
    private static readonly BookingSite Site = BookingSite.For(AirlineSite.Parse(Saved)!);
    private static readonly Uri Start = new($"https://{Saved}/list");

    /// <summary>An airline whose looks are the test's.</summary>
    private sealed class Reads(Func<string, Answer<AirlineLook>> list, Func<string, Answer<AirlineEventsLook>>? events = null) : IPlugin, IAirline, IAirlinePages
    {
        private int _asked;
        public int Asked => Volatile.Read(ref _asked);
        public List<string> Addresses { get; } = [];
        public PluginManifest Manifest { get; init; } = Declared;
        public AirlineFacts Facts { get; } = new();
        public void Start(IPluginHost host) { }

        public Answer<AirlineLook> Read(string address, string json)
        {
            Interlocked.Increment(ref _asked);
            Addresses.Add(address);
            return list(json);
        }

        public Answer<AirlineEventsLook> ReadEvents(string address, string json)
        {
            Interlocked.Increment(ref _asked);
            Addresses.Add(address);
            return events!(json);
        }
    }

    private static PluginManifest Declared => Manifested("reads", PluginKind.Network, Capability.PageWindow) with
    {
        Settings = [new("site", SettingKind.Account, "Site") { Saved = "reads", Shapes = [new(ShapeKind.Address, 1, 300)] }],
        Sites = [new("reads", "Example reads", TimeSpan.FromSeconds(1), 1000, 9000, "read it", "read") { Use = SiteUse.PilotsPages }],
        SignIn = new("reads", "Sign in to reads", null, "/list", "look"),
        Airline = new("/list", "/events", "look", "look"),
    };

    private static AirlineLook Look(params AirlineRow[] rows) =>
        new(true, 1, "/list", false, false, true, false, false, "m", [.. rows], null, null, null, null, []) { Page = AirlinePage.Flights };

    private static AirlineRow Row(string to = "XEXB", string? flight = "XAMPLE1") => new(to, "XEXA", flight, "Example Air", "XTWN", "10:05", "12:05", "2:00", "Daily", ["UTC"]);

    private static AirlineSource Source(IPlugin plugin)
    {
        var registry = Registries.Start([() => plugin], _ => { }, scenarios: Registries.With(airline: plugin.Manifest.Id));
        return new PluginPages(null, () => registry) { PilotsHost = _ => Saved }.Airline(Start)!;
    }

    private static Task<AirlineLook?> Held(AirlineLook look) => Source(new Reads(_ => Answer.Of(look))).ReadAsync(new(1, Start, "{}"));

    // Risk 1, X15: the saved address and the windows.

    [Theory]
    [InlineData("https://other.example/phoenix/flight-center/routes")]
    [InlineData("https://airline.example.other.example/")]
    [InlineData("https://sub.airline.example/")]
    [InlineData("https://airline.example./")]
    [InlineData("https://name@airline.example/")]
    [InlineData("http://airline.example/")]
    // The sign-in may lead there; no reading starts there.
    [InlineData("https://vamsys.io/")]
    public void Only_the_saved_address_has_an_airline(string address)
    {
        Assert.NotNull(VamsysPages.At(Site));
        Assert.Null(new PluginPages(null, () => VamsysPages.Plugins) { PilotsHost = _ => Saved }.Airline(new(address)));
    }

    [Theory]
    [InlineData("my.vatsim.net")]
    [InlineData("dispatch.simbrief.com")]
    public void A_saved_address_that_is_another_plugin_s_host_opens_no_window(string held)
    {
        var pages = new AirlineListStepsTests.Pages();
        var at = BookingSite.For(AirlineSite.Parse(held)!);
        var lists = new AirlineListWindow(pages, new ManualClock(), VamsysPages.At);
        var events = new AirlineEventsWindow(pages, new ManualClock(), VamsysPages.At);
        lists.Read(at, again: true);
        lists.ReadAircraft(at, new("XEXB", "XAMPLE1", "10:05"));
        lists.Choose(at);
        events.Read(at);
        Assert.Empty(pages.Opened);
        Assert.Equal((ListsAt.NoWindow, false, EventsAt.NoWindow, false), (lists.View.At, lists.Busy, events.View.At, events.Busy));
        Assert.Null(lists.View.ReadAt);
    }

    [Fact]
    public void A_changed_address_ends_the_old_one_and_the_rules_keep_a_redirect_out()
    {
        var saved = Saved;
        var pages = new PluginPages(null, () => VamsysPages.Plugins) { PilotsHost = _ => saved };
        var place = pages.Airline(Site.Start)!.Place!;
        foreach (var address in new[] { place.Flights, place.Events, place.Choice!, place.Booking! })
            Assert.Equal((Saved, PageVerdict.Load), (address.Host, place.Rules.Page(address, clicked: false)));
        Assert.Equal(PageVerdict.Load, place.Rules.Page(new("https://vamsys.io/select"), clicked: false));
        foreach (var away in new[] { "https://other.example/", "https://airline.example.other.example/", "https://my.vatsim.net/", "https://dispatch.simbrief.com/",
            "http://airline.example/", "https://airline.example:444/" })
            Assert.Equal(PageVerdict.Refuse, place.Rules.Page(new(away), clicked: false));

        saved = "second.example";
        Assert.Null(pages.Airline(Site.Start));
        var second = pages.Airline(BookingSite.For(AirlineSite.Parse(saved)!).Start)!.Place!;
        Assert.Equal((PageVerdict.Load, PageVerdict.Refuse), (second.Rules.Page(second.Flights, false), second.Rules.Page(place.Flights, false)));
        // The scripts are the same whoever the pilot's airline is.
        Assert.Equal((place.Script, place.EventsScript), (second.Script, second.EventsScript));
    }

    [Fact]
    public void The_plugin_gets_an_address_and_what_its_script_returned_and_nothing_of_the_session()
    {
        Assert.Equal(["Read(String, String)", "ReadEvents(String, String)"], typeof(IAirlinePages).GetMethods()
            .Select(m => $"{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))})").Order());
        // Whose window it is stands on the request, so the limiter counts it as this plugin's.
        var pages = new ScriptedPages();
        new AirlineListWindow(pages, new ManualClock(), VamsysPages.At).Read(Site, again: true);
        new AirlineEventsWindow(pages, new ManualClock(), VamsysPages.At).Read(Site);
        Assert.Equal([("vamsys", VamsysPages.Title), ("vamsys", VamsysPages.Title)], pages.Windows.Select(w => (w.Request.Plugin!, w.Request.Title)));
    }

    // Risk 2: the scripts are built in and only read; the page's text is text.

    [Fact]
    public void The_scripts_look_and_press_only_what_a_pilot_who_reads_presses()
    {
        static string Text(string name)
        {
            using var file = new StreamReader(typeof(BuiltIn).Assembly.GetManifestResourceStream($"WayPoint.Plugins.Vamsys.{name}.js")!);
            return file.ReadToEnd();
        }
        foreach (var (name, script) in new[] { ("list", VamsysPages.Place.Script), ("events", VamsysPages.Place.EventsScript) })
        {
            Assert.Equal("function (command) {\n" + PageSigns.Robot + PageSigns.SignIn + Text(name) + "\n}", script);
            Assert.DoesNotMatch(@"\.submit\(|cookie|localStorage|sessionStorage|indexedDB|fetch\(|XMLHttp|WebSocket|sendBeacon|\beval\b|new Function|innerHTML|outerHTML|insertAdjacent|"
                + @"location\s*=[^=]|location\.(href|assign|replace)|window\.open", Text(name));
            Assert.Single(Regex.Matches(Text(name), @"\.click\("));
        }
        Assert.DoesNotMatch("Create Booking|'pick'|'press'|'jumpseat'|'network'", Text("list"));
        Assert.Equal(["aircraftList", "dispatch", "list", "next", "openAircraft", "pageSize"],
            Regex.Matches(Text("list"), @"command\.do (?:!==|===) '(\w+)'").Select(m => m.Groups[1].Value).Distinct().Order());
        Assert.Equal(["next"], Regex.Matches(Text("events"), @"command\.do === '(\w+)'").Select(m => m.Groups[1].Value).Distinct());
    }

    [Fact]
    public async Task Markup_in_a_page_stays_the_text_it_is_and_hidden_characters_go()
    {
        const string bad = "<img src=x onerror=alert(1)>";
        var look = (await Held(Look(Row(flight: bad + "\u202e\u0007") with { Operator = "</script>" }) with { ListName = " " + bad }))!;
        Assert.Equal((bad, "</script>", bad), (look.Rows[0].Flight, look.Rows[0].Operator, look.ListName));
        Assert.DoesNotContain("<", JsonSerializer.Serialize(ListText.Flight(look.Rows[0], Support.T0), Snapshot.Json));
    }

    [Fact]
    public async Task A_long_list_is_cut_as_before_and_a_bad_row_takes_no_other_away()
    {
        // The script gives the first 200 rows of a page, as it did; more are no reason to read nothing.
        var look = (await Held(Look([.. Enumerable.Range(0, 300).Select(i => Row(flight: $"XAMPLE{i}"))])))!;
        Assert.Equal((200, "XAMPLE199"), (look.Rows.Count, look.Rows[^1].Flight));
        look = (await Held(Look(Row(null!), null!, Row() with { Zones = null! }, Row("XEXC"))))!;
        Assert.Equal("XEXC", Assert.Single(look.Rows).To);
        // Rows of which none can be read are not "no flights".
        Assert.Null(await Held(Look(Row(null!))));
        Assert.Empty((await Held(Look()))!.Rows);
    }

    [Fact]
    public void The_plugin_reads_a_long_list_and_a_row_without_a_destination_the_same_way()
    {
        static string Page(IEnumerable<string?> to) => $$"""
            {"ready":true,"origin":1,"path":"/","signIn":false,"robot":false,"listRead":true,"more":false,"pageSize":false,"mark":"","from":null,"passengers":null,"level":null,
             "alternate":null,"aircraft":[],"rows":[{{string.Join(',', to.Select(t => $$"""
                {"to":{{JsonSerializer.Serialize(t)}},"from":null,"flight":null,"operator":null,"types":null,"departs":null,"arrives":null,"duration":null,"days":null,"zones":[]}
                """))}}]}
            """;
        Assert.Equal(200, VamsysPages.List(Page(Enumerable.Repeat("XEXB", 300)))!.Rows.Count);
        Assert.Equal(["XEXB", "XEXC"], VamsysPages.List(Page(["XEXB", null, "XEXC"]))!.Rows.Select(r => r.To));
        Assert.Null(VamsysPages.List(Page([null])));
        Assert.Empty(VamsysPages.List(Page([]))!.Rows);
    }

    [Fact]
    public async Task The_core_holds_what_a_plugin_gives_to_its_limits()
    {
        var many = new string('x', 100);
        var look = (await Held(Look(Row(many) with { Zones = [.. Enumerable.Repeat(many, 9)] }) with
        {
            Path = new string('/', 900), From = many, Pilot = "not a username", ListName = "  ", BookedFrom = "xexa", BookedTo = "XEXB\n", AirlinesWhy = "my own words",
            Aircraft = [.. Enumerable.Repeat(new AirlineAircraft("X-EXMP", many, false), 400), new("<b>", null, false)],
        }))!;
        Assert.Equal((60, 6, 60, 500, 60), (look.Rows[0].To.Length, look.Rows[0].Zones.Count, look.Rows[0].Zones[0].Length, look.Path.Length, look.From!.Length));
        Assert.Equal((null, null, null, null, "badCard"), (look.Pilot, look.ListName, look.BookedFrom, look.BookedTo, look.AirlinesWhy));
        // More than are kept: the count says so.
        Assert.Equal((300, 401, 60), (look.Aircraft.Count, look.Offered, look.Aircraft[0].AircraftType!.Length));
        Assert.Null(await Held(Look() with { Origin = double.NaN }));
        Assert.Null(await Held(Look() with { Page = (AirlinePage)9 }));
        Assert.Null(await Held(Look() with { Path = null! }));
    }

    [Fact]
    public async Task The_pilot_s_airlines_are_taken_whole_or_not_at_all()
    {
        static async Task<string> Cards(params AirlineCard[] cards)
        {
            var look = (await Held(Look() with { Airlines = [.. cards] }))!;
            return look.AirlinesWhy ?? $"{look.Airlines!.Count}";
        }
        AirlineCard one = new("901", "Example Air", "XEXA", "EXA0000"), two = new("902", "Sample Air", "XEXB", "EXB0001");
        Assert.Equal("2", await Cards(one, two));
        Assert.Equal("noCards", await Cards());
        foreach (var wrong in new[] { two with { Id = "901" }, two with { Id = "9\"2" }, two with { Pilot = "EXA0000" }, two with { Pilot = "A name" },
            two with { Name = " \u200b" }, two with { Prefix = null! } })
            Assert.Equal("badCard", await Cards(one, wrong));
        Assert.Equal("badCard", await Cards([.. Enumerable.Range(0, 51).Select(i => new AirlineCard($"{i}", "Example", "XEXA", $"EXA{i}"))]));
    }

    [Fact]
    public async Task The_core_holds_the_events_to_its_limits_too()
    {
        // A flag of several characters that a joiner holds together.
        const string flag = "Flag \U0001F3F3\uFE0F\u200D\U0001F308";
        static AirlineEventCard Card(string id, string href = "/events/1") => new(id, href, flag + new string('x', 200), new()
        {
            Airports = ["XEXA", "nowhere", null!, "XEXB\n"], Networks = ["VATSIM", "", new string('x', 90)], FlightTime = new string('x', 90), Kind = (AirlineEventKind)9,
        });
        static async Task<AirlineEventsLook?> Hold(params AirlineEventCard[] cards) =>
            await Source(new Reads(null!, _ => Answer.Of(new AirlineEventsLook(true, "/events", false, false, [.. cards], false, "m", 0, null)))).ReadEventsAsync(new(1, Start, "{}"));
        var look = (await Hold([.. Enumerable.Range(0, 130).Select(i => Card($"{i}"))]))!;
        var says = look.Cards[0].Says;
        Assert.Equal((100, 120, null, null), (look.Cards.Count, look.Cards[0].Name.Length, says.FlightTime, says.Kind));
        Assert.StartsWith(flag, look.Cards[0].Name, StringComparison.Ordinal);
        Assert.Equal(["XEXA"], says.Airports);
        Assert.Equal(["VATSIM"], says.Networks);
        Assert.Equal("2", Assert.Single((await Hold(Card("1", new string('/', 501)), Card("2")))!.Cards).Id);
        Assert.Null(await Hold(Card("")));
        // The event's own page is opened on the airline's host alone.
        Assert.Equal($"https://{Saved}/events/1", AirlineEvent.Of(Card("1"), Start).Link);
        foreach (var away in new[] { "https://other.example/events/1", "//other.example/events/1", "javascript:alert(1)", "https://name@airline.example/events/1", "http://airline.example/events/1" })
            Assert.Null(AirlineEvent.Of(Card("1", away), Start).Link);
    }

    [Fact]
    public async Task An_answer_over_the_limit_never_reaches_the_plugin_nor_does_a_security_check()
    {
        var plugin = new Reads(_ => Answer.Of(Look()));
        var source = Source(plugin);
        Assert.NotNull(await source.ReadAsync(new(1, Start, new string(' ', AirlineLimits.LongestAnswer))));
        Assert.Null(await source.ReadAsync(new(1, Start, new string(' ', AirlineLimits.LongestAnswer + 1))));
        Assert.Null(await source.ReadEventsAsync(new(1, Start, new string(' ', AirlineLimits.LongestAnswer + 1))));
        Assert.True((await source.ReadAsync(new(1, Start, null) { Check = true }))!.Robot);
        Assert.True((await source.ReadEventsAsync(new(1, Start, null) { Check = true }))!.Robot);
        Assert.Null(await source.ReadAsync(new(1, Start, null)));
        Assert.Null(await source.ReadAsync(null));
        Assert.Equal(1, plugin.Asked);
    }

    /// <summary>What a sign-in carries in its address, such as a code, is the pilot's session: the plugin gets the page and no more.</summary>
    [Fact]
    public async Task The_plugin_gets_the_page_s_address_without_its_query()
    {
        var plugin = new Reads(_ => Answer.Of(Look()), _ => Answer.CantTell<AirlineEventsLook>("nothing"));
        var source = Source(plugin);
        var at = new Uri($"https://{Saved}/list?code=made-up-code&state=x#made-up-code");
        await source.ReadAsync(new(1, at, "{}"));
        await source.ReadEventsAsync(new(1, at, "{}"));
        Assert.Equal([$"https://{Saved}/list", $"https://{Saved}/list"], plugin.Addresses);
    }

    /// <summary>No look at the page is had then: the path tells which it is, as it does in the plugin, with or without a slash at the end.</summary>
    [Theory]
    [InlineData("/phoenix/flight-center/routes", AirlinePage.Flights)]
    [InlineData("/phoenix/flight-center/routes/", AirlinePage.Flights)]
    [InlineData("/select", AirlinePage.Choice)]
    [InlineData("/select/", AirlinePage.Choice)]
    [InlineData("/select//", AirlinePage.Other)]
    [InlineData("/selected", AirlinePage.Other)]
    [InlineData("/", AirlinePage.Other)]
    public async Task A_security_check_is_known_by_its_page(string path, AirlinePage page) =>
        Assert.Equal(page, (await VamsysPages.At(Site)!.ReadAsync(new(1, new(Site.Start, path), null) { Check = true }))!.Page);

    // A plugin that fails: no list, no "no flights", and nobody waits for it.

    private sealed class Run
    {
        public readonly AirlineListStepsTests.Pages Pages = new();
        public readonly ManualClock Clock = new();
        public readonly ConcurrentQueue<string> Log = new();
        public readonly ConcurrentQueue<SessionState> Sessions = new();
        public readonly PluginRegistry Registry;
        public readonly AirlineListWindow Lists;

        public Run(IPlugin plugin)
        {
            Registry = Registries.Start([() => plugin], Log.Enqueue, scenarios: Registries.With(airline: plugin.Manifest.Id));
            var pages = new PluginPages(null, () => Registry) { PilotsHost = _ => Saved };
            Lists = new(Pages, Clock, at => pages.Airline(at.Start), Log.Enqueue, session: Sessions.Enqueue);
        }

        /// <summary>A look a second, as the time is told; the window's own watch never runs.</summary>
        public async Task Look(int looks = 1)
        {
            for (var i = 0; i < looks; i++)
            {
                Clock.SetWall(Clock.GetUtcNow() + TimeSpan.FromSeconds(1));
                await Lists.LookAsync();
            }
        }

        public async Task<AirlineListsView> Read()
        {
            Lists.Read(Site, again: true);
            for (var i = 0; i < 90 && Lists.Busy; i++) await Look();
            return Lists.View;
        }
    }

    [Theory]
    [InlineData("throws")]
    [InlineData("null")]
    [InlineData("can't tell")]
    [InlineData("nothing to read")]
    public async Task A_plugin_that_fails_leaves_what_was_read_and_never_says_no_flights(string how)
    {
        var works = true;
        Answer<AirlineLook> Say(string json) => works ? Answer.Of(Look(Row())) : how switch
        {
            "throws" => throw new InvalidOperationException($@"C:\{"Users"}\Example\marker"),
            "null" => null!,
            "can't tell" => Answer.CantTell<AirlineLook>("a marker of its own"),
            _ => Answer.Of(Look(Row(null!))),
        };
        var run = new Run(new Reads(Say));
        var view = await run.Read();
        Assert.Equal((ListsAt.Ready, 1), (view.At, view.Flights.Count));
        works = false;
        view = await run.Read();
        Assert.False(run.Lists.Busy);
        Assert.Equal((ListsAt.NoAnswer, 1), (view.At, view.Flights.Count));
        // Its own words and its exception's reach neither the page nor the log.
        Assert.DoesNotContain("marker", JsonSerializer.Serialize(view, Snapshot.Json));
        Assert.All(run.Log, line => Assert.DoesNotMatch("marker|XEX|XAMPLE|airline\\.example", line));

        // Nothing was read before: there is no list, and not an empty one.
        var never = new Run(new Reads(Say));
        view = await never.Read();
        Assert.Equal((ListsAt.NoAnswer, null, 0), (view.At, view.ReadAt, view.Flights.Count));
    }

    [Fact]
    public async Task A_plugin_that_hangs_holds_nobody_who_asks_or_stops_and_its_late_answer_is_nobody_s()
    {
        using var never = new ManualResetEventSlim();
        using var asked = new ManualResetEventSlim();
        var run = new Run(new Reads(_ =>
        {
            asked.Set();
            never.Wait();
            return Answer.Of(Look() with { Path = "/list" });
        }));
        run.Lists.Read(Site, again: true);
        var look = Task.Run(() => run.Look());
        Assert.True(asked.Wait(TimeSpan.FromSeconds(30)));
        // What the session does meanwhile: it looks at the view, and takes the reading back.
        var session = Task.Run(() =>
        {
            var seen = (run.Lists.View.At, run.Lists.Busy);
            run.Lists.Stop();
            run.Lists.Forget();
            return seen;
        });
        Assert.Equal((ListsAt.Reading, true), await session.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(look.IsCompleted);
        never.Set();
        await look.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal((ListsAt.None, (DateTimeOffset?)null), (run.Lists.View.At, run.Lists.View.ReadAt));
        Assert.True(run.Pages.Opened.Single().Closed);
        Assert.Empty(run.Sessions);
    }

    [Fact]
    public void Without_a_plugin_or_its_script_nothing_opens()
    {
        foreach (var plugin in new IPlugin?[]
        {
            null,
            new Reads(_ => Answer.Of(Look())) { Manifest = Declared with { Airline = Declared.Airline! with { Script = "missing" } } },
            new Reads(_ => Answer.Of(Look())) { Manifest = Declared with { Version = "none" } },
        })
        {
            var registry = Registries.Start(plugin is null ? [] : [() => plugin], _ => { }, scenarios: Registries.With(airline: "reads"));
            var own = new PluginPages(null, () => registry) { PilotsHost = _ => Saved };
            var pages = new AirlineListStepsTests.Pages();
            var lists = new AirlineListWindow(pages, new ManualClock(), at => own.Airline(at.Start));
            lists.Read(Site, again: true);
            Assert.Equal((0, ListsAt.NoWindow, false), (pages.Opened.Count, lists.View.At, lists.Busy));
        }
    }

    [Fact]
    public async Task A_sign_in_a_robot_check_and_a_page_that_does_not_come_are_no_fault_of_the_plugin()
    {
        var run = new Run(new VamsysPlugin());
        run.Lists.Read(Site, again: true);
        var window = run.Pages.Opened.Single();
        window.SignIn = true;
        await run.Look(20);
        Assert.Equal(ListsAt.SignedOut, run.Lists.View.At);
        (window.SignIn, window.Robot) = (false, true);
        await run.Look(20);
        Assert.Equal(ListsAt.RobotCheck, run.Lists.View.At);
        // A page of another shape, then none at all.
        window.Raw = """{"signIn":true}""";
        await run.Look(20);
        window.Closed = true;
        await run.Look(20);
        var plugin = run.Registry.All[0];
        Assert.Null(plugin.Failed);
        Assert.Equal((0L, false), (plugin.Counts[nameof(IAirlinePages)].Failures, plugin.Counts[nameof(IAirlinePages)].Off));
        Assert.DoesNotContain(run.Log, line => line.StartsWith("Plugin ", StringComparison.Ordinal));
    }

    // K22.3: the network of an event.

    [Theory]
    [InlineData("VATSIM", true, "VATSIM")]
    [InlineData("Example Net", true, "example net", "Example")]
    [InlineData("VATSIM", false, "Example Net")]
    [InlineData("VATSIM", false)]
    public void An_event_counts_on_the_flight_s_network_by_the_names_that_network_declares(string said, bool only, params string[] names)
    {
        var read = AirlineEvent.Of(new("1", "/events/1", "Invented", new()), Start).With(new() { Networks = [said] });
        Assert.Equal((only, said), (read.For(names).NetworkRequired, read.For(names).Networks.Single()));
        // Two, or none said: it is not this network alone.
        Assert.False(read.With(new() { Networks = [said, "Offline"] }).For(names).NetworkRequired);
        Assert.False(read.With(new()).For(names).NetworkRequired);
    }

    [Fact]
    public void The_plan_of_a_booking_comes_through_the_airline_with_its_tag() => Assert.Equal(PlanMatch.Tag, ((IAirline)new VamsysPlugin()).Facts.PlanOfBooking);

    [Fact]
    public void An_airline_s_pages_that_are_not_in_order_leave_the_plugin_out()
    {
        const string why = "it declares an airline's pages that are not valid";
        Assert.Null(ManifestCheck.Refuse(Declared));
        var good = Declared.Airline!;
        PluginAirline[] refused =
        [
            good with { Flights = "list" }, good with { Flights = "https://other.example/list" }, good with { Flights = "//other.example/list" }, good with { Events = "/events?a=b" },
            good with { Events = null! }, good with { Choice = "/../x" }, good with { Booking = "" }, good with { Script = "../look" }, good with { Script = "return 1;" }, good with { EventsScript = "" },
        ];
        Assert.All(refused, a => Assert.Equal(why, ManifestCheck.Refuse(Declared with { Airline = a })));
        // Its pages are at the pilot's address and behind its sign-in: without either there are none.
        Assert.Equal(why, ManifestCheck.Refuse(Declared with { SignIn = null }));
        var fixedHost = Declared with
        {
            Settings = [], SignIn = Declared.SignIn! with { Host = "reads.example" },
            Sites = [new("reads", "Example reads", TimeSpan.FromSeconds(1), 1000, 9000, "read it", "read") { Use = SiteUse.Pages, Hosts = ["reads.example"] }],
        };
        Assert.Equal(why, ManifestCheck.Refuse(fixedHost));
        Assert.Null(ManifestCheck.Refuse(fixedHost with { Airline = null }));
    }
}
