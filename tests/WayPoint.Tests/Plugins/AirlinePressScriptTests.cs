using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Plugins.Vamsys;

namespace WayPoint.Tests.Plugins;

/// <summary>K23, risk 1: what the scripts that press on the airline's pages hold, beside the text of 1.0.12, and what a plugin may declare.</summary>
public sealed class AirlinePressScriptTests
{
    private static readonly PluginManifest Own = new VamsysPlugin().Manifest;

    public static TheoryData<string> Files => ["booking", "jumpseat", "switch"];

    private static string Text(string file)
    {
        using var text = new StreamReader(typeof(VamsysPlugin).Assembly.GetManifestResourceStream(typeof(VamsysPlugin), file + ".js")!);
        return text.ReadToEnd().ReplaceLineEndings("\n");
    }

    /// <summary>What every look of the pages tells of the notices: its one text in the lists' script.</summary>
    private static readonly string Notices = Assert.Single(Regex.Matches(Text("list"), @"  // Notices the airline wants read[\s\S]*?\n  if \(must && command && [^\n]*\n")).Value;

    private static string Was(string file) => file == "jumpseat" ? JumpseatPageScript.Source : BookingPageScript.Source;
    private static string Bare(string script) => Regex.Replace(script, @"\s+", " ");
    private static string Never(string script) => Assert.Single(Regex.Matches(script, @"var NEVER = [^\n]*;")).Value;
    private static string Click(string script) => Bare(Assert.Single(Regex.Matches(script, @"var click = function \([^)]*\) \{[\s\S]*?\n\s*\};")).Value);

    /// <summary>The one place where the mouse goes down and up: the list of the jumpseat takes an airport then, as seen on 27 December 2026.</summary>
    private const string Mouse = "['mousedown', 'mouseup'].forEach(function (type) { el.dispatchEvent(new MouseEvent(type, { bubbles: true, cancelable: true })); });";

    /// <summary>Point 4: each script has the whole list of what is never pressed and the one function that clicks, word for word as in 1.0.12, and no other way to press.</summary>
    [Theory]
    [MemberData(nameof(Files))]
    public void Each_script_has_the_whole_list_of_1_0_12_and_its_one_click(string file)
    {
        var script = Text(file);
        Assert.Equal(Never(Was(file)), Never(script));
        Assert.Equal(Click(Was(file)), Click(script));
        Assert.Contains("NEVER.test(nameOf(el)) || NEVER.test(el.textContent || '') || NEVER.test(el.value || '')", Click(script));
        Assert.Contains("cancel|rebook", Never(script));
        Assert.Single(Regex.Matches(script, @"\.click\b"));
        if (file == "jumpseat")
        {
            // On the one wanted option alone, behind the same list of what is never pressed.
            Assert.Single(Regex.Matches(script, @"\bmouse\("));
            Assert.Contains("found.length === 1 && mouse(found[0]) && click(found[0])", script);
            Assert.Equal(Click(script).Replace("var click", "var mouse").Replace("el.click();", Mouse), Bare(Assert.Single(Regex.Matches(script, @"var mouse = function \([^)]*\) \{[\s\S]*?\n\s*\};")).Value));
            Assert.Equal(2, script.Split(Mouse).Length);
            script = script.Replace(Mouse, "");
        }
        // No other way to press, to leave the page or to send anything, and no secret is read.
        foreach (var no in new[] { "submit(", "requestSubmit", "MouseEvent", "mousedown", "mouseup", "pointerup", "'click'", "\"click\"", "fetch(", "XMLHttpRequest", "sendBeacon", "WebSocket", "location.href", "location.assign", "location.replace",
            "history.", "window.open", "eval(", "new Function", "innerHTML", "document.cookie", "localStorage", "sessionStorage", "password.value", "postMessage" })
            Assert.DoesNotContain(no, script);
    }

