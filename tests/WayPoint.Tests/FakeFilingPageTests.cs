using WayPoint.App;
using WayPoint.Core.Network;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The script and the click in a real browser window, against the invented page: they can be proven nowhere else.</summary>
[Collection(WebView2Tests.Cases)]
public sealed class FakeFilingPageTests
{
    private static string Pages => Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim-page");

    private static readonly Uri Link = new("https://my.vatsim.net/pilots/flightplan?raw=" + Uri.EscapeDataString(
        "(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA1003\n-N0420F250 XAAAB DCT XAAAC\n-XEXB0035 XEXC\n-0)"));

    private static FilingText Text => FilingText.Parse(Link)!;

    private sealed class Told : IFilingJobTold
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<FilingStep> Steps = new();
        public void Step(FilingStep step) => Steps.Enqueue(step);
        public Task<bool> MayPressAsync() => Task.FromResult(true);
        public void NoWindow() => Steps.Enqueue(new(FilingAt.NoRuntime));
    }

    private sealed class Real : IAsyncDisposable
    {
        private readonly UiThread _ui = new();
        private readonly TempFolder _folder = new();
        public FakeFilingPage Page { get; }
        public WebViewPageHost Host { get; }
        public PlanSite Site { get; }

        public Real(string mode)
        {
            Page = new FakeFilingPage(Pages, mode, () => DateTimeOffset.UtcNow);
            Host = new WebViewPageHost(_folder.Path, _ui.Post, new RecordingUrlOpener(_ => { }), localOnly: true, _ => { }) { MayShow = () => true };
            var origin = Page.Start();
            Site = new(new PageRules([origin]), address => new Uri(origin, address.PathAndQuery));
        }

        public async ValueTask DisposeAsync()
        {
            Host.Dispose();
            await Page.DisposeAsync();
            _ui.Dispose();
            // The browser may hold its profile for a moment.
            for (var i = 0; i < 40; i++)
            {
                try { _folder.Dispose(); return; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(250); }
            }
        }
    }

    /// <summary>
    /// The window looks only when the clock moves. Loading the page is real time, so the clock moves in small steps, one awaited
    /// look at a time: its limits (settled, trouble) pass by counting looks, not by waiting.
    /// </summary>
    private static async Task<FilingStep> Run(Real real, Func<FilingStep, bool> done, Task? before = null)
    {
        var told = new Told();
        var clock = new ManualClock();
        var window = new FilingWindow(real.Host, clock, () => real.Site);
        window.File(new("f", "p", Link, Text, false, told));
        // Until the page has begun to load, the clock stays where it is: the load limit is not for a slow start.
        await real.Page.Served.WaitAsync(TimeSpan.FromSeconds(30));
        var until = DateTime.UtcNow.AddSeconds(60);
        while (!told.Steps.Any(done))
        {
            Assert.True(DateTime.UtcNow < until, "timed out: " + string.Join(", ", told.Steps.Select(s => s.At)));
            clock.Advance(TimeSpan.FromMilliseconds(10));
            await window.LookAsync();
        }
        // The click is a form post: the window stays until the page has it.
        if (before is not null) await before.WaitAsync(TimeSpan.FromSeconds(20));
        window.Stop();
        return told.Steps.First(done);
    }

    [RuntimeFact]
    public async Task The_form_is_read_back_and_file_plan_is_pressed_once_and_nothing_else()
    {
        await using var real = new Real("ok");
        await Run(real, s => s.At == FilingAt.Pressed, real.Page.NextPress);
        Assert.Equal("file", await real.Page.NextPress);
        Assert.Equal(["file"], real.Page.Presses);
    }

    [RuntimeTheory]
    [InlineData("differs-route", FilingAt.Differs)]
    [InlineData("differs-level", FilingAt.Differs)]
    [InlineData("differs-offblock", FilingAt.Differs)]
    [InlineData("missing", FilingAt.Missing)]
    [InlineData("no-button", FilingAt.NoButton)]
    [InlineData("disabled", FilingAt.ButtonOff)]
    [InlineData("twice", FilingAt.NoButton)]
    [InlineData("changed", FilingAt.PageChanged)]
    [InlineData("error", FilingAt.PageError)]
    [InlineData("signed-out", FilingAt.SignedOut)]
    public async Task Each_case_stops_and_nothing_is_pressed(string mode, FilingAt at)
    {
        await using var real = new Real(mode);
        Assert.Equal(at, (await Run(real, s => !s.Works)).At);
        Assert.Empty(real.Page.Presses);
    }

    [RuntimeFact]
    public async Task A_value_changed_between_look_and_press_gives_no_click()
    {
        await using var real = new Real("ok");
        var window = real.Host.Open(new("myVATSIM · wayPoint", real.Site.At(Link), real.Site.Rules, FilingPageScript.Source), _ => { });
        FilingLook? look = null;
        PageAnswer? answer = null;
        var until = DateTime.UtcNow.AddSeconds(30);
        while (look is not { Ready: true } && DateTime.UtcNow < until)
        {
            answer = await window.AskAsync(FilingPageScript.Look(), acts: false);
            look = answer?.Json is { } json ? FilingPageScript.Parse(json) : null;
            await Task.Delay(100);
        }
        var values = look!.Fields.ToDictionary(f => f.Key, f => f.Value!);
        var changed = new Dictionary<string, string>(values) { ["route"] = "XAAAF" };
        var pressed = await window.AskAsync(FilingPageScript.Press(changed, look.Origin), acts: true, answer!.Document);
        Assert.False(FilingPageScript.Pressed(pressed!.Json!));
        Assert.Empty(real.Page.Presses);
        pressed = await window.AskAsync(FilingPageScript.Press(values, look.Origin), acts: true, answer.Document);
        Assert.True(FilingPageScript.Pressed(pressed!.Json!));
        Assert.Equal("file", await real.Page.NextPress.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal(["file"], real.Page.Presses);
        window.Close();
    }

    /// <summary>The tests without the real browser: they run beside all others.</summary>
    public sealed class WithoutBrowser
    {
        [Fact]
        public async Task It_listens_on_127_0_0_1_and_fills_the_form_from_the_link()
        {
            await using var page = new FakeFilingPage(Pages, "ok", () => DateTimeOffset.UnixEpoch);
            Assert.Null(page.Origin);
            var origin = page.Start();
            Assert.Equal(("127.0.0.1", "http"), (origin.Host, origin.Scheme));
            using var http = new HttpClient { BaseAddress = origin };
            var html = await http.GetStringAsync(Link.PathAndQuery);
            Assert.Contains("value=\"XAAAB DCT XAAAC\"", html);
            Assert.Contains(">File Plan (FPL)</button>", html);
            Assert.Empty(page.Presses);
        }

        [Fact]
        public void The_option_goes_with_the_fake_source_only_and_takes_known_cases()
        {
            Assert.Equal("differs-offblock", AppOptions.Parse(["--sim", "fake", "--fixture", "x", "--file-page", "differs-offblock"]).FilePage);
            Assert.Throws<OptionsException>(() => AppOptions.Parse(["--file-page", "ok"]));
            Assert.Throws<OptionsException>(() => AppOptions.Parse(["--sim", "fake", "--fixture", "x", "--file-page", "nope"]));
        }
    }
}
