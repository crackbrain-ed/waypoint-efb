using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The one script that jumpseats, on invented boxes in the real browser: what it presses, and all it must not.</summary>
public sealed class JumpseatPageScriptTests
{
    [Fact]
    public void It_has_one_click_a_list_of_what_is_never_clicked_and_reads_no_secret()
    {
        Assert.Single(Regex.Matches(VamsysPages.Jumpseat, @"\.click\(\)"));
        // The mouse goes down and up in one place, on the option alone.
        Assert.Equal(["mousedown", "mouseup"], Regex.Matches(VamsysPages.Jumpseat, "'(mouse[a-z]+|click|dblclick|touch[a-z]+|pointerup)'").Select(m => m.Groups[1].Value));
        Assert.Single(Regex.Matches(VamsysPages.Jumpseat, "MouseEvent"));
        Assert.Equal(["found[0]"], Regex.Matches(VamsysPages.Jumpseat, @"\bmouse\(([^()]*)\)").Select(m => m.Groups[1].Value));
        Assert.Contains("/cancel|rebook|pirep|claim|book|create|delete/i", VamsysPages.Jumpseat);
        foreach (var secret in new[] { "document.cookie", "localStorage", "sessionStorage", "password.value", "fetch(", "XMLHttpRequest" })
            Assert.DoesNotContain(secret, VamsysPages.Jumpseat);
    }

    [Fact]
    public void The_code_goes_in_as_data()
    {
        using var act = JsonDocument.Parse(JumpseatCommand.Act("press", JumpseatStepsTests.Ask with { Icao = "XEXA\");x(\"" }, JumpseatStepsTests.Chosen));
        Assert.Equal("XEXA\");x(\"", act.RootElement.GetProperty("icao").GetString());
        Assert.Equal(("airline.example", "/phoenix/flight-center/routes"), (act.RootElement.GetProperty("host").GetString(), act.RootElement.GetProperty("path").GetString()));
    }

    [Fact]
    public void A_wrong_shape_is_nothing()
    {
        var json = JsonSerializer.Serialize(JumpseatStepsTests.Box, JsonSerializerOptions.Web);
        Assert.NotNull(VamsysPages.JumpseatOf(json));
        foreach (var bad in new[] { "null", "[]", "{}", json.Replace("\"known\":true", "\"known\":1"), json.Replace("\"robot\":false,", "") })
            Assert.Null(VamsysPages.JumpseatOf(bad));
    }

    private const string Files = "fixtures/vamsys-page/jumpseat.html";
    private const string Location = "Current Location: XEXB - Example Coast Airport";

    private static readonly string Header = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures/vamsys-page/header.html")).Replace("{pilot}", "EXA0000");

    /// <summary>The page's header, with one change to it.</summary>
    private static string Other(string find, string put)
    {
        Assert.Contains(find, Header);
        return Box().Replace(Header, Header.Replace(find, put));
    }

