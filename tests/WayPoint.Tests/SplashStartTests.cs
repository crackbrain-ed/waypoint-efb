using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using WayPoint.App;
using WayPoint.Core.Reset;

namespace WayPoint.Tests;

/// <summary>
/// Whole starts of the program with the splash, on a desktop no screen shows (HiddenDesktop), so without the test's switch:
/// what is seen there is what a pilot would see. Example data, a data folder and a port of the test's own.
/// </summary>
[Collection(WebView2Tests.Shown)]
public sealed class SplashStartTests : IDisposable
{
    private readonly TempFolder _folder = new(browser: true);
    private readonly List<Started> _starts = [];

    public void Dispose()
    {
        foreach (var start in _starts) start.Dispose();
        _folder.Dispose();
    }

    /// <summary>What stood on the desktop at a moment.</summary>
    /// <param name="Opacity">The splash's, 0 to 255; null without it.</param>
    /// <param name="Over">The splash stands over wayPoint's window and lets presses through to it.</param>
    private sealed record Moment(double At, bool Splash, bool App, bool AppMade, string[] Listed, int? Opacity, bool Over);

    private sealed class Started : IDisposable
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly List<Moment> _moments = [];
        private readonly Thread _watch;
        private volatile bool _stop;
        public Process Launcher { get; }
        private readonly string _desktop, _orders;

        public Started(ProcessStartInfo start, string orders)
        {
            _orders = orders;
            Launcher = Process.Start(start)!;
            _desktop = $"wayPoint-test-{Launcher.Id}";
            _watch = new Thread(() =>
            {
                var there = false;
                for (; !_stop; Thread.Sleep(4))
                {
                    there = there || Win.Enter(_desktop);
                    var all = Win.On(_desktop);
                    // Asked first: it only falls once the window is there, so what is seen of the window below is never older.
                    var splash = all.FindIndex(w => w.Title == Splash.Title && w.Seen);
                    int? opacity = splash < 0 ? null : Win.Opacity(all[splash].Handle);
                    var app = all.Where(w => w.Title == "wayPoint" && w.Listed).ToList();
                    lock (_moments)
                        _moments.Add(new(_clock.Elapsed.TotalMilliseconds, splash >= 0, app.Any(w => w.Seen), app.Count > 0, [.. all.Where(w => w.Listed).Select(w => $"{w.Title}")],
                            opacity, splash >= 0 && all[splash].LetsPressesThrough && app.All(w => all.IndexOf(w) > splash)));
                }
            }) { IsBackground = true };
            _watch.Start();
        }

        public List<Moment> Moments { get { lock (_moments) return [.. _moments]; } }
        public List<Win.Found> Windows => Win.On(_desktop);
        public Win.Found? SplashWindow => Windows.FirstOrDefault(w => w.Title == Splash.Title && w.Seen);
        public void Order(string what) => File.WriteAllText(Path.Combine(_orders, what), "");
        public Process Program => Process.GetProcessById(int.Parse(Path.GetFileName(Directory.GetFiles(_orders).Single(f => int.TryParse(Path.GetFileName(f), out _)))));

