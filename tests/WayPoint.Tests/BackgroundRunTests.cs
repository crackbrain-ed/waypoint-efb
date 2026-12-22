using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>
/// The program, the real window and the invented pages: vAMSYS's window is on the screen from Dispatch to the booking, and
/// not before. Only the real host shows forms, so only it can tell.
/// </summary>
[Collection(WebView2Tests.Shown)]
public sealed class BackgroundRunTests : IDisposable
{
    public enum Site { SimBrief, Vamsys }

    /// <summary>The real host, with the pilot's hand on the newest window's page.</summary>
    private sealed class Pilot(WebViewPageHost inner) : IPageWindowHost
    {
        private readonly List<IPageWindow> _windows = [];
        public WebViewPageHost Real => inner;
        public WebViewPageHost.Window Window { get { lock (_windows) return (WebViewPageHost.Window)_windows[^1]; } }
        public int Opened { get { lock (_windows) return _windows.Count; } }
        public Func<bool> MayShow { get => inner.MayShow; set => inner.MayShow = value; }

        public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
        {
            var window = inner.Open(request with
            {
                Script = """
                    function (command) {
                      if (command.do === 'meddle') {
                        var button = document.querySelector('form button');
                        if (!button) return { done: false };
                        button.click();
                        return { done: true };
                      }
                      return (
                    """ + request.Script + """
                      )(command);
                    }
                    """,
            }, ended);
            lock (_windows) _windows.Add(window);
            return window;
        }

        /// <summary>Signs in, passes the check or picks the airline, once the page has its button.</summary>
        public async Task Does()
        {
            var until = DateTime.UtcNow.AddSeconds(60);
            while (true)
            {
                var answer = await Window.AskAsync("""{"do":"meddle"}""", acts: true);
                if (answer?.Json is { } json && json.Contains("true")) return;
                Assert.True(DateTime.UtcNow < until, "no button on the page");
                await Task.Delay(100);
            }
        }

        public void Dispose() => inner.Dispose();
    }

    private readonly UiThread _ui = new();
    private readonly TempFolder _folder = new();