    /// <summary>The box open and XEXA chosen, with one change to it.</summary>
    private static string Box(string find = "", string put = "")
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Files)).Replace("aria-modal=\"true\" hidden", "aria-modal=\"true\"")
            .Replace("{here}", "XEXB").Replace("{more}", "").Replace("Select an option", "XEXA / XEA - Example Field");
        Assert.True(find == "" || html.Contains(find), find);
        if (find != "") html = html.Replace(find, put);
        return $"<!doctype html>{Header}<button>Jumpseat</button><button>Jumpseat to XEXA</button><button>Cancel Booking</button>{html}<script>window.clicks = []; document.addEventListener('click', function (e) {{ clicks.push(e.target.textContent); }}, true); {Heard}</script>";
    }

    /// <summary>The page hears the mouse too: with a click it is never expected.</summary>
    private const string Heard = "['mousedown', 'mouseup'].forEach(function (t) { document.addEventListener(t, function (e) { clicks.push(t + ' ' + e.target.textContent); }, true); });";

    /// <summary>What is changed in the box, and whether it may still be pressed.</summary>
    private static readonly Dictionary<string, (string Html, bool Presses)> Boxes = new()
    {
        ["known"] = (Box(), true),
        ["hidden-text"] = (Box("<p>Search by", "<p hidden>This costs 500.</p><p>Search by"), true),
        ["no-help"] = (Box("<p>Search by airport code or name</p>", ""), true),
        ["charge"] = (Box("<p>Search by", "<p>This costs 500.</p><p>Search by"), false),
        ["charge-in-the-sentence"] = (Box("in the network.", "in the network. 500 will be taken."), false),
        ["charge-in-the-location"] = (Box(Location, Location + ". Your balance is low"), false),
        ["charge-in-the-choice"] = (Box("XEA - Example Field", "XEA - Example Field, costs a lot"), false),
        ["limit"] = (Box("<p>Search by", "<p>1 of 2 today</p><p>Search by"), false),
        ["input"] = (Box("<p>Search by", "<input><p>Search by"), false),
        ["tick"] = (Box("<p>Search by", "<input type=\"checkbox\"><p>Search by"), false),
        ["select"] = (Box("<p>Search by", "<select><option>One</option></select><p>Search by"), false),
        ["button"] = (Box("id=\"cancel\">Cancel</button>", "id=\"cancel\">Cancel</button><button>Buy</button>"), false),
        ["two-submits"] = (Box("id=\"cancel\">Cancel</button>", "id=\"cancel\">Cancel</button><button>Submit</button>"), false),
        ["no-submit"] = (Box(">Submit<", ">Send<"), false),
        ["disabled"] = (Box("id=\"send\"", "id=\"send\" disabled"), false),
        ["no-location"] = (Box($"<p>{Location}</p>", ""), false),
        ["elsewhere"] = (Box("Current Location: XEXB", "Current Location: XEXC"), false),
        ["digits-in-the-name"] = (Box(Location, "Current Location: XEXB - Example Field 2"), true),
        ["two-lines"] = (Box($"<p>{Location}</p>", "<p>Current Location:</p><p>XEXB - Example Field 2</p>"), true),
        ["charge-on-the-second-line"] = (Box($"<p>{Location}</p>", "<p>Current Location:</p><p>XEXB - Example Field, costs 5</p>"), false),
        ["label-alone"] = (Box($"<p>{Location}</p>", "<p>Current Location:</p>"), false),
        // The same airport, under another airline's username or one that can't be read for sure.
        ["another-airline"] = (Other("EXA0000", "EXB0001"), false),
        ["no-header"] = (Other("app-header", "other-header"), false),
        ["names-differ"] = (Other("EXA0000 Rank", "EXB0001 Rank"), false),
        ["no-username"] = (Other("EXA0000", "Example"), false),
        ["one-copy"] = (Other("<span class=\"text-xs\">EXA0000</span>", ""), false),
        ["two-headers"] = (Box() + Header, false),
        ["there-already"] = (Box("Current Location: XEXB", "Current Location: XEXA"), false),
        ["longer-code"] = (Box("<span>XEXA / XEA", "<span>XEXAB / XEA"), false),
        ["another-choice"] = (Box("<span>XEXA / XEA - Example Field", "<span>XEXD / XEXA - Example Coast Airport"), false),
        ["list-open"] = (Box("id=\"place\" role=\"combobox\" aria-expanded=\"false\"", "id=\"place\" role=\"combobox\" aria-expanded=\"true\""), false),
        ["two-boxes"] = (Box() + Box().Replace(Header, ""), false),
        ["booking-open"] = (Box() + "<a href=\"/phoenix/flight-center/booking\">View Booking</a>", false),
        ["never"] = (Box(">Submit<", " value=\"Cancel Booking\">Submit<"), false),
    };

    /// <summary>The tests in the real browser: they run in one of the lanes, as every test on the WebView2 runtime does.</summary>
    [Collection(WebView2Tests.Jumpseat)]
    public sealed class InTheBrowser
    {
        private const string Listed = "XEXD / XEXA - Example Coast Airport", Wanted = "XEXA / XEA - Example Field";

        /// <summary>The list open, with these airports.</summary>
        private static string Open(params string[] airports) =>
            Box("aria-expanded=\"false\"", "aria-expanded=\"true\"").Replace("id=\"down\" hidden", "id=\"down\"")
                .Replace("role=\"listbox\">", "role=\"listbox\">" + string.Concat(airports.Select(a => $"<div role=\"option\">{a}</div>")))
                .Replace(Heard, Heard + " document.querySelector('#find').addEventListener('focus', function () { clicks.push('focus'); });");

        [RuntimeFact]
        public async Task The_mouse_goes_down_on_the_one_wanted_airport_alone()
        {
            using var ui = new UiThread();
            using var folder = new TempFolder(browser: true);
            var lists = new Dictionary<string, (string Html, bool Takes)>
            {
                ["wanted"] = (Open(Listed, Wanted), true),
                ["none"] = (Open(Listed), false),
                ["two"] = (Open(Wanted, Wanted), false),
                ["never"] = (Open(Listed, "XEXA / Cancel Booking"), false),
            };
            await using var pages = await LocalPages.Start(path => lists.GetValueOrDefault(path).Html ?? "<p>none</p>");
            using var host = new WebViewPageHost(folder.Path, ui.Post, new RecordingUrlOpener(), localOnly: true);
            var script = $"function (c) {{ return c.do === 'clicks' ? window.clicks : ({VamsysPages.Jumpseat})(c); }}";
            var window = host.Open(new("Test", new Uri(pages.Origin, "/start"), new PageRules([pages.Origin]), script), _ => { });
            foreach (var (name, (_, takes)) in lists)
            {
                async Task<string> Ask(string command)
                {
                    for (var i = 0; i < 600; i++, await Task.Delay(50))
                        if (await window.AskAsync(command, acts: false) is { Json: { } json } answer && answer.Address.AbsolutePath == "/" + name) return json;
                    throw new TimeoutException(name);
                }
                window.Go(new Uri(pages.Origin, "/" + name));
                var look = VamsysPages.JumpseatOf(await Ask(JumpseatCommand.Look(JumpseatStepsTests.Ask)))!;
                Assert.True(PageSaid.Done(await Ask(JumpseatCommand.Act("search", JumpseatStepsTests.Ask, look))), name);
                // The field hears of the focus also in a window that has none, and nothing is pressed for it.
                Assert.Matches("""^\["focus"(,"focus")?\]$""", await Ask("""{"do":"clicks"}"""));
                Assert.Equal((name, takes), (name, PageSaid.Done(await Ask(JumpseatCommand.Act("choose", JumpseatStepsTests.Ask, look)))));
                var heard = JsonSerializer.Deserialize<string[]>(await Ask("""{"do":"clicks"}"""))!.Where(h => h != "focus");
                Assert.Equal(takes ? ["mousedown " + Wanted, "mouseup " + Wanted, Wanted] : [], heard);
            }
            ui.Run(() => { host.Dispose(); return 0; });
        }

        [RuntimeFact]
        public async Task Submit_is_pressed_in_the_known_box_alone_and_nothing_else_ever()
        {
            using var ui = new UiThread();
            using var folder = new TempFolder(browser: true);
            await using var pages = await LocalPages.Start(path => Boxes.GetValueOrDefault(path).Html ?? "<p>none</p>");
            using (var host = new WebViewPageHost(folder.Path, ui.Post, new RecordingUrlOpener(), localOnly: true))
            {
                // The script itself, and the clicks the page saw.
                var script = $"function (c) {{ return c.do === 'clicks' ? window.clicks : c.do === 'list' ? ({VamsysPages.Place.Script})(c) : ({VamsysPages.Jumpseat})(c); }}";
                var window = host.Open(new("Test", new Uri(pages.Origin, "/start"), new PageRules([pages.Origin]), script), _ => { });
                async Task<string> Ask(string command, string path)
                {
                    for (var i = 0; i < 600; i++, await Task.Delay(50))
                        if (await window.AskAsync(command, acts: false) is { Json: { } json } answer && answer.Address.AbsolutePath == path)
                        {
                            // The pilot's own name, and what only looks like a username, never leave the page.
                            foreach (var never in new[] { "Personname", "Invented", "XMPA1234", "XMPB5678", "XMPC9012" }) Assert.DoesNotContain(never, json);
                            if (!command.Contains("\"list\"")) Assert.DoesNotContain("EXA0000", json);
                            return json;
                        }
                    throw new TimeoutException(path);
                }
                foreach (var (name, (_, presses)) in Boxes)
                {
                    window.Go(new Uri(pages.Origin, "/" + name));
                    var look = VamsysPages.JumpseatOf(await Ask(JumpseatCommand.Look(JumpseatStepsTests.Ask), "/" + name))!;
                    var read = VamsysPages.List(await Ask(WayPoint.Core.Booking.Lists.AirlineCommand.List, "/" + name))!.Pilot;
                    Assert.Equal((name, name switch { "another-airline" => "EXB0001", "no-header" or "names-differ" or "no-username" or "one-copy" or "two-headers" => null, _ => "EXA0000" }), (name, read));
                    Assert.Equal((name, read == "EXA0000"), (name, look.Same));
                    Assert.Equal((name, true, name == "two-boxes" ? 2 : 1), (name, look.Ready, look.Buttons));
                    async Task<string> Act(string what, JumpseatLook seen, string icao = "XEXA") => await Ask(JumpseatCommand.Act(what, JumpseatStepsTests.Ask with { Icao = icao }, seen), "/" + name);
                    async Task Refuses(JumpseatLook seen, string icao = "XEXA")
                    {
                        Assert.False(PageSaid.Done(await Act("press", seen, icao)), name);
                        Assert.Equal("[]", await Ask("""{"do":"clicks"}""", "/" + name));
                    }
                    if (name == "known")
                    {
                        Assert.Equal((true, "XEXB", "XEXA"), (look.Known, look.At, look.Chosen));
                        // Another document, host or path than was looked at; another airport than was asked for.
                        await Refuses(look with { Origin = look.Origin + 1 });
                        await Refuses(look with { Host = "other.example" });
                        await Refuses(look with { Path = "/other" });
                        await Refuses(look, "XEXD");
                        // The check itself clicks nothing.
                        Assert.True(PageSaid.Done(await Act("check", look)));
                        Assert.Equal("[]", await Ask("""{"do":"clicks"}""", "/known"));
                    }
                    if (!presses)
                    {
                        if (name != "never") Assert.False(PageSaid.Done(await Act("check", look)), name);
                        await Refuses(look);
                        continue;
                    }
                    Assert.True(PageSaid.Done(await Act("press", look)), name);
                    Assert.Equal("""["Submit"]""", await Ask("""{"do":"clicks"}""", "/" + name));
                }
                ui.Run(() => { host.Dispose(); return 0; });
            }
        }
    }
}
