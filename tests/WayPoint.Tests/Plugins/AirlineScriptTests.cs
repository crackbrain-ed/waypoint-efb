using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>K22: the plugin's scripts beside the core's own of before, on every made-up page of the airline, in a real window.</summary>
[Collection(WebView2Tests.Lists)]
public sealed class AirlineScriptTests : IDisposable
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "fixtures", "vamsys-page");
    private readonly TempFolder _folder = new(browser: true);
    private readonly UiThread _ui = new();

    public void Dispose()
    {
        _ui.Dispose();
        _folder.Dispose();
    }

    /// <summary>Looks by both in the same document, or one press by one of them: what it did is heard, and goes no further.</summary>
    private static readonly string Both = $$"""
        function (command) {
          var own = {{VamsysPages.Place.Script}}, core = {{AirlinePageScripts.Lists}}, ownEvents = {{VamsysPages.Place.EventsScript}}, coreEvents = {{AirlinePageScripts.Events}};
          if (document.readyState !== 'complete') return null;
          if (command.looks) return command.looks.map(function (c) { return { what: c, own: own({ do: c }), core: core({ do: c }) }; })
            .concat([{ what: 'events', own: ownEvents({ do: 'look' }), core: coreEvents({ do: 'look' }) }]);
          // Asked again before the first answer counted: the press is made once in a document.
          if (window.pressed) return window.pressed;
          var did = [], hear = function (e) { did.push(e.type + ' ' + e.target.tagName + ' ' + (e.target.textContent || e.target.value || '').trim().slice(0, 40)); };
          window.addEventListener('click', function (e) { hear(e); e.preventDefault(); e.stopImmediatePropagation(); }, true);
          ['pointerdown', 'change', 'input'].forEach(function (t) { window.addEventListener(t, hear, true); });
          window.pressed = { done: null, did: did };
          if (command.act === 'events') {
            window.pressed.done = (command.core ? coreEvents : ownEvents)({ do: 'next' }).done;
            return window.pressed;
          }
          var row = command.act === 'dispatch' ? own({ do: 'list' }).rows[0] : null;
          var act = { do: command.act, origin: performance.timeOrigin, path: location.pathname, from: row && row.from || '', to: row ? row.to : 'XEXB',
            row: row ? { callsign: row.flight, time: row.departs } : null };
          window.pressed.done = (command.core ? core : own)(act).done;
          return window.pressed;
        }
        """;

    private const string Looks = """{"looks":["list","aircraftList"]}""";
    private static readonly string[] Paths =
        ["/phoenix/flight-center/routes", "/phoenix/flight-center/dispatch/12/101", "/phoenix/flight-center/booking", "/select", "/phoenix/events", "/phoenix/events/41"];

    /// <summary>A newly loaded page, and what it answers.</summary>
    private static async Task<JsonNode> Show(IPageWindow window, Uri page, string command)
    {
        var before = -1;
        if (await window.AskAsync("""{"looks":[]}""", acts: false) is { } last) before = last.Document;
        window.Go(page);
        var until = DateTime.UtcNow.AddSeconds(60);
        for (; ; await Task.Delay(20))
        {
            if (await window.AskAsync(command, acts: false) is { Json: { } json } answer && json != "null" && answer.Document != before) return JsonNode.Parse(json)!;
            Assert.True(DateTime.UtcNow < until, $"{page.AbsolutePath} answers");
        }
    }

    private static async Task Compare(IPageWindow window, Uri origin, string where, bool acts, HashSet<string> seen)
    {
        foreach (var path in Paths)
            foreach (var look in (await Show(window, new(origin, path), Looks)).AsArray())
            {
                var what = (string)look!["what"]!;
                // The core's own script of before never read the plan a booking links to.
                foreach (var by in new[] { "own", "core" }) look[by]!.AsObject().Remove("bookedPlan");
                Assert.True(JsonNode.DeepEquals(look["own"], look["core"]), $"{where} at {path}, {what}: {look["own"]!.ToJsonString()} and was {look["core"]!.ToJsonString()}");
                // What the pages gave at all: a page that shows nothing proves nothing.
                foreach (var (name, value) in look["own"]!.AsObject())
                    if (value is not null && value.ToJsonString() is not ("false" or "\"\"" or "[]" or "0")) seen.Add($"{what}.{name}");
            }
        if (!acts) return;
        foreach (var (act, path) in new[] { ("pageSize", Paths[0]), ("next", Paths[0]), ("dispatch", Paths[0]), ("openAircraft", Paths[1]), ("events", Paths[4]) })
        {
            var own = await Show(window, new(origin, path), JsonSerializer.Serialize(new { act, core = false }));
            var core = await Show(window, new(origin, path), JsonSerializer.Serialize(new { act, core = true }));
            Assert.True(JsonNode.DeepEquals(own, core), $"{where}, {act}: {own.ToJsonString()} and was {core.ToJsonString()}");
            if ((bool?)own["done"] == true) seen.Add($"did {act}");
        }
    }

    [RuntimeFact]
    public async Task Each_look_and_each_press_is_the_same_on_every_made_up_page_at_every_address()
    {
        var file = "";
        await using var pages = await LocalPages.Start(_ => file == "" ? "<!doctype html>" : File.ReadAllText(Path.Combine(Folder, file)));
        using var host = new WebViewPageHost(_folder.Path, _ui.Post, new RecordingUrlOpener(), localOnly: true);
        var window = host.Open(new("Test", new Uri(pages.Origin, "/none"), new PageRules([pages.Origin]), Both), _ => { });
        var files = Directory.GetFiles(Folder, "*.html").Select(f => Path.GetFileName(f)!).ToList();
        Assert.Equal(15, files.Count);
        foreach (var name in files)
        {
            file = name;
            await Compare(window, pages.Origin, name, acts: true, []);
        }
        window.Close();
    }

    /// <summary>The same on the pages as the invented site fills them in, with its rows, airlines, aircraft and events.</summary>
    [RuntimeFact]
    public async Task Each_look_and_each_press_is_the_same_on_the_pages_of_the_invented_site()
    {
        var seen = new HashSet<string>();
        using var host = new WebViewPageHost(_folder.Path, _ui.Post, new RecordingUrlOpener(), localOnly: true);
        foreach (var mode in new[] { "ok", "two-pages", "very-long", "no-flights", "no-from", "no-list-zone", "no-times", "fleet-booked", "open-booking", "airlines",
            "airlines-unreadable", "airline-changed", "robot", "signed-out", "jumpseat-booked" })
        {
            await using var site = new FakeBookingPages(Folder, mode, () => Support.T0, (_, _) => { });
            var origin = site.Start();
            var window = host.Open(new("Test", new Uri(origin, Paths[0]), new PageRules([origin]), Both), _ => { });
            await Compare(window, origin, mode, mode is "ok" or "two-pages" or "fleet-booked", seen);
            Assert.Equal((0, 0), (site.Created, site.Jumpseats));
            window.Close();
        }
        foreach (var part in new[] { "list.rows", "list.airlines", "list.pilot", "list.open", "list.listName", "list.bookedFrom", "list.changed", "list.more", "list.pageSize", "list.from",
            "list.signIn", "list.robot", "events.cards", "events.lines", "events.more", "did dispatch", "did next", "did pageSize", "did openAircraft", "did events" })
            Assert.True(seen.Contains(part), $"no page showed {part}: {string.Join(" ", seen.Order())}");
    }
}
