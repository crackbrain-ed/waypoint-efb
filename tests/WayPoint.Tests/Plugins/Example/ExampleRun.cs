using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Nodes;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// The example flight of a pilot whose own airline, planner and network are the three invented ones, with the program's own plugins
/// beside them, each with the pilot's account there and every switch on. What was asked of the invented services and what the
/// program said is kept.
/// </summary>
internal sealed class ExampleRun : IAsyncDisposable
{
    public const string Way = "exampleFlight", Member = "AB1234";
    /// <summary>Markup, a short one for a value that may not be longer than 20 characters, and one in the words with which a service says that it can't answer.</summary>
    public const string Img = "<img src=x onerror=alert(1)>", Bold = "<b onclick=x>y</b>", Reason = "because <img src=x onerror=alert(2)>";
    /// <summary>Stands where only a code, a level or a registration can: it is no such thing, so it is to be nowhere.</summary>
    public const string Lost = "<i onclick=x>z</i>";
    /// <summary>The network has a '>' of its own between the parts of a plan.</summary>
    public static string Filed(string text) => text.Replace('>', '\u203a');
    private const int Read = 6, Made = 10, FiledAt = 60, Online = 100, More = 400, Quiet = 1100, Off = 3500;

    public PinnedRun Run { get; private set; } = null!;
    public ConcurrentQueue<(DateTimeOffset At, string Text)> Asked { get; } = new();
    /// <summary>The answers of the program's routes, by a name for each.</summary>
    public Dictionary<string, JsonNode> Said { get; } = [];
    /// <summary>Every ask that was the pilot's, with its title and line, in order.</summary>
    public List<string> Asks { get; } = [];

    private readonly bool _markup;
    private bool _sorry, _made, _odd, _lostPlace;
    private int _second;

    private ExampleRun(bool markup) => (_markup, _sorry) = (markup, markup);

    public static async Task<ExampleRun> Start(bool markup = false)
    {
        var made = new ExampleRun(markup);
        var shipped = Registries.Ways;
        // The first in the table: the accounts, the lists and the past the pilot has without a flight are theirs too.
        var ways = new ScenarioTable([new(Way, new() { Airline = "exampleair", Planner = "exampleplanner", Network = "examplenet" }, Lasting: true),
            .. shipped.Ids.Select(id => new Scenario(id, shipped.Of(id), Lasting: true))]) { RealFlights = shipped.RealFlights };
        var net = new ExampleNet().Manifest;
        var settings = (PinnedRun.Everything with { Scenarios = [.. ways.Ids] }).Of(net).With(net.Settings[0], Member)!;
        settings = settings with { FileForMe = true, ConnectForMe = true, BookForMe = true, MakePlan = true, HandlePegasus = true, SubmitReport = true };
        made.Run = await PinnedRun.Start(settings, guests: new([() => new ExampleAir(), () => new ExamplePlanner(), () => markup ? new MarkedNet() : new ExampleNet(keeps: false)], ways, made.Answers)
            { Keys = m => m.Id == "exampleair" ? Core.Plugins.SecretKey.Parse(AirlineKeyTests.Token) : null });
        foreach (var tool in Support.Programs.All) made.Run.Programs.Runs(tool, true);
        return made;
    }

    private string T(string plain, string marked) => _markup ? marked : plain;

