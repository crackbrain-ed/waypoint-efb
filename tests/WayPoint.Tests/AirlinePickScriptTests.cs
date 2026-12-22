using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The choice page's airlines and the one press on a card, on invented pages in the real browser.</summary>
[Collection(WebView2Tests.Jumpseat)]
public sealed class AirlinePickScriptTests
{

    private static readonly string Header = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures/vamsys-page/header.html")).Replace("{pilot}", "EXA0000");

    private static string Card(string id, string name, string prefix, string pilot, string? pick = null, string? attributes = null) =>
        $"""
        <div class="card" {attributes ?? $"data-airline-id=\"{id}\" data-airline-name=\"{name}\" data-airline-prefix=\"{prefix}\" data-pilot-username=\"{pilot}\""}>
          <p>Invented motto</p>
          <div class="row">{pick ?? $"<button type=\"button\" wire:click=\"login({id}, 'phoenix')\">{pilot}</button>"}<button type="button" data-star-action="toggle" data-pilot-id="{id}1">Star</button></div>
          <div wire:click="login({id}, 'phoenix')">Last report</div>
        </div>
        """;

    private static readonly string Example = Card("901", "Example Air", "XEXA", "EXA0000"), Sample = Card("902", "Sample Air", "XEXB", "EXB0001");

    /// <summary>The star comes before the login button in this card.</summary>
    private static readonly string StarFirst = Card("902", "Sample Air", "XEXB", "EXB0001",
        pick: "<button type=\"button\" data-star-action=\"toggle\" data-pilot-id=\"9020\">Star</button><button type=\"button\" wire:click=\"login(902, 'phoenix')\">EXB0001</button>");

    private const string Partners = """
        <h2>Virtual Airline Partnerships</h2>
        <div><h5>Invented Partner One</h5><a href="/register/xpa">Register</a></div>
        <div><h5>Invented Partner Two</h5><a href="/register/xpb">Register</a></div>
        <div><h5>Invented Partner Three</h5><a href="/register/xpc">Register</a></div>
        """;

    private static string Page(params string[] cards) =>
        $"<!doctype html><title>Invented airline choice</title>{Header}<input id=\"clientSearchInput\" type=\"search\"><h2>Your Starred Virtual Airlines</h2>{string.Join("", cards)}{Partners}"
        + "<script>window.clicks = []; document.addEventListener('click', function (e) { clicks.push(e.target.textContent); }, true);</script>";

    /// <summary>Each page, and the airlines it lists or why it lists none.</summary>
    private static readonly (string Html, string[]? Ids, string? Why)[] Pages =
    [
        (Page(Example, Sample), ["901", "902"], null),
        (Page(), null, "noCards"),
        (Page(Example, Card("902", "", "", "", attributes: "data-airline-id=\"902\" data-airline-prefix=\"XEXB\" data-pilot-username=\"EXB0001\"")), null, "badCard"),
        (Page(Example, Card("902", "Sample Air", "XEXB", "Invented Personname")), null, "badCard"),
        // The same username on two cards.
        (Page(Example, Card("902", "Sample Air", "XEXB", "EXA0000")), null, "badCard"),
        // The star toggle is the only one that names the card: no pick wayPoint knows.
        (Page(Example, Card("902", "Sample Air", "XEXB", "EXB0001", pick: "<button type=\"button\" data-star-action=\"toggle\" wire:click=\"login(902, 'phoenix')\">Star</button>")), null, "noPick"),
        (Page(Example, Card("902", "Sample Air", "XEXB", "EXB0001", pick: "<button type=\"button\" wire:click=\"login(901, 'phoenix')\">EXB0001</button>")), null, "noPick"),
        (Page(Example, Card("902", "Sample Air", "XEXB", "EXB0001", pick: "<a href=\"/register/xpb\"><button type=\"button\" wire:click=\"login(902, 'phoenix')\">EXB0001</button></a>")), null, "noPick"),
        (Page(Example, Card("902", "Sample Air", "XEXB", "EXB0001", pick: "<button type=\"button\" wire:click=\"login(902, 'phoenix')\">EXB0001</button><button type=\"button\" wire:click=\"login(902, 'phoenix')\">EXB0001</button>")), null, "noPick"),
    ];

