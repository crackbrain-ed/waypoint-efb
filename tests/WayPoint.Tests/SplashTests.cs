using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using WayPoint.App;

namespace WayPoint.Tests;

/// <summary>What Windows says of the windows, of any program and desktop.</summary>
internal static class Win
{
    public sealed record Found(IntPtr Handle, string Title, bool Visible, bool Cloaked, long Style, uint Process)
    {
        public bool Seen => Visible && !Cloaked;
        public bool Tool => (Style & 0x80) != 0;
        public bool NoActivate => (Style & 0x08000000) != 0;
        public bool LetsPressesThrough => (Style & 0x20) != 0;
        public bool Topmost => (Style & 0x8) != 0;
        /// <summary>Windows' own rule for the taskbar and Alt+Tab: visible, no owner, no tool window, can be activated, or marked for it.</summary>
        public bool Listed => Visible && (Style & 0x40000 | (Tool || NoActivate || GetWindow(Handle, 4) != IntPtr.Zero ? 0 : 1)) != 0;
    }

    /// <summary>How much of a window is seen, 0 to 255; 255 for one that has no such setting.</summary>
    public static byte Opacity(IntPtr window) => GetLayeredWindowAttributes(window, out _, out var alpha, out var which) && (which & 2) != 0 ? alpha : (byte)255;

    public static Found Of(IntPtr window)
    {
        var text = new StringBuilder(200);
        _ = GetWindowText(window, text, text.Capacity);
        _ = GetWindowThreadProcessId(window, out var process);
        _ = DwmGetWindowAttribute(window, 14, out var cloaked, 4);
        return new(window, text.ToString(), IsWindowVisible(window), cloaked != 0, GetWindowLong(window, -20).ToInt64(), process);
    }

    public static List<Found> Mine()
    {
        var all = new List<Found>();
        EnumWindows((w, l) =>
        {
            _ = GetWindowThreadProcessId(w, out var process);
            if (process == (uint)Environment.ProcessId) all.Add(Of(w));
            return true;
        }, IntPtr.Zero);
        return all;
    }

    /// <summary>The windows of a desktop no screen shows; none before it is there.</summary>
    public static List<Found> On(string desktop)
    {
        var all = new List<Found>();
        var handle = OpenDesktop(desktop, 0, false, 0x41);
        if (handle == IntPtr.Zero) return all;
        EnumDesktopWindows(handle, (w, _) => { all.Add(Of(w)); return true; }, IntPtr.Zero);
        CloseDesktop(handle);
        return all;
    }

    /// <summary>This thread's desktop from now on: only from there is the opacity of another program's window told.</summary>
    public static bool Enter(string desktop) => OpenDesktop(desktop, 0, false, 0x41) is var handle && handle != IntPtr.Zero && SetThreadDesktop(handle);

    private delegate bool Each(IntPtr window, IntPtr l);
    [DllImport("user32.dll")] private static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(IntPtr window, out int key, out byte alpha, out uint which);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Each each, IntPtr l);
    [DllImport("user32.dll", EntryPoint = "OpenDesktopW", CharSet = CharSet.Unicode)] private static extern IntPtr OpenDesktop(string name, uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll")] private static extern bool EnumDesktopWindows(IntPtr desktop, Each each, IntPtr l);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint which);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int most);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLong(IntPtr window, int index);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
}

/// <summary>
/// The splash's own window, and how wayPoint's window waits behind it. The windows are real and unseen, as every test's:
/// what is seen and what is not is asked of a program without the test's switch in <see cref="SplashStartTests"/>.
/// </summary>
[Collection(WebView2Tests.Shown)]
public sealed class SplashTests : IDisposable
{
    private readonly DesktopRig _rig = new();
    private readonly List<string> _log = [];
    private Splash? _splash;

    public void Dispose()
    {
        _splash?.End();
        _rig.Dispose();
    }

    private static readonly Rectangle Place = new(200, 200, 608, 246);

    private Splash Begin(bool refused = false, Action? shown = null, Action? draw = null, bool still = false, Action? fading = null) => _splash = Splash.Begin(
        new Splash.Look(() => new(Place, true, still, refused), (graphics, size, at, colours, font, still) =>
        {
            draw?.Invoke();
            SplashDrawing.Draw(graphics, size, at, colours, font, still);
        }) { Shown = shown, Fading = fading }, line => { lock (_log) _log.Add(line); });

    private static List<Win.Found> Shown() => Win.Mine().Where(w => w.Title == Splash.Title).ToList();
    private static async Task<Win.Found> Window()
    {
        await DesktopRig.Until(() => Shown().Count == 1 && Shown()[0].Visible, "the splash");
        return Shown()[0];
    }
    private static Task Gone() => DesktopRig.Until(() => Shown().Count == 0, "the splash to go");

    private sealed class StandIn : ISplash
    {
        public volatile bool Stands = true;
        public bool Standing => Stands;
        public TimeSpan Hold { get; set; }
        public int Ends;
        public void End() { Stands = false; Interlocked.Increment(ref Ends); }
        public IntPtr Rises { get; init; }
        public Action? Fading;
        public int Fades;
        public IntPtr Rise() => Rises;
        public void Fade() { Stands = false; Interlocked.Increment(ref Fades); Fading?.Invoke(); }
    }