        public async Task<int> Ended()
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            await Launcher.WaitForExitAsync(limit.Token);
            return Launcher.ExitCode;
        }

        public void Dispose()
        {
            _stop = true;
            _watch.Join();
            if (!Launcher.HasExited) Launcher.Kill(entireProcessTree: true);
            Launcher.Dispose();
        }
    }

    private string? _data;
    private string Data => _data ?? Path.Combine(_folder.Path, "data");
    /// <summary>Where a fake start keeps its files.</summary>
    private string Kept => Path.Combine(Data, "replay");
    private string Log => new FileLog(Kept).Tail();

    private Started Start(int port, bool unseen = false, params string[] more) => Run(unseen,
        ["--sim", "fake", "--fixture", Path.Combine(AppContext.BaseDirectory, "fixtures", "example-flight.jsonl"), "--port", $"{port}", "--data", Data, .. more]);

    private Started Run(bool unseen, params string[] args)
    {
        var orders = Directory.CreateDirectory(Path.Combine(_folder.Path, $"orders-{_starts.Count}")).FullName;
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "WayPoint.WindowRounds.exe"))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var arg in new[] { "hidden", Path.Combine(AppContext.BaseDirectory, "WayPoint.App.exe") }.Concat(args)) start.ArgumentList.Add(arg);
        start.Environment[UnseenWindows.Variable] = unseen ? "1" : UnseenWindows.Drawn;
        start.Environment["DOTNET_STARTUP_HOOKS"] = Path.Combine(AppContext.BaseDirectory, "WayPoint.WindowRounds.dll");
        start.Environment["WAYPOINT_TEST_ORDERS"] = orders;
        var started = new Started(start, orders);
        _starts.Add(started);
        return started;
    }

    private static string? Registered()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"Software\Classes\AppUserModelId\{WindowsToasts.AppId}");
        return key?.GetValue("IconUri") as string;
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static Task AppSeen(Started start) => DesktopRig.Until(() => start.Moments.Any(m => m.App), "wayPoint's window");
    private static Task SplashSeen(Started start) => DesktopRig.Until(() => start.Moments.Any(m => m.Splash), "the splash");

    private static async Task End(Started start)
    {
        start.Order("end");
        Assert.Equal(0, await start.Ended());
    }

    /// <summary>A failure says what the program wrote, as its folder is gone after the test.</summary>
    private async Task WithLog(Func<Task> test)
    {
        try { await test(); }
        catch (Exception e) { throw new InvalidOperationException($"{e.Message}\nThe program's log:\n{Log}", e); }
    }

    [RuntimeFact]
    public Task A_start_shows_the_splash_first_and_then_the_window_with_its_page() => WithLog(async () =>
    {
        var registered = Registered();
        var start = Start(FreePort());
        await AppSeen(start);
        await DesktopRig.Until(() => !start.Moments[^1].Splash, "the splash to go");
        await Task.Delay(300);
        // The pilot's own wayPoint keeps its entry in Windows: these starts write none.
        Assert.Equal(registered, Registered());
        var moments = start.Moments;
        var (first, last, app) = (moments.First(m => m.Splash).At, moments.Last(m => m.Splash).At, moments.First(m => m.App).At);
        Assert.True(first < app);
        // The window comes, then the splash goes, with its fade and for good.
        Assert.True(last - app <= 400 + Splash.FadesOut.TotalMilliseconds, $"the splash stood {last - app:0} ms beside the window");
        // Between the two the screen is never empty. The watcher asks window after window, so one look may miss the change-over
        // itself; two looks after each other with neither are a gap. Counted in looks: how long one takes is the PC's load.
        var change = moments.Where(m => m.At >= first && m.At <= app).ToList();
        Assert.DoesNotContain(change.Zip(change.Skip(1)), two => !two.First.Splash && !two.First.App && !two.Second.Splash && !two.Second.App);
        Assert.InRange(app - first, 650, 6_500);
        Assert.Contains(moments, m => m is { Splash: true, AppMade: true, App: false });
        // One entry in the taskbar and Alt+Tab at any time, the window's own.
        Assert.All(moments, m => Assert.Equal(m.AppMade ? ["wayPoint"] : [], m.Listed));
        Assert.DoesNotContain(moments.SkipWhile(m => m.At < app), m => !m.App);
        // The page says its theme when it is drawn. On a busy PC that can be after the splash's longest time, 6 s: a start
        // without the splash took 5.6 s. How long it takes is measured elsewhere (S1.21); here it has to come at all.
        string? Theme() => new WindowFile(Kept, _ => { }).Load()?.Theme;
        for (var clock = Stopwatch.StartNew(); Theme() is null && clock.Elapsed < TimeSpan.FromSeconds(12);) await Task.Delay(50);
        await End(start);
        Assert.DoesNotContain("start picture", Log);
        Assert.NotNull(Theme());
    });

    [RuntimeFact]
    public Task The_splash_fades_in_and_out_over_the_window_that_already_stands_under_it() => WithLog(async () =>
    {
        // A PC with Windows' "Animation effects" off has no fade: SplashTests holds that.
        if (Splash.Ask(_folder.Path, 0).Still) return;
        var start = Start(FreePort());
        await AppSeen(start);
        await DesktopRig.Until(() => !start.Moments[^1].Splash, "the splash to go");
        await End(start);
        var seen = start.Moments.Where(m => m.Splash).ToList();
        var before = seen.TakeWhile(m => !m.App).ToList();
        var under = seen.Skip(before.Count).Where(m => m.Opacity is not null).ToList();
        Assert.Equal(before.Select(m => m.Opacity).Order(), before.Select(m => m.Opacity));
        Assert.Contains(before, m => m.Opacity is > 0 and < 255);
        Assert.Contains(before, m => m.Opacity == 255);
        Assert.Contains(under, m => m.Opacity is > 0 and < 255);
        Assert.All(under, m => Assert.True(m.Over, $"{m}"));
        // S1-R2: the moments come in their order, and the window does not wait for the fade.
        var told = System.Text.RegularExpressions.Regex.Matches(Log, @"Start: ([a-z ]+) at ([0-9]+) ms\.")
            .Select(l => (Name: l.Groups[1].Value, At: int.Parse(l.Groups[2].Value))).ToList();
        StartMoment[] page = [StartMoment.FirstFrame, StartMoment.BrowserReady, StartMoment.BrowserInWindow, StartMoment.NavigationBegun, StartMoment.NavigationDone, StartMoment.PageDrawn, StartMoment.WindowShown];
        var names = page.Select(StartMoments.Name).ToList();
        Assert.Equal(names, told.Select(l => l.Name).Where(names.Contains));
        Assert.InRange(told.Single(l => l.Name == names[^1]).At - told.Single(l => l.Name == names[^2]).At, 0, Splash.FadesOut.TotalMilliseconds - 100);
    });

    /// <summary>D1-R1: what a start tells of its moments, and all else it writes, names no user and no address with a value.</summary>
    [RuntimeFact]
    public Task A_start_tells_its_moments_and_never_the_user_or_a_query() => WithLog(async () =>
    {
        const string user = "zorvakq";
        _data = Path.Combine(_folder.Path, "Users", user, "data");
        // The run before: its end is not mixed with this start's lines.
        new FileLog(Kept).Write("Stopped.");
        var start = Start(FreePort());
        await AppSeen(start);
        await DesktopRig.Until(() => Log.Contains("Start: page says it is drawn at ") && Log.Contains("Start: window shown at "), "the last moments");
        await End(start);
        var lines = Log.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        Assert.All(lines, l => Assert.DoesNotContain(user, l, StringComparison.OrdinalIgnoreCase));
        Assert.All(lines, l => Assert.DoesNotContain('?', l));
        var told = lines.Select(l => l[(l.IndexOf(' ') + 1)..]).Where(l => l.StartsWith("Start: ", StringComparison.Ordinal)).ToList();
        Assert.All(told, l => Assert.Matches(@"^Start: [a-z ]+( [0-9]+)? at [0-9]+ ms(, took [0-9]+ ms)?\.\z", l));
        foreach (var moment in Enum.GetValues<StartMoment>())
            Assert.Single(told, l => l.StartsWith($"Start: {StartMoments.Name(moment)} at ", StringComparison.Ordinal));
        Assert.Contains(told, l => l.StartsWith("Start: browser try 1 at ", StringComparison.Ordinal));
        Assert.Single(told, l => l.StartsWith("Start: cache cleared at ", StringComparison.Ordinal));
    });

    [RuntimeFact]
    public async Task A_test_run_shows_none_and_its_window_stays_unseen()
    {
        var start = Start(FreePort(), unseen: true);
        await DesktopRig.Until(() => start.Moments.Any(m => m.AppMade), "wayPoint's window");
        await Task.Delay(1500);
        Assert.DoesNotContain(start.Moments, m => m.Splash || m.App);
        await End(start);
    }

    [RuntimeFact]
    public async Task A_start_that_opens_no_window_shows_none()
    {
        var port = FreePort();
        var running = Start(port, unseen: true);
        await DesktopRig.Until(() => Log.Contains("Started at"), "the start");
        foreach (var (start, code) in new[]
        {
            // A second start of the same data folder, and one that wants a reset beside it.
            (Start(port), 0), (Start(port, more: "--reset"), 4),
            // A wrong option, and the runs of the updater's hooks that change nothing of the PC.
            (Run(false, "--nonsense", "1"), 2), (Run(false, "--veloapp-install", "1.0.0"), 0), (Run(false, "--veloapp-updated", "1.0.0"), 0), (Run(false, "--veloapp-obsolete", "1.0.0"), 0),
            // Another data folder on a port that is taken.
            (Run(false, "--sim", "fake", "--fixture", Path.Combine(AppContext.BaseDirectory, "fixtures", "example-flight.jsonl"), "--port", $"{port}", "--data", Data + "2"), 3),
        })
        {
            Assert.Equal(code, await start.Ended());
            Assert.NotEmpty(start.Moments);
            Assert.DoesNotContain(start.Moments, m => m.Splash);
        }
        await End(running);
    }

    [RuntimeFact]
    public async Task A_restart_after_a_reset_shows_none_while_it_waits_and_one_after()
    {
        Directory.CreateDirectory(Kept);
        new FolderReset(Kept).Ask(ResetKind.Settings);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Kept.ToUpperInvariant())))[..16];
        using var held = new ManualResetEventSlim();
        using var free = new ManualResetEventSlim();
        // The wayPoint that is closing: a mutex belongs to a thread.
        var old = new Thread(() =>
        {
            using var mutex = new Mutex(true, $@"Local\wayPoint-{key}", out _);
            held.Set();
            free.Wait();
            mutex.ReleaseMutex();
        }) { IsBackground = true };
        old.Start();
        held.Wait();
        var start = Start(FreePort());
        await Task.Delay(2500);
        Assert.NotEmpty(start.Moments);
        Assert.DoesNotContain(start.Moments, m => m.Splash || m.AppMade);
        free.Set();
        await AppSeen(start);
        await DesktopRig.Until(() => !start.Moments[^1].Splash, "the splash to go");
        var times = start.Moments.Zip(start.Moments.Skip(1), (a, b) => !a.Splash && b.Splash).Count(came => came);
        Assert.Equal(1, times);
        await End(start);
    }

    [RuntimeFact]
    public async Task An_exit_and_a_kill_while_it_stands_leave_nothing_and_the_next_start_is_normal()
    {
        var port = FreePort();
        var start = Start(port);
        await SplashSeen(start);
        start.Order("end");
        Assert.Equal(0, await start.Ended());
        Assert.Empty(start.Windows);

        start = Start(port);
        await SplashSeen(start);
        await Task.Delay(300);
        using (var program = start.Program) program.Kill();
        await start.Ended();
        Assert.DoesNotContain(start.Windows, w => w.Title == Splash.Title);
        var file = Path.Combine(Kept, "window.json");
        if (File.Exists(file)) Assert.NotNull(new WindowFile(Kept, _ => { }).Load());

        start = Start(port);
        await AppSeen(start);
        await DesktopRig.Until(() => start.SplashWindow is null, "the splash to go");
        Assert.DoesNotContain(start.Windows, w => w.Seen && w.Title is not ("" or "wayPoint") && w.Listed);
        await End(start);
    }

    [RuntimeFact]
    public async Task A_press_and_a_second_start_while_it_stands_show_the_window()
    {
        var port = FreePort();
        var start = Start(port);
        await SplashSeen(start);
        var splash = start.SplashWindow!;
        DesktopRig.PostMessage(splash.Handle, 0x0201, 1, 0x00100010);
        await DesktopRig.Until(() => start.SplashWindow is null, "the splash to go");
        await AppSeen(start);
        await End(start);

        start = Start(port);
        await SplashSeen(start);
        var second = Start(port);
        Assert.Equal(0, await second.Ended());
        await AppSeen(start);
        await DesktopRig.Until(() => start.SplashWindow is null, "the splash to go");
        Assert.DoesNotContain(second.Moments, m => m.Splash);
        await End(start);
    }

    [RuntimeFact]
    public async Task A_crash_while_it_stands_ends_it()
    {
        var start = Start(FreePort());
        await SplashSeen(start);
        start.Order("crash");
        Assert.Equal(unchecked((int)0xE0434352), await start.Ended());
        Assert.DoesNotContain(start.Windows, w => w.Title == Splash.Title);
        Assert.Contains("Crashed: System.InvalidOperationException: example crash", Log);
    }

    /// <summary>The updater's hooks run before anything else: the splash's one call stands behind them, the instance and the refused reset.</summary>
    [Fact]
    public void The_splash_begins_after_the_hooks_and_the_one_instance_and_before_the_reset()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "WayPoint.slnx"))) root = root.Parent;
        var source = File.ReadAllText(Path.Combine(root.FullName, "src", "WayPoint.App", "Program.cs"));
        var places = new[] { "OnBeforeUninstallFastCallback", ".Run();", "AppOptions.Parse(", "WaitedFor(mutex)", "return Fail(4,", "second.Ask();", "SetHighDpiMode", "Splash.Begin(", "reset.RunPending()", "new ReopeningStore(" }
            .Select(text => source.IndexOf(text, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, places);
        Assert.Equal(places.Order(), places);
        Assert.Single(source.Split("Splash.Begin(").Skip(1));
    }
}