    /// <summary>The plugin's scripts are the core's own of before with parts left out: no line is new but the first of the switch, which turns every other command away.</summary>
    [Theory]
    [MemberData(nameof(Files))]
    public void No_line_of_a_script_is_new(string file)
    {
        static IEnumerable<string> Lines(string script) => script.Split('\n').Select(l => Regex.Replace(l, @"(^|\s)//.*$", "").Trim()).Where(l => l.Length > 0);
        var was = Lines(Was(file)).Select(l => l.TrimEnd(',')).ToHashSet();
        var fresh = Lines(Text(file).Replace(Notices, "")).Where(l => l != "notices: must" && !was.Contains(l.TrimEnd(','))).ToList();
        Assert.Equal(file switch
        {
            "switch" => ["if (command.do !== 'pick' || performance.timeOrigin !== command.origin || location.pathname !== command.path) return { done: false };"],
            // The lists are read by another script now.
            "booking" => ["if (command.do !== 'look') {"],
            // What the real list needed, as seen on 27 December 2026.
            "jumpseat" => ["var mouse = function (el) {", Mouse, "search.dispatchEvent(new FocusEvent('focus'));", "return { done: found.length === 1 && mouse(found[0]) && click(found[0]) };"],
            _ => [],
        }, fresh.Where(l => l != "function (command) {"));
    }

    [Theory]
    [InlineData("signIn")]
    [InlineData("list")]
    [InlineData("booking")]
    [InlineData("jumpseat")]
    [InlineData("events")]
    public void Every_look_tells_of_the_notices_in_the_same_words_and_none_acts_while_they_stand(string file)
    {
        Assert.Equal(2, Text(file).Split(Notices).Length);
        Assert.Contains("notices: must", Text(file).Replace(Notices, ""));
        // Said before anything else of the script can press.
        Assert.DoesNotContain("click(", Text(file)[..Text(file).IndexOf(Notices, StringComparison.Ordinal)]);
        Assert.DoesNotContain("click", Notices);
    }

    /// <summary>K23.1 and point 6: what a script can be told to do is this and nothing else. None of it touches a booking that exists.</summary>
    [Fact]
    public void Every_command_is_known_and_none_cancels_or_changes_a_booking()
    {
        static IEnumerable<string> Known(string file) => Regex.Matches(Text(file), "command\\.do [!=]== '([A-Za-z]+)'").Select(m => m.Groups[1].Value).Distinct().Order();
        Assert.Equal(["aircraft", "dispatch", "look", "network", "next", "pageSize", "press", "search", "time"], Known("booking"));
        Assert.Equal(["box", "check", "choose", "look", "open", "press", "search"], Known("jumpseat"));
        Assert.Equal(["pick"], Known("switch"));
        foreach (var file in new[] { "booking", "jumpseat", "switch", "list", "events" })
        {
            // The words stand in the list of what is never pressed alone.
            var rest = Regex.Replace(Text(file), @"var NEVER = [^\n]*", "");
            rest = Regex.Replace(rest, @"//[^\n]*", "");
            // The jumpseat's box has a button of this name, which is known there so that a box with any other is left alone.
            Assert.DoesNotMatch(@"click\([^)]*CANCEL", rest);
            if (file == "jumpseat") rest = rest.Replace("CANCEL = 'Cancel', ", "").Replace("SUBMIT, CANCEL, CLOSE]", "").Replace("name !== CANCEL", "").Replace(Mouse, "");
            Assert.DoesNotMatch("(?i)cancel|rebook|delete booking|change booking|edit booking", rest);
        }
        Assert.DoesNotContain(Capability.All, c => Regex.IsMatch(c, "(?i)cancel|change|rebook|delete"));
        var members = new[] { typeof(IBooksFlights), typeof(IJumpseats), typeof(ISwitchesAirlines), typeof(IBookingPage), typeof(IJumpseatPage) }.SelectMany(t => t.GetMethods()).Select(m => m.Name);
        Assert.Equal(["BookAsync", "JumpseatAsync", "Read", "Read", "SwitchAsync"], members.Order());
    }