    private DesktopWindow Behind(ISplash splash, Uri address, Func<string>? runtime = null, StartMoments? moments = null)
    {
        var window = new DesktopWindow(address, _rig.Folder, _rig.Ui.Post, _rig.Opener, localOnly: true,
            line => { lock (_rig.Log) _rig.Log.Add(line); }, text => { lock (_rig.Told) _rig.Told.Add(text); },
            () => { Assert.False(splash.Standing); Interlocked.Increment(ref _rig.Browser); }, runtime) { Splash = splash, Moments = moments };
        _windows.Add(window);
        return window;
    }
    private readonly List<DesktopWindow> _windows = [];

    private async Task<DesktopWindow> Waiting(ISplash splash, LocalPages pages)
    {
        var window = Behind(splash, pages.Origin);
        window.Open();
        await DesktopRig.Page(window, $"location.port === '{pages.Origin.Port}' && document.readyState === 'complete'");
        return window;
    }

    private void End() => _rig.On(() => { foreach (var window in _windows) window.Dispose(); });
    private static Task Draws(DesktopWindow window, string root = "document.documentElement") => window.ScriptAsync($"{root}.setAttribute('data-drawn', '')");

    /// <summary>Behind the picture, and in a start that has none, as beside a sim that fills the screen.</summary>
    [RuntimeTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_moments_of_the_windows_start_are_told_once_each(bool behind)
    {
        await using var pages = await LocalPages.Start();
        var log = new List<string>();
        List<string> Told() { lock (log) return log.Select(l => l[7..l.IndexOf(" at ", StringComparison.Ordinal)]).ToList(); }
        var moments = new StartMoments(TimeSpan.Zero);
        moments.WriteTo(line => { lock (log) log.Add(line); });
        var window = Behind(new StandIn { Stands = behind }, pages.Origin, moments: moments);
        window.Open();
        await DesktopRig.Page(window, $"location.port === '{pages.Origin.Port}' && document.readyState === 'complete'");
        Assert.DoesNotContain("page says it is drawn", Told());
        await Draws(window);
        await DesktopRig.Until(() => Told().Contains("page says it is drawn") && Told().Contains("window shown"), "the last moments");
        string[] browser = ["process begun", "browser environment ready", "browser try 1", "browser in the window", "cache cleared", "navigation begun", "navigation done", "page says it is drawn"];
        Assert.Equal(browser, Told().Where(name => name != "window shown"));
        // The window is seen last behind the picture, and first without it.
        Assert.Equal(behind ? browser.Length : 1, Told().IndexOf("window shown"));
        _rig.On(() => window.ToggleFullScreen());
        window.Open();
        await Task.Delay(200);
        Assert.Equal(browser.Length + 1, Told().Count);
        End();
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, true, false)]
    public void Only_a_first_start_that_opens_the_window_for_a_pilot_has_one(bool first, bool shows, bool unseen, bool wanted) =>
        Assert.Equal(wanted, Splash.Wanted(new(first, shows, unseen)));

    [Fact]
    public void With_the_tests_switch_no_thread_is_started()
    {
        Assert.True(UnseenWindows.On);
        Assert.Null(Splash.Begin(new(true, true, UnseenWindows.On), _rig.Folder, 0, _log.Add));
    }

    [RuntimeFact]
    public async Task It_is_no_entry_anywhere_never_on_top_and_takes_no_focus()
    {
        var front = Foreground();
        (IntPtr Active, IntPtr Focus) had = (1, 1);
        Begin(shown: () => had = (GetActiveWindow(), GetFocus()));
        var window = await Window();
        await DesktopRig.Until(() => had.Active != 1, "its first frame");
        Assert.Equal((IntPtr.Zero, IntPtr.Zero), had);
        Assert.True(window is { Tool: true, NoActivate: true, Topmost: false, Listed: false });
        GetWindowRect(window.Handle, out var at);
        Assert.Equal((Place.Left, Place.Top, Place.Right, Place.Bottom), (at.Left, at.Top, at.Right, at.Bottom));
        // Windows asks whether a press activates it: no.
        Assert.Equal(3, SendMessage(window.Handle, 0x21, IntPtr.Zero, 0x02010001));
        Assert.NotEqual(window.Handle, Foreground());
        if (front != IntPtr.Zero) Assert.NotEqual((uint)Environment.ProcessId, Win.Of(Foreground()).Process);
    }

    [RuntimeFact]
    public async Task A_press_ends_it_at_once()
    {
        Begin();
        var window = await Window();
        Assert.True(_splash!.Standing);
        DesktopRig.PostMessage(window.Handle, 0x0201, 1, 0x00100010);
        await DesktopRig.Until(() => !_splash.Standing, "the end");
        await Gone();
        Assert.Empty(_log);
    }

