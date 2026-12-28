using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Network;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Tests.Plugins;

namespace WayPoint.Tests;

/// <summary>The script and the click in a real browser window, against the invented page: they can be proven nowhere else.</summary>
[Collection(WebView2Tests.Cases)]
public sealed class FakeFilingPageTests
{
    private static string Pages => Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim-page");

    private static readonly Uri Link = new("https://my.vatsim.net/pilots/flightplan?raw=" + Uri.EscapeDataString(
        "(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA1003\n-N0420F250 XAAAB DCT XAAAC\n-XEXB0035 XEXC\n-0)"));

    private static FilingText Text => VatsimForm.Text(Link)!;

    private sealed class Told : IFilingJobTold
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<FilingStep> Steps = new();
        public void Step(FilingStep step) => Steps.Enqueue(step);
        public Task<bool> MayPressAsync() => Task.FromResult(true);
        public bool SwitchedOn => true;
        public void NoWindow() => Steps.Enqueue(new(FilingAt.NoRuntime));
    }

    private sealed class Real : IAsyncDisposable
    {
        private readonly UiThread _ui = new();
        private readonly TempFolder _folder = new(browser: true);
        public FakeFilingPage Page { get; }
        public WebViewPageHost Host { get; }
        /// <summary>The plugin's own window, its site stood in for by the invented page.</summary>
        public FilingPlace? Site(Uri address) => new PluginPages(null, () => VatsimForm.Plugins, _ => Page.Start()).Filing(VatsimForm.On, address);

        public Real(string mode)
        {
            Page = new FakeFilingPage(Pages, mode, () => DateTimeOffset.UtcNow);
            Host = new WebViewPageHost(_folder.Path, _ui.Post, new RecordingUrlOpener(_ => { }), localOnly: true, _ => { }) { MayShow = () => true };
        }

        public async ValueTask DisposeAsync()
        {
            Host.Dispose();
            await Page.DisposeAsync();
            _ui.Dispose();
            _folder.Dispose();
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
        var window = new FilingWindow(real.Host, clock, job => real.Site(job.Address));
        window.File(new("f", "p", Link, Text, false, told) { On = VatsimForm.On });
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

    [RuntimeFact]
    public async Task A_sign_in_sent_twice_ends_signed_in_on_the_form_which_is_pressed_once()
    {
        await using var real = new Real("signed-in-twice");
        await Run(real, s => s.At == FilingAt.Pressed, real.Page.NextPress);
        // The second one's answer is an expired page. The window left it for its start, and sent the form no third time.
        Assert.Equal(2, real.Page.SignIns);
        Assert.Equal(["file"], real.Page.Presses);
    }

    /// <summary>The form had no usable button, the pilot sent it, and the site answered with an error. The form is opened again with its button.</summary>
    [RuntimeTheory]
    [InlineData("by-hand-419", false)]
    [InlineData("by-hand-500", true)]
    public async Task A_form_the_pilot_sent_is_not_filed_a_second_time_when_it_is_opened_again(string mode, bool button)
    {
        await using var real = new Real(mode);
        var (told, clock) = (new Told(), new ManualClock());
        var window = new FilingWindow(real.Host, clock, job => real.Site(job.Address));
        void File() => window.File(new("f", "p", Link, Text, false, told) { On = VatsimForm.On });
        async Task Looks(Func<bool> done)
        {
            var until = DateTime.UtcNow.AddSeconds(60);
            while (!done())
            {
                Assert.True(DateTime.UtcNow < until, "timed out: " + string.Join(", ", told.Steps.Select(s => s.At)));
                clock.Advance(TimeSpan.FromMilliseconds(100));
                await window.LookAsync();
            }
        }
        File();
        await real.Page.Served.WaitAsync(TimeSpan.FromSeconds(30));
        await Looks(() => told.Steps.Any(s => s.At == FilingAt.ButtonOff));
        real.Page.SendByHand();
        Assert.Equal("pilot", await real.Page.NextPress.WaitAsync(TimeSpan.FromSeconds(20)));
        await Looks(() =>
        {
            // Before the error stands, the button finds nothing to open again.
            if (button) File();
            return real.Page.FormAgain.IsCompleted;
        });
        var looks = 0;
        await Looks(() => ++looks > 100);
        Assert.Equal(["pilot"], real.Page.Presses);
        Assert.Equal([FilingAt.Working, FilingAt.ButtonOff], told.Steps.Select(s => s.At));
        window.Stop();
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
        var window = real.Host.Open(new("myVATSIM · wayPoint", real.Site(Link)!.Start, real.Site(Link)!.Rules, real.Site(Link)!.Script), _ => { });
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

    /// <summary>
    /// K19, risk 2: on every invented form the plugin's script says and clicks what the core's own did, for a look, a press with
    /// the values it found, one with another value and one for another document. No click leaves the page: it is counted and undone.
    /// </summary>
    [RuntimeFact]
    public async Task The_plugins_script_does_on_every_form_what_the_cores_did()
    {
        var clicked = new List<string>();
        foreach (var mode in new[] { "ok", "differs-route", "differs-level", "differs-offblock", "differs-speed", "missing", "no-button", "disabled", "twice", "changed", "error", "signed-out" })
        {
            await using var real = new Real(mode);
            var place = real.Site(Link)!;
            var both = $$"""
                function (command) {
                  let clicks = [];
                  const count = e => { clicks.push(e.target.value || e.target.tagName); e.preventDefault(); e.stopImmediatePropagation(); };
                  const ask = script => { clicks = []; const said = script(command); return { said: said, clicks: clicks }; };
                  document.addEventListener('click', count, true);
                  try { return { own: ask({{place.Script}}), core: ask({{FilingPageScript.Source}}) }; }
                  finally { document.removeEventListener('click', count, true); }
                }
                """;
            var window = real.Host.Open(new("Test", place.Start, place.Rules, both), _ => { });
            async Task<JsonNode> Ask(string command)
            {
                var until = DateTime.UtcNow.AddSeconds(30);
                while (true)
                {
                    if (await window.AskAsync(command, acts: false) is { Json: { } json } && JsonNode.Parse(json) is { } said && said["own"]!["said"]!["ready"]?.GetValue<bool>() != false)
                    {
                        Assert.True(JsonNode.DeepEquals(said["own"], said["core"]), $"{mode}: {json}");
                        return said["own"]!;
                    }
                    Assert.True(DateTime.UtcNow < until, $"{mode} answers");
                    await Task.Delay(50);
                }
            }
            var look = (await Ask(FilingPageScript.Look()))["said"]!;
            var origin = (double)look["origin"]!;
            var values = look["fields"]!.AsObject().Where(f => f.Value is not null).ToDictionary(f => f.Key, f => (string)f.Value!);
            if ((await Ask(FilingPageScript.Press(values, origin)))["clicks"]!.AsArray() is { Count: > 0 } clicks) clicked.Add($"{mode}: {string.Join(',', clicks.Select(c => (string?)c))}");
            Assert.Empty((await Ask(FilingPageScript.Press(values, origin + 1)))["clicks"]!.AsArray());
            Assert.Empty((await Ask(FilingPageScript.Press(new Dictionary<string, string>(values) { ["route"] = "XAAAZ" }, origin)))["clicks"]!.AsArray());
            window.Close();
        }
        // The core's checks before the press are not the script's: it presses a form that holds what it is told to.
        Assert.Contains("ok: file", clicked);
        Assert.All(clicked, c => Assert.EndsWith(": file", c));
        Assert.DoesNotContain(clicked, c => c.StartsWith("no-button") || c.StartsWith("twice") || c.StartsWith("disabled") || c.StartsWith("signed-out") || c.StartsWith("error"));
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
