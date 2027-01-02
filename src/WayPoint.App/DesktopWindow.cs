using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>The window's bar in the page's own colours, so the two read as one surface.</summary>
internal static class BarColours
{
    public sealed record Set(Color Back, Color Text, Color Hover, Color Line);

    public static Set Dark { get; } = new(Rgb(0x0B0D10), Rgb(0xECEEF1), Rgb(0x23272E), Rgb(0x2A2F37));
    public static Set Light { get; } = new(Rgb(0xF3F5F8), Rgb(0x15171B), Rgb(0xDCDFE4), Rgb(0xDCDFE4));

    private static Color Rgb(int value) => Color.FromArgb(unchecked((int)0xFF000000) | value);
}

/// <summary>
/// The program's own window: wayPoint's page and nothing else, with a bar of its own. Everything of the window happens
/// on the UI thread, reached through <c>post</c>. When the window can't be used the page opens in the browser.
/// </summary>
public sealed class DesktopWindow : IDisposable
{
    public const string ProfileName = "app-profile";
    /// <summary>What the window's browser calls itself: the server tells its socket from a browser's by it.</summary>
    public const string UserAgent = "wayPoint-window";

    /// <summary>Nothing is dragged.</summary>
    private const string PageScript = """
        (function () {
          addEventListener('dragstart', function (e) { e.preventDefault(); }, true);
        })();
        """;

    /// <summary>
    /// Asked of the page while the splash stands, and again when the pilot leaves the window: whether it has drawn what the
    /// core told first, its theme and whether it moves less. Only the words of <see cref="Answers"/> count.
    /// </summary>
    private const string DrawnScript = """
        (function () {
          var root = document.documentElement, theme = root.getAttribute('data-wl-theme');
          if (!root.hasAttribute('data-drawn')) return 'waits';
          return (theme === 'dark' || theme === 'light' ? theme : 'none') + (root.getAttribute('data-motion') === 'reduced' ? ' less' : ' full');
        })();
        """;

    internal sealed record Drawn(string? Theme, bool LessMovement);

    private static readonly Dictionary<string, Drawn> Answers = new()
    {
        ["\"dark full\""] = new("dark", false), ["\"dark less\""] = new("dark", true),
        ["\"light full\""] = new("light", false), ["\"light less\""] = new("light", true),
        ["\"none full\""] = new(null, false), ["\"none less\""] = new(null, true),
    };

    /// <summary>What the page answered, or null: not drawn yet, or anything but the fixed words.</summary>
    internal static Drawn? Read(string? answer) => answer is not null && Answers.TryGetValue(answer, out var drawn) ? drawn : null;

    private readonly Uri _address;
    private readonly string _dataFolder;
    private readonly Action<Action> _post;
    private readonly IUrlOpener _opener;
    private readonly bool _localOnly;
    private readonly Action<string> _log, _tell;
    private readonly Action _browser;
    private readonly Func<string> _runtime;
    private readonly WindowFile _file;

    private AppForm? _form;
    private CoreWebView2Controller? _controller;
    private CoreWebView2? _core;
    private ulong? _first;
    private bool _firstDone;
    private bool _inTray, _toldTray, _toldFailure, _toldWork;
    private Drawn _look = new(null, false);
    /// <summary>The window is made, and stays unseen while the splash stands.</summary>
    private volatile bool _cloaked;
    private int _uiThread;
    /// <summary>What the page is told once it is drawn. On the UI thread only.</summary>
    private string? _toTell;
    private volatile bool _disposed, _onScreen, _onTop;
    /// <summary>The splash fades over the window. On the UI thread only.</summary>
    private bool _under;

    /// <param name="post">Runs an action on the UI thread without blocking.</param>
    /// <param name="localOnly">Nothing but the page's own host can be reached from the window.</param>
    /// <param name="tell">Says something to the pilot at the tray.</param>
    /// <param name="browser">Opens the page in the browser instead.</param>
    /// <param name="runtime">Stands in for the look for the browser's runtime, for a test.</param>
    public DesktopWindow(Uri address, string dataFolder, Action<Action> post, IUrlOpener opener, bool localOnly,
        Action<string> log, Action<string> tell, Action browser, Func<string>? runtime = null)
    {
        (_address, _dataFolder, _post, _opener, _localOnly) = (address, dataFolder, post, opener, localOnly);
        (_log, _tell, _browser) = (log, tell, browser);
        _runtime = runtime ?? (() => CoreWebView2Environment.GetAvailableBrowserVersionString());
        _file = new WindowFile(dataFolder, log);
    }

    /// <summary>The start picture, while the program starts; the first window waits unseen until its page is drawn.</summary>
    internal ISplash? Splash { get; init; }

    /// <summary>Hears the moments of the first window's start, for the log.</summary>
    internal StartMoments? Moments { get; init; }

    /// <summary>"Close to the tray". Off: closing the window ends wayPoint, unless something is under way.</summary>
    internal Func<bool> ToTray { get; init; } = () => true;

    /// <summary>Whether the end of wayPoint would cut a flight or a job of its own.</summary>
    internal Func<Task<bool>> UnderWay { get; init; } = () => Task.FromResult(true);

    /// <summary>Ends wayPoint, as the tray's Exit does.</summary>
    internal Action Exit { get; init; } = () => { };