    /// <summary>What a plugin may not declare for its presses.</summary>
    [Fact]
    public void A_declaration_that_would_loosen_a_press_is_refused()
    {
        Assert.Null(ManifestCheck.Refuse(Own));
        var air = Own.Airline!;
        var books = air.Books!;
        PluginManifest With(PluginAirline a) => Own with { Airline = a };
        PluginManifest Site(string key, Func<PluginSite, PluginSite> change) => Own with { Sites = [.. Own.Sites.Select(s => s.Key == key ? change(s) : s)] };
        PluginManifest Without(string capability) => Own with { Capabilities = [.. Own.Capabilities.Where(c => c != capability)] };
        foreach (var (why, bad) in new (string, PluginManifest)[]
        {
            ("a cancel button", With(air with { Books = books with { Button = "Cancel Booking" } })),
            ("a rebook button", With(air with { Books = books with { Button = "Rebook" } })),
            ("a delete button", With(air with { Books = books with { Button = "Delete" } })),
            ("the booking's own page as the form", With(air with { Books = books with { Form = air.Booking! } })),
            ("a form of any depth", With(air with { Books = books with { FormParts = 9 } })),
            ("one script for booking and jumpseat", With(air with { Jumpseats = air.Jumpseats! with { Script = books.Script } })),
            ("one script for booking and switch", With(air with { SwitchScript = books.Script })),
            ("the reading script for the press", With(air with { SwitchScript = air.Script })),
            ("the events' script for the press", With(air with { Jumpseats = air.Jumpseats! with { Script = air.EventsScript } })),
            ("one limit for two presses", With(air with { Jumpseats = air.Jumpseats! with { Site = books.Site } })),
            ("no limit", With(air with { Books = books with { Site = "Nowhere" } })),
            ("the pages' limit", With(air with { Books = books with { Site = "VamsysPage" } })),
            ("a shorter wait for a booking", Site("VamsysBooking", s => s with { Gap = TimeSpan.FromSeconds(119) })),
            ("a shorter wait for a jumpseat", Site("VamsysJumpseat", s => s with { Gap = TimeSpan.FromSeconds(119) })),
            ("booking not asked for", Without(Capability.Book)),
            ("jumpseat not asked for", Without(Capability.Jumpseat)),
            ("switch not asked for", Without(Capability.SwitchAirline)),
        })
            Assert.True(ManifestCheck.Refuse(bad) is not null, why);
    }

    /// <summary>K23.3: the two lines keep their two minutes and their numbers.</summary>
    [Fact]
    public void The_two_lines_of_the_limiter_are_as_before() =>
        Assert.Equal([("VamsysBooking", TimeSpan.FromMinutes(2), 6, 12), ("VamsysJumpseat", TimeSpan.FromMinutes(2), 6, 12)],
            Own.Sites.Where(s => s.Use == SiteUse.Presses).Select(s => (s.Key, s.Gap, s.PerHour, s.PerDay)));

    // ---- What the pages said ----

    /// <summary>The strict readers are the plugin's now, and read the same of every answer as the core's of 1.0.12.</summary>
    [Fact]
    public void The_plugin_reads_every_answer_as_the_core_did()
    {
        BookingLook form = new(true, 1.5, "/p", false, true, true, ["XEXA", "A\u0007\u200b" + new string('x', 100)], 2, true, "XEXA", null, new string('y', 90), 3, "XMP900", "11:00", "time",
            ["UTC", "Local", "1", "2", "3", "4", "5"], "Offline", true, true, 1, ["No alternate selected", new string('z', 300), "", "d"], true, true, "m");
        JumpseatLook box = new(true, 1.5, "airline.example", "/p", false, false, true, 1, true, true, "XEXA", new string('q', 30), true, false, 4, 1, new string('k', 60), ["a", new string('b', 300), "c", "d"], null, "XEXB", true);
        var asked = 0;
        List<string> other = [];
        foreach (var json in Broken(JsonSerializer.Serialize(form, JsonSerializerOptions.Web)))
        {
            asked++;
            var was = BookingPageScript.Parse(json);
            if (Said(was is { Matches: < 0 } or { AircraftOptions: < 0 } or { Buttons: < 0 } ? null : was) != Said(VamsysPages.BookingOf(json))) other.Add(json);
        }
        foreach (var json in Broken(JsonSerializer.Serialize(box, JsonSerializerOptions.Web)))
        {
            asked++;
            var was = JumpseatPageScript.Parse(json);
            // Without its host, path or mark, or with fewer than no buttons, no step was ever taken on it; now it is no look at all.
            if (Said(was is { Host: null } or { Path: null } or { Mark: null } or { Buttons: < 0 } or { Options: < 0 } or { Matches: < 0 } ? null : was) != Said(VamsysPages.JumpseatOf(json))) other.Add(json);
        }
        Assert.Empty(other);
        Assert.True(asked > 250, $"{asked}");
    }

