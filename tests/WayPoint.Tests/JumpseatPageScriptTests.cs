using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The one script that jumpseats, on invented boxes in the real browser: what it presses, and all it must not.</summary>
public sealed class JumpseatPageScriptTests
{
    [Fact]
    public void It_has_one_click_a_list_of_what_is_never_clicked_and_reads_no_secret()
    {
        Assert.Single(Regex.Matches(JumpseatPageScript.Source, @"\.click\(\)"));
        Assert.Contains("/cancel|rebook|pirep|claim|book|create|delete/i", JumpseatPageScript.Source);
        foreach (var secret in new[] { "document.cookie", "localStorage", "sessionStorage", "password.value", "fetch(", "XMLHttpRequest" })
            Assert.DoesNotContain(secret, JumpseatPageScript.Source);
    }

    [Fact]
    public void The_code_goes_in_as_data()
    {
        using var act = JsonDocument.Parse(JumpseatPageScript.Act("press", "XEXA\");x(\"", JumpseatStepsTests.Chosen));
        Assert.Equal("XEXA\");x(\"", act.RootElement.GetProperty("icao").GetString());
        Assert.Equal(("airline.example", "/phoenix/flight-center/routes"), (act.RootElement.GetProperty("host").GetString(), act.RootElement.GetProperty("path").GetString()));
    }

    [Fact]
    public void A_wrong_shape_is_nothing()
    {
        var json = JsonSerializer.Serialize(JumpseatStepsTests.Box, JsonSerializerOptions.Web);
        Assert.NotNull(JumpseatPageScript.Parse(json));
        foreach (var bad in new[] { "null", "[]", "{}", json.Replace("\"known\":true", "\"known\":1"), json.Replace("\"robot\":false,", "") })
            Assert.Null(JumpseatPageScript.Parse(bad));
    }

    private const string Files = "fixtures/vamsys-page/jumpseat.html";
    private const string Location = "Current Location: XEXB - Example Coast Airport";

    /// <summary>The box open and XEXA chosen, with one change to it.</summary>
    private static string Box(string find = "", string put = "")
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, Files)).Replace("aria-modal=\"true\" hidden", "aria-modal=\"true\"")
            .Replace("{here}", "XEXB").Replace("{more}", "").Replace("Select an option", "XEXA / XEA - Example Field");
        Assert.True(find == "" || html.Contains(find), find);
        if (find != "") html = html.Replace(find, put);
        return $"<!doctype html><button>Jumpseat</button><button>Jumpseat to XEXA</button><button>Cancel Booking</button>{html}<script>window.clicks = []; document.addEventListener('click', function (e) {{ clicks.push(e.target.textContent); }}, true);</script>";
    }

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
        ["there-already"] = (Box("Current Location: XEXB", "Current Location: XEXA"), false),
        ["longer-code"] = (Box("<span>XEXA / XEA", "<span>XEXAB / XEA"), false),
        ["another-choice"] = (Box("<span>XEXA / XEA - Example Field", "<span>XEXD / XEXA - Example Coast Airport"), false),
        ["list-open"] = (Box("id=\"place\" role=\"combobox\" aria-expanded=\"false\"", "id=\"place\" role=\"combobox\" aria-expanded=\"true\""), false),
        ["two-boxes"] = (Box() + Box(), false),
        ["booking-open"] = (Box() + "<a href=\"/phoenix/flight-center/booking\">View Booking</a>", false),
        ["never"] = (Box(">Submit<", " value=\"Cancel Booking\">Submit<"), false),
    };

    [RuntimeFact]
    public async Task Submit_is_pressed_in_the_known_box_alone_and_nothing_else_ever()
    {
        using var ui = new UiThread();
        var folder = new TempFolder();
        await using var pages = await LocalPages.Start(path => Boxes.GetValueOrDefault(path).Html ?? "<p>none</p>");
        using (var host = new WebViewPageHost(folder.Path, ui.Post, new RecordingUrlOpener(), localOnly: true))
        {
            // The script itself, and the clicks the page saw.
            var script = $"function (c) {{ return c.do === 'clicks' ? window.clicks : ({JumpseatPageScript.Source})(c); }}";
            var window = host.Open(new("Test", new Uri(pages.Origin, "/start"), new PageRules([pages.Origin]), script), _ => { });
            async Task<string> Ask(string command, string path)
            {
                for (var i = 0; i < 600; i++, await Task.Delay(50))
                    if (await window.AskAsync(command, acts: false) is { Json: { } json } answer && answer.Address.AbsolutePath == path) return json;
                throw new TimeoutException(path);
            }
            foreach (var (name, (_, presses)) in Boxes)
            {
                window.Go(new Uri(pages.Origin, "/" + name));
                var look = JumpseatPageScript.Parse(await Ask(JumpseatPageScript.Look("XEXA"), "/" + name))!;
                Assert.Equal((name, true, name == "two-boxes" ? 2 : 1), (name, look.Ready, look.Buttons));
                async Task<string> Act(string what, JumpseatLook seen, string icao = "XEXA") => await Ask(JumpseatPageScript.Act(what, icao, seen), "/" + name);
                async Task Refuses(JumpseatLook seen, string icao = "XEXA")
                {
                    Assert.True(JumpseatPageScript.NotClicked(await Act("press", seen, icao)), name);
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
                    Assert.True(BookingPageScript.Done(await Act("check", look)));
                    Assert.Equal("[]", await Ask("""{"do":"clicks"}""", "/known"));
                }
                if (!presses)
                {
                    if (name != "never") Assert.False(BookingPageScript.Done(await Act("check", look)), name);
                    await Refuses(look);
                    continue;
                }
                Assert.True(BookingPageScript.Done(await Act("press", look)), name);
                Assert.Equal("""["Submit"]""", await Ask("""{"do":"clicks"}""", "/" + name));
            }
            ui.Run(() => { host.Dispose(); return 0; });
        }
        for (var i = 0; i < 40; i++)
        {
            try { folder.Dispose(); break; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(250); }
        }
    }
}