    /// <summary>Whether the window is on the screen: visible, not cloaked and not minimised. Any thread may ask.</summary>
    public bool OnScreen => _onScreen;

    /// <summary>Makes or shows the window and brings it to the front. Any thread may ask.</summary>
    public void Open() => _post(OpenOnUi);

    /// <summary>
    /// Tells the page what to open, after the window has come forward. The first window of a start in the tray has no page yet:
    /// the last message waits until it is drawn. Without a window the page opens in the browser, where it opens.
    /// </summary>
    public void Tell(string json) => _post(() =>
    {
        if (_form is null) return;
        var waits = _toTell is not null;
        _toTell = json;
        if (!waits) TellOnceDrawn();
    });

    private async void TellOnceDrawn()
    {
        // As long as a slow first page may take; then the pilot has gone on without it.
        for (var end = Environment.TickCount64 + 60_000; _form is { IsDisposed: false } && Environment.TickCount64 < end; await Task.Delay(100))
        {
            var asked = DrawnAsync();
            // A question that a load has swallowed is never answered.
            if (await Task.WhenAny(asked, Task.Delay(500)) != asked || Read(await asked) is null) continue;
            if (_toTell is not { } json) return;
            _toTell = null;
            // The browser's web messages stay off, and with them its own way to do this. The text is JSON of wayPoint's own making.
            try { if (_core is { } core) await core.ExecuteScriptAsync($"chrome.webview.dispatchEvent(new MessageEvent('message', {{ data: {json} }}))"); }
            catch (Exception e) when (e is InvalidOperationException or COMException) { _log($"The page was not told what to open: {e.GetType().Name}."); }
            return;
        }
        _toTell = null;
    }

    public void KeepOnTop(bool on)
    {
        _onTop = on;
        _post(() => { if (_form is { } form) KeepOnTop(form); });
    }

    /// <summary>Not before the splash has gone: a window on top would come over it.</summary>
    private void KeepOnTop(AppForm form)
    {
        if (!_cloaked && !_under) form.KeepOnTop(_onTop);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Splash?.End();
        if (_form is not { } form) return;
        Save(form);
        var controller = Detach();
        // The browser and the form belong to their thread: from any other they are only asked.
        if (Environment.CurrentManagedThreadId == _uiThread) Release(controller, form);
        else _post(() => Release(controller, form));
    }

    /// <summary>Only the page's own address is shown here; another https page is for the browser.</summary>
    internal static PageVerdict Verdict(Uri own, Uri address)
    {
        if (!address.IsAbsoluteUri || address.UserInfo.Length > 0) return PageVerdict.Refuse;
        if (address.Scheme == own.Scheme && string.Equals(address.Host, own.Host, StringComparison.OrdinalIgnoreCase) && address.Port == own.Port)
            return PageVerdict.Load;
        return address.Scheme == Uri.UriSchemeHttps ? PageVerdict.Browser : PageVerdict.Refuse;
    }

    /// <summary>Which items of the browser's menu stay: Copy and Paste in a field, none elsewhere.</summary>
    internal static IReadOnlyList<int> MenuKept(bool editable, IReadOnlyList<string> names) =>
        editable ? Enumerable.Range(0, names.Count).Where(i => names[i] is "copy" or "paste").ToList() : [];

    private async void OpenOnUi()
    {
        if (_disposed) return;
        _uiThread = Environment.CurrentManagedThreadId;
        if (_form is { } open)
        {
            // Asked for while the splash stands: the window comes as it is.
            if (!Reveal(open)) Bring(open);
            return;
        }
        AppForm? form = null;
        try
        {
            // Every await must come back to this thread.
            WindowsThread.Here(_log);
            // First, so nothing flashes on a PC without the runtime.
            _runtime();
            form = Make();
            if (_cloaked) Wait(form);
            else
            {
                Bring(form);
                // Nobody else asks this page: a start without the picture, as beside a sim that fills the screen.
                if (Moments is not null) KeepLate(form, keep: false);
            }
            await Start(form);
        }
        catch (Exception e)
        {
            // A form that failed while it was made is held already, but not returned.
            Fail(form ?? _form, e.GetType().Name);
        }
    }

    private AppForm Make()
    {
        var saved = _file.Load();
        _toldTray |= saved?.ToldTray ?? false;
        _look = new(saved?.Theme, saved?.LessMovement ?? false);
        _cloaked = Splash?.Standing == true;
        (_inTray, _first, _firstDone) = (false, null, false);
        var placed = WindowPlace.For(saved, Screens(), AppForm.Frame);
        var form = _form = new AppForm(Colours());
        UnseenWindows.Apply(form);
        // Again for each handle, as UnseenWindows.
        if (_cloaked) form.HandleCreated += (_, _) => { if (_cloaked) UnseenWindows.Cloak(form.Handle, true); };
        form.Place(placed);
        form.FormClosing += (_, e) =>
        {
            // The program's end is never cancelled. Every other close hides first, so nothing is cut before it is asked for.
            if (e.CloseReason is CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown)
            {
                Save(form);
                return;
            }
            e.Cancel = true;
            _inTray = true;
            form.Hide();
            // Closed from the taskbar while the splash stands: it stays closed.
            Uncloak(form);
            Save(form);
            if (!ToTray())
            {
                Leave(form);
                return;
            }
            if (_toldTray) return;
            _toldTray = true;
            _tell("wayPoint keeps running in the tray and goes on tracking. Open it or exit from its icon there.");
            Save(form);
        };
        form.FormClosed += (_, _) => { if (form == _form) Release(Detach(), form); };
        form.VisibleChanged += (_, _) => Follow(form);
        form.Resize += (_, _) => Follow(form);
        form.Activated += (_, _) => FocusPage(form);
        form.Deactivate += (_, _) => AskLook(form);
        form.PlaceChanged += () => { if (form == _form) Save(form); };
        form.ThemeChanged += () =>
        {
            form.Colours = Colours();
            if (form != _form || _controller is not { } controller) return;
            try { controller.DefaultBackgroundColor = form.Colours.Back; }
            // The browser may have gone a moment before it says so.
            catch (Exception x) when (x is InvalidOperationException or COMException) { }
        };
        return form;
    }