    private static string Said<T>(T? look) => JsonSerializer.Serialize(look);

    /// <summary>The answer, and with each of its values left out or of another kind.</summary>
    private static IEnumerable<string> Broken(string json)
    {
        foreach (var other in new[] { "null", "[]", "{}", "1", "\"x\"", "nonsense", "", json }) yield return other;
        var whole = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        foreach (var name in whole.Select(p => p.Key).ToList())
        {
            var without = whole.DeepClone().AsObject();
            without.Remove(name);
            yield return without.ToJsonString();
            foreach (var put in new[] { "null", "1", "-1", "1.5", "\"x\"", "true", "[]", "[1]", "[null]", "{}" })
            {
                var changed = whole.DeepClone().AsObject();
                changed[name] = System.Text.Json.Nodes.JsonNode.Parse(put);
                yield return changed.ToJsonString();
            }
        }
    }

    /// <summary>What another plugin says of a page is held to the core's own limits.</summary>
    [Fact]
    public async Task What_a_plugin_says_too_much_of_is_cut_or_is_no_look()
    {
        var plugin = new TooMuch();
        var registry = TestPlugin.Started([plugin]).Registry;
        AirlineSource source = new(registry.Filling<IAirline>().Single(), null, null) { Booking = registry.Filling<IBookingPage>().Single() };
        Core.Pages.PageAnswer page = new(1, new("https://airline.example/"), "{}");
        var look = (await source.ReadBookingAsync(page, default))!;
        Assert.Equal((60, 60, 50, 6, 3, 200), (look.From!.Length, look.Departures[0].Length, look.Departures.Count, look.Zones.Count, look.Messages.Count, look.Messages[0].Length));
        plugin.Bad = l => l with { Buttons = -1 };
        Assert.Null(await source.ReadBookingAsync(page, default));
        plugin.Bad = l => l with { Departures = null! };
        Assert.Null(await source.ReadBookingAsync(page, default));
        plugin.Bad = l => l with { Origin = double.NaN };
        Assert.Null(await source.ReadBookingAsync(page, default));
        // Too long for anyone to read.
        plugin.Bad = l => l;
        Assert.Null(await source.ReadBookingAsync(page with { Json = "{}" + new string(' ', PluginPages.LongestAnswer) }, default));
    }

    private sealed class TooMuch : IPlugin, IAirline, IBookingPage
    {
        public Func<BookingLook, BookingLook> Bad = l => l;
        public PluginManifest Manifest { get; } = TestPlugin.Manifested("much", PluginKind.Network);
        public AirlineFacts Facts { get; } = new();
        public void Start(IPluginHost host) { }
        public Answer<BookingLook> Read(string json)
        {
            var t = new string('x', 900);
            return Answer.Of(Bad(new(true, 1, "/p", false, false, true, [.. Enumerable.Repeat(t, 90)], 0, false, t, t, t, 0, t, t, t, [.. Enumerable.Repeat(t, 90)], t, false, false, 0, [.. Enumerable.Repeat(t, 90)])));
        }
    }
}