    private string? Answers(HttpRequestMessage request)
    {
        Asked.Enqueue((Run.Now, $"{request.RequestUri} {string.Join(' ', request.Headers.SelectMany(h => h.Value))} {request.Content?.ReadAsStringAsync().Result}"));
        if ((_sorry || _markup && _second is >= Quiet and < Quiet + 360 && request.RequestUri!.AbsolutePath == "/online") && request.RequestUri!.Host.Contains("example-")) return ExampleAir.Sorry + Reason;
        var (now, start) = (Run.Now, Support.Example().StartUtc);
        var route = T("XAAAB DCT XAAAC", $"XAAAB {Img} XAAAC");
        string Odd(string plain) => T(plain, Filed(Bold));
        // As the plan has it. It was filed without an alternate, and the planner tells of none: whether that is the same can't be told.
        var plan = $"{Odd("XEXA")}>{Odd("XEXB")}>{Odd("")}>{T("FL250", Filed(Lost))}>{Odd("XTWN")}>{Filed(route)}";
        return (request.RequestUri!.Host, Uri.UnescapeDataString(request.RequestUri.AbsolutePath)) switch
        {
            (ExamplePlanner.Host, _) => !_made ? "" : ExamplePlanner.Line(T("P1", Img), now, registration: _odd ? Lost : "X-EXMP", off: start.AddMinutes(5),
                more: ["callsign=WPT101", $"route={route}", "level=25000", .. _markup ? new[] { "alternate", "fromName", "toName", "out", "in", "airline", "number", "briefing", "fix" }.Select(name => $"{name}={Img}") : []]),
            (ExampleAir.Host, "/place") => _lostPlace ? Lost : "XEXA",
            // From the very place it told: nothing but what a code looks like is against it.
            (ExampleAir.Host, var path) when _lostPlace && path.StartsWith("/flights/") => $"WPT104|{Lost}|XEXB|XTWN|",
            (ExampleAir.Host, "/flights/XEXA") => $"{T("WPT101", Img)}|XEXA|XEXB|XTWN+{T("XJET", Img)}|{start.AddMinutes(5):O}\nWPT102|XEXA|XEXC|XTWN|" + T("", $"\nWPT103|XEXA|{Lost}|XTWN|"),
            (ExampleAir.Host, "/events") => string.Create(CultureInfo.InvariantCulture, $"7|{T("Invented evening", Img)}|{start:O}|{start.AddHours(2):O}|XEXA+XEXB{T("", "+" + Lost)}|{T("example net", Img)}|https://{ExampleAir.Links}/e/7"),
            (ExampleAir.Host, var path) when path.StartsWith("/aircraft/") => $"X-EXMP|{T("Example type", Img)}|\nX-EXMQ|Example type|taken" + T("", $"\n{Lost}|Example type|"),
            (ExampleNet.Host, "/online") => $"made|{now:O}\nstation|Tower {T("XEXA", Bold + " XEXA")}|{T("120.500", Bold)}"
                + (_second >= More ? $"\nstation|Radar {T("XEXB", Bold + " XEXB")}|119.100\nstation|{T("Company XEXA", $"Company {Bold} XEXA")}|130.000" : "")
                + (_second is >= Online and < Off ? $"\npilot|{Member}|WPT101|{T("1200", Bold)}|{T("1200", Bold)}|{plan}" : ""),
            (ExampleNet.Host, "/plans/atis") => $"{T("Weather XEXA", Img)}|XEXA|{T("A", Img)}|{Img} RUNWAY 09\n{Img}|XEXB|B|{Img} RUNWAY 27",
            (ExampleNet.Host, "/plans/events") => $"1|{Img}|{start:O}|{start.AddHours(3):O}|XEXA+{Img}|{Img}|https://{ExampleNet.Host}/{Img}|{Img}",
            (ExampleNet.Host, "/plans/past") => $"{Img}|{Img}|{start.AddDays(-2):O}|{start.AddDays(-2).AddHours(1):O}\npast two|{Img}|{start.AddDays(-3):O}|{start.AddDays(-3).AddHours(1):O}",
            (ExampleNet.Host, "/plans/routes") => $"{Img}|{Img}|{Lost}|{Lost}|{start.AddDays(-2):O}\npast two|{Img}|XEXA|{Lost}|{start.AddDays(-3):O}",
            (ExampleNet.Host, _) => _second >= FiledAt ? $"plan|WPT101|{plan}|{now:O}" : "",
            _ => null,
        };
    }

    public async Task FlyAsync()
    {
        if (_sorry)
        {
            await Run.Post("/api/airline/read", new { again = true });
            await Ready("/api/airline/lists", l => l["at"]!.GetValue<string>() is not ("reading" or "none"));
            Said["sorryLists"] = await Run.Get("/api/airline/lists");
        }
        _sorry = false;
        if (_markup)
        {
            _lostPlace = true;
            await Run.Post("/api/airline/read", new { again = true });
            await Ready("/api/airline/lists", l => l["at"]!.GetValue<string>() is not ("reading" or "none"));
            Said["lostPlace"] = await Run.Get("/api/airline/lists");
            _lostPlace = false;
        }
        await Run.Post("/api/airline/read", new { again = true });
        await Ready("/api/airline/lists", l => l["at"]!.GetValue<string>() is not ("reading" or "none"));
        await Run.State();
        var lists = await Run.Get("/api/airline/lists");
        var row = lists["flights"]!.AsArray().FirstOrDefault();
        if (row is not null) await Run.Post("/api/airline/aircraft", new { to = "XEXB", flight = row["callsign"]?.GetValue<string>(), callsign = row["callsign"]?.GetValue<string>(), departs = row["departs"]?.GetValue<string>(), version = lists["version"]!.GetValue<string>() });
        await Ready("/api/airline/lists", l => l["fleet"] is { } f && f["at"]!.GetValue<string>() != "reading");
        await Ready("/api/events", e => e["airline"]!["at"]!.GetValue<string>() is not ("reading" or "none"));
        Said["lists"] = await Run.Get("/api/airline/lists");
        Said["events"] = await Run.Get("/api/events");
        Said["start"] = await Run.State();
        Said["catalogue"] = await Run.Get("/api/plugins?with=page");
        _sorry = _markup;
        await PinnedFlightTests.Fly(Run, Way, Support.Example(), pilot: false, until: Off + 90, each: async second =>
        {
            _second = second;
            if (second is Read or Made)
            {
                (_made, _sorry) = (second == Made, _sorry && second == Read);
                if (_markup && second == Made)
                {
                    // A registration that is none is no registration of this flight's aircraft: that plan is not taken.
                    _odd = true;
                    await Run.Post($"/api/flights/{Run.FlightId}/plan/read", new { reason = "made" });
                    Said["oddPlan"] = await Run.Until(s => s["flight"]!["planRead"]!["latest"] is not null, "the answer of the planner");
                    _odd = false;
                }
                await Run.Post($"/api/flights/{Run.FlightId}/plan/read", new { reason = "made" });
                await Run.Until(s => second == Made ? s["flight"]!["plan"] is not null : !_markup || s["flight"]!["planRead"]!["state"]!.GetValue<string>() == "failed", "the answer of the planner");
            }
            var state = await Run.State();
            if (state["flight"] is not { } flight) return;
            foreach (var ask in flight["asks"]!.AsArray().Where(a => a!["state"]!.GetValue<string>() == "current").Select(a => $"{a!["id"]}: {a["title"]} / {a["line"]}").Where(a => !Asks.Contains(a))) Asks.Add(ask);
            if (second is 9 or 30 or 90 or 900 or Quiet + 340 or 2540 or 2880 or Off + 90) Said[$"state{second}"] = state;
        });
        Said["debrief"] = await Run.Get($"/api/flights/{Run.FlightId}/debrief");
        // It waits between its questions on the flight's own clock.
        await Run.Post("/api/history/read");
        await Ready("/api/history", h => h["state"]!.GetValue<string>() != "reading", () => Run.Clock.Advance(TimeSpan.FromSeconds(1)));
        Said["history"] = await Run.Get("/api/history");
        if (Said["history"]["preview"] is { } preview) Said["brought"] = await Run.Post("/api/history/bring-in", new { preview = preview["stamp"]!.GetValue<string>() });
        Said["insights"] = await Run.Get("/api/insights");
        Said["plugins"] = await Run.Get("/api/plugins");
        Said["setup"] = await Run.Get("/api/setup");
    }