    public void Dispose()
    {
        _ui.Dispose();
        // The browser holds its profile folder for a moment after its window is closed.
        for (var i = 0; i < 40; i++)
        {
            try { _folder.Dispose(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(250); }
        }
    }

    private sealed record Run(Host Host, Pilot Pilot) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Host.DisposeAsync();
            Pilot.Dispose();
        }
    }

    private async Task<Run> Ready(Site site, string mode = "ok")
    {
        var pilot = new Pilot(new WebViewPageHost(_folder.Path, _ui.Post, new RecordingUrlOpener(), localOnly: true));
        var host = await Host.Start(site == Site.SimBrief ? new QuietSource() : new PumpedSource(), folder: _folder, pages: pilot, quick: true,
            planPage: site == Site.SimBrief ? mode : "ok", bookPage: site == Site.Vamsys ? mode : "ok", booksForMe: true);
        await host.SetUp();
        if (site == Site.Vamsys)
        {
            await host.Setup("airline", new { value = "airline.example" });
            await host.Setup("airline/window", new { on = true });
        }
        else await host.Setup("simbrief/window", new { on = true });
        return new(host, pilot);
    }

    private static async Task<string> Start(Run run, Site site)
    {
        var state = await run.Host.Ok("/api/flights", site == Site.SimBrief ? Calls.Offline : new
        {
            scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
        });
        return state.GetProperty("flight").GetProperty("id").GetString()!;
    }

    private static JsonElement Ask(JsonElement state) =>
        state.GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan");

    private static string? Of(JsonElement ask, string name) => ask.TryGetProperty(name, out var v) ? v.GetString() : null;

    private static string? Session(JsonElement state, Site site) =>
        state.TryGetProperty("sessions", out var s) && s.TryGetProperty(site == Site.SimBrief ? "simbrief" : "vamsys", out var v)
            ? v.GetString() : null;

    private static async Task Until(Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(60);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, "timed out");
            await Task.Delay(50);
        }
    }

    private bool Visible(Run run) => _ui.Run(() => run.Pilot.Window.Visible);

    /// <summary>The plan is read, after exactly one press.</summary>
    private static async Task Result(Run run, Site site)
    {
        var state = await run.Host.Until(s => s.GetProperty("flight").GetProperty("plan").ValueKind != JsonValueKind.Null, 90);
        Assert.Equal("seen", state.GetProperty("flight").Ask("makePlan"));
        if (site == Site.SimBrief) Assert.Equal(1, run.Host.FakePage.Generated);
        else
        {
            Assert.Equal(1, run.Host.FakeBooking.Created);
            Assert.Single(run.Host.FakeBooking.Presses, p => p == "Create Booking");
        }
    }

    [RuntimeTheory]
    [InlineData(Site.Vamsys)]
    public async Task Signed_in_the_window_is_never_seen_and_goes_with_the_booking(Site site)
    {
        await using var run = await Ready(site);
        // Nothing of vAMSYS before the press.
        Assert.Equal(0, run.Pilot.Opened);
        await Start(run, site);
        var seen = false;
        var result = Result(run, site);
        while (!result.IsCompleted)
        {
            seen |= run.Pilot.Opened > 0 && Visible(run);
            await Task.Delay(50);
        }
        await result;
        Assert.Equal((1, false), (run.Pilot.Opened, seen));
    }

    [RuntimeTheory]
    [InlineData(Site.Vamsys)]
    public async Task Signed_out_before_Start_the_pilot_signs_in_from_the_state(Site site)
    {
        await using var run = await Ready(site, "signed-out");
        Assert.Equal(0, run.Pilot.Opened);
        await run.Host.Ok($"/api/sessions/{(site == Site.SimBrief ? "simbrief" : "vamsys")}/sign-in");
        await Until(() => Visible(run));
        var window = run.Pilot.Window;
        await run.Pilot.Does();
        await run.Host.Until(s => Session(s, site) == "signedIn", 60);
        await Until(() => !_ui.Run(() => window.Visible));
        await Start(run, site);
        await Result(run, site);
    }

    [RuntimeTheory]
    [InlineData(Site.Vamsys, "signed-out", "not signed in to vAMSYS", "Sign in to vAMSYS")]
    [InlineData(Site.Vamsys, "signed-out-later", "not signed in to vAMSYS", "Sign in to vAMSYS")]
    [InlineData(Site.Vamsys, "robot", "asks for a security check", "Do the security check")]
    [InlineData(Site.Vamsys, "choose-airline", "asks which airline", "Choose the airline")]
    public async Task A_stop_is_said_the_pilot_does_it_in_the_window_and_wayPoint_goes_on(Site site, string mode, string words, string button)
    {
        await using var run = await Ready(site, mode);
        var id = await Start(run, site);
        var state = await run.Host.Until(s => Of(Ask(s), "line")!.Contains(words), 90);
        Assert.Equal(("stopped", button), (Of(Ask(state), "window"), Of(Ask(state), "open")));
        Assert.False(Visible(run));
        // The button shows the same window.
        await run.Host.Ok($"/api/flights/{id}/plan/open");
        await Until(() => Visible(run));
        Assert.Equal(1, run.Pilot.Opened);
        await run.Pilot.Does();
        await Result(run, site);
    }

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [RuntimeTheory]
    [InlineData(Site.Vamsys)]
    public async Task A_close_by_the_pilot_ends_the_job_and_a_lock_hides_what_is_shown(Site site)
    {
        await using var run = await Ready(site, "signed-out");
        var id = await Start(run, site);
        await run.Host.Until(s => Of(Ask(s), "open") == "Sign in to vAMSYS", 90);
        await run.Host.Ok($"/api/flights/{id}/plan/open");
        await Until(() => Visible(run));
        var opened = run.Pilot.Opened;
        PostMessage(_ui.Run(() => run.Pilot.Window.Handle), 0x0112, 0xF060, 0);
        await run.Host.Until(s => Of(Ask(s), "line")!.Contains("page is closed"));
        await QuickClock.Passes(1.5);
        Assert.Equal(opened, run.Pilot.Opened);
        await run.Host.Ok($"/api/flights/{id}/plan/open");
        await Until(() => run.Pilot.Opened == opened + 1);
        await run.Host.Until(s => Of(Ask(s), "open") == "Sign in to vAMSYS", 90);
        await run.Host.Ok($"/api/flights/{id}/plan/open");
        await Until(() => Visible(run));

        var pin = Pins.NewPin();
        Assert.Equal(WayPoint.Core.Lock.PinResult.Ok, (await run.Host.Lock.SetAsync(pin, null, null)).Result);
        run.Host.Lock.LockAll();
        await Until(() => !Visible(run));
        await run.Host.Lock.UnlockAsync(pin);
        await Until(() => Visible(run));
    }

    [RuntimeTheory]
    [InlineData(Site.Vamsys)]
    public async Task A_cancel_ends_the_job_and_the_next_Start_has_its_own(Site site)
    {
        await using var run = await Ready(site, "signed-out");
        var id = await Start(run, site);
        await run.Host.Until(s => Of(Ask(s), "open") == "Sign in to vAMSYS", 90);
        var first = run.Pilot.Window;
        await run.Host.Ok($"/api/flights/{id}/cancel");
        await Until(() => _ui.Run(() => first.Handle) == IntPtr.Zero);
        await Start(run, site);
        await run.Host.Until(s => Of(Ask(s), "open") == "Sign in to vAMSYS", 90);
        Assert.NotSame(first, run.Pilot.Window);
    }

    /// <summary>Its window is never shown, so it need not wait for the screen: a class of its own in another lane.</summary>
    [Collection(WebView2Tests.Pilot)]
    public sealed class WithNoAnswer : IDisposable
    {
        /// <summary>The class's own data folder and UI thread.</summary>
        private readonly BackgroundRunTests _runs = new();
        public void Dispose() => _runs.Dispose();

        [RuntimeTheory]
        [InlineData(Site.Vamsys)]
        public async Task A_page_that_never_answers_stops_with_its_button_and_cant_tell(Site site)
        {
            await using var run = await _runs.Ready(site, "no-answer");
            await Start(run, site);
            var state = await run.Host.Until(s => Of(Ask(s), "open") == "Look at vAMSYS", 240);
            Assert.Contains("has not answered in time", Of(Ask(state), "line"));
        }
    }
}
