using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using WayPoint.App;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>A real window of the program on a UI thread of its own, and what it told and opened.</summary>
internal sealed class DesktopRig : IDisposable
{
    private readonly TempFolder _folder = new(browser: true);
    public UiThread Ui { get; } = new();
    public RecordingUrlOpener Opener { get; } = new();
    public List<string> Log { get; } = [];
    public List<string> Told { get; } = [];
    public int Browser;
    private readonly List<DesktopWindow> _windows = [];

    public string Folder => _folder.Path;

    /// <summary>"Close to the tray", what is asked when it is off, and how often wayPoint was to end. Set before the window is made.</summary>
    public bool ToTray = true;
    public Func<Task<bool>> UnderWay = () => Task.FromResult(false);
    public int Exits;

    public DesktopWindow Make(Uri address, Func<string>? runtime = null)
    {
        var window = new DesktopWindow(address, _folder.Path, Ui.Post, Opener, localOnly: true,
            line => { lock (Log) Log.Add(line); }, text => { lock (Told) Told.Add(text); }, () => Interlocked.Increment(ref Browser), runtime)
            { ToTray = () => ToTray, UnderWay = () => UnderWay(), Exit = () => Interlocked.Increment(ref Exits) };
        _windows.Add(window);
        return window;
    }

    public T On<T>(Func<T> work) => Ui.Run(work);
    public void On(Action work) => Ui.Run(() => { work(); return 0; });

    public IntPtr Handle(DesktopWindow window) => On(() => window.Handle);
    public Form Form(DesktopWindow window) => On(() => (Form)Control.FromHandle(window.Handle)!);

