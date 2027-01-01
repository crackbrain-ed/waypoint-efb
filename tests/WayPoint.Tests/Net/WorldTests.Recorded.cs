using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;
using WayPoint.Plugins.Pegasus;

namespace WayPoint.Tests.Net;

/// <summary>One thing a real program, site or the sim showed.</summary>
/// <param name="Shows">What was read of it, by name.</param>
/// <param name="Page">The page of the file's capture that shows it.</param>
internal sealed record RecordedEntry(string Id, string What, JsonObject? Shows = null, string? Page = null);

/// <param name="Seen">The day; null for a flight, whose day is not told.</param>
/// <param name="Capture">The file its pages are in, as they were read.</param>
/// <param name="Documented">It is what the maker's documentation says.</param>
internal sealed record Recording(string Tool, string Program, string Version, string? Seen, IReadOnlyList<RecordedEntry> Entries, string? Capture = null, bool Documented = false)
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "fixtures", "net", "recorded");
    public const string Versions = "versions.json";

    public static string Text(string file) => File.ReadAllText(Path.Combine(Folder, file));

    /// <summary>By "tool/file".</summary>
    public static IReadOnlyDictionary<string, Recording> All { get; } = Directory.GetFiles(Folder, "*.json", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(Folder, f).Replace('\\', '/')).Where(f => f != Versions)
        .ToDictionary(f => f[..^".json".Length], f => JsonSerializer.Deserialize<Recording>(Text(f), StateTable.Json)!);

    public static (Recording File, RecordedEntry Entry)? Find(string at) =>
        at.Split('#') is [var file, var id] && All.GetValueOrDefault(file) is { } of && of.Entries.SingleOrDefault(e => e.Id == id) is { } entry ? (of, entry) : null;
}

/// <summary>The stand-ins against what the real ones showed: they show no less of it, and nothing beside it.</summary>
public sealed partial class WorldTests
{
    // The sim's browser is no state of an evening. The page itself is run in a stand-in for it: src/web/tablet.
    private const string Panel = "panel";

    /// <summary>By entry, what the invented answer holds beside it.</summary>
    private static readonly Dictionary<string, string[]> Beside = new()
    {
        ["planner#plan"] =
        [
            "origin.pos_lat", "origin.pos_long", "destination.pos_lat", "destination.pos_long", "files.directory", "files.pdf.name", "files.pdf.link", "general.initial_altitude", "fuel.enroute_burn",
            "times.taxi_out", "navlog[].fuel_totalused", "navlog[].wind_dir", "navlog[].wind_spd",
        ],
        ["weather#forecast"] = ["[].fcsts[].clouds", "[].fcsts[].clouds[].cover", "[].fcsts[].clouds[].base"],
    };

    // Where a part begins can always be set.
    private static bool Settable(PartState state) => World.Makes(state) || World.Table.Parts.Single(p => p.Id == state.Part).Default == state.Id;
    public static IEnumerable<object[]> Observed => World.Table.States.Where(Settable).SelectMany(s => (s.Observed?.At ?? []).Select(at => new object[] { s.Key, at }));

    [Theory]
    [MemberData(nameof(Observed))]
    public async Task A_state_that_was_seen_shows_what_was_seen(string state, string at)
    {
        var (file, entry) = Recording.Find(at) ?? throw new InvalidDataException($"{state} rests on {at}, which is not recorded.");
        Afresh(state);
        if (entry.Page is { } page) SamePage(file, page, [.. (entry.Shows?["off"]?.AsArray() ?? []).Select(n => (string)n!)]);
        if (entry.Shows is not { } said) return;
        var plays = JsonSerializer.SerializeToNode(await Plays($"{file.Tool}#{entry.Id}", said, state), JsonSerializerOptions.Web)!.AsObject();
        Assert.Equal(Lines(said), Lines(plays));
    }

