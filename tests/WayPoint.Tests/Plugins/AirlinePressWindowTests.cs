using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// K23: the plugin's scripts with a press beside the core's own of 1.0.12, on every made-up page of the airline in a real window: each
/// look, each step up to the press and the press itself. What a step did to the page is heard; the last press goes no further.
/// </summary>
[Collection(WebView2Tests.Lists)]
public sealed class AirlinePressWindowTests : IDisposable
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "fixtures", "vamsys-page");
    private readonly TempFolder _folder = new(browser: true);
    private readonly UiThread _ui = new();

    public void Dispose()
    {
        _ui.Dispose();
        _folder.Dispose();
    }

    private static readonly string All = $$"""
        function (command) {
          if (document.readyState !== 'complete') return null;
          if (!window.did) {
            window.did = [];
            var hear = function (e) { window.did.push(e.type + ' ' + e.target.tagName + ' ' + (e.target.textContent || e.target.value || '').trim().slice(0, 40)); };
            window.addEventListener('click', function (e) { hear(e); if (window.held) { e.preventDefault(); e.stopImmediatePropagation(); } }, true);
            ['pointerdown', 'mousedown', 'mouseup', 'change', 'input', 'keyup', 'focus', 'focusin'].forEach(function (t) { window.addEventListener(t, hear, true); });
          }
          if (command.did) return window.did;
          window.held = !!command.hold;
          var scripts = {
            booking: {{VamsysPages.Booking}}, bookingWas: {{BookingPageScript.Source}},
            jumpseat: {{VamsysPages.Jumpseat}}, jumpseatWas: {{JumpseatPageScript.Mended}},
            switch: {{VamsysPages.Switch}}, switchWas: {{BookingPageScript.Source}}
          };
          var c = command.c;
          if (c.do !== 'look') { c.origin = performance.timeOrigin; c.host = location.host; c.path = location.pathname; }
          try { return { said: scripts[command.who](c) }; } catch (e) { return { said: null }; }
        }
        """;

    private sealed class Shown(IPageWindow window)
    {
        private int _document = -1;

        public async Task Go(Uri page)
        {
            if (await window.AskAsync("""{"did":true}""", acts: false) is { } last) _document = last.Document;
            window.Go(page);
            var until = DateTime.UtcNow.AddSeconds(60);
            for (; ; await Task.Delay(20))
            {
                if (await window.AskAsync("""{"did":true}""", acts: false) is { Json: { } json } answer && json != "null" && answer.Document != _document)
                {
                    _document = answer.Document;
                    return;
                }
                Assert.True(DateTime.UtcNow < until, $"{page.AbsolutePath} answers");
            }
        }

        public async Task<JsonNode?> Ask(string who, object command, bool hold = false) =>
            JsonNode.Parse((await window.AskAsync(JsonSerializer.Serialize(new { who, c = command, hold }), acts: false))?.Json ?? "null")?["said"]?.DeepClone();

        public async Task<string> Did() => (await window.AskAsync("""{"did":true}""", acts: false))?.Json ?? "null";
    }

    private static object BookingLook => new { @do = "look", from = "XEXA", to = "XEXB", reg = "X-EXMP", network = "Offline" };
    private static object BookingAct(string what, string? value = null, JsonNode? seen = null, string? pilot = null) =>
        new { @do = what, from = "XEXA", to = "XEXB", reg = "X-EXMP", value, seen, pilot };
    private static object JumpseatLook => new { @do = "look", icao = "XEXA", pilot = "EXA0000" };
    private static object JumpseatAct(string what) => new { @do = what, icao = "XEXA", from = "XEXC", pilot = "EXA0000" };
    private static object Pick => new { @do = "pick", id = "902", name = "Sample Air", prefix = "XEXB" };

    /// <summary>How long after a step the invented site shows what it brought.</summary>
    private static int Follows(string step) => step is "search" or "open" ? 1000 : step is "box" ? 500 : 60;

    /// <summary>All the steps of one window by one of the two scripts, each with what it said, and what the page heard of them.</summary>
    private static async Task<List<string>> Steps(Shown page, Uri at, string which, string who, string? pilot, bool lives)
    {
        List<string> all = [];
        await page.Go(at);
        async Task Do(string name, object command, bool hold = false)
        {
            var said = await page.Ask(who, command, hold);
            all.Add($"{name}: {said?.ToJsonString()}");
            // The invented site shows what follows a while after a step.
            if (lives && !hold && said?["done"]?.GetValue<bool>() == true) await Task.Delay(Follows(name));
        }
        JsonNode? Bare(JsonNode? look)
        {
            // Another document has another time of birth.
            if (look is JsonObject o) o.Remove("origin");
            return look;
        }
        switch (which)
        {
            case "booking":
                foreach (var act in new[] { "pageSize", "next", "search", "aircraft" }) await Do(act, BookingAct(act), hold: act == "next");
                await Do("network", BookingAct("network", "Offline"));
                await Do("network", BookingAct("network", "Offline"));
                await Do("another network", BookingAct("network", "Other"));
                await Do("a time without its day", BookingAct("time", "11:00"));
                await Do("time", BookingAct("time", "2026-12-22T11:00"));
                var form = await page.Ask(who, BookingLook);
                await Do("press after a change", BookingAct("press", null, JsonNode.Parse("""{"from":"XEXA","to":"XEXD","aircraft":"X-EXMP","callsign":null,"time":"11:00","network":"Offline","timeKind":"time","zones":["UTC"]}"""), pilot), hold: true);
                await Do("press at another airline", BookingAct("press", null, form?.DeepClone(), "EXC0009"), hold: true);
                await Do("press", BookingAct("press", null, form?.DeepClone(), pilot), hold: true);
                await Do("unknown", BookingAct("cancel"), hold: true);
                await Do("dispatch", BookingAct("dispatch"), hold: true);
                break;
            case "jumpseat":
                foreach (var act in new[] { "press", "box", "open", "search", "choose", "check" }) await Do(act, JumpseatAct(act));
                await Do("press", JumpseatAct("press"), hold: true);
                await Do("unknown", JumpseatAct("cancel"), hold: true);
                break;
            default:
                await Do("pick of another name", new { @do = "pick", id = "902", name = "Example Air", prefix = "XEXB" }, hold: true);
                await Do("pick", Pick, hold: true);
                break;
        }
        if (which != "switch") all.Add($"look: {Bare(await page.Ask(who, which == "booking" ? BookingLook : JumpseatLook))?.ToJsonString()}");
        all.Add(await page.Did());
        return all;
    }

    private static readonly string[] Paths = ["/phoenix/flight-center/routes", "/phoenix/flight-center/dispatch/12/101", "/phoenix/flight-center/booking", "/select"];

    private static async Task Compare(Shown page, Uri origin, string where, HashSet<string> done, bool lives)
    {
        foreach (var path in Paths)
        {
            await page.Go(new(origin, path));
            Assert.Equal((await page.Ask("bookingWas", BookingLook))?.ToJsonString(), (await page.Ask("booking", BookingLook))?.ToJsonString());
            Assert.Equal((await page.Ask("jumpseatWas", JumpseatLook))?.ToJsonString(), (await page.Ask("jumpseat", JumpseatLook))?.ToJsonString());
            foreach (var which in new[] { "booking", "jumpseat", "switch" })
            {
                // The pages of the invented site answer after a while; each window's steps there on its own pages, and on every page in one of them.
                if (lives && where != "ok" && (which == "switch" ? path != Paths[3] : which == "jumpseat" ? path != Paths[0] : path != Paths[0] && path != Paths[1])) continue;
                var own = await Steps(page, new(origin, path), which, which, "EXA0000", lives);
                var was = await Steps(page, new(origin, path), which, which + "Was", "EXA0000", lives);
                Assert.True(own.SequenceEqual(was), $"{where} at {path}, {which}:\n{string.Join('\n', own)}\nand was\n{string.Join('\n', was)}");
                foreach (var step in own.Where(s => s.Contains("\"done\":true"))) done.Add($"{which} {step.Split(':')[0]}");
                Assert.DoesNotContain(own, s => (s.StartsWith("unknown") || s.StartsWith("another") || s.StartsWith("press after") || s.StartsWith("press at") || s.StartsWith("pick of")) && s.Contains("\"done\":true"));
            }
        }
    }

    [RuntimeFact]
    public async Task Each_look_step_and_press_is_as_in_1_0_12_on_every_made_up_page()
    {
        var file = "";
        await using var pages = await LocalPages.Start(_ => file == "" ? "<!doctype html>" : File.ReadAllText(Path.Combine(Folder, file)));
        using var host = new WebViewPageHost(_folder.Path, _ui.Post, new RecordingUrlOpener(), localOnly: true);
        var window = host.Open(new("Test", new Uri(pages.Origin, "/none"), new PageRules([pages.Origin]), All), _ => { });
        var files = Directory.GetFiles(Folder, "*.html").Select(f => Path.GetFileName(f)!).ToList();
        Assert.Equal(15, files.Count);
        foreach (var name in files)
        {
            file = name;
            await Compare(new(window), pages.Origin, name, [], lives: false);
        }
        window.Close();
    }

    /// <summary>The same where the pages are filled in, so that each press is really made at least once.</summary>
    [RuntimeFact]
    public async Task Each_look_step_and_press_is_as_in_1_0_12_on_the_invented_site()
    {
        var done = new HashSet<string>();
        using var host = new WebViewPageHost(_folder.Path, _ui.Post, new RecordingUrlOpener(), localOnly: true);
        foreach (var mode in new[] { "ok", "two-pages", "two-flights", "two-aircraft", "no-zone", "not-ready", "no-button", "callsign", "open-booking", "airlines", "airlines-unreadable", "airline-changed",
            "robot", "signed-out", "jumpseat", "jumpseat-charge", "jumpseat-field", "jumpseat-two", "jumpseat-submits", "jumpseat-booked", "jumpseat-airline" })
        {
            await using var site = new FakeBookingPages(Folder, mode, () => Support.T0, (_, _) => { });
            var origin = site.Start();
            var window = host.Open(new("Test", new Uri(origin, Paths[0]), new PageRules([origin]), All), _ => { });
            await Compare(new(window), origin, mode, done, lives: true);
            // Every last press was held back.
            Assert.Equal((0, 0), (site.Created, site.Jumpseats));
            window.Close();
        }
        foreach (var part in new[] { "booking dispatch", "booking pageSize", "booking next", "booking search", "booking aircraft", "booking network", "booking time", "booking press",
            "jumpseat box", "jumpseat open", "jumpseat search", "jumpseat choose", "jumpseat check", "jumpseat press", "switch pick" })
            Assert.True(done.Contains(part), $"never done: {part} (done: {string.Join(", ", done.Order())})");
    }

    /// <summary>Point 5: on the page of each press, with all in place for it, the press of either other changes and clicks nothing, whichever script gets it.</summary>
    [RuntimeFact]
    public async Task No_script_makes_the_press_of_another()
    {
        using var host = new WebViewPageHost(_folder.Path, _ui.Post, new RecordingUrlOpener(), localOnly: true);
        foreach (var (mode, path, right) in new[] { ("ok", Paths[1], "booking"), ("jumpseat", Paths[0], "jumpseat"), ("airlines", Paths[3], "switch") })
        {
            await using var site = new FakeBookingPages(Folder, mode, () => Support.T0, (_, _) => { });
            var origin = site.Start();
            var window = host.Open(new("Test", new Uri(origin, path), new PageRules([origin]), All), _ => { });
            Shown page = new(window);
            await page.Go(new(origin, path));
            JsonNode? form = null;
            if (right == "booking")
            {
                foreach (var (act, value) in new[] { ("search", null), ("aircraft", null), ("network", "Offline"), ("network", "Offline"), ("time", (string?)"2026-12-22T11:00") })
                {
                    await page.Ask("booking", BookingAct(act, value));
                    await Task.Delay(Follows(act));
                }
                form = await page.Ask("booking", BookingLook);
            }
            if (right == "jumpseat")
                foreach (var act in new[] { "box", "open", "search", "choose" })
                {
                    await page.Ask("jumpseat", JumpseatAct(act));
                    await Task.Delay(Follows(act));
                }
            var presses = new Dictionary<string, object> { ["booking"] = BookingAct("press", null, form, "EXA0000"), ["jumpseat"] = JumpseatAct("press"), ["switch"] = Pick };
            var before = await page.Did();
            foreach (var script in presses.Keys)
                foreach (var (command, press) in presses)
                {
                    if (script == right && command == right) continue;
                    var said = await page.Ask(script, press, hold: true);
                    Assert.False(said?["done"]?.GetValue<bool>() == true, $"never done: {script} did the {command}'s press on the {right}'s page");
                }
            Assert.Equal(before, await page.Did());
            // The page was ready for its own.
            Assert.True((await page.Ask(right, presses[right], hold: true))?["done"]?.GetValue<bool>(), $"never done: {right}: {form?.ToJsonString()}");
            Assert.NotEqual(before, await page.Did());
            Assert.Equal((0, 0), (site.Created, site.Jumpseats));
            window.Close();
        }
    }
}