    [RuntimeFact]
    public async Task It_fades_in_then_over_the_window_and_away_and_takes_no_press_meanwhile()
    {
        var clock = new Stopwatch();
        var first = 255;
        Begin(shown: () => { first = Win.Opacity(Shown()[0].Handle); clock.Start(); });
        var window = await Window();
        await DesktopRig.Until(() => clock.IsRunning && Win.Opacity(window.Handle) == 255, "its fade in");
        Assert.InRange(first, 0, 60);
        Assert.InRange(clock.ElapsedMilliseconds, 100, 500);
        Assert.False(Win.Of(window.Handle).LetsPressesThrough);
        await DesktopRig.Until(() => _splash!.Hold == TimeSpan.Zero, "its shortest time");

        Assert.Equal(window.Handle, _splash!.Rise());
        Assert.True(Win.Of(window.Handle) is { Topmost: false, LetsPressesThrough: true, NoActivate: true, Listed: false });
        Assert.Equal(255, Win.Opacity(window.Handle));
        Assert.True(_splash.Standing);
        clock.Restart();
        _splash.Fade();
        _splash.Fade();
        // From here on the window has the screen, for a notification too.
        Assert.False(_splash.Standing);
        var seen = new List<int>();
        while (Shown().Count > 0 && clock.Elapsed < TimeSpan.FromSeconds(5))
        {
            // One that has gone meanwhile has no opacity any more.
            var at = Win.Opacity(window.Handle);
            if (Shown().Count > 0) seen.Add(at);
            await Task.Delay(5);
        }
        Assert.InRange(clock.ElapsedMilliseconds, 290, 900);
        Assert.Equal(seen.OrderDescending(), seen);
        Assert.Contains(seen, at => at is > 20 and < 230);
        Assert.Empty(_log);
    }

    /// <summary>S1-R1. Off the screen is one thing with Over: both are set in End.</summary>
    [RuntimeTheory]
    [InlineData("its thread stands still")]
    [InlineData("a step throws")]
    [InlineData("the window closes")]
    public async Task Whatever_happens_to_its_fade_it_is_off_the_screen_within_the_limit(string what)
    {
        using var free = new ManualResetEventSlim();
        try
        {
            Begin(fading: what switch
            {
                "its thread stands still" => free.Wait,
                "a step throws" => () => throw new InvalidOperationException("example"),
                _ => null,
            });
            await Window();
            await DesktopRig.Until(() => _splash!.Hold == TimeSpan.Zero, "its shortest time");
            Assert.NotEqual(IntPtr.Zero, _splash!.Rise());
            var clock = Stopwatch.StartNew();
            _splash.Fade();
            if (what == "the window closes") _splash.End();
            while (!_splash.Over && clock.Elapsed < TimeSpan.FromSeconds(5)) await Task.Delay(5);
            Assert.InRange(clock.Elapsed, TimeSpan.Zero, what == "its thread stands still" ? Splash.FadeLimit + TimeSpan.FromMilliseconds(250) : TimeSpan.FromMilliseconds(250));
            free.Set();
            await Gone();
            if (what == "a step throws") Assert.Equal("The start picture ended early: InvalidOperationException", Assert.Single(_log));
            else Assert.Empty(_log);
        }
        finally { free.Set(); }
    }

    [RuntimeFact]
    public async Task It_does_not_rise_with_less_movement_after_its_end_or_when_its_thread_is_busy()
    {
        Begin(still: true);
        var window = await Window();
        Assert.Equal(255, Win.Opacity(window.Handle));
        Assert.Equal(IntPtr.Zero, _splash!.Rise());
        _splash.End();
        Assert.Equal(IntPtr.Zero, _splash.Rise());
        await Gone();

        using var free = new ManualResetEventSlim();
        try
        {
            Begin(shown: () => free.Wait());
            await Window();
            await DesktopRig.Until(() => _splash!.Hold > TimeSpan.Zero, "its first frame");
            var clock = Stopwatch.StartNew();
            Assert.Equal(IntPtr.Zero, _splash!.Rise());
            Assert.InRange(clock.ElapsedMilliseconds, 0, 150);
            // As the window does then. What was asked too late changes nothing.
            _splash.End();
        }
        finally { free.Set(); }
        await Gone();
        Assert.Empty(_log);
    }

    /// <summary>S1.2, with the real one: whatever raises the window meanwhile, it stays right under the picture.</summary>
    [RuntimeFact]
    public async Task The_window_stands_under_the_splash_from_before_its_fade_until_its_end()
    {
        await using var pages = await LocalPages.Start();
        var until = DateTime.UtcNow + Support.Hung;
        // On a busy PC the picture may give up its fade, as it should: then another start shows it.
        for (var steps = 0; steps <= 3;)
        {
            Assert.True(DateTime.UtcNow < until, $"{steps} steps");
            steps = await Once();
        }

        async Task<int> Once()
        {
            var looks = new List<(bool Seen, bool Under, bool Topmost)>();
            DesktopWindow window = null!;
            IntPtr handle = default;
            Begin(fading: () =>
            {
                var all = Win.Mine();
                var (over, under) = (all.FindIndex(w => w.Title == Splash.Title), all.FindIndex(w => w.Handle == handle));
                lock (looks) looks.Add((window.OnScreen, over >= 0 && over < under, all[under].Topmost));
                if (looks.Count == 3) window.Open();
            });
            window = Behind(_splash!, pages.Origin);
            window.KeepOnTop(true);
            window.Open();
            await DesktopRig.Page(window, $"location.port === '{pages.Origin.Port}' && document.readyState === 'complete'");
            handle = _rig.Handle(window);
            await Draws(window);
            await Gone();
            // A fault in a step ends the picture early: it is no fade given up.
            lock (_log) Assert.Empty(_log);
            lock (looks) Assert.All(looks, look => Assert.Equal((true, true, false), look));
            await DesktopRig.Until(() => Win.Of(handle).Topmost, "the window on top");
            End();
            return looks.Count;
        }
    }