    private sealed class Browser : IAsyncDisposable
    {
        private readonly UiThread _ui = new();
        private readonly TempFolder _folder = new();
        private LocalPages _pages = null!;
        private WebViewPageHost _host = null!;
        private IPageWindow _window = null!;
        private int _visit;
        public string Html = "<p>none</p>";

        public static async Task<Browser> Start()
        {
            var browser = new Browser();
            browser._pages = await LocalPages.Start(_ => browser.Html);
            browser._host = new WebViewPageHost(browser._folder.Path, browser._ui.Post, new RecordingUrlOpener(), localOnly: true);
            var script = $"function (c) {{ return c.do === 'clicks' ? window.clicks : ({BookingPageScript.Source})(c); }}";
            browser._window = browser._host.Open(new("Test", new Uri(browser._pages.Origin, "/start"), new PageRules([browser._pages.Origin]), script), _ => { });
            return browser;
        }

        /// <summary>The page at /select, newly loaded.</summary>
        public void Show(string html)
        {
            Html = html;
            _window.Go(new Uri(_pages.Origin, $"/select?v={++_visit}"));
        }

        public async Task<string> Ask(string command)
        {
            for (var i = 0; i < 600; i++, await Task.Delay(50))
                if (await _window.AskAsync(command, acts: false) is { Json: { } json } answer && answer.Address.Query == $"?v={_visit}")
                {
                    // The pilot's own name, and what only looks like a username, never leave the page.
                    foreach (var never in new[] { "Personname", "XMPA1234", "XMPB5678", "XMPC9012" }) Assert.DoesNotContain(never, json);
                    return json;
                }
            throw new TimeoutException(command);
        }

        public async Task<ListLook> Look() => BookingPageScript.ParseList(await Ask(BookingPageScript.LookList))!;
        public Task<string> Clicks() => Ask("""{"do":"clicks"}""");

        public async ValueTask DisposeAsync()
        {
            _ui.Run(() => { _host.Dispose(); return 0; });
            await _pages.DisposeAsync();
            _ui.Dispose();
            for (var i = 0; i < 40; i++)
            {
                try { _folder.Dispose(); break; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(250); }
            }
        }
    }

    [RuntimeFact]
    public async Task The_pick_presses_only_the_login_button_of_the_card_with_that_id()
    {
        await using var browser = await Browser.Start();
        browser.Show(Page(Example, StarFirst));
        var look = await browser.Look();
        var cards = look.Airlines!;
        Assert.Equal(["901", "902"], cards.Select(c => c.Id));
        Assert.Equal(("Sample Air", "XEXB", "EXB0001"), (cards[1].Name, cards[1].Prefix, cards[1].Pilot));
        // Another document or path, a name or code that changed, an id the page does not have: nothing is pressed.
        foreach (var refused in new[]
        {
            BookingPageScript.Pick(cards[1], look.Origin + 1, look.Path),
            BookingPageScript.Pick(cards[1], look.Origin, "/other"),
            BookingPageScript.Pick(cards[1] with { Name = "Sample Air Two" }, look.Origin, look.Path),
            BookingPageScript.Pick(cards[1] with { Prefix = "XEXC" }, look.Origin, look.Path),
            BookingPageScript.Pick(cards[1] with { Id = "903" }, look.Origin, look.Path),
        })
        {
            Assert.False(BookingPageScript.Done(await browser.Ask(refused)), refused);
            Assert.Equal("[]", await browser.Clicks());
        }
        Assert.True(BookingPageScript.Done(await browser.Ask(BookingPageScript.Pick(cards[1], look.Origin, look.Path))));
        Assert.Equal("""["EXB0001"]""", await browser.Clicks());
    }

