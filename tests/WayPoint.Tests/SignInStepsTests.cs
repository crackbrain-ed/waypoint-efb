using System.Collections.Immutable;
using WayPoint.App;
using WayPoint.Core.Setup;
using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

/// <summary>The steps of a sign-in that are not the password form, challenges, pop-ups and the way back to wayPoint.</summary>
public sealed class SignInStepsTests
{
    private static readonly Uri Flightplan = new("https://my.vatsim.net/pilots/flightplan?raw=x");

    [Theory]
    [InlineData("https://vamsys.io/two-factor-challenge", true)]
    [InlineData("https://vamsys.io/forgot-password", true)]
    [InlineData("https://vamsys.io/reset-password/abc", true)]
    [InlineData("https://auth.vatsim.net/anything", true)]
    [InlineData("https://vamsys.io/phoenix/flight-center/routes", false)]
    [InlineData("https://my.vatsim.net/pilots/flightplan", false)]
    public void Sign_in_steps_are_known_by_address(string address, bool step) =>
        Assert.Equal(step, SignInPages.Is(new Uri(address), hosts: VatsimForm.SignInHosts));

    [Fact]
    public void A_filing_window_waits_on_a_two_factor_page_and_never_reopens_from_it()
    {
        var text = new FilingText("XAMPLE1", "XTWN", "XEXA", "1003", "F250", "XAAAB DCT XAAAC", "XEXB", "XEXC");
        var steps = new FilingSteps(Flightplan, text);
        var t = DateTimeOffset.Parse("2026-01-10T10:00:00Z");
        FilingLook Page(bool signIn) => new(true, signIn, false, 1, 0, 0, 0, ImmutableDictionary<string, string?>.Empty);
        steps.Look(Page(signIn: true), Flightplan, 1, t);
        Assert.Equal(FilingAt.SignedOut, steps.Step.At);
        var code = new Uri("https://my.vatsim.net/two-factor-challenge");
        for (var s = 1; s <= 120; s++)
            Assert.IsType<FilingNext.Nothing>(steps.Look(Page(signIn: false), code, 2, t.AddSeconds(s)));
    }

    [Fact]
    public void A_challenge_page_is_sign_in_needed_never_cant_tell()
    {
        var look = new FilingLook(true, false, true, 1, 0, 0, 0, ImmutableDictionary<string, string?>.Empty);
        Assert.Equal(SessionState.SignedOut, FilingSteps.Session(look, Flightplan, Flightplan));
        Assert.Equal(SessionState.SignedOut, PlanPageScript.Session(new PageLook(true, false, 0, 1, new Dictionary<string, string?>(), Robot: true),
            SimBriefAddress.Planning, SimBriefAddress.Planning));
    }

    [Fact]
    public void Pop_ups_go_to_the_window_the_browser_or_the_notice()
    {
        var rules = new PageRules([new Uri("https://vamsys.io")]);
        Assert.Equal(EmbeddedSignIn.PopupMove.SameWindow, EmbeddedSignIn.Popup(rules, new Uri("https://vamsys.io/two-factor-challenge"), clicked: false));
        Assert.Equal(EmbeddedSignIn.PopupMove.Browser, EmbeddedSignIn.Popup(rules, new Uri("https://help.example/register"), clicked: true));
        Assert.Equal(EmbeddedSignIn.PopupMove.Nothing, EmbeddedSignIn.Popup(rules, new Uri("https://help.example/register"), clicked: false));
        Assert.Equal(EmbeddedSignIn.PopupMove.Notice, EmbeddedSignIn.Popup(rules, new Uri("https://accounts.google.com/o/oauth2/auth"), clicked: true));
        Assert.Equal("Microsoft", EmbeddedSignIn.Refuses(new Uri("https://login.microsoftonline.com/common/oauth2/authorize")));
    }

    [Fact]
    public void A_refused_move_on_the_screen_is_explained_and_a_hidden_one_is_not()
    {
        var away = new Uri("https://identity.example/oauth/authorize");
        Assert.True(EmbeddedSignIn.Explains(away, shown: true));
        Assert.False(EmbeddedSignIn.Explains(away, shown: false));
        Assert.False(EmbeddedSignIn.Explains(new Uri("http://identity.example/"), shown: true));
        var page = EmbeddedSignIn.ElsewherePage("SimBrief (Navigraph)", away);
        Assert.Contains("This sign-in method can&#39;t run inside wayPoint.", page);
        Assert.Contains("Use your SimBrief (Navigraph) email and password, or open identity.example in your browser.", page);
        Assert.Contains("Back to sign-in", page);
        Assert.Contains("href=\"https://identity.example/oauth/authorize\"", page);
    }
}

/// <summary>A sign-in step on the page itself, read by the same script the windows run.</summary>
[Collection(WebView2Tests.Cases)]
public sealed class SignInSignsTests : IDisposable
{
    private const string Eval = "function (command) { return eval(command.js); }";
    private readonly TempFolder _folder = new(browser: true);
    private readonly UiThread _ui = new();

    public void Dispose()
    {
        _ui.Dispose();
        _folder.Dispose();
    }

    private static readonly Dictionary<string, string> Pages = new()
    {
        ["password"] = "<title>x</title><form><input name=email type=email><input name=password type=password></form>",
        ["one-time-code"] = "<title>x</title><form><input name=c autocomplete=one-time-code></form>",
        ["numeric-code"] = "<title>x</title><form><input name=code inputmode=numeric></form>",
        ["email-first"] = "<title>x</title><form><input name=email type=email><button>Next</button></form>",
        ["challenge"] = "<title>Just a moment...</title><p>Checking your browser</p>",
        ["form"] = "<title>x</title><form><input name=callsign><input name=route><input name=level><button>File</button></form>",
    };

    [RuntimeTheory]
    [InlineData("password", true, false)]
    [InlineData("one-time-code", true, false)]
    [InlineData("numeric-code", true, false)]
    [InlineData("email-first", true, false)]
    [InlineData("challenge", false, true)]
    [InlineData("form", false, false)]
    public async Task Each_sign_in_step_and_challenge_is_seen(string page, bool signIn, bool robot)
    {
        await using var pages = await LocalPages.Start(path => "<!doctype html>" + Pages[path]);
        using var host = new WebViewPageHost(_folder.Path, _ui.Post, new RecordingUrlOpener(), localOnly: true);
        var window = host.Open(new("Test", new Uri(pages.Origin, page), new PageRules([pages.Origin]), Eval), _ => { });
        var js = PageSigns.Robot + PageSigns.SignIn + "({ signIn: signIn(), robot: robot() })";
        var until = DateTime.UtcNow.AddSeconds(30);
        PageAnswer? answer;
        while ((answer = await window.AskAsync(JsonSerializer.Serialize(new { js }), false))?.Json is null
            || answer.Address.AbsolutePath != "/" + page)
        {
            Assert.True(DateTime.UtcNow < until, "the page answers");
            await Task.Delay(100);
        }
        using var read = JsonDocument.Parse(answer.Json);
        Assert.Equal((signIn, robot), (read.RootElement.GetProperty("signIn").GetBoolean(), read.RootElement.GetProperty("robot").GetBoolean()));
        window.Close();
    }
}