    [Fact]
    public void Every_state_rests_on_an_entry_or_is_an_example_and_every_entry_is_played()
    {
        List<string> wrong = [];
        foreach (var state in World.Table.States.Where(s => !s.Example))
        {
            var seen = state.Observed!;
            if (seen.Program == "wayPoint" != seen.At is null) wrong.Add($"{state.Key}: \"at\" names the entry of another program, and only of one");
            wrong.AddRange((seen.At ?? []).Where(at => Recording.Find(at) is null).Select(at => $"{state.Key}: {at} is not recorded"));
            if (seen.At is [var first, ..] && Recording.Find(first) is var (file, _) && (file.Program, file.Version) != (seen.Program, seen.Version))
                wrong.Add($"{state.Key}: {first} is of {file.Program} {file.Version}");
        }
        var played = World.Table.States.Where(Settable).SelectMany(s => s.Observed?.At ?? []).ToHashSet();
        foreach (var (name, file) in Recording.All)
        {
            wrong.AddRange(file.Entries.Where(e => e.Shows is null && e.Page is null).Select(e => $"{name}#{e.Id} shows nothing"));
            if (file.Tool != Panel) wrong.AddRange(file.Entries.Select(e => $"{name}#{e.Id}").Except(played).Select(e => $"{e} was seen, and no state plays it"));
            if (!name.StartsWith(file.Tool + "/", StringComparison.Ordinal) || (file.Seen is { } day && !name.EndsWith(day, StringComparison.Ordinal))) wrong.Add($"{name}: its name is not its tool and its day");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    /// <summary>What a release is compared with: see tools/app-versions for the ids.</summary>
    [Fact]
    public void The_versions_are_those_of_the_recordings_and_the_examples_those_of_the_table()
    {
        var file = JsonNode.Parse(Recording.Text(Recording.Versions))!.AsObject();
        Assert.Equal(Recording.All.Values.Select(r => r.Tool).Distinct().Order(), file.Select(t => t.Key).Order());
        foreach (var (tool, said) in file)
        {
            var of = Recording.All.Values.Where(r => r.Tool == tool).ToList();
            Assert.Equal(of[0].Program, (string?)said!["program"]);
            Assert.Equal(of.Where(r => !r.Documented).Select(r => $"{r.Version} {r.Seen}").Distinct().Order(), said["recorded"]!.AsArray().Select(r => $"{r!["version"]} {r["seen"]}").Order());
            string[] parts = [.. said["parts"]!.AsArray().Select(p => (string)p!)];
            Assert.Equal(World.Table.States.Where(s => parts.Contains(s.Part) && s.Example).Select(s => s.Key).Order(), said["example"]!.AsArray().Select(s => (string)s!).Order());
        }
        var ways = JsonNode.Parse(File.ReadAllText(Path.Combine(BuildOutputTests.Root(), "src", "WayPoint.Plugins", "Apps", "app-version-ways.json")))!.ToJsonString();
        Assert.All(file.Select(t => (string?)t.Value!["app"]).OfType<string>(), id => Assert.Contains($"\"{id}\"", ways));
    }

    [Fact]
    public void The_sims_browser_is_asked_for_as_it_showed_itself()
    {
        JsonObject Of(string id) => Recording.All.Values.Where(r => r.Tool == Panel).SelectMany(r => r.Entries).Single(e => e.Id == id).Shows!;
        Assert.Equal(CardRoute.TheSim, (string?)Of("request")["origin"]);
        var stand = File.ReadAllText(Path.Combine(BuildOutputTests.Root(), "src", "web", "tablet", "old.mjs"));
        foreach (var missing in Of("mediaLists")["missing"]!.AsArray().Select(m => (string)m!))
        {
            var (on, name) = missing[..missing.LastIndexOf('.')] is var before ? (before.Replace(".", "?."), missing[(before.Length + 1)..]) : default;
            Assert.Contains(stand.Split('\n'), l => l.Contains($"without({on},", StringComparison.Ordinal) && l.Contains($"'{name}'", StringComparison.Ordinal));
        }
    }

    // WHAT THE STAND-INS SHOW

    private void Afresh(string state) => With([.. Needs(state), state]);

    private static IEnumerable<string> Lines(JsonObject of) => of.Select(p => $"{p.Key}: {p.Value?.ToJsonString() ?? "null"}").Order(StringComparer.Ordinal);

    /// <summary>Element by element, and as the reader understands it. Of the texts only those that name the flight are the world's own.</summary>
    /// <param name="off">The buttons that are off, and on in the capture.</param>
    private void SamePage(Recording file, string page, string[] off)
    {
        Assert.EndsWith(file.Capture!, "fixtures/pegasus/pages-2.0.19-beta12-20261228.txt");
        ImmutableList<WindowElement> real = [.. RealPages.Of(page).Select(e => off.Contains(e.Name) ? e with { Enabled = false, Shown = null } : e)];
        var drawn = _world.Tracker.Drawn();
        if (page == "question")
        {
            var from = drawn.FindIndex(e => e.Class == "MsBoxStandardView");
            // Behind the box the page is as it was.
            Assert.Equal(RealPages.Of("flight").Select(Element), drawn.Take(from).Select(Element));
            drawn = [.. drawn.Skip(from).Select(e => e with { In = e.In < 0 ? -1 : e.In - from })];
        }
        else
        {
            static string Told(TrackerLook look) => $"{look.Page} {look.Step} {look.Line} {string.Join(' ', look.Buttons.Select(b => $"{b.Key} {b.Value}").Order())}";
            Assert.Equal(Told(PegasusShapes.Told(real.Look())), Told(_world.Tracker.Look(Flight)));
        }
        Assert.Equal(real.Select(Element), drawn.Select(Element));

        static string Element(WindowElement e) => $"{e.In} {e.Kind} {e.Class} {Regex.Replace(e.Name, "EXA001|WPT101|XEXA|XEXB", "")} {e.Enabled} {e.Empty}";
    }

    /// <summary>A button by its name, one that shows an icon alone as "icon". The header's stand on every page, and a table has its own to scroll.</summary>
    private static List<string> Buttons(ImmutableList<WindowElement> page)
    {
        bool Within(WindowElement e, params string[] classes) { for (var up = e.In; up >= 0; up = page[up].In) if (classes.Contains(page[up].Class)) return true; return false; }
        var names = page.Where(e => e.Kind == ElementKind.Button && !Within(e, "HeaderControl", "ScrollBar"))
            .Select(e => (e.Name.Length == 0 || e.Name[0] is >= '\uE000' and <= '\uF8FF' ? "icon" : e.Name) + (e.Enabled == false ? ", off" : "")).ToList();
        return [.. names.Order(StringComparer.Ordinal)];
    }

    /// <summary>Its fixed words: without the flight, the invented texts, and what stands on the flight's page all the time.</summary>
    private static List<string> Texts(ImmutableList<WindowElement> page)
    {
        var always = RealPages.Of("flight").Select(e => e.Name).ToHashSet();
        return [.. page.Where(e => e.Kind == ElementKind.Text && !always.Contains(e.Name) && !Regex.IsMatch(e.Name, "Example|^(WPT[0-9]|XEX)")).Select(e => e.Name)];
    }

    /// <summary>Every value however deep, by its path. An empty list is one of its own.</summary>
    private static ILookup<string, string> Leaves(string body)
    {
        List<(string At, string Is)> all = [];
        void Into(JsonNode? of, string at)
        {
            if (of is JsonArray { Count: > 0 } list) foreach (var one in list) Into(one, one is JsonObject or JsonArray ? at + "[]" : at);
            else if (of is JsonObject o) foreach (var (name, value) in o) Into(value, at.Length == 0 ? name : $"{at}.{name}");
            else all.Add((at, $"{of}"));
        }
        Into(JsonNode.Parse(body), "");
        return all.ToLookup(l => l.At, l => l.Is);
    }

    /// <summary>In the order of the recording, and after them what it has not.</summary>
    private static List<string> InOrder(IEnumerable<string> found, JsonObject said)
    {
        var known = said["fields"]!.AsArray().Select(f => (string)f!).ToList();
        return [.. found.OrderBy(f => known.IndexOf(f) is >= 0 and var at ? at : known.Count)];
    }

    private static List<string> Fields(string entry, string body, JsonObject said)
    {
        var (found, beside) = (Leaves(body).Select(l => l.Key).ToList(), Beside.GetValueOrDefault(entry, []));
        Assert.Empty(beside.Except(found));
        return InOrder(found.Except(beside), said);
    }

    /// <summary>Seconds until it is so.</summary>
    private int Until(Func<bool> so, int most = 600)
    {
        for (var i = 0; i <= most; i++, _world.Pass(1)) if (so()) return i;
        throw new InvalidOperationException($"It did not come in {most} s.");
    }

    /// <summary>The recorded first and last second if all it took lies between them, or else what it took.</summary>
    private static int[] Within(JsonNode said, int least, int most) => (int)said[0]! <= least && most <= (int)said[1]! ? [(int)said[0]!, (int)said[1]!] : [least, most];
    private static int[] Within(JsonObject said, int took) => Within(said["withinSeconds"]!, took, took);

    private static List<string> Phases(IEnumerable<string> log) => [.. log.Select(l => l.Split(" for booking")[0])];

    private async Task<AirlineLook> List(string path = AirlineStand.Routes) =>
        VamsysPages.List((await (await Ready(new($"https://{AirlineStand.Host}{path}"))).AskAsync(AirlineCommand.List, false))!.Json!, path)!;

    private async Task<string> From(AirlineLook list)
    {
        string Rows(AirlineLook of) => string.Join(',', of.Rows.Select(r => r.Flight));
        if (!list.BookingOpen) return list.From == _world.Truth.PilotAt ? "the pilot's airport" : $"{list.From}";
        var (rows, to) = (Rows(list), _world.Airline.Open[^1].To);
        With().Truth.PilotAt = to;
        return Rows(await List()) == rows ? "the booking's arrival" : rows;
    }

    private async Task<JsonElement> Feed() => JsonDocument.Parse((await Ask(FeedAt)).Body).RootElement;
    private static JsonElement? Mine(JsonElement feed, string of) => feed.GetProperty(of).EnumerateArray().Where(p => p.GetProperty("cid").GetInt32() == 9000001).Select(p => (JsonElement?)p).FirstOrDefault();
    private bool InFeed(string of) => Mine(Feed().GetAwaiter().GetResult(), of) is not null;
    /// <summary>By the feed's own time: it is older than that when it can be read.</summary>
    private int Stamped(DateTimeOffset since) => (int)(_world.Network.Stamp - since).TotalSeconds;

    /// <summary>The soonest and the latest it shows, over every second between two feeds.</summary>
    private async Task<(int Soonest, int Latest)> ToFeed(string of, Func<Task> act, params string[] first)
    {
        List<int> all = [];
        for (var at = 0; at < NetworkStand.Every.TotalSeconds; at++)
        {
            With(first);
            _world.Pass(at);
            await act();
            var since = _world.Now;
            Until(() => InFeed(of), 120);
            all.Add(Stamped(since));
        }
        return (all.Min(), all.Max());
    }
    private async Task<JsonObject> Status() => (await _core.Loader.For(null!).GetAsync("/v1/status", default)).Is(out var said) ? JsonNode.Parse(said)!.AsObject() : [];

    /// <summary>The states of one service as they follow each other, each with its seconds. The first began a second before its first reading.</summary>
    private List<int[]> Service(string service, int seconds)
    {
        List<int[]> all = [];
        for (var i = 0; i < seconds; i++)
        {
            _world.Pass(1);
            var now = (int)_world.Sim.Last!.Sample.Declared[$"gsx.{service}"];
            if (all.Count > 0 && all[^1][0] == now) all[^1][1]++; else all.Add([now, all.Count == 0 ? 2 : 1]);
        }
        // The last one goes on.
        all[^1] = [all[^1][0]];
        return all;
    }

    private object Second()
    {
        List<(SimSample Is, DateTimeOffset At)> all = [];
        for (var i = 0; i < 5; i++) { _world.Pass(1); all.Add((_world.Sim.Last!.Sample, _world.Sim.Last.At)); }
        var (first, last) = (all[0], all[^1]);
        return new { everySeconds = (last.At - first.At).TotalSeconds / 4, onGround = last.Is.OnGround, moves = last.Is.GroundSpeedKt > 0, engines = last.Is.EnginesRunning.Any(e => e == true) };
    }

    private async Task<object> Plays(string entry, JsonObject said, string state)
    {
        var w = _world;
        var page = w.Tracker.Page == "tray" ? [] : w.Tracker.Drawn();
        switch (entry)
        {
            case "tracker#program" or "client#program" or "loader#program":
                return new { process = Support.Programs.ProcessName(entry[..^8] switch { "tracker" => "pegasus", "client" => "vpilot", _ => "any2gsx" }) };
            case "tracker#tray": return new { window = w.Tracker.Look(Flight).Reach == WindowReach.Open };
            case "tracker#phases": return Recorded();
            case "tracker#summary": return new { buttons = Buttons(page), fields = page.Where(e => e.Kind == ElementKind.Field).Select(e => e.Empty == true ? "empty" : "filled") };
            case "tracker#notice" or "tracker#end": return new { buttons = Buttons(page), texts = Texts(page) };
            case "tracker#noBookings": return new { view = View(page), buttons = Buttons(page), texts = Texts(page) };
            case "tracker#startOff": return new { off = page.Where(e => e.Kind == ElementKind.Button && e.Enabled == false).Select(e => e.Name) };
            case "tracker#sent":
                Afresh("pegasus.report");
                var before = _world.Tracker.Written.Count;
                _world.Tracker.Press(TrackerStep.Submit, "core");
                var log = _world.Tracker.Written.Skip(before).ToList();
                var took = Until(() => Texts(_world.Tracker.Drawn()).Contains("No Flight"), 60);
                return new { log, withinSeconds = Within(said, took), texts = Texts(_world.Tracker.Drawn()) };
            case "tracker#question":
                Afresh("pegasus.tracking");
                var reports = !_world.Tracker.Press("Cancel", Ledger.Pilot);
                var asked = _world.Tracker.Drawn();
                _world.Tracker.Press("Cancel", Ledger.Pilot);
                // The service tells whether a button is on for the declared ones alone, so "Cancel" shows that it is off by what a press does.
                var dead = _world.Tracker.Drawn().SequenceEqual(asked) && _world.Tracker.Open is not null;
                return new { pressReportsError = reports, behind = new[] { dead ? "Cancel, off" : "Cancel" }.Concat(asked.Where(e => e.Name == "Complete Flight").Select(e => e.Name + (e.Enabled == false ? ", off" : ""))) };
            case "tracker#cancelled":
                var after = w.Tracker.Written.Skip(1).ToList();
                await Track(TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start);
                return new { view = View(page), buttons = Buttons(page), texts = Texts(page), log = after, startsAgain = w.Truth.Trackings is [{ Cancelled: true }, { Cancelled: false }] };
            case "tracker#rejected" or "tracker#returned":
                Afresh("pegasus.tracking");
                _world.Set(state);
                _world.Sim.Fly();
                _world.Pass(3400);
                var flown = _world.Tracker.Written.ToList();
                const string roll = "Flight Phase: Takeoff";
                return entry == "tracker#returned" ? new { cruise = flown.Contains("Flight Phase: Cruise"), lastLog = flown[^1] } : new { log = flown[flown.IndexOf(roll)..(flown.LastIndexOf(roll) + 1)] };

            case "airline#location": return new { flightsFrom = await From(await List()) };
            case "airline#ownPlan":
                With().Airline.Book("XEXA", "XEXB");
                return new { afterSeconds = Until(() => _world.Planner.Latest is not null) };
            case "airline#planLink": return new { link = w.Airline.Open[^1].Plan == w.Planner.Latest!.RequestId ? "the plan's request id" : "another" };
            case "airline#planTag": return new { staticId = w.Planner.Latest!.StaticId.Replace(w.Airline.Open[^1].Number, "{booking}") };
            case "airline#noBooking" or "airline#bookingOpen":
                var (list, box) = (await List(), await SeeBox(await Ready(Routes, VamsysPages.Jumpseat)));
                string[] menu = [.. box.Menu is null ? [] : new[] { "Flights From (code)" }, .. list.BookingOpen ? ["Additional Booking", "View Booking"] : Array.Empty<string>()];
                var coded = list.From is not null || list.Rows.Any(r => r.From is not null);
                var from = await From(list);
                return entry == "airline#noBooking" ? new { menu, jumpseatButtons = box.Buttons, flightsFrom = from } : new { menu, jumpseatButtons = box.Buttons, flightsFrom = from, airportCode = coded };
            case "airline#jumpseat":
                With();
                var window = await Jump();
                var gone = Until(() => !SeeBox(window).GetAwaiter().GetResult().Box, 60);
                var seat = await SeeBox(window);
                string Is(string? airport) => airport == Seat.Icao ? "the new airport" : $"{airport}";
                return new { address = window.Address.AbsolutePath, withinSeconds = Within(said, gone), box = seat.Box, message = Is(seat.Arrived), menu = Is(seat.Menu) };
            case "airline#ownAirport" or "airline#picker":
                var other = await Ready(Routes, VamsysPages.Jumpseat);
                foreach (var act in new[] { "box", "open" }) Assert.True(await Did(other, JumpseatCommand.Act(act, Seat, await SeeBox(other))));
                var open = await SeeBox(other);
                // In this state the pilot is at the airport the hand looks for; the other end is any other.
                var ask = entry == "airline#picker" ? new JumpseatAsk("XEXA", w.Truth.PilotAt, AirlineStand.Pilot) : Seat;
                Assert.True(await Did(other, JumpseatCommand.Act("search", ask, open)));
                w.Pass(2);
                var found = VamsysPages.JumpseatOf((await other.AskAsync(JumpseatCommand.Look(ask), false))!.Json!)!.Matches;
                return entry == "airline#ownAirport" ? new { ownAirportOffered = found > 0 } : new { drawn = open.Options, foundBefore = open.Matches, foundAfterSearch = found };
            case "airline#choice" or "airline#card":
                var choice = await Ready(Routes, VamsysPages.Switch);
                var raw = Read(await choice.AskAsync(AirlineCommand.List, false)).GetProperty("airlines").GetProperty("cards").EnumerateArray().ToList();
                string Case(string of) => raw.All(c => c.GetProperty(of).GetString() is var t && t == t!.ToLowerInvariant()) ? "lower case" : "not lower case";
                if (entry == "airline#card") return new { pilot = Case("pilot"), prefix = Case("prefix") };
                string[] holds = [.. raw.SelectMany(c => c.EnumerateObject().Select(p => p.Name)).Distinct().Order()];
                return new { address = choice.Address.AbsolutePath, cardHolds = holds, marked = holds.Length > 4 };
            case "airline#changed": return new { airlineChanged = (await List()).Changed, flights = (await List()).Rows.Count };
            case "airline#head": return new { pilot = (await List()).Pilot is { } name && name == name.ToUpperInvariant() ? "upper case" : "not upper case" };

            case "planner#plan":
                var plan = await Ask(PlanAt);
                return new { status = plan.Status, fields = Fields(entry, plan.Body, said) };
            case "planner#durations":
                var spans = Leaves((await Ask(PlanAt)).Body).Where(l => l.All(t => Regex.IsMatch(t, @"^\d\d:\d\d:\d\d$"))).Select(l => l.Key);
                return new { durations = "HH:MM:SS", fields = InOrder(spans, said) };
            case "planner#tripFuel":
                var fuel = JsonNode.Parse((await Ask(PlanAt)).Body)!["fuel"]!;
                int Kg(string name) => int.Parse((string)fuel[name]!);
                return new { fields = new[] { "fuel.enroute_burn" }, isTakeoffLessLanding = Kg("enroute_burn") == Kg("plan_takeoff") - Kg("plan_landing") };
            case "planner#signedOut": return new { form = (await Said(await Ready(Planning))).GetProperty("buttons").GetInt32() > 0 };
            case "planner#form":
                string[] names = [.. said["filled"]!.AsArray().Select(f => (string)f!)];
                var link = new Uri("https://dispatch.simbrief.com/system/dispatch.php?" + string.Join('&', names.Select(n => $"{n}={(n == "orig" ? "XEXA" : n == "dest" ? "XEXB" : "example-1")}")));
                var form = await Ready(link);
                var look = Read(await form.AskAsync(JsonSerializer.Serialize(new { @do = "look", fields = names }), false));
                await PressForm(form);
                var made = Until(() => _world.Planner.Latest is not null, 60);
                return new { filled = Filled(look), buttons = One(look, said), withinSeconds = Within(said, made), foundById = (await Ask($"{PlanAt}?static_id=example-1")).Status == 200 };

            case "network#nothingFiled": return new { inFeed = InFeed("prefiles") };
            case "network#filed":
                var (soonest, latest) = await ToFeed("prefiles", async () => await PressForm(await Ready(Filing)), "filing.none");
                return new { seconds = soonest <= (int)said["seconds"]! && (int)said["seconds"]! <= latest ? (int)said["seconds"]! : soonest,
                    atMostSeconds = latest <= (int)said["atMostSeconds"]! ? (int)said["atMostSeconds"]! : latest, inFeed = true, fields = Mine(await Feed(), "prefiles")!.Value.EnumerateObject().Select(p => p.Name).Order() };
            case "network#filings":
                Afresh("filing.none");
                await PressForm(await Ready(Filing));
                var filed = JsonNode.Parse((await Ask("https://api.vatsim.net/v2/members/9000001/flightplans")).Body)!.AsArray();
                return new { moreThanOnce = filed.Count > 1, procedures = filed.Any(f => ((string)f!["route"]!).Split(' ').Any(r => Regex.IsMatch(r, @"\d[A-Z]$"))),
                    fields = Fields(entry, filed[0]!.ToJsonString(), said) };
            case "network#connected":
                var (first, last) = await ToFeed("pilots", async () => { await Connect(); Until(() => _world.Client.State is ClientState.Connected, 10); }, "progClient.running", "filing.filed");
                return new { seconds = Within(said["seconds"]!, first, last), online = true, plan = Mine(await Feed(), "pilots")!.Value.GetProperty("flight_plan").ValueKind == JsonValueKind.Object, waits = InFeed("prefiles") };
            case "network#refused": return new { status = (await Ask(FeedAt)).Status };
            case "network#form":
                var filing = await Said(await Ready(Filing));
                // The page script gives four of the form's own names in words of its own.
                return new { filled = Filled(filing).Select(n => n switch { "type" => "aircraft", "destination" => "arrival", "level" => "altitude", "offBlock" => "off_block_time", _ => n }).Order(StringComparer.Ordinal),
                    buttons = One(filing, said) };
            case "network#signIn": return new { signIn = SignIn(await Said(await Ready(Filing))) };
            case "network#signInTwice":
                var twice = await Ready(Filing);
                Assert.True(SignIn(await Said(twice)));
                twice.SignsIn(twice: true);
                w.Pass(1);
                var answer = await Said(twice);
                twice.Go(Filing);
                w.Pass(1);
                return new { signIn = SignIn(answer), form = answer.GetProperty("buttons").GetInt32() > 0, formOnceOpenedAgain = (await Said(twice)).GetProperty("buttons").GetInt32() > 0 };

            case "client#disconnected" or "client#connected":
                return new { online = w.Client.State is ClientState.Connected, tells = w.Client.State is ClientState.Connected c ? new[] { c.Callsign, c.Type }.Zip(["callsign", "type"], (v, n) => v is null ? "nothing" : n) : [] };

            case "loader#samePlan" or "loader#planBefore":
                var status = await Status();
                var id = $"{status["ofpId"]}" == w.Planner.Latest!.RequestId ? "the plan's request id" : $"{status["ofpId"]}" == LoaderStand.PlanBefore ? "the plan before" : $"{status["ofpId"]}";
                return entry == "loader#planBefore" ? new { ofpId = id } : new { ofpId = id, fields = Fields(entry, status.ToJsonString(), said) };
            case "loader#pushback": return new { phase = (string?)(await Status())["phase"] };
            case "loader#arrival":
                // With a plan there is one to let go of.
                With("msfs.gate", "plan.new", "loader.same", state);
                return new { phase = (string?)(await Status())["phase"], ofpId = (int)(await Status())["ofpId"]! };
            case "loader#waits":
                string[] services = ["boarding", "refuel", "pushback"];
                return new { phase = (string?)(await Status())["phase"], called = services.Where(s => Service(s, 60).Count > 1).Concat((await Status())["servicesCalled"]!.AsArray().Select(s => (string)s!)) };

            case "handling#idle": return new { boarding = Service("boarding", 30)[^1][0], refuel = Service("refuel", 30)[^1][0], pushback = Service("pushback", 30)[^1][0] };
            case "handling#boarding":
                Afresh("handling.idle");
                var idle = Service("boarding", 5);
                _world.Set("handling.called");
                return new { boarding = idle.Concat(Service("boarding", 300)).Select(s => s[0]) };
            case "handling#called":
                var called = Service("boarding", 100);
                return new { states = called.Select(s => s[0]), calledForMoreThanSeconds = called[0][1] > 60 ? 60 : called[0][1] };
            case "handling#running": return new { state = Service("refuel", 30)[^1][0] };
            case "handling#done" or "handling#pushback":
                var each = said.ToDictionary(s => s.Key, s => { Afresh(state); return Service(s.Key, 400); });
                return each;

            case "sim#gate" or "sim#enginesOff" or "sim#taxi" or "sim#air": return Second();
            case "sim#paused":
                w.Pass(1);
                var still = w.Sim.Last!;
                w.Pass(5);
                var (same, every) = (JsonSerializer.Serialize(w.Sim.Last!.Sample) == JsonSerializer.Serialize(still.Sample), (w.Sim.Last.At - still.At).TotalSeconds / w.Truth.Readings.Count(r => r.At > still.At));
                w.Set("msfs.gate");
                var flags = w.Truth.Happened.OfType<SimPaused>().Select(p => (int)p.Flags).ToList();
                return new { everySeconds = every, flags = flags[0], frozen = same, flagsAfter = flags[^1] };
            case "sim#startsPrograms": return new { startsIt = (await _core.Programs.StartAsync(ProgramStand.ExampleTool, "", default)).Result == AppStartResult.StartedBySim };
            case "sim#load": return Load(said, state);
            case "sim#late" or "sim#rejected" or "sim#intersection" or "sim#otherRunway" or "sim#levelOff" or "sim#returned": return Flew(entry, said);

            case "weather#forecast": return new { fields = Fields(entry, (await Ask("https://aviationweather.gov/api/data/taf")).Body, said) };
            default: throw new InvalidOperationException($"Nothing reads {entry}.");
        }

        static string? View(ImmutableList<WindowElement> of) => of.LastOrDefault(e => e.Kind == ElementKind.Other && e.Class.EndsWith("View", StringComparison.Ordinal))?.Class;
        static string[] Filled(JsonElement look) => [.. look.GetProperty("fields").EnumerateObject().Where(f => !string.IsNullOrEmpty(f.Value.GetString())).Select(f => f.Name)];
        // The page script counts the button by its words and says the number alone.
        static object One(JsonElement look, JsonObject said) => look.GetProperty("buttons").GetInt32() is 1 ? said["buttons"]! : look.GetProperty("buttons").GetInt32();
    }

    /// <summary>One flight from the stand to the stand, and what the tracker's log says of it.</summary>
    private object Recorded()
    {
        _world.Pass(5);
        void Fly(SimSample as_, int seconds = 5) { _world.Sim.Give(new SimSampled(_world.Now, as_)); _world.Pass(seconds); }
        SimSample Up(double feet, double rate) => Support.Air(feet, 0, feet) with { VerticalSpeedFpm = rate };
        Fly(Support.Ground(3));
        Fly(Support.Ground(15, true));
        Fly(Support.Ground(120, true));
        Fly(Up(9000, 2000));
        _world.Sim.Give(new SimSampled(_world.Now, Up(9000, 0)));
        var level = Until(() => _world.Tracker.Written[^1].EndsWith("Cruise", StringComparison.Ordinal));
        foreach (var feet in new[] { 8000, 5000, 2000 }) Fly(Up(feet, -1000));
        Fly(Support.Ground(120, true));
        Fly(Support.Ground(15, true));
        Fly(Support.Ground());
        return new { log = Phases(_world.Tracker.Written), levelBeforeCruiseSeconds = level };
    }

    [Fact]
    public void The_tracker_calls_it_a_cruise_after_a_minute_at_the_booked_level()
    {
        foreach (var (feet, seconds) in new[] { (25000, 60), (24000, 240) })
        {
            With("progTracker.running", "msfs.gate", "booking.open", "pegasus.tracking");
            _world.Sim.Give(new SimSampled(_world.Now, Support.Air(feet, 0)));
            Assert.Equal(seconds, Until(() => _world.Tracker.Written[^1].EndsWith("Cruise", StringComparison.Ordinal)));
        }
    }

    /// <summary>The load by its seconds, of the last flight the sim says is loaded.</summary>
    private object Load(JsonObject said, string state)
    {
        With();
        if (state == "msfs.reloaded") _world.Set("msfs.gate");
        var from = _world.Now;
        _world.Set(state);
        _world.Pass(45);
        var all = _world.Truth.Readings.Where(r => (r.At - from).TotalSeconds <= 37).Select(r => (At: (int)(r.At - from).TotalSeconds, r.Sample)).ToList();
        bool Paused(int at) => _world.Truth.Happened.OfType<SimPaused>().Last(p => p.At <= from.AddSeconds(at)).Flags != 0;
        var seen = said["seen"]!.AsArray().Select(s => s!.AsObject()).Select(s =>
        {
            var (first, last) = ((int)s["at"]!, (int?)s["to"] ?? (int)s["at"]!);
            var shown = all.Where(r => r.At >= first && r.At <= last).Select(r =>
            {
                var o = new JsonObject();
                foreach (var (name, was) in s) o[name] = name switch
                {
                    "onGround" => r.Sample.OnGround, "heightFt" => r.Sample.HeightAboveGroundFt, "altitudeFt" => r.Sample.AltitudeFt, "paused" => Paused(r.At), "stand" => r.Sample.Latitude < -30, _ => was!.DeepClone(),
                };
                return o.ToJsonString();
            }).ToList();
            Assert.Equal(last - first + 1, shown.Count);
            return JsonNode.Parse(Assert.Single(shown.Distinct()));
        }).ToList();
        Assert.Equal(all.Count, seen.Sum(s => ((int?)s!["to"] ?? (int)s["at"]!) - (int)s["at"]! + 1));
        return new
        {
            engines = all.Any(r => r.Sample.EnginesRunning.Any(e => e == true)), speed = all.Max(r => r.Sample.GroundSpeedKt),
            loadedAt = (int)(_world.Truth.Happened.OfType<SimFlightLoaded>().Last(l => !l.Initial).At - from).TotalSeconds, seen,
        };
    }

    /// <summary>The flight of the path that is set, in seconds from its first reading that moves.</summary>
    private object Flew(string entry, JsonObject said)
    {
        if (_world.Is("path", "planned")) _world.Set("path.returned");
        var signals = _world.Sim.Path();
        var all = signals.OfType<SimSampled>().ToList();
        var off = all.First(r => r.Sample.GroundSpeedKt >= 2).At;
        int At(DateTimeOffset at) => (int)Math.Round((at - off).TotalSeconds);
        var head = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "returned-flight.head.json")))!;
        var roll = all.First(r => r.Sample.GroundSpeedKt >= 40);
        var stopped = all.First(r => r.At > roll.At && r.Sample.GroundSpeedKt < 15);
        var again = all.First(r => r.At > stopped.At && r.Sample.GroundSpeedKt >= 40);
        var up = all.First(r => r.Sample.OnGround == false);
        var down = all.First(r => r.At > up.At && r.Sample.OnGround == true);
        switch (entry)
        {
            case "sim#late":
                var planned = Flown.Fixture("returned-flight.jsonl").Signals().OfType<SimSampled>().First().At - (DateTimeOffset)head["plan"]!["offBlocksUtc"]!;
                return new { offBlocksLate = (int)(off - all[0].At + planned).TotalSeconds };
            case "sim#rejected":
                return new { knots = said["knots"]!.AsObject().ToDictionary(k => k.Key, k => Math.Round(all.Single(r => At(r.At) == At(roll.At) + int.Parse(k.Key)).Sample.GroundSpeedKt!.Value)), airborne = up.At < stopped.At };
            case "sim#intersection":
                var ends = head["airports"]![0]!["runways"]!.AsArray().ToDictionary(r => (string)r!["name"]!, r => (double)r!["lon"]!);
                return new { atTheRunwaysEnd = (ends["27"] - roll.Sample.Longitude!.Value) / (ends["27"] - ends["09"]) < 0.1 };
            case "sim#otherRunway": return new { headingsDeg = new[] { roll, again }.Select(r => Math.Round(r.Sample.HeadingMagneticDeg!.Value)) };
            case "sim#levelOff": return new { highestFt = Math.Round(all.Max(r => r.Sample.HeightAboveGroundFt!.Value) / 50) * 50 };
            default:
                var parked = all.First(r => r.At > down.At && r.Sample.EnginesRunning.All(e => e != true));
                return new
                {
                    airborne = At(up.At), touchdown = At(down.At), touchdownFpm = Math.Round(down.Sample.TouchdownVelocityFps!.Value * 60), touchdownG = down.Sample.PeakG, enginesOff = At(parked.At),
                    closed = At(signals.OfType<SimClosed>().Single().At), parksWhereItLeft = Math.Abs(all[^1].Sample.Longitude!.Value - all[0].Sample.Longitude!.Value) < 0.05,
                };
        }
    }
}