    [RuntimeFact]
    public async Task A_name_with_a_zero_width_space_or_a_soft_hyphen_can_be_switched()
    {
        await using var browser = await Browser.Start();
        // As vAMSYS may write them: a soft hyphen, a zero-width space and a line break in the attributes.
        browser.Show(Page(Example, Card("902", "Sam&shy;ple&#8203; Air", "XE&#8203;XB&#10;", "EXB0001")));
        var look = await browser.Look();
        var card = look.Airlines![1];
        Assert.Equal(("Sample Air", "XEXB"), (card.Name, card.Prefix));
        Assert.True(BookingPageScript.Done(await browser.Ask(BookingPageScript.Pick(card, look.Origin, look.Path))));
        Assert.Equal("""["EXB0001"]""", await browser.Clicks());
    }

    [RuntimeFact]
    public async Task The_changed_page_is_known_by_a_title_or_heading_that_holds_its_words_or_by_its_sentence_and_never_with_a_sign_in()
    {
        await using var browser = await Browser.Start();
        foreach (var (html, changed) in new[]
        {
            ("<!doctype html><title>Virtual Airline Changed | vAMSYS</title><p>Invented page</p>", true),
            ("<!doctype html><title>Invented</title><div role=\"heading\" aria-level=\"1\">You have changed Virtual Airlines</div>", true),
            ("<!doctype html><title>Invented</title><h5>virtual AIRLINE changed</h5>", true),
            ("<!doctype html><title>Invented</title><p>As a result of changing your virtual airline, you were redirected here for security purposes.</p>", true),
            ("<!doctype html><title>Virtual Airline Changed | vAMSYS</title><h1>You have changed Virtual Airlines</h1><form><input type=\"email\"><input type=\"password\"></form>", false),
            ("<!doctype html><title>Invented dashboard</title><h1>Your virtual airlines</h1>", false),
        })
        {
            browser.Show(html);
            var look = await browser.Look();
            Assert.True(changed == look.Changed, html);
        }
    }

    [RuntimeFact]
    public async Task Star_buttons_and_register_links_are_never_counted_or_pressed()
    {
        await using var browser = await Browser.Start();
        foreach (var (html, ids, why) in Pages)
        {
            browser.Show(html);
            var look = await browser.Look();
            Assert.Equal((ids is null ? null : string.Join(",", ids), why), (look.Airlines is null ? null : string.Join(",", look.Airlines.Select(c => c.Id)), look.AirlinesWhy));
            // A page without a list: no pick is pressed on it, whatever is asked.
            if (ids is null)
                Assert.False(BookingPageScript.Done(await browser.Ask(BookingPageScript.Pick(new("902", "Sample Air", "XEXB", "EXB0001"), look.Origin, look.Path))));
            Assert.Equal("[]", await browser.Clicks());
        }
        // The page that says the airline was changed elsewhere: known, not a sign-in, and its button left alone.
        browser.Show(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures/vamsys-page/airline-changed.html"))
            .Replace("{script}", "<script>window.clicks = []; document.addEventListener('click', function (e) { clicks.push(e.target.textContent); }, true);</script>"));
        var changed = await browser.Look();
        Assert.Equal((true, false, "noCards"), (changed.Changed, changed.SignIn, changed.AirlinesWhy));
        Assert.Equal("[]", await browser.Clicks());
    }

    /// <summary>The tests without the real browser: they run beside all others.</summary>
    public sealed class WithoutBrowser
    {
        [Fact]
        public void The_pick_command_is_plain_json_whatever_the_id_holds()
        {
            var odd = new AirlineCard("901\");x(\"", "Example </script> Air", "XEXA'", "EXA0000");
            using var act = JsonDocument.Parse(BookingPageScript.Pick(odd, 3, "/select"));
            var r = act.RootElement;
            Assert.Equal(("pick", "901\");x(\"", "Example </script> Air", "XEXA'", 3d, "/select"),
                (r.GetProperty("do").GetString(), r.GetProperty("id").GetString(), r.GetProperty("name").GetString(), r.GetProperty("prefix").GetString(),
                    r.GetProperty("origin").GetDouble(), r.GetProperty("path").GetString()));
            Assert.DoesNotContain("EXA0000", BookingPageScript.Pick(odd, 3, "/select"));
            Assert.False(AirlineCard.IsId(odd.Id));
        }
    }
}