    [RuntimeFact]
    public async Task It_fades_over_a_page_that_is_drawn_only_and_goes_with_a_window_that_goes()
    {
        await using var pages = await LocalPages.Start();
        var above = _rig.On(() => { var form = new Form(); return (Form: form, form.Handle); });
        // Closed or minimised in the middle of it: the splash goes at once.
        foreach (var leave in new Action<Form>[] { form => form.Close(), form => form.WindowState = FormWindowState.Minimized })
        {
            var fades = new StandIn { Rises = above.Handle };
            var left = await Waiting(fades, pages);
            var before = -1;
            fades.Fading = () => { before = fades.Ends; leave((Form)Control.FromHandle(left.Handle)!); };
            await Draws(left);
            await DesktopRig.Until(() => fades.Ends > 0, "the splash to go");
            Assert.Equal((1, 0), (fades.Fades, before));
            End();
        }

        // Asked for by a second start before its page is drawn, and a splash that has no fade: at once, as before.
        foreach (var asked in new[] { true, false })
        {
            var splash = new StandIn { Rises = asked ? above.Handle : IntPtr.Zero };
            var window = await Waiting(splash, pages);
            if (asked) window.Open();
            else await Draws(window);
            await DesktopRig.Until(() => splash.Ends == 1, "the splash to go");
            Assert.Equal(0, splash.Fades);
            End();
        }
        _rig.On(above.Form.Dispose);
    }

    [RuntimeFact]
    public async Task It_ends_by_itself_after_its_longest_time_and_not_before()
    {
        // Nothing asks it to: as while the main thread is blocked.
        var clock = new Stopwatch();
        Begin(shown: clock.Start);
        await Window();
        await DesktopRig.Until(() => clock.Elapsed > TimeSpan.FromSeconds(5.7), "most of its time");
        Assert.True(_splash!.Standing);
        Assert.Single(Shown());
        await Gone();
        Assert.InRange(clock.Elapsed.TotalSeconds, 5.9, 6.6);
        Assert.False(_splash.Standing);
    }

    [RuntimeFact]
    public async Task An_exception_while_it_paints_ends_it_with_one_line_and_nothing_else()
    {
        foreach (var good in new[] { 0, 5 })
        {
            _log.Clear();
            var painted = 0;
            Begin(draw: () => { if (painted++ >= good) throw new InvalidOperationException("example"); });
            await DesktopRig.Until(() => !_splash!.Standing, "the end");
            await Gone();
            await Task.Delay(100);
            Assert.Equal("The start picture ended early: InvalidOperationException", Assert.Single(_log));
        }
    }

    [RuntimeFact]
    public async Task Its_own_thread_standing_still_holds_nobody()
    {
        using var free = new ManualResetEventSlim();
        try
        {
            Begin(shown: () => free.Wait());
            await using var pages = await LocalPages.Start();
            var window = await Waiting(_splash!, pages);
            // From the page on: how long the browser itself takes to start is the PC's.
            var clock = Stopwatch.StartNew();
            await Draws(window);
            await DesktopRig.Until(() => window.OnScreen, "the window");
            Assert.InRange(clock.Elapsed.TotalSeconds, 0, 1.5);
            await DesktopRig.Until(() => !_splash!.Standing, "the splash to end");
            clock.Restart();
            _splash.End();
            Assert.InRange(clock.ElapsedMilliseconds, 0, 50);
            // And when nobody ends it, its time is over all the same.
            free.Set();
            await Gone();
        }
        finally { free.Set(); }
        End();
    }

    [RuntimeFact]
    public async Task A_refused_one_makes_no_window_and_an_end_before_it_shows_neither()
    {
        Begin(refused: true);
        await DesktopRig.Until(() => !_splash!.Standing, "the end");
        Assert.Empty(Shown());
        Begin().End();
        Assert.False(_splash!.Standing);
        await Task.Delay(400);
        Assert.Empty(Shown());
        Assert.Empty(_log);
    }

    private static readonly Rectangle Screen = new(0, 0, 1920, 1080);
    private static readonly Splash.Front Sim = new(Screen, "SimClass", 0, false);
    private static SavedWindow Saved(string? theme, bool less) => new(0, 0, 1280, 800, false, false, false, theme, less);