    private async Task Ready(string path, Func<JsonNode, bool> there, Action? meanwhile = null)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        for (JsonNode now; !there(now = await Run.Get(path)); await Task.Delay(10))
        {
            meanwhile?.Invoke();
            Assert.True(DateTime.UtcNow < until, $"{path}: {now.ToJsonString()}\n{string.Join('\n', Run.Log)}");
        }
    }

    public IEnumerable<string> Counts() => Run.Plugins.SelectMany((r, i) => r.All.SelectMany(p => p.Counts.Select(c => $"{i} {p.Id} {c.Key} calls {c.Value.Calls} failures {c.Value.Failures}")));

    /// <summary>What was asked of these hosts, each address with its headers and what it held.</summary>
    public List<string> To(params string[] hosts) => Asked.Select(a => a.Text).Where(t => hosts.Contains(new Uri(t.Split(' ')[0]).Host)).ToList();

    public ValueTask DisposeAsync() => Run.DisposeAsync();
}

/// <summary>The invented network with the parts too that it lacks as it is, for what becomes of their texts.</summary>
internal sealed class MarkedNet : ExampleNet, IPlugin, IFlyingNetwork
{
    private IPluginHost _own = null!;

    void IPlugin.Start(IPluginHost host)
    {
        _own = host;
        Start(host);
    }

    Task<Answer<ImmutableList<NetworkAtis>>> IFlyingNetwork.AtisAsync(CancellationToken ct) => Read<ImmutableList<NetworkAtis>>("atis", lines =>
        [.. lines.Select(l => new NetworkAtis(l[0], l[1], AtisFor.Both, l[2], l[3]))], ct);

    Task<Answer<ImmutableList<ServiceEvent>>> IFlyingNetwork.EventsAsync(CancellationToken ct) => Read<ImmutableList<ServiceEvent>>("events", lines =>
        [.. lines.Select(l => new ServiceEvent(l[1], At(l[2]), At(l[3]), [.. l[4].Split('+')]) { Id = int.Parse(l[0], CultureInfo.InvariantCulture), Type = l[5], Link = l[6], Description = l[7] })], ct);

    Task<Answer<NetworkFlights>> IFlyingNetwork.HistoryAsync(string memberId, int offset, int count, CancellationToken ct) => Read("past", lines =>
    {
        var page = lines.Skip(offset).Take(count).Select(l => new NetworkFlight(l[0], l[1], At(l[2]), At(l[3]))).ToImmutableList();
        return new NetworkFlights(page, page.Count, lines.Count, 1);
    }, ct);

    Task<Answer<PastFilings>> IFlyingNetwork.PastFilingsAsync(string memberId, CancellationToken ct) => Read("routes", lines =>
        new PastFilings([.. lines.Select(l => new PastFiling(l[0], l[1], l[2], l[3], At(l[4])))], 1), ct);

    private async Task<Answer<T>> Read<T>(string what, Func<List<string[]>, T> read, CancellationToken ct) where T : notnull
    {
        var answer = await _own.Get<IOutsideClient>().GetAsync($"https://{Host}/plans/{what}", ct);
        return !answer.Is(out var text) ? answer.As<T>() : text.StartsWith(ExampleAir.Sorry) ? Answer.CantTell<T>(text) : Answer.Of(read([.. Lines(text)]));
    }

    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