    /// <summary>The longest a close waits for the answer whether something is under way.</summary>
    internal static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The window was closed and "Close to the tray" is off: wayPoint ends, but only when it is sure that nothing is under way. No answer
    /// counts as something. A window opened again meanwhile is wanted.
    /// </summary>
    private async void Leave(AppForm form)
    {
        var busy = true;
        try { busy = await UnderWay().WaitAsync(AnswerWait); }
        catch (Exception e) { _log($"Closing the window: whether something is under way is not known ({e.GetType().Name})."); }
        if (_disposed || form != _form || !_inTray) return;
        if (!busy) Exit();
        // Once a run: a pilot who wants wayPoint to end hears why it did not.
        else if (!_toldWork)
        {
            _toldWork = true;
            _tell("wayPoint is still at work, so it keeps running in the tray. Exit from its icon there.");
        }
    }

    private async Task Start(AppForm form)
    {
        bool Gone() => _disposed || _form != form;
        var arguments = $"--user-agent={UserAgent}";
        if (_localOnly) arguments += $" --host-resolver-rules=\"MAP * ~NOTFOUND, EXCLUDE {_address.DnsSafeHost}\"";
        var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = arguments, IsCustomCrashReportingEnabled = true };
        var profile = Path.Combine(_dataFolder, ProfileName);
        Directory.CreateDirectory(profile);
        if (await WebViewStart.ControllerAsync(profile, options, form.Handle, Gone, _log, o => o.DefaultBackgroundColor = form.Colours.Back, Moments)
            is not { } controller) return;
        _controller = controller;
        Moments?.Mark(StartMoment.BrowserInWindow);
        form.Waits = false;
        var core = _core = controller.CoreWebView2;
        Wire(form, controller);
        Follow(form);
        // The server sends no cache header: after an update an old page could ask for files that are gone.
        var clearing = Stopwatch.GetTimestamp();
        await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache);
        Moments?.Took(StartStep.CacheCleared, clearing);
        if (Gone()) return;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(PageScript);
        if (Gone()) return;
        core.Navigate(_address.AbsoluteUri);
        if (Form.ActiveForm == form) FocusPage(form);
    }

    private void Wire(AppForm form, CoreWebView2Controller controller)
    {
        var core = controller.CoreWebView2;
        var settings = core.Settings;
        settings.AreDevToolsEnabled = false;
        settings.AreHostObjectsAllowed = false;
        settings.IsWebMessageEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsZoomControlEnabled = false;
        settings.IsPinchZoomEnabled = false;
        settings.IsSwipeNavigationEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        controller.AllowExternalDrop = false;
        core.ContextMenuRequested += (_, e) =>
        {
            var items = e.MenuItems;
            var kept = MenuKept(e.ContextMenuTarget.IsEditable, items.Select(i => i.Name).ToList());
            for (var i = items.Count - 1; i >= 0; i--)
                if (!kept.Contains(i)) items.RemoveAt(i);
            if (items.Count == 0) e.Handled = true;
        };
        core.NavigationStarting += (_, e) =>
        {
            var address = Parsed(e.Uri);
            var verdict = address is null ? PageVerdict.Refuse : Verdict(_address, address);
            if (verdict == PageVerdict.Load)
            {
                _first ??= e.NavigationId;
                Moments?.Mark(StartMoment.NavigationBegun);
                return;
            }
            e.Cancel = true;
            if (verdict == PageVerdict.Browser && e.IsUserInitiated && !e.IsRedirected) _opener.OpenClicked(address!);
        };
        core.FrameNavigationStarting += (_, e) =>
        {
            if (Parsed(e.Uri) is not { } address || Verdict(_address, address) != PageVerdict.Load) e.Cancel = true;
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (Parsed(e.Uri) is { } address && e.IsUserInitiated && Verdict(_address, address) == PageVerdict.Browser)
                _opener.OpenClicked(address);
        };
        core.NavigationCompleted += (_, e) =>
        {
            // Only the first: a later navigation wayPoint cancels also ends as unsuccessful.
            if (form != _form || _firstDone || e.NavigationId != _first) return;
            _firstDone = true;
            if (e.IsSuccess) Moments?.Mark(StartMoment.NavigationDone);
            else Fail(form, e.WebErrorStatus.ToString());
        };
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.PermissionRequested += (_, e) => (e.State, e.Handled) = (CoreWebView2PermissionState.Deny, true);
        core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
        core.BasicAuthenticationRequested += (_, e) => e.Cancel = true;
        core.ServerCertificateErrorDetected += (_, e) => e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
        core.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessExited) Fail(form, e.ProcessFailedKind.ToString());
        };
        controller.AcceleratorKeyPressed += (_, e) =>
        {
            if (e.KeyEventKind is not (CoreWebView2KeyEventKind.KeyDown or CoreWebView2KeyEventKind.SystemKeyDown)) return;
            if (e.VirtualKey == (uint)Keys.F11)
            {
                e.Handled = true;
                if (e.PhysicalKeyStatus.WasKeyDown == 0) _post(() => { if (form == _form) form.ToggleFull(); });
            }
            // Not handled: the page closes an open sheet with the same key.
            else if (e.VirtualKey == (uint)Keys.Escape && form.Full) _post(() => { if (form == _form && form.Full) form.ToggleFull(); });
        };
    }

    private static Uri? Parsed(string address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri : null;

    private void Bring(AppForm form)
    {
        _inTray = false;
        form.Settle();
        if (!form.Visible) form.Show();
        // On the shown window: Windows may drop it on one that was never shown.
        KeepOnTop(form);
        // Back to what it was before it was minimised: normal, maximised or full screen.
        if (IsIconic(form.Handle)) ShowWindow(form.Handle, Restore);
        form.Reach();
        form.Activate();
        Follow(form);
    }

    /// <summary>
    /// Shows the window cloaked and without the focus, so its page loads and draws, and asks every 50 ms whether the page is
    /// drawn. The splash over, whatever ended it, the window comes as it is.
    /// </summary>
    private void Wait(AppForm form)
    {
        form.ShowQuietly();
        Follow(form);
        var timer = new System.Windows.Forms.Timer { Interval = 50 };
        Task<string>? asked = null;
        long askedAt = 0;
        long? free = null;
        timer.Tick += (_, _) =>
        {
            if (form != _form || !_cloaked)
            {
                timer.Dispose();
                KeepLate(form);
                return;
            }
            if (asked is { IsCompletedSuccessfully: true } && Read(asked.Result) is { } drawn && free is null)
            {
                Moments?.Mark(StartMoment.PageDrawn);
                Keep(form, drawn);
                var hold = Splash!.Hold;
                free = Environment.TickCount64 + (long)hold.TotalMilliseconds;
                if (hold > TimeSpan.Zero) timer.Interval = Math.Max(1, (int)hold.TotalMilliseconds);
            }
            if (!Splash!.Standing || free <= Environment.TickCount64)
            {
                timer.Dispose();
                if (free is null) _log(_core is null ? "The window is shown before its browser is there." : "The window is shown before its page is drawn.");
                Reveal(form, fade: free is not null);
                if (free is null) KeepLate(form);
            }
            // One question at a time: a page that is busy answers late. One that a load has swallowed is asked anew.
            else if (free is null && (asked is not { IsCompleted: false } || Environment.TickCount64 - askedAt > 500))
                (asked, askedAt) = (DrawnAsync(), Environment.TickCount64);
        };
        timer.Start();
    }

    private async Task<string> DrawnAsync()
    {
        try { return _core is { } core ? await core.ExecuteScriptAsync(DrawnScript) : "null"; }
        catch (Exception e) when (e is InvalidOperationException or COMException) { return "null"; }
    }

    /// <summary>The window takes the splash's place: seen first, then in front, then the splash goes. False when it was not waiting.</summary>
    /// <param name="fade">The page is drawn: the window comes under the splash, which fades. Else the splash goes at once.</param>
    private bool Reveal(AppForm form, bool fade = false)
    {
        if (!_cloaked) return false;
        form.Settle();
        var splash = fade ? Splash?.Rise() ?? IntPtr.Zero : IntPtr.Zero;
        _under = splash != IntPtr.Zero;
        if (_under) form.ComeUnder(splash);
        Uncloak(form);
        Bring(form);
        // One that is maximised was given the focus a moment before it could be seen.
        if (Form.ActiveForm == form) FocusPage(form);
        if (_under) Uncover(form);
        else Splash?.End();
        return true;
    }

    private async void Uncover(AppForm form)
    {
        Splash?.Fade();
        await Task.Delay(App.Splash.FadeLimit);
        _under = false;
        form.ComeUnder(IntPtr.Zero);
        if (form == _form && !form.IsDisposed) KeepOnTop(form);
    }

    private void Uncloak(AppForm form)
    {
        if (!_cloaked) return;
        _cloaked = false;
        UnseenWindows.Cloak(form.Handle, false);
        Follow(form);
        if (!form.Visible) Splash?.End();
    }

    /// <summary>The theme or the movement may have been changed since the page was drawn: the next splash goes by the last.</summary>
    private async void AskLook(AppForm form)
    {
        if (Read(await DrawnAsync()) is { } drawn && form == _form && !form.IsDisposed) Keep(form, drawn);
    }

    /// <summary>
    /// For a window that came before its page: the theme is kept once the page is drawn, so the next start has it also when
    /// the pilot never leaves this window. After half a minute to a minute only a pilot who leaves the window asks.
    /// </summary>
    /// <param name="keep">False: only the moment is told, and nothing is kept.</param>
    private async void KeepLate(AppForm form, bool keep = true)
    {
        for (var i = 0; i < 60; i++)
        {
            await Task.Delay(500);
            if (form != _form || form.IsDisposed) return;
            var asked = DrawnAsync();
            // A question that a load has swallowed is never answered.
            if (await Task.WhenAny(asked, Task.Delay(500)) != asked || Read(await asked) is not { } drawn) continue;
            if (form != _form || form.IsDisposed) return;
            Moments?.Mark(StartMoment.PageDrawn);
            if (keep) Keep(form, drawn);
            return;
        }
    }

    private void Keep(AppForm form, Drawn drawn)
    {
        if (_look == drawn) return;
        _look = drawn;
        Save(form);
    }

    private void Follow(AppForm form)
    {
        if (form != _form || form.IsDisposed || form.Settling) return;
        var on = form.Visible && !IsIconic(form.Handle);
        _onScreen = on && !_cloaked;
        // Closed or minimised under the splash's fade: nothing is left for it to uncover.
        if (_under && !on) Splash?.End();
        if (_onScreen) Moments?.Mark(StartMoment.WindowShown);
        if (_controller is not { } controller) return;
        try
        {
            if (on) controller.Bounds = form.PageArea;
            if (controller.IsVisible != on) controller.IsVisible = on;
        }
        // The browser may have gone a moment before it says so.
        catch (Exception e) when (e is InvalidOperationException or COMException) { }
    }

    private void FocusPage(AppForm form)
    {
        if (form != _form || _controller is not { } controller || !_onScreen) return;
        try { controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic); }
        catch (Exception e) when (e is InvalidOperationException or COMException or ArgumentException) { }
    }

    private void Save(AppForm form) => _file.Save(form.Saved(_toldTray) with { Theme = _look.Theme, LessMovement = _look.LessMovement });

    /// <summary>The one path of every failure. A later Open tries the window again.</summary>
    private void Fail(AppForm? form, string reason)
    {
        if (_disposed || form != _form) return;
        Splash?.End();
        Moments?.End();
        var closed = _inTray;
        _inTray = false;
        if (form is not null)
        {
            Save(form);
            var controller = Detach();
            // Never inside the browser's own event.
            _post(() => Release(controller, form));
        }
        if (!_toldFailure)
        {
            _toldFailure = true;
            _log($"wayPoint's own window can't be used ({reason}): the page opens in your browser.");
            _tell("wayPoint can't use its own window. The page opens in your browser.");
        }
        // A pilot who closed the window is not looking for the page.
        if (!closed) _browser();
    }

    private CoreWebView2Controller? Detach()
    {
        var controller = _controller;
        (_form, _controller, _core, _onScreen, _cloaked) = (null, null, null, false, false);
        return controller;
    }

    private void Release(CoreWebView2Controller? controller, Form form)
    {
        try
        {
            controller?.Close();
            form.Dispose();
        }
        catch (Exception e) when (e is InvalidOperationException or COMException)
        {
            _log($"Closing the window failed: {e.GetType().Name}");
        }
    }

    /// <summary>Windows' own setting for programs, only read. Without it Windows means light.</summary>
    internal static bool WindowsIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }

    /// <summary>The frame Windows draws, dark or light.</summary>
    internal static void DarkFrame(IntPtr window, bool dark)
    {
        var on = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(window, 20, ref on, sizeof(int));
    }

    private static BarColours.Set Colours() => WindowsIsDark() ? BarColours.Dark : BarColours.Light;

    /// <summary>Where the splash stands for a kept place: on the screen this window will open on.</summary>
    internal static Rectangle SplashPlace(SavedWindow? saved) => WindowPlace.Splash(saved, Screens(), AppForm.Frame);

    private static List<ScreenArea> Screens() => Screen.AllScreens.Select(s =>
    {
        var monitor = MonitorFromPoint(new Point(s.Bounds.X + s.Bounds.Width / 2, s.Bounds.Y + s.Bounds.Height / 2), 2);
        var dpi = GetDpiForMonitor(monitor, 0, out var x, out _) == 0 ? (int)x : 96;
        return new ScreenArea(s.Bounds, s.WorkingArea, dpi, s.Primary);
    }).ToList();

    // For the tests only, on the UI thread unless said otherwise.
    internal IntPtr Handle => _form is { IsDisposed: false, IsHandleCreated: true } form ? form.Handle : IntPtr.Zero;
    internal bool FullScreen => _form?.Full == true;
    internal bool SaysStarting => _form?.SaysStarting == true;
    internal bool HasBrowser => _controller is not null;
    internal void ToggleFullScreen() => _form?.ToggleFull();
    internal BarColours.Set? BarInUse => _form?.Colours;
    internal Color? BrowserColour => _controller?.DefaultBackgroundColor;
    internal Rectangle? PageBounds => _controller?.Bounds;
    internal uint BrowserProcessId => _core?.BrowserProcessId ?? 0;

    /// <summary>Any thread may ask. "null" while there is no page.</summary>
    internal Task<string> ScriptAsync(string js)
    {
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _post(async () =>
        {
            try { done.TrySetResult(_core is { } core ? await core.ExecuteScriptAsync(js) : "null"); }
            catch (Exception e) when (e is InvalidOperationException or COMException) { done.TrySetResult("null"); }
        });
        return done.Task;
    }

    /// <summary>What of the browser's own helpers is on: every one is to be off.</summary>
    internal IReadOnlyDictionary<string, bool>? BrowserSettings => _controller is not { } c ? null : new Dictionary<string, bool>
    {
        ["devTools"] = c.CoreWebView2.Settings.AreDevToolsEnabled, ["hostObjects"] = c.CoreWebView2.Settings.AreHostObjectsAllowed,
        ["webMessages"] = c.CoreWebView2.Settings.IsWebMessageEnabled, ["passwordSaving"] = c.CoreWebView2.Settings.IsPasswordAutosaveEnabled,
        ["autofill"] = c.CoreWebView2.Settings.IsGeneralAutofillEnabled, ["statusBar"] = c.CoreWebView2.Settings.IsStatusBarEnabled,
        ["zoom"] = c.CoreWebView2.Settings.IsZoomControlEnabled, ["pinchZoom"] = c.CoreWebView2.Settings.IsPinchZoomEnabled,
        ["swipe"] = c.CoreWebView2.Settings.IsSwipeNavigationEnabled, ["browserKeys"] = c.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled,
        ["externalDrop"] = c.AllowExternalDrop,
    };

    private const int Restore = 9;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

    /// <summary>
    /// A window without a caption. Windows still moves, snaps, maximises and resizes it: the form only says which part
    /// of its own area is the caption.
    /// </summary>
    private sealed class AppForm : Form
    {
        private const int BarUnits = 36, ButtonUnits = 46;
        private const int NcCalcSize = 0x83, NcHitTest = 0x84, PlaceChanging = 0x46, SettingChange = 0x1A, DisplayChange = 0x7E;
        private const int HitClient = 1, HitCaption = 2, HitTop = 12, HitTopLeft = 13, HitTopRight = 14;

        private readonly BarButton _minimise, _full, _close;
        private readonly Icon _drawing = TrayIcon.Draw();
        /// <summary>A move or resize fires many times: the place is saved once it rests.</summary>
        private readonly System.Windows.Forms.Timer _rest = new() { Interval = 500 };
        private BarColours.Set _colours;
        private Font _title = null!;
        private Rectangle _normal;
        private IntPtr _above;
        private bool _maximised, _beforeFull, _changing, _quiet, _waits = true;

        public event Action PlaceChanged = () => { };
        public event Action ThemeChanged = () => { };

        public AppForm(BarColours.Set colours)
        {
            Text = "wayPoint";
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            Icon = _drawing;
            DoubleBuffered = true;
            ResizeRedraw = true;
            _minimise = new BarButton("Minimise", Glyph.Minimise, () => WindowState = FormWindowState.Minimized);
            _full = new BarButton("Full screen", Glyph.Full, ToggleFull);
            _close = new BarButton("Close", Glyph.Close, Close);
            Controls.AddRange([_minimise, _full, _close]);
            _colours = colours;
            Colours = colours;
            _rest.Tick += (_, _) =>
            {
                _rest.Stop();
                PlaceChanged();
            };
        }

        public bool Full { get; private set; }

        /// <summary>No browser covers the page's area yet: the window says that wayPoint is starting.</summary>
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Waits
        {
            get => _waits;
            set
            {
                _waits = value;
                Invalidate();
            }
        }

        /// <summary>The window is there to be seen and has nothing else to show.</summary>
        public bool SaysStarting => _waits && !_quiet;

        /// <summary>The window is on its way from the size it was shown with to its own: the page is not told of the steps.</summary>
        public bool Settling { get; private set; }

        protected override bool ShowWithoutActivation => _quiet;

        /// <summary>However the window is raised from now on, it stays right under this one. Zero: no more.</summary>
        public void ComeUnder(IntPtr window)
        {
            _above = window;
            // No move, no size, no focus.
            if (window != IntPtr.Zero) SetWindowPos(Handle, window, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
        }

        /// <summary>Asked of Windows, not of TopMost: that one says what was wanted, and setting it activates the window.</summary>
        public void KeepOnTop(bool on)
        {
            if ((GetWindowLong(Handle, -20) & 0x8) != 0 == on) return;
            // On a busy PC Windows ignores "on top" for a window just shown, says it worked, and may go on so until "not on top" was asked.
            SetWindowPos(Handle, -2, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
            if (on) SetWindowPos(Handle, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
        }

        /// <summary>
        /// Shown without the focus. Windows gives it to every window it maximises, so a maximised one is shown as a normal one
        /// whose page has the same size, until <see cref="Settle"/>.
        /// </summary>
        public void ShowQuietly()
        {
            _changing = _quiet = true;
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
                var (work, border) = (Screen.FromRectangle(_normal).WorkingArea, Border(DeviceDpi));
                Bounds = new(work.X - border.Width, work.Y, work.Width + 2 * border.Width, work.Height + border.Height);
            }
            Show();
        }

        /// <summary>The window's own size and state again, before it is seen.</summary>
        public void Settle()
        {
            if (!_quiet) return;
            if (_maximised && !Full)
            {
                Settling = true;
                // Its normal place first: Windows keeps the one it is maximised from.
                Bounds = _normal;
                WindowState = FormWindowState.Maximized;
                Settling = false;
            }
            _changing = _quiet = false;
            Invalidate();
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public BarColours.Set Colours
        {
            get => _colours;
            set
            {
                _colours = value;
                BackColor = value.Back;
                foreach (var button in new[] { _minimise, _full, _close })
                {
                    button.BackColor = value.Back;
                    button.ForeColor = value.Text;
                    button.FlatAppearance.MouseOverBackColor = value.Hover;
                    button.FlatAppearance.MouseDownBackColor = value.Hover;
                }
                if (IsHandleCreated) DarkFrame();
                Invalidate(true);
            }
        }

        private static int Scaled(int units, int dpi) => units * dpi / 96;

        /// <summary>The borders Windows keeps at the sides and below, and at the top of a maximised window.</summary>
        private static Size Border(int dpi)
        {
            var padding = GetSystemMetricsForDpi(92, (uint)dpi);
            return new(GetSystemMetricsForDpi(32, (uint)dpi) + padding, GetSystemMetricsForDpi(33, (uint)dpi) + padding);
        }

        /// <summary>What bar and borders add to the page's area.</summary>
        public static Size Frame(int dpi)
        {
            var border = Border(dpi);
            return new(2 * border.Width, border.Height + Scaled(BarUnits, dpi));
        }

        private int Bar => Scaled(BarUnits, DeviceDpi);

        /// <summary>Where the page goes: all of it in full screen, else below the bar.</summary>
        public Rectangle PageArea => Full ? ClientRectangle : new(0, Bar, ClientSize.Width, Math.Max(0, ClientSize.Height - Bar));

        public void Place(Placed placed)
        {
            _changing = true;
            _ = Handle;
            // Twice: a move to a screen of another scale resizes the window on the way.
            Bounds = placed.Window;
            Bounds = placed.Window;
            MinimumSize = placed.Minimum;
            (_normal, _maximised) = (placed.Window, placed.Maximised);
            if (placed.FullScreen) EnterFull();
            else if (placed.Maximised) WindowState = FormWindowState.Maximized;
            _changing = false;
        }

        /// <summary>Always the normal window's place, whatever the window is now.</summary>
        public SavedWindow Saved(bool toldTray)
        {
            var (scale, around) = (DeviceDpi / 96.0, Frame(DeviceDpi));
            return new(_normal.X, _normal.Y, (_normal.Width - around.Width) / scale, (_normal.Height - around.Height) / scale,
                Full ? _beforeFull : _maximised, Full, toldTray);
        }

        public void ToggleFull()
        {
            if (IsIconic(Handle)) return;
            _changing = true;
            if (Full) LeaveFull();
            else
            {
                _beforeFull = IsZoomed(Handle) || (!Visible && _maximised);
                EnterFull();
            }
            _changing = false;
            PerformLayout();
            OnResize(EventArgs.Empty);
            Invalidate(true);
            PlaceChanged();
        }

        private void EnterFull()
        {
            var screen = Screen.FromHandle(Handle).Bounds;
            if (!Visible) _beforeFull = _maximised;
            if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
            Full = true;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = screen;
        }

        private void LeaveFull()
        {
            Full = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            FrameChanged();
            // Its screen may have gone while the window filled another.
            MoveToAScreen();
            _maximised = _beforeFull;
            if (_beforeFull) WindowState = FormWindowState.Maximized;
        }

        /// <summary>
        /// Windows leaves a window where it is shown, beyond every screen too: one whose screen has gone is brought back
        /// onto one there is, as at a start.
        /// </summary>
        public void Reach()
        {
            if (IsIconic(Handle)) return;
            if (Full) FillScreen();
            else if (!WindowPlace.OnAScreen(Bounds, DeviceDpi))
            {
                var maximised = IsZoomed(Handle);
                _changing = true;
                if (maximised) WindowState = FormWindowState.Normal;
                MoveToAScreen();
                if (maximised) WindowState = FormWindowState.Maximized;
                _changing = false;
                PlaceChanged();
            }
        }

        /// <summary>Gives the window its normal place, or one inside a screen when its bar would be out of reach there.</summary>
        private void MoveToAScreen()
        {
            if (!WindowPlace.OnAScreen(_normal, DeviceDpi))
            {
                var placed = WindowPlace.For(Saved(false), Screens(), Frame);
                MinimumSize = placed.Minimum;
                _normal = placed.Window;
            }
            // Twice: a move to a screen of another scale resizes the window on the way.
            var normal = _normal;
            Bounds = normal;
            Bounds = normal;
        }

        private void FillScreen()
        {
            if (Full && !IsIconic(Handle)) Bounds = Screen.FromHandle(Handle).Bounds;
        }

        private void Track()
        {
            if (_changing || Full || !IsHandleCreated || IsIconic(Handle)) return;
            _maximised = IsZoomed(Handle);
            if (!_maximised) _normal = Bounds;
            if (!Visible) return;
            _rest.Stop();
            _rest.Start();
        }

        protected override void OnMove(EventArgs e)
        {
            base.OnMove(e);
            Track();
        }

        protected override void OnResize(EventArgs e)
        {
            Track();
            base.OnResize(e);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_close is null) return;
            var (width, height) = (Scaled(ButtonUnits, DeviceDpi), Bar - 1);
            var right = ClientSize.Width;
            foreach (var button in new[] { _close, _full, _minimise })
            {
                button.Visible = !Full;
                button.SetBounds(right -= width, 0, width, height);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Full)
            {
                PaintWaits(e.Graphics);
                return;
            }
            _title ??= new Font(SystemFonts.MessageBoxFont!.FontFamily, Scaled(13, DeviceDpi), GraphicsUnit.Pixel);
            TextRenderer.DrawText(e.Graphics, Text, _title, new Rectangle(Scaled(12, DeviceDpi), 0, ClientSize.Width / 2, Bar),
                _colours.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
            using var line = new SolidBrush(_colours.Line);
            e.Graphics.FillRectangle(line, 0, Bar - 1, ClientSize.Width, 1);
            PaintWaits(e.Graphics);
        }

        /// <summary>Not while the window waits unseen, and not in a test run: the font is loaded only for a pilot who reads it.</summary>
        private void PaintWaits(Graphics graphics)
        {
            if (!SaysStarting || UnseenWindows.On) return;
            using var font = new SplashFont();
            SplashDrawing.DrawStarting(graphics, PageArea, DeviceDpi, _colours == BarColours.Dark ? SplashDrawing.Dark : SplashDrawing.Light, font);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            var minimum = WindowPlace.MinimumWidth;
            // The old minimum must not stop the new size.
            MinimumSize = Size.Empty;
            base.OnDpiChanged(e);
            _title?.Dispose();
            _title = null!;
            var around = Frame(e.DeviceDpiNew);
            var work = Screen.FromHandle(Handle).WorkingArea;
            MinimumSize = new(Math.Min(Scaled(minimum, e.DeviceDpiNew) + around.Width, work.Width),
                Math.Min(Scaled(WindowPlace.MinimumHeight, e.DeviceDpiNew) + around.Height, work.Height));
            FillScreen();
            PerformLayout();
            OnResize(EventArgs.Empty);
            Invalidate(true);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            PlaceChanged();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkFrame();
            FrameChanged();
        }

        private void DarkFrame() => DesktopWindow.DarkFrame(Handle, _colours == BarColours.Dark);

        /// <summary>Asks Windows to measure the frame again: not to move, size or raise the window.</summary>
        private void FrameChanged() => SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0020 | 0x0001 | 0x0002 | 0x0004 | 0x0010);

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F11)
            {
                // A held key repeats.
                if (((long)msg.LParam & (1L << 30)) == 0) ToggleFull();
                return true;
            }
            if (keyData == Keys.Escape && Full) ToggleFull();
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case NcCalcSize when !Full && m.WParam != IntPtr.Zero:
                    // The first rectangle's top: the caption goes to the form, the other borders stay.
                    var top = Marshal.ReadInt32(m.LParam, sizeof(int));
                    base.WndProc(ref m);
                    Marshal.WriteInt32(m.LParam, sizeof(int), top + (IsZoomed(m.HWnd) ? Border(DeviceDpi).Height : 0));
                    return;
                case NcHitTest when !Full:
                    base.WndProc(ref m);
                    if (m.Result == HitClient) m.Result = Hit(m.LParam);
                    return;
                case PlaceChanging when _above != IntPtr.Zero && IsWindow(_above):
                    base.WndProc(ref m);
                    // The second field: behind which window it goes.
                    Marshal.WriteIntPtr(m.LParam, IntPtr.Size, _above);
                    return;
                case SettingChange:
                    base.WndProc(ref m);
                    ThemeChanged();
                    return;
                case DisplayChange:
                    base.WndProc(ref m);
                    BeginInvoke(FillScreen);
                    return;
            }
            base.WndProc(ref m);
        }

        private int Hit(IntPtr at)
        {
            var point = PointToClient(new Point(unchecked((short)(long)at), unchecked((short)((long)at >> 16))));
            var edge = Border(DeviceDpi).Height;
            if (point.Y < edge && !IsZoomed(Handle))
                return point.X < 2 * edge ? HitTopLeft : point.X >= ClientSize.Width - 2 * edge ? HitTopRight : HitTop;
            return point.Y < Bar ? HitCaption : HitClient;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _rest.Dispose();
                _title?.Dispose();
            }
            base.Dispose(disposing);
            if (disposing) _drawing.Dispose();
        }

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetricsForDpi(int index, uint dpi);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    }

    private enum Glyph { Minimise, Full, Close }

    /// <summary>A button of the bar. It never takes the focus: the page would see a blur and a focus.</summary>
    private sealed class BarButton : Button
    {
        private readonly Glyph _glyph;

        public BarButton(string name, Glyph glyph, Action press)
        {
            _glyph = glyph;
            AccessibleName = name;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            Click += (_, _) => press();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var unit = DeviceDpi / 96f;
            var (x, y, half) = (Width / 2f, Height / 2f, 5 * unit);
            using var pen = new Pen(ForeColor, unit);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (_glyph == Glyph.Minimise) e.Graphics.DrawLine(pen, x - half, y, x + half, y);
            else if (_glyph == Glyph.Close)
            {
                e.Graphics.DrawLine(pen, x - half, y - half, x + half, y + half);
                e.Graphics.DrawLine(pen, x - half, y + half, x + half, y - half);
            }
            else
                foreach (var (dx, dy) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
                {
                    var corner = new PointF(x + dx * half, y + dy * half);
                    e.Graphics.DrawLines(pen, [new(corner.X - dx * 3 * unit, corner.Y), corner, new(corner.X, corner.Y - dy * 3 * unit)]);
                }
        }
    }
}