    [Theory]
    [InlineData("dark", false, true)]
    [InlineData("light", true, false)]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    public void The_theme_is_the_pages_last_one_and_else_windows(string? kept, bool windows, bool dark)
    {
        Assert.Equal(dark, Splash.Decide(Saved(kept, false), Place, Screen, new(windows, true, null, false)).Dark);
        if (kept is null) Assert.Equal(dark, Splash.Decide(null, Place, Screen, new(windows, true, null, false)).Dark);
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    public void It_is_still_when_the_pilot_or_windows_asks_for_less_movement(bool kept, bool animated, bool still) =>
        Assert.Equal(still, Splash.Decide(Saved("dark", kept), Place, Screen, new(true, animated, null, false)).Still);

    [Fact]
    public void There_is_none_over_another_program_that_fills_the_screen_or_beside_a_taken_port()
    {
        bool Refused(Splash.Front? front, bool taken = false) => Splash.Decide(null, Place, Screen, new(true, true, front, taken)).Refused;
        Assert.False(Refused(null));
        Assert.True(Refused(Sim));
        Assert.False(Refused(Sim with { Ours = true }));
        Assert.False(Refused(Sim with { Area = new(100, 100, 800, 600) }));
        Assert.False(Refused(Sim with { Area = new(1920, 0, 1920, 1080) }));
        Assert.False(Refused(Sim with { Name = "Progman" }));
        Assert.True(Refused(null, taken: true));
        Assert.Equal(Place, Splash.Decide(null, Place, Screen, new(true, true, null, false)).Place);
    }

    [Fact]
    public void What_it_asks_comes_from_the_kept_file_from_windows_and_from_the_ports()
    {
        var file = new WindowFile(_rig.Folder, _ => { });
        Assert.Equal(DesktopWindow.WindowsIsDark(), Splash.Ask(_rig.Folder, 0).Dark);
        foreach (var theme in new[] { "dark", "light" })
        {
            file.Save(Saved(theme, true));
            var seen = Splash.Ask(_rig.Folder, 0);
            Assert.Equal((theme == "dark", true), (seen.Dark, seen.Still));
            Assert.Equal(DesktopWindow.SplashPlace(file.Load()), seen.Place);
        }
        using var other = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        other.Start();
        Assert.True(Splash.Ask(_rig.Folder, ((System.Net.IPEndPoint)other.LocalEndpoint).Port).Refused);
        // Windows' animation setting is this PC's: with nothing kept it alone decides.
        file.Save(Saved("dark", false));
        Assert.Equal(!Animations(), Splash.Ask(_rig.Folder, 0).Still);
    }

    private static bool Animations()
    {
        Assert.True(SystemParametersInfo(0x1042, 0, out var on, 0));
        return on != 0;
    }

    [Fact]
    public void A_start_that_fails_ends_it_before_the_message()
    {
        var splash = new StandIn();
        var told = new List<string>();
        Assert.Equal(3, StartFailure.Tell(3, "example", line => told.Add($"log {line} {splash.Ends}"), splash, text => told.Add($"show {text} {splash.Ends}")));
        Assert.Equal(["log example 1", "show example 1"], told);
        told.Clear();
        Assert.Equal(2, StartFailure.Tell(2, "example", null, null, told.Add));
        Assert.Equal(["example"], told);
        var program = File.ReadAllText(Path.Combine(Root(), "src", "WayPoint.App", "Program.cs"));
        Assert.Contains("StartFailure.Tell(code, message, log is null ? null : log.Write, _splash, text =>", program);
        Assert.Contains("using var splash = _splash = Splash.Begin(", program);
        Assert.Contains("catch (Exception e) when (StartFailure.OfPort(e, options.Port) is { } why)", program);
        // No message of the start's own beside it.
        Assert.Single(program.Split("MessageBox.Show(").Skip(1));
    }

    [Theory]
    [InlineData(System.Net.Sockets.SocketError.AddressAlreadyInUse, "wayPoint can't start: another program uses port 9317. Close that program or restart the PC, then start wayPoint again.")]
    [InlineData(System.Net.Sockets.SocketError.AccessDenied, "wayPoint can't start: Windows doesn't let it use port 9317. Restart the PC, then start wayPoint again.")]
    public void A_port_that_is_not_to_be_had_is_one_sentence_however_the_server_throws_it(System.Net.Sockets.SocketError error, string says)
    {
        var socket = new System.Net.Sockets.SocketException((int)error);
        foreach (var thrown in new Exception[] { socket, new IOException("x", new InvalidOperationException("x", socket)), new IOException("x", new AggregateException(new InvalidOperationException(), socket)) })
            Assert.Equal(says, StartFailure.OfPort(thrown, 9317));
        Assert.Null(StartFailure.OfPort(new IOException("x", new InvalidOperationException()), 9317));
    }

    [Fact]
    public void A_crash_ends_it_before_the_line_and_the_dialog()
    {
        var splash = new StandIn();
        var told = new List<string>();
        CrashLine.Caught(new InvalidOperationException("example"), line => told.Add($"log {splash.Ends} {line.Split(':')[0]}"), splash.End, _ => told.Add($"ask {splash.Ends}"));
        Assert.Equal(["log 1 Crashed", "ask 1", $"log 1 {WayPoint.Core.Report.LastRun.WentOn}"], told);
        told.Clear();
        CrashLine.Written("example", told.Add, () => throw new InvalidOperationException("the splash itself"));
        Assert.Equal(["Crashed: example"], told);
        Assert.Contains("CrashLine.Watch(log.Write, () => _splash?.End(), () => _comeback?.Leave());", File.ReadAllText(Path.Combine(Root(), "src", "WayPoint.App", "Program.cs")));
    }

    [RuntimeFact]
    public async Task One_whose_first_frame_comes_after_its_longest_time_is_never_seen()
    {
        var seen = false;
        _splash = Splash.Begin(new Splash.Look(() =>
        {
            Thread.Sleep(Splash.Longest + TimeSpan.FromMilliseconds(200));
            return new(Place, true, false, false);
        }, SplashDrawing.Draw) { Shown = () => seen = true }, _log.Add);
        await DesktopRig.Until(() => !_splash.Standing, "its time");
        await Task.Delay(1500);
        Assert.False(seen);
        Assert.Empty(Shown());
        Assert.Empty(_log);
    }

    [RuntimeFact]
    public async Task A_window_that_comes_without_the_splash_says_it_is_starting_until_its_browser_is_there()
    {
        await using var pages = await LocalPages.Start();
        var window = Behind(new StandIn { Stands = false }, pages.Origin);
        // Asked in one turn of its thread, so neither changes between the two.
        (bool Says, bool Browser, bool There) Now() => _rig.On(() => (window.SaysStarting, window.HasBrowser, window.Handle != IntPtr.Zero));
        window.Open();
        var before = false;
        await DesktopRig.Until(() =>
        {
            var now = Now();
            if (!now.There) return false;
            Assert.NotEqual(now.Says, now.Browser);
            before |= now.Says;
            return now.Browser;
        }, "the browser");
        Assert.True(before);
        Assert.False(Now().Says);
        End();

        // While the splash stands it says nothing: nobody sees it.
        var splash = new StandIn();
        window = Behind(splash, pages.Origin);
        window.Open();
        await DesktopRig.Until(() => Now().There, "the window");
        Assert.False(Now().Says);
        End();
    }

    [Theory]
    [InlineData("SimClass", 0, 0, 0, 1920, 1080, true)]
    [InlineData("SimClass", 0, -10, -10, 1940, 1100, true)]
    [InlineData("SimClass", 0, 0, 0, 1920, 1040, false)]
    [InlineData("SimClass", 0x00CF0000, -8, -8, 1936, 1096, false)]
    [InlineData("SimClass", 0, 1920, 0, 1920, 1080, false)]
    [InlineData("Progman", 0, 0, 0, 1920, 1080, false)]
    [InlineData("WorkerW", 0, 0, 0, 1920, 1080, false)]
    public void Only_a_window_that_fills_the_screen_without_a_caption_covers_it(string name, int style, int x, int y, int width, int height, bool covers) =>
        Assert.Equal(covers, Splash.Fills(new(0, 0, 1920, 1080), new(x, y, width, height), name, style));

    [RuntimeFact]
    public async Task The_window_waits_unseen_until_its_page_is_drawn()
    {
        await using var pages = await LocalPages.Start();
        var splash = new StandIn();
        var window = await Waiting(splash, pages);
        Assert.True(DesktopRig.IsWindowVisible(_rig.Handle(window)));
        Assert.Equal("\"visible\"", await window.ScriptAsync("document.visibilityState"));
        await Task.Delay(300);
        Assert.False(window.OnScreen);
        Assert.Equal(0, splash.Ends);
        var active = _rig.On(() => Form.ActiveForm);
        Assert.Null(active);

        await window.ScriptAsync("document.documentElement.setAttribute('data-wl-theme', 'light'); document.documentElement.setAttribute('data-motion', 'reduced')");
        var clock = Stopwatch.StartNew();
        await Draws(window);
        await DesktopRig.Until(() => window.OnScreen, "the window");
        Assert.InRange(clock.ElapsedMilliseconds, 0, 400);
        await DesktopRig.Until(() => splash.Ends == 1, "the splash to go");
        var kept = new WindowFile(_rig.Folder, _ => { }).Load();
        Assert.Equal(("light", true), (kept?.Theme, kept?.LessMovement));
        // The test's own cloak is never lifted.
        Assert.True(Win.Of(_rig.Handle(window)).Cloaked);
        End();
    }

    [RuntimeFact]
    public async Task The_first_look_at_the_window_has_the_page_in_it_and_not_the_bare_ground()
    {
        // The page draws late and says so as startPicture.ts does. Its colour is none of the window's.
        await using var pages = await LocalPages.Start(_ => """
            <!doctype html><body style="margin:0"><script>setTimeout(function () {
              document.body.innerHTML = '<div style="height:100vh;background:#20c060"></div>';
              requestAnimationFrame(function () { requestAnimationFrame(function () { document.documentElement.setAttribute('data-drawn', ''); }); });
            }, 700)</script>
            """);
        var splash = new StandIn();
        var window = Behind(splash, pages.Origin);
        window.Open();
        await DesktopRig.Until(() => window.OnScreen, "the window");
        var handle = _rig.Handle(window);
        using var look = Picture(handle);
        foreach (var (x, y) in new[] { (0.3, 0.3), (0.5, 0.5), (0.8, 0.9) })
        {
            var seen = look.GetPixel((int)(look.Width * x), (int)(look.Height * y));
            Assert.True(seen is { G: > 170, R: < 60, B: > 70 and < 120 }, $"{seen}");
        }
        End();
    }

    private static Bitmap Picture(IntPtr window)
    {
        GetWindowRect(window, out var at);
        var picture = new Bitmap(at.Right - at.Left, at.Bottom - at.Top);
        using var graphics = Graphics.FromImage(picture);
        var to = graphics.GetHdc();
        // 2: with what the browser draws.
        var done = PrintWindow(window, to, 2);
        graphics.ReleaseHdc(to);
        Assert.True(done);
        return picture;
    }

    /// <summary>Windows' own events of this program: what a screen reader hears.</summary>
    [RuntimeFact]
    public async Task It_raises_no_alert_and_no_focus_from_its_first_frame_to_its_end()
    {
        var heard = new List<(uint Event, IntPtr Window)>();
        Heard hear = (_, what, window, _, _, _, _) => { lock (heard) heard.Add((what, window)); };
        // 2 an alert, 3 a window in front, 0x8002 shown, 0x8005 the focus.
        var hooks = _rig.On(() => new[] { SetWinEventHook(2, 3, 0, hear, Environment.ProcessId, 0, 0), SetWinEventHook(0x8002, 0x8005, 0, hear, Environment.ProcessId, 0, 0) });
        try
        {
            Assert.DoesNotContain(IntPtr.Zero, hooks);
            Begin();
            var window = await Window();
            await DesktopRig.Until(() => { lock (heard) return heard.Contains((0x8002, window.Handle)); }, "its own show");
            await Task.Delay(300);
            _splash!.End();
            await Gone();
            await Task.Delay(100);
            lock (heard) Assert.DoesNotContain(heard, h => h.Window == window.Handle && h.Event is (2 or 3 or 0x8005));
        }
        finally { _rig.On(() => { foreach (var hook in hooks) UnhookWinEvent(hook); }); }
        GC.KeepAlive(hear);
    }

    [RuntimeFact]
    public async Task A_page_that_is_ready_early_is_held_for_what_is_missing_only()
    {
        await using var pages = await LocalPages.Start();
        var splash = new StandIn { Hold = TimeSpan.FromMilliseconds(500) };
        var window = await Waiting(splash, pages);
        var clock = Stopwatch.StartNew();
        await Draws(window);
        await DesktopRig.Until(() => window.OnScreen, "the window");
        Assert.InRange(clock.ElapsedMilliseconds, 480, 900);
        End();
    }

    [RuntimeFact]
    public async Task What_it_holds_is_the_rest_of_its_shortest_time()
    {
        var clock = new Stopwatch();
        Begin(shown: clock.Start);
        await DesktopRig.Until(() => clock.IsRunning, "its first frame");
        Assert.InRange(_splash!.Hold.TotalMilliseconds, 1, 700);
        Assert.InRange(_splash.Hold.TotalMilliseconds + clock.ElapsedMilliseconds, 600, 760);
        await DesktopRig.Until(() => clock.ElapsedMilliseconds > 700, "it");
        Assert.Equal(TimeSpan.Zero, _splash.Hold);
        Assert.True(_splash.Standing);
        _splash.End();
        Assert.Equal(TimeSpan.Zero, _splash.Hold);
    }

    [RuntimeFact]
    public async Task A_page_that_is_never_drawn_comes_as_it_is_when_the_splash_is_over()
    {
        await using var pages = await LocalPages.Start();
        var splash = new StandIn();
        var window = await Waiting(splash, pages);
        Assert.False(window.OnScreen);
        splash.Stands = false;
        await DesktopRig.Until(() => window.OnScreen, "the window");
        // A window made later is never unseen.
        End();
        var later = await Waiting(splash, pages);
        Assert.True(later.OnScreen);
        End();
    }

    [RuntimeTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_theme_of_a_page_that_is_drawn_after_the_window_came_is_kept_without_leaving_the_window(bool opened)
    {
        await using var pages = await LocalPages.Start();
        var splash = new StandIn();
        var window = await Waiting(splash, pages);
        if (opened) window.Open();
        else splash.Stands = false;
        await DesktopRig.Until(() => window.OnScreen, "the window");
        string? Kept() => new WindowFile(_rig.Folder, _ => { }).Load()?.Theme;
        Assert.Null(Kept());
        await window.ScriptAsync("document.documentElement.setAttribute('data-wl-theme', 'light')");
        await Draws(window);
        await DesktopRig.Until(() => Kept() == "light", "the theme");
        End();
    }

    [RuntimeFact]
    public async Task Another_open_shows_the_window_as_it_is_and_a_close_leaves_it_closed()
    {
        await using var pages = await LocalPages.Start();
        var splash = new StandIn();
        var window = await Waiting(splash, pages);
        window.Open();
        await DesktopRig.Until(() => window.OnScreen, "the window");
        await DesktopRig.Until(() => splash.Ends == 1, "the splash to go");
        End();

        var second = new StandIn();
        var closed = await Waiting(second, pages);
        await _rig.PressClose(closed);
        await DesktopRig.Until(() => second.Ends > 0, "the splash to go");
        await Task.Delay(200);
        Assert.False(closed.OnScreen);
        Assert.False(DesktopRig.IsWindowVisible(_rig.Handle(closed)));
        closed.Open();
        await DesktopRig.Until(() => closed.OnScreen, "the window again");
        End();
    }

    [RuntimeFact]
    public async Task Every_failure_ends_it_before_the_browser_opens()
    {
        // The browser's stand-in itself asserts that the splash is over.
        var splash = new StandIn();
        Behind(splash, new("http://127.0.0.1:1/"), () => throw new InvalidOperationException("no runtime")).Open();
        await DesktopRig.Until(() => _rig.Browser == 1, "the browser");
        Assert.True(splash.Ends > 0);

        splash = new StandIn();
        Behind(splash, new("http://127.0.0.1:1/")).Open();
        await DesktopRig.Until(() => _rig.Browser == 2, "the browser again");
        Assert.True(splash.Ends > 0);

        await using var pages = await LocalPages.Start();
        splash = new StandIn();
        var window = await Waiting(splash, pages);
        using (var process = Process.GetProcessById((int)_rig.On(() => window.BrowserProcessId))) process.Kill();
        await DesktopRig.Until(() => _rig.Browser == 3, "the browser a third time");
        Assert.True(splash.Ends > 0);
        End();
    }

    [RuntimeTheory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task The_window_comes_in_its_own_size_and_the_page_is_not_resized_on_the_way(bool maximised, bool full)
    {
        await using var pages = await LocalPages.Start();
        var saved = new SavedWindow(120, 90, 1100, 780, maximised, full, true);
        new WindowFile(_rig.Folder, _ => { }).Save(saved);
        var splash = new StandIn();
        var window = await Waiting(splash, pages);
        Assert.Null(_rig.On(() => Form.ActiveForm));
        await window.ScriptAsync("window.sizes = 0; addEventListener('resize', function () { sizes++; })");
        var before = _rig.On(() => window.PageBounds);
        await Draws(window);
        await DesktopRig.Until(() => window.OnScreen, "the window");
        Assert.Equal(before, _rig.On(() => window.PageBounds));
        Assert.Equal((maximised, full), (DesktopRig.IsZoomed(_rig.Handle(window)), _rig.On(() => window.FullScreen)));
        await Task.Delay(150);
        Assert.Equal("0", await window.ScriptAsync("sizes"));
        if (maximised)
        {
            // Back to the normal place it had before, not to the one it waited in.
            _rig.On(() => _rig.Form(window).WindowState = FormWindowState.Normal);
            var bounds = _rig.On(() => _rig.Form(window).Bounds);
            Assert.InRange(bounds.X, 118, 122);
            Assert.InRange(bounds.Width / (_rig.On(() => _rig.Form(window).DeviceDpi) / 96.0), 1090, 1130);
        }
        End();
        var kept = new WindowFile(_rig.Folder, _ => { }).Load()!;
        Assert.Equal((120, 90, full), (kept.X, kept.Y, kept.FullScreen));
        Assert.InRange(kept.Width, 1099, 1101);
    }

    [Theory]
    [InlineData("\"dark full\"", "dark", false)]
    [InlineData("\"light less\"", "light", true)]
    [InlineData("\"none full\"", null, false)]
    public void The_pages_answer_is_one_of_the_fixed_words(string answer, string? theme, bool less) =>
        Assert.Equal(new DesktopWindow.Drawn(theme, less), DesktopWindow.Read(answer));

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("\"waits\"")]
    [InlineData("dark full")]
    [InlineData("\"dark full \"")]
    [InlineData("\"C:\\\\x\"")]
    [InlineData("\"\\u003cb>dark full\\u003c/b>\"")]
    [InlineData("{\"theme\":\"dark\"}")]
    public void Any_other_answer_is_none(string? answer)
    {
        Assert.Null(DesktopWindow.Read(answer));
        Assert.Null(DesktopWindow.Read(new string('d', 100_000)));
    }

    [RuntimeFact]
    public async Task A_page_that_answers_something_else_is_neither_logged_nor_kept()
    {
        await using var pages = await LocalPages.Start();
        var splash = new StandIn();
        var window = await Waiting(splash, pages);
        // The script's own means, turned: it now answers a long text of the page's.
        await window.ScriptAsync("Element.prototype.hasAttribute = function () { return true; }; Element.prototype.getAttribute = function () { return { toString: function () { return 'planted'; } }; }");
        await DesktopRig.Until(() => window.OnScreen, "the window");
        Assert.DoesNotContain("planted", string.Join('\n', _rig.Log));
        var file = Path.Combine(_rig.Folder, "window.json");
        if (File.Exists(file)) Assert.DoesNotContain("planted", File.ReadAllText(file));
        End();
    }

    [Fact]
    public void The_font_is_asked_for_by_nothing_in_a_test_run()
    {
        // Both places that load it are behind the switch: the splash's thread, and the sentence of a window without a page.
        var source = File.ReadAllText(Path.Combine(Root(), "src", "WayPoint.App", "DesktopWindow.cs"));
        Assert.Equal(2, source.Split("new SplashFont(").Length);
        Assert.Contains("if (!SaysStarting || UnseenWindows.On) return;", source);
    }

    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        return root!.FullName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges { public int Left, Top, Right, Bottom; }

    private delegate void Heard(IntPtr hook, uint what, IntPtr window, int thing, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, Heard heard, int process, uint thread, uint how);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] private static extern bool SystemParametersInfo(uint action, uint with, out int value, uint how);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr to, uint how);
    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] private static extern IntPtr Foreground();
    [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Edges area);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wide, IntPtr @long);
}