    public static async Task Until(Func<bool> done, string what)
    {
        var until = DateTime.UtcNow + Support.Hung;
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, $"waited too long: {what}");
            await Task.Delay(50);
        }
    }

    /// <summary>Waits until the page answers this with true.</summary>
    public static async Task Page(DesktopWindow window, string js)
    {
        var until = DateTime.UtcNow + Support.Hung;
        while (await window.ScriptAsync(js) != "true")
        {
            Assert.True(DateTime.UtcNow < until, $"the page never said: {js}");
            await Task.Delay(50);
        }
    }

    /// <summary>Opens and waits for a page of the address.</summary>
    public async Task<DesktopWindow> Opened(Uri address)
    {
        var window = Make(address);
        window.Open();
        await Page(window, $"location.port === '{address.Port}' && document.readyState === 'complete'");
        return window;
    }

    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    public static extern bool IsZoomed(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLong(IntPtr window, int index);

    public static bool Topmost(IntPtr window) => (GetWindowLong(window, -20).ToInt64() & 8) != 0;

    /// <summary>As when Windows does it by itself: the program is not told.</summary>
    public static void Place(IntPtr window, bool onTop)
    {
        // Windows may ignore "on top" alone.
        SetWindowPos(window, -2, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
        if (onTop) SetWindowPos(window, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint how);

    /// <summary>As the X or Alt+F4.</summary>
    public async Task PressClose(DesktopWindow window)
    {
        var handle = Handle(window);
        PostMessage(handle, 0x0112, 0xF060, IntPtr.Zero);
        await Until(() => !IsWindowVisible(handle), "the window to hide");
    }

    public void Minimise(DesktopWindow window)
    {
        var form = Form(window);
        On(() => form.WindowState = FormWindowState.Minimized);
    }

    public void Dispose()
    {
        On(() => { foreach (var window in _windows) window.Dispose(); });
        Ui.Dispose();
        _folder.Dispose();
    }
}

[Collection(WebView2Tests.Shown)]
public sealed class DesktopWindowTests : IDisposable
{
    private readonly DesktopRig _rig = new();
    public void Dispose() => _rig.Dispose();

    [RuntimeFact]
    public async Task It_opens_on_its_address_with_its_own_profile()
    {
        await using var pages = await LocalPages.Start();
        var window = await _rig.Opened(pages.Origin);
        var handle = _rig.Handle(window);
        Assert.True(DesktopRig.IsWindowVisible(handle));
        Assert.True(window.OnScreen);
        Assert.Equal("wayPoint", _rig.On(() => _rig.Form(window).Text));
        Assert.Equal("\"wayPoint-window\"", await window.ScriptAsync("navigator.userAgent"));
        Assert.True(Directory.Exists(Path.Combine(_rig.Folder, "app-profile")));
        Assert.False(Directory.Exists(Path.Combine(_rig.Folder, "window-profile")));
        Assert.Equal(0, _rig.Browser);
    }

    /// <summary>C1-R1: with "Close to the tray" off a close hides the window while something is under way, and ends wayPoint only without it.</summary>
    [RuntimeFact]
    public async Task With_the_tray_off_a_close_ends_wayPoint_only_when_nothing_is_under_way()
    {
        const string Works = "wayPoint is still at work, so it keeps running in the tray. Exit from its icon there.";
        await using var pages = await LocalPages.Start();
        var window = await _rig.Opened(pages.Origin);
        async Task Again()
        {
            window.Open();
            await DesktopRig.Until(() => window.OnScreen, "back");
        }
        // The switch and what is under way are asked at each close, never before.
        _rig.ToTray = false;
        _rig.UnderWay = () => Task.FromResult(true);
        for (var i = 0; i < 2; i++)
        {
            await _rig.PressClose(window);
            await DesktopRig.Until(() => _rig.Told.Count == 1, "the sentence");
            await Again();
        }
        Assert.Equal((0, Works), (_rig.Exits, Assert.Single(_rig.Told)));

        // An answer that does not come is no "nothing".
        _rig.UnderWay = () => Task.FromCanceled<bool>(new(true));
        await _rig.PressClose(window);
        await DesktopRig.Until(() => _rig.Log.Count == 1, "the line");
        Assert.Equal((0, "Closing the window: whether something is under way is not known (TaskCanceledException)."), (_rig.Exits, _rig.Log.Single()));
        await Again();

        // Opened again before the answer is there: the pilot wants it.
        var answer = new TaskCompletionSource<bool>();
        _rig.UnderWay = () => answer.Task;
        await _rig.PressClose(window);
        await Again();
        answer.SetResult(false);
        await Task.Delay(300);
        Assert.Equal(0, _rig.Exits);

        _rig.UnderWay = () => Task.FromResult(false);
        await _rig.PressClose(window);
        await DesktopRig.Until(() => _rig.Exits == 1, "the end");
        Assert.Single(_rig.Told);
        await Again();

        // On again: as ever, and its own sentence once.
        _rig.ToTray = true;
        await _rig.PressClose(window);
        Assert.Equal((1, "wayPoint keeps running in the tray and goes on tracking. Open it or exit from its icon there."), (_rig.Exits, _rig.Told[^1]));
    }

    /// <summary>An update and Windows end it as they end every window: nothing in it holds them.</summary>
    [RuntimeFact]
    public async Task The_question_before_an_exit_keeps_wayPoint_open_by_every_key_and_holds_no_end()
    {
        foreach (var (press, exits) in new (Action<Form>, bool?)[]
        {
            (f => f.AcceptButton!.PerformClick(), false), (f => f.CancelButton!.PerformClick(), false), (f => f.Close(), false),
            (f => Buttons(f).Single(b => b.Text == "Exit wayPoint").PerformClick(), true),
            // Windows asks whether it may close, then closes.
            (f => { DesktopRig.PostMessage(f.Handle, 0x11, 0, 0); DesktopRig.PostMessage(f.Handle, 0x10, 0, 0); }, null),
        })
        {
            var asked = Task.Run(() => _rig.On(() => ExitWindow.Ask(["What came after is lost."])));
            Form? Found() => Application.OpenForms.OfType<ExitWindow>().FirstOrDefault(f => f.Visible);
            await DesktopRig.Until(() => Found() is not null, "the question");
            var form = Found()!;
            form.Invoke(() =>
            {
                Assert.Equal(["Exit wayPoint?", "What came after is lost."], All(form).OfType<Label>().Select(l => l.Text));
                Assert.Equal(["Keep wayPoint open", "Exit wayPoint"], Buttons(form).Select(b => b.Text));
                Assert.All(Buttons(form), b => Assert.True(form.ClientRectangle.Contains(form.RectangleToClient(b.RectangleToScreen(b.ClientRectangle)))));
                press(form);
            });
            Assert.Equal(exits, await asked.WaitAsync(Support.Hung));
        }
        static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(k => All(k).Prepend(k));
        static IEnumerable<Button> Buttons(Control c) => All(c).OfType<Button>();
    }

    [RuntimeFact]
    public async Task The_question_before_an_exit_is_on_top_though_Windows_ignored_it_at_first()
    {
        var form = _rig.On(() =>
        {
            var question = new ExitWindow(["What came after is lost."], dark: true);
            question.VisibleChanged += (_, _) => { if (question.Visible) DesktopRig.Place(question.Handle, onTop: false); };
            question.Show();
            return question;
        });
        var handle = _rig.On(() => form.Handle);
        await DesktopRig.Until(() => DesktopRig.Topmost(handle), "the question on top");
        _rig.On(form.Dispose);
    }

    /// <summary>C2.4: a notification pressed while the first window is still loading, as after a start in the tray, opens what it is about.</summary>
    [RuntimeFact]
    public async Task What_the_page_is_told_waits_until_it_is_drawn()
    {
        const string Page = """
            <!doctype html><p>page</p><script>
            var told = [];
            setTimeout(function () {
              chrome.webview.addEventListener('message', function (e) { told.push(e.data.id); });
              document.documentElement.setAttribute('data-drawn', '');
            }, 1500);
            </script>
            """;
        await using var pages = await LocalPages.Start(_ => Page);
        var window = _rig.Make(pages.Origin);
        // Nothing was opened: nothing is kept for later.
        window.Tell("""{"open":"debrief","id":"none"}""");
        window.Open();
        window.Tell("""{"open":"debrief","id":"first"}""");
        window.Tell("""{"open":"debrief","id":"last"}""");
        await DesktopRig.Page(window, "told.join() === 'last'");
        // A page that is there hears it at once, and nothing twice.
        window.Tell("""{"open":"debrief","id":"next"}""");
        await DesktopRig.Page(window, "told.join() === 'last,next'");
        Assert.Empty(_rig.Log);
    }

    [RuntimeFact]
    public async Task Open_shows_the_same_window_again_after_minimise_and_close()
    {
        await using var pages = await LocalPages.Start();
        var window = await _rig.Opened(pages.Origin);
        var handle = _rig.Handle(window);
        await window.ScriptAsync("window.kept = 1");
        var normal = _rig.On(() => _rig.Form(window).Bounds);

        _rig.Minimise(window);
        await DesktopRig.Until(() => !window.OnScreen, "off the screen");
        window.Open();
        await DesktopRig.Until(() => window.OnScreen, "back");
        Assert.Equal(normal, _rig.On(() => _rig.Form(window).Bounds));

        await _rig.PressClose(window);
        Assert.False(window.OnScreen);
        window.Open();
        await DesktopRig.Until(() => window.OnScreen, "back from the tray");
        Assert.Equal(handle, _rig.Handle(window));
        Assert.Equal("1", await window.ScriptAsync("window.kept"));
        Assert.Equal(normal, _rig.On(() => _rig.Form(window).Bounds));

        _rig.On(() => _rig.Form(window).WindowState = FormWindowState.Maximized);
        _rig.Minimise(window);
        window.Open();
        await DesktopRig.Until(() => window.OnScreen, "back");
        Assert.True(DesktopRig.IsZoomed(handle));
        // Minimised and then closed to the tray comes back the same way.
        _rig.Minimise(window);
        DesktopRig.PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero);
        await DesktopRig.Until(() => !DesktopRig.IsWindowVisible(handle), "hidden");
        window.Open();
        await DesktopRig.Until(() => window.OnScreen, "back");
        Assert.True(DesktopRig.IsZoomed(handle));
        _rig.On(() => _rig.Form(window).WindowState = FormWindowState.Normal);
        Assert.Equal(normal, _rig.On(() => _rig.Form(window).Bounds));
    }

    [RuntimeFact]
    public async Task A_close_only_hides_and_is_told_once_and_the_programs_end_is_not_cancelled()
    {
        await using var pages = await LocalPages.Start();
        var window = await _rig.Opened(pages.Origin);
        await _rig.PressClose(window);
        Assert.Equal("1", await window.ScriptAsync("1"));
        window.Open();
        await DesktopRig.Until(() => window.OnScreen, "back");
        // As another program closes it.
        DesktopRig.PostMessage(_rig.Handle(window), 0x0010, IntPtr.Zero, IntPtr.Zero);
        await DesktopRig.Until(() => !window.OnScreen, "hidden");
        Assert.Equal(["wayPoint keeps running in the tray and goes on tracking. Open it or exit from its icon there."], _rig.Told);
        _rig.On(window.Dispose);

        var second = await _rig.Opened(pages.Origin);
        await _rig.PressClose(second);
        Assert.Single(_rig.Told);
        second.Open();
        await DesktopRig.Until(() => second.OnScreen, "back");
        var form = _rig.Form(second);
        // Also where a close asks about an open report before it ends wayPoint.
        _rig.ToTray = false;
        foreach (var reason in new[] { CloseReason.ApplicationExitCall, CloseReason.WindowsShutDown })
        {
            var closing = new FormClosingEventArgs(reason, false);
            _rig.On(() => typeof(Form).GetMethod("OnFormClosing", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [closing]));
            Assert.False(closing.Cancel);
        }
        Assert.Equal((0, 0), (_rig.Browser, _rig.Exits));
    }

    [RuntimeFact]
    public async Task The_browsers_helpers_are_off()
    {
        await using var pages = await LocalPages.Start();
        var window = await _rig.Opened(pages.Origin);
        var settings = _rig.On(() => window.BrowserSettings)!;
        Assert.Equal(11, settings.Count);
        Assert.All(settings, s => Assert.False(s.Value, s.Key));
        Assert.Equal("\"denied\"", await Permission(window));
    }

    private static async Task<string> Permission(DesktopWindow window)
    {
        await window.ScriptAsync("window.permission = ''; Notification.requestPermission().then(function (r) { permission = r; }); 1");
        await DesktopRig.Page(window, "window.permission !== ''");
        return await window.ScriptAsync("window.permission");
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "WayPoint.slnx"))) folder = folder.Parent;
        return folder!.FullName;
    }

    [RuntimeFact]
    public async Task The_bar_and_the_empty_browser_have_the_pages_background()
    {
        await using var host = await Host.Start(new QuietSource(), Path.Combine(AppContext.BaseDirectory, "page"));
        var window = await _rig.Opened(host.Address);
        var (bar, browser) = _rig.On(() => (window.BarInUse!.Back, window.BrowserColour!.Value));
        var page = await window.ScriptAsync("getComputedStyle(document.body).backgroundColor");
        Assert.Equal($"\"rgb({bar.R}, {bar.G}, {bar.B})\"", page);
        Assert.Equal(bar.ToArgb(), browser.ToArgb());
    }

    [RuntimeFact]
    public async Task Full_screen_covers_the_screen_and_gives_the_window_back()
    {
        await using var pages = await LocalPages.Start();
        var window = await _rig.Opened(pages.Origin);
        var form = _rig.Form(window);
        var before = _rig.On(() => form.Bounds);
        var page = _rig.On(() => window.PageBounds!.Value);
        Assert.True(page.Top > 0);
        _rig.On(window.ToggleFullScreen);
        var (bounds, screen, inside, client) = _rig.On(() => (form.Bounds, Screen.FromControl(form).Bounds, window.PageBounds!.Value, form.ClientRectangle));
        Assert.Equal(screen, bounds);
        Assert.Equal(screen.Size, client.Size);
        Assert.Equal(client, inside);
        Assert.All(_rig.On(() => form.Controls.OfType<Button>().ToList()), b => Assert.False(_rig.On(() => b.Visible)));
        _rig.On(window.ToggleFullScreen);
        Assert.Equal(before, _rig.On(() => form.Bounds));
        Assert.Equal(page, _rig.On(() => window.PageBounds!.Value));
        Assert.Equal(["Close", "Full screen", "Minimise"], _rig.On(() => form.Controls.OfType<Button>().Where(b => b.Visible).Select(b => b.AccessibleName!).Order().ToList()));

        _rig.On(() => form.WindowState = FormWindowState.Maximized);
        _rig.On(window.ToggleFullScreen);
        Assert.Equal(screen, _rig.On(() => form.Bounds));
        _rig.On(window.ToggleFullScreen);
        Assert.True(_rig.On(() => form.WindowState == FormWindowState.Maximized));
        _rig.On(() => form.WindowState = FormWindowState.Normal);
        Assert.Equal(before, _rig.On(() => form.Bounds));
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr Ask(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [RuntimeFact]
    public async Task Windows_is_told_that_the_bar_is_the_caption_and_its_top_resizes()
    {
        await using var pages = await LocalPages.Start();
        var window = await _rig.Opened(pages.Origin);
        var form = _rig.Form(window);
        // The answer to WM_NCHITTEST at a point of the form's own area.
        int Hit(int x, int y) => _rig.On(() =>
        {
            var at = form.PointToScreen(new Point(x, y));
            return (int)Ask(form.Handle, 0x84, IntPtr.Zero, (at.Y << 16) | (at.X & 0xFFFF));
        });
        var bar = _rig.On(() => window.PageBounds!.Value.Top);
        var width = _rig.On(() => form.ClientSize.Width);
        Assert.Equal(12, Hit(width / 2, 0));
        Assert.Equal(13, Hit(1, 0));
        Assert.Equal(2, Hit(width / 4, bar / 2));
        Assert.Equal(1, Hit(width / 4, bar + 40));
        _rig.On(window.ToggleFullScreen);
        Assert.Equal(1, Hit(width / 4, 0));
    }

    [RuntimeFact]
    public async Task The_next_window_has_the_size_and_full_screen_of_the_last()
    {
        await using var pages = await LocalPages.Start();
        var first = await _rig.Opened(pages.Origin);
        var form = _rig.Form(first);
        var wanted = _rig.On(() =>
        {
            var work = Screen.FromControl(form).WorkingArea;
            var size = new Size(Math.Min(form.MinimumSize.Width + 40, work.Width), Math.Min(form.MinimumSize.Height + 20, work.Height));
            return form.Bounds = new Rectangle(new(work.X + (work.Width - size.Width) / 2, work.Y + (work.Height - size.Height) / 2), size);
        });
        _rig.On(first.ToggleFullScreen);
        _rig.Minimise(first);
        DesktopRig.PostMessage(_rig.Handle(first), 0x0010, IntPtr.Zero, IntPtr.Zero);
        await DesktopRig.Until(() => !DesktopRig.IsWindowVisible(_rig.Handle(first)), "hidden");
        _rig.On(first.Dispose);

        var second = await _rig.Opened(pages.Origin);
        var again = _rig.Form(second);
        Assert.True(_rig.On(() => second.FullScreen));
        Assert.Equal(_rig.On(() => Screen.FromControl(again).Bounds), _rig.On(() => again.Bounds));
        _rig.On(second.ToggleFullScreen);
        Assert.Equal(wanted, _rig.On(() => again.Bounds));
    }

    [RuntimeTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_next_window_is_maximised_as_the_last_and_restores_to_its_size(bool full)
    {
        await using var pages = await LocalPages.Start();
        var first = await _rig.Opened(pages.Origin);
        var form = _rig.Form(first);
        var normal = _rig.On(() => form.Bounds);
        _rig.On(() => form.WindowState = FormWindowState.Maximized);
        if (full) _rig.On(first.ToggleFullScreen);
        _rig.On(first.Dispose);

        var second = await _rig.Opened(pages.Origin);
        var again = _rig.Form(second);
        Assert.Equal(full, _rig.On(() => second.FullScreen));
        if (full) _rig.On(second.ToggleFullScreen);
        Assert.True(DesktopRig.IsZoomed(_rig.Handle(second)));
        _rig.On(() => again.WindowState = FormWindowState.Normal);
        Assert.Equal(normal, _rig.On(() => again.Bounds));
    }

    [RuntimeTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task A_window_left_beyond_every_screen_comes_back_from_full_screen_and_on_Open(bool full, bool snapped)
    {
        await using var pages = await LocalPages.Start();
        var window = await _rig.Opened(pages.Origin);
        var form = _rig.Form(window);
        var size = _rig.On(() => form.Size);
        // The page's own area: Windows' side borders are invisible, so their touch of a screen shows the pilot nothing.
        bool OnAScreen() => _rig.On(() =>
        {
            var client = form.RectangleToScreen(form.ClientRectangle);
            return Screen.AllScreens.Any(s => Rectangle.Intersect(s.WorkingArea, client).Width >= 100);
        });
        // As a screen that was unplugged leaves it: snapped beside the edge it shared, the border reaches over it.
        void Away() => _rig.On(() =>
        {
            var last = Screen.AllScreens.MaxBy(s => s.Bounds.Right)!.Bounds;
            form.Location = snapped ? new Point(last.Right - 7, last.Top + 100) : new Point(30000, 100);
        });

        if (full)
        {
            Away();
            _rig.On(window.ToggleFullScreen);
            _rig.On(window.ToggleFullScreen);
        }
        else
        {
            await _rig.PressClose(window);
            Away();
            window.Open();
            await DesktopRig.Until(() => window.OnScreen, "back");
        }

        Assert.True(OnAScreen(), _rig.On(() => form.Bounds.ToString()));
        Assert.Equal(size, _rig.On(() => form.Size));
    }

    [RuntimeFact]
    public async Task Another_address_goes_to_the_browser_or_nowhere_and_the_page_stays()
    {
        await using var pages = await LocalPages.Start(_ => "<!doctype html><a href='https://example.invalid/out'>out</a>");
        await using var other = await LocalPages.Start();
        var window = await _rig.Opened(pages.Origin);
        await window.ScriptAsync("window.kept = 1; document.querySelector('a').click()");
        await DesktopRig.Until(() => _rig.Opener.Clicked.Count > 0, "the link at the opener");
        await Task.Delay(500);
        Assert.Equal(new Uri("https://example.invalid/out"), Assert.Single(_rig.Opener.Clicked));
        foreach (var address in new[] { "http://example.invalid/", "file:///C:/Windows/win.ini", other.Origin.ToString(), "custom-thing:x" })
        {
            await window.ScriptAsync($"setTimeout(function () {{ location.href = '{address}'; }}, 50)");
            await Task.Delay(500);
            Assert.Equal("1", await window.ScriptAsync("window.kept"));
        }
        foreach (var address in new[] { "/again", "http://example.invalid/" })
            Assert.Equal("\"null\"", await window.ScriptAsync($"String(window.open('{address}'))"));
        await window.ScriptAsync($"var f = document.createElement('iframe'); f.src = '{other.Origin}'; document.body.appendChild(f); 1");
        await Task.Delay(500);
        Assert.Equal("1", await window.ScriptAsync("window.kept"));
        Assert.Single(_rig.Opener.Clicked);
        Assert.Equal(0, _rig.Browser);
    }

    [RuntimeFact]
    public async Task Without_the_runtime_the_page_opens_in_the_browser_and_is_said_once()
    {
        await using var pages = await LocalPages.Start();
        var window = _rig.Make(pages.Origin, () => throw new FileNotFoundException());
        window.Open();
        await DesktopRig.Until(() => _rig.Browser == 1, "the browser");
        window.Open();
        await DesktopRig.Until(() => _rig.Browser == 2, "the browser again");
        Assert.Equal(IntPtr.Zero, _rig.Handle(window));
        Assert.Equal(["wayPoint's own window can't be used (FileNotFoundException): the page opens in your browser."], _rig.Log);
        Assert.Equal(["wayPoint can't use its own window. The page opens in your browser."], _rig.Told);
    }

    [RuntimeFact]
    public async Task A_first_page_that_does_not_load_opens_the_browser()
    {
        // No page is served there: the answer is 404.
        await using var host = await Host.Start(new QuietSource());
        var window = _rig.Make(host.Address);
        window.Open();
        await DesktopRig.Until(() => _rig.Browser == 1, "the browser");
        await DesktopRig.Until(() => _rig.Handle(window) == IntPtr.Zero, "the window to go");
        Assert.Single(_rig.Log, l => l.StartsWith("wayPoint's own window can't be used (", StringComparison.Ordinal));
    }

    [RuntimeTheory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task A_crash_opens_the_browser_unless_the_window_was_closed_to_the_tray(bool closed, int opened)
    {
        await using var pages = await LocalPages.Start();
        var window = await _rig.Opened(pages.Origin);
        if (closed) await _rig.PressClose(window);
        // The window's own browser process, by its id.
        using (var browser = Process.GetProcessById((int)_rig.On(() => window.BrowserProcessId))) browser.Kill();
        await DesktopRig.Until(() => _rig.Handle(window) == IntPtr.Zero, "the window to go");
        await DesktopRig.Until(() => _rig.Log.Count == 1, "the line");
        Assert.Equal(opened, _rig.Browser);
        window.Open();
        await DesktopRig.Page(window, $"location.port === '{pages.Origin.Port}'");
        Assert.True(window.OnScreen);
        Assert.Equal(opened, _rig.Browser);
    }

    [RuntimeFact]
    public async Task Disposing_while_the_browser_starts_leaves_no_window_and_opens_no_browser()
    {
        await using var pages = await LocalPages.Start();
        var window = _rig.Make(pages.Origin);
        window.Open();
        var handle = _rig.Handle(window);
        Assert.NotEqual(IntPtr.Zero, handle);
        _rig.On(window.Dispose);
        _rig.On(window.Dispose);
        await Task.Delay(3000);
        Assert.False(DesktopRig.IsWindowVisible(handle));
        window.Open();
        await Task.Delay(200);
        Assert.Equal(IntPtr.Zero, _rig.Handle(window));
        Assert.Equal(0, _rig.Browser);
        Assert.Empty(_rig.Log);
    }

    [RuntimeFact]
    public async Task Keep_on_top_holds_for_a_window_made_later_and_is_taken_back()
    {
        await using var pages = await LocalPages.Start();
        var window = _rig.Make(pages.Origin);
        window.KeepOnTop(true);
        window.Open();
        await DesktopRig.Until(() => window.OnScreen, "shown");
        var handle = _rig.Handle(window);
        Assert.True(DesktopRig.Topmost(handle));
        window.KeepOnTop(false);
        await DesktopRig.Until(() => !DesktopRig.Topmost(handle), "not on top");
        window.KeepOnTop(true);
        await DesktopRig.Until(() => DesktopRig.Topmost(handle), "on top");
        _rig.On(() => window.ToggleFullScreen());
        Assert.True(DesktopRig.Topmost(handle));
        _rig.On(() => window.ToggleFullScreen());
        Assert.True(DesktopRig.Topmost(handle));
    }

    [RuntimeFact]
    public async Task A_window_that_Windows_took_off_the_top_comes_back_there_and_takes_no_focus()
    {
        await using var pages = await LocalPages.Start();
        var window = _rig.Make(pages.Origin);
        window.KeepOnTop(true);
        window.Open();
        await DesktopRig.Until(() => window.OnScreen, "shown");
        var form = _rig.Form(window);
        var activated = 0;
        var other = _rig.On(() =>
        {
            var front = new Form { ShowInTaskbar = false };
            UnseenWindows.Apply(front);
            front.Show();
            front.Activate();
            form.Activated += (_, _) => activated++;
            DesktopRig.Place(form.Handle, onTop: false);
            return front;
        });
        Assert.False(DesktopRig.Topmost(form.Handle));
        foreach (var on in new[] { true, false, true })
        {
            window.KeepOnTop(on);
            await DesktopRig.Until(() => DesktopRig.Topmost(form.Handle) == on, $"on top: {on}");
        }
        Assert.Equal(0, _rig.On(() => activated));
        _rig.On(other.Dispose);
    }

    /// <summary>The tests without the real browser: they run beside all others.</summary>
    public sealed class WithoutBrowser
    {
        [Theory]
        [InlineData(true, "copy,paste")]
        [InlineData(false, "")]
        public void Only_copy_and_paste_stay_in_a_field_and_nothing_elsewhere(bool editable, string kept)
        {
            string[] names = ["back", "undo", "copy", "separator", "paste", "pasteAndMatchStyle", "selectAll", "inspectElement"];
            Assert.Equal(kept, string.Join(',', DesktopWindow.MenuKept(editable, names).Select(i => names[i])));
        }

        [Fact]
        public void The_bar_colours_are_pinned()
        {
            // The page's ground on a phone's home screen has the dark one too: src/web/src/icons.test.ts.
            Assert.Equal([0x0B0D10, 0xECEEF1, 0x23272E, 0x2A2F37], Colours(BarColours.Dark));
            Assert.Equal([0xF3F5F8, 0x15171B, 0xDCDFE4, 0xDCDFE4], Colours(BarColours.Light));
            static int[] Colours(BarColours.Set set) => [.. new[] { set.Back, set.Text, set.Hover, set.Line }.Select(c => c.ToArgb() & 0xFFFFFF)];
        }

        [Theory]
        [InlineData("http://127.0.0.1:9317/", "http://127.0.0.1:9317/x?y#z", PageVerdict.Load)]
        [InlineData("http://localhost:9317/", "http://LOCALHOST:9317/", PageVerdict.Load)]
        [InlineData("http://[::1]:9317/", "http://[::1]:9317/assets/a.js", PageVerdict.Load)]
        [InlineData("http://127.0.0.1:9317/", "http://localhost:9317/", PageVerdict.Refuse)]
        [InlineData("http://127.0.0.1:9317/", "http://127.0.0.1.example.invalid:9317/", PageVerdict.Refuse)]
        [InlineData("http://127.0.0.1:9317/", "http://user@127.0.0.1:9317/", PageVerdict.Refuse)]
        [InlineData("http://127.0.0.1:9317/", "http://127.0.0.1:9318/", PageVerdict.Refuse)]
        [InlineData("http://127.0.0.1:9317/", "file:///C:/x", PageVerdict.Refuse)]
        [InlineData("http://127.0.0.1:9317/", "about:blank", PageVerdict.Refuse)]
        [InlineData("http://127.0.0.1:9317/", "https://example.invalid/", PageVerdict.Browser)]
        [InlineData("http://127.0.0.1:9317/", "https://user@example.invalid/", PageVerdict.Refuse)]
        [InlineData("http://127.0.0.1:9317/", "https://127.0.0.1:9317/", PageVerdict.Browser)]
        public void Only_the_own_address_is_loaded(string own, string address, PageVerdict verdict) =>
            Assert.Equal(verdict, DesktopWindow.Verdict(new Uri(own), new Uri(address)));
    }
}
