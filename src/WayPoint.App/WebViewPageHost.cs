using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>The start of the browser in a window of wayPoint's own.</summary>
internal static class WebViewStart
{
    /// <summary>The waits before a browser that did not start is tried again.</summary>
    private static readonly TimeSpan[] Retries = [TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)];

    /// <summary>
    /// The browser in the window; null when the window was closed meanwhile. A browser that is still closing after the
    /// window before this one refuses a new one for a moment, so a failure is tried again before it counts.
    /// </summary>
    /// <param name="moments">Hears how long each try took, for the start of the program's own window.</param>
    public static async Task<CoreWebView2Controller?> ControllerAsync(string profile, CoreWebView2EnvironmentOptions options, IntPtr handle,
        Func<bool> closed, Action<string>? retrying, Action<CoreWebView2ControllerOptions>? set = null, StartMoments? moments = null)
    {
        for (var attempt = 0; ; attempt++)
        {
            if (closed()) return null;
            var began = Stopwatch.GetTimestamp();
            try
            {
                CoreWebView2Controller controller;
                try
                {
                    var environment = await CoreWebView2Environment.CreateAsync(null, profile, options);
                    if (closed()) return null;
                    moments?.Mark(StartMoment.BrowserReady);
                    if (set is null) controller = await environment.CreateCoreWebView2ControllerAsync(handle);
                    else
                    {
                        var with = environment.CreateCoreWebView2ControllerOptions();
                        set(with);
                        controller = await environment.CreateCoreWebView2ControllerAsync(handle, with);
                    }
                }
                finally { moments?.Took(StartStep.BrowserTry, began); }
                if (!closed()) return controller;
                controller.Close();
                return null;
            }
            catch (Exception e) when (!closed() && e is not WebView2RuntimeNotFoundException && attempt < Retries.Length)
            {
                retrying?.Invoke($"The browser did not start, trying again: {e.GetType().Name} 0x{e.HResult:X8}");
            }
            await Task.Delay(Retries[attempt]);
        }
    }
}

/// <summary>
/// wayPoint's own browser window. It knows nothing of the pages it shows: the request says where to start, what may load
/// and what script to ask. Everything of a window happens on the UI thread, reached through <c>post</c>.
/// </summary>
public sealed class WebViewPageHost : IPageWindowHost
{
    public const string ProfileName = "window-profile";
    // A form whose token has expired.
    private const int FormExpired = 419;
    // Whatever counts as the pilot's press, a site can't have its start opened for ever.
    internal const int MostReopens = 3;
    private static readonly TimeSpan AskCap = TimeSpan.FromSeconds(10);

    private readonly List<Window> _windows = [];
    private volatile bool _disposed;
    private int _uiThread;
    private int _shows;
    private readonly string _dataFolder;
    private readonly Action<Action>? _post;
    private readonly IUrlOpener _opener;
    private readonly bool _localOnly;
    private readonly Action<string>? _log;

    /// <param name="post">Runs an action on the UI thread without blocking; null when there is none.</param>
    /// <param name="localOnly">Nothing outside this PC is contacted, and only rules that allow nothing else are taken.</param>
    public WebViewPageHost(string dataFolder, Action<Action>? post, IUrlOpener opener, bool localOnly, Action<string>? log = null) =>
        (_dataFolder, _post, _opener, _localOnly, _log) = (dataFolder, post, opener, localOnly, log);

    public Func<bool> MayShow { get; set; } = () => false;

    /// <summary>Whether a shown window stays over other programs, as wayPoint's own then does.</summary>
    public Func<bool> OnTop { get; set; } = () => false;

    // For the tests, which touch no mouse: the pilot is at the window, and has pressed there. Null: Windows is asked.
    internal Func<bool>? AtTheWindow, Pressed;

    /// <summary>How often any window was put on the screen.</summary>
    public int Shows => Volatile.Read(ref _shows);

    public string ProfileFolder => Path.Combine(_dataFolder, ProfileName);

    public string BrowserArguments => _localOnly ? "--host-resolver-rules=\"MAP * ~NOTFOUND, EXCLUDE 127.0.0.1\"" : "";

    public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
    {
        var window = new Window(this, request, ended);
        if (_disposed || _post is null || (_localOnly && !request.Rules.LocalOnly))
        {
            window.Closed = true;
            ended(PageEnd.NotAvailable);
            return window;
        }
        lock (_windows) _windows.Add(window);
        _post(async () =>
        {
            _uiThread = Environment.CurrentManagedThreadId;
            await window.Create();
        });
        return window;
    }

    public void Dispose()
    {
        _disposed = true;
        List<Window> open;
        lock (_windows) open = _windows.ToList();
        foreach (var window in open)
        {
            window.Closed = true;
            if (Environment.CurrentManagedThreadId == _uiThread) window.Release();
            else _post?.Invoke(window.Release);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput info);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    private const int ExtendedStyle = -20, OnTopStyle = 8;
    private const uint SamePlace = 0x1 | 0x2, NotActive = 0x10;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    // The mouse buttons, Enter, Space and F5.
    private static readonly int[] PressKeys = [0x01, 0x02, 0x0D, 0x20, 0x74];

    // Since this was asked last. Input alone may be a mouse that only moves.
    private bool PressedSinceAsked()
    {
        if (Pressed is { } said) return said();
        var pressed = false;
        foreach (var key in PressKeys) pressed |= GetAsyncKeyState(key) != 0;
        return pressed;
    }

    private static bool RecentInput()
    {
        var info = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref info) && unchecked((uint)Environment.TickCount - info.Time) <= 1000;
    }

    public sealed class Window : IPageWindow
    {
        private readonly WebViewPageHost _host;
        private readonly PageRequest _request;
        private readonly Action<PageEnd> _ended;
        private PageForm? _form;
        private CoreWebView2Controller? _controller;
        private CoreWebView2? _core;
        private System.Windows.Forms.Timer? _timer;
        private Uri? _wanted;
        private bool _own, _navigating, _acted, _notice, _noticeUp;

        /// <summary>The providers refused so far, for the tests.</summary>
        internal readonly List<string> Refused = [];

        /// <summary>The pop-ups that went somewhere, for the tests.</summary>
        internal readonly List<Uri> Popups = [];
        // The last one let through, and the last one that brought a page.
        private ulong _navigation, _came;
        private int _document;
        // Of the page that stands; the status is 0 where no answer came.
        private int _status;
        private bool _failed;
        // Never reset: a second filing or booking could follow from a page opened again after wayPoint's press.
        private bool _everActed;
        // By itself; a press of the pilot's allows one more.
        private bool _reopened;
        private int _reopens;
        private bool _reopening;
        /// <summary>The document that is a site's security check; no script is run on it.</summary>
        private int _check;
        private string? _asked;
        internal volatile bool Closed;
        /// <summary>Whether it is to be on the screen, which <see cref="MayShow"/> still has to allow.</summary>
        private volatile bool _shown;
        /// <summary>It came by itself and only tells something: put on the screen, now or later, it does not take the front.</summary>
        private volatile bool _behind;
        private volatile string? _name;

        internal Window(WebViewPageHost host, PageRequest request, Action<PageEnd> ended) =>
            (_host, _request, _ended) = (host, request, ended);

        /// <summary>Whether the window is on the screen now.</summary>
        public bool Visible => _form is { IsDisposed: false, Visible: true };

        /// <summary>The window's handle, on the UI thread; zero when there is no window.</summary>
        public IntPtr Handle => _form is { IsDisposed: false, IsHandleCreated: true } form ? form.Handle : IntPtr.Zero;

        internal async Task Create()
        {
            if (Closed) return;
            try
            {
                WindowsThread.Here(_host._log);
                CoreWebView2Environment.GetAvailableBrowserVersionString();
                Directory.CreateDirectory(_host.ProfileFolder);
                _form = NewForm(_name ?? _request.Title);
                UnseenWindows.Apply(_form);
                _ = _form.Handle;
                // Watched from the start: the window can be closed while the browser is still coming up.
                _form.FormClosing += (_, e) =>
                {
                    // The program's end is never cancelled, so the tray's Exit keeps working. Every other close that is not
                    // wayPoint's own is the pilot's, whether by the X or by another program: the window only hides.
                    if (Closed || e.CloseReason is CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown) return;
                    e.Cancel = true;
                    _shown = false;
                    _form?.Hide();
                    _request.Hidden?.Invoke();
                };
                _form.FormClosed += (_, _) => Release();
                var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = _host.BrowserArguments, IsCustomCrashReportingEnabled = true };
                if (await WebViewStart.ControllerAsync(_host.ProfileFolder, options, _form.Handle, () => Closed, _host._log) is not { } controller) return;
                _controller = controller;
                _core = controller.CoreWebView2;
                Wire(_core);
                _form.Resize += (_, _) =>
                {
                    try { if (_controller is not null) _controller.Bounds = new Rectangle(Point.Empty, _form.ClientSize); }
                    // The browser may have gone a moment before it says so.
                    catch (Exception x) when (x is InvalidOperationException or COMException) { }
                };
                controller.Bounds = new Rectangle(Point.Empty, _form.ClientSize);
                // On while its window is hidden too: a page that is switched off draws nothing and slows its timers, and
                // the steps work unseen.
                controller.IsVisible = true;
                _timer = new System.Windows.Forms.Timer { Interval = 500 };
                _timer.Tick += (_, _) => Follow(front: false);
                _timer.Start();
                Navigate(_wanted ?? _request.Start);
                Follow(front: true);
            }
            catch (Exception e)
            {
                // Closed while it was still coming up: nothing failed.
                if (Closed) return;
                _host._log?.Invoke($"The window can't open: {e.GetType().Name} 0x{e.HResult:X8}");
                Closed = true;
                Release();
                _ended(PageEnd.NotAvailable);
            }
        }

        private void Wire(CoreWebView2 core)
        {
            var settings = core.Settings;
            settings.AreDevToolsEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.IsWebMessageEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            core.NavigationStarting += Starting;
            core.FrameNavigationStarting += (_, e) =>
            {
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var address) || !_request.Rules.Frame(address)) e.Cancel = true;
            };
            core.WebResourceResponseReceived += (_, e) =>
            {
                // Cloudflare names its own check pages in this header.
                if (_document > 0 && e.Request.Uri == _asked && e.Response.Headers.Contains("cf-mitigated")
                    && e.Response.Headers.GetHeader("cf-mitigated") == "challenge") _check = _document;
            };
            core.NavigationCompleted += (_, e) =>
            {
                if (e.NavigationId == _navigation)
                {
                    _navigating = false;
                    // From here on a press is one on this page.
                    _host.PressedSinceAsked();
                    // Cancelled, or an answer with no page such as a download: the page before it still stands.
                    if (e.NavigationId == _came)
                    {
                        (_status, _failed) = (e.HttpStatusCode, OpeningAgainHelps(e.HttpStatusCode, e.IsSuccess));
                        if (_status == FormExpired) _ = Reopen(byThePilot: false);
                    }
                }
                // A check is no refusal: the page comes once it is passed.
                if (e.HttpStatusCode > 0 && _check != _document && Uri.TryCreate(core.Source, UriKind.Absolute, out var at) && at.Host == _request.Start.Host)
                    _request.Answered?.Invoke(e.HttpStatusCode);
                // Each page anew: the window takes the page's size, so a sign-in form has no scrollbar. Again a moment
                // later, for a page that draws itself after it has loaded.
                if (!e.IsSuccess) return;
                _ = FitAsync();
                var again = new System.Windows.Forms.Timer { Interval = 1200 };
                again.Tick += (_, _) => { again.Dispose(); _ = FitAsync(); };
                again.Start();
            };
            core.ContentLoading += (_, e) => (_acted, _came) = (false, e.NavigationId);
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var address)) return;
                var inFront = _form is { Visible: true } form && GetForegroundWindow() == form.Handle;
                var clicked = PageRules.ByThePilot(e.IsUserInitiated, redirected: false, own: false, inFront, RecentInput(), _acted);
                switch (EmbeddedSignIn.Popup(_request.Rules, address, clicked))
                {
                    // A sign-in with Google opened as a pop-up: the same notice, in this window.
                    case EmbeddedSignIn.PopupMove.Notice:
                        Notice(EmbeddedSignIn.Refuses(address)!);
                        break;
                    // A pop-up of the site's own (a second step of its sign-in): in this window, not lost.
                    case EmbeddedSignIn.PopupMove.SameWindow:
                        Popups.Add(address);
                        // After the request has returned: a navigation started inside it never ends.
                        _host._post?.Invoke(() =>
                        {
                            try { if (!Closed) core.Navigate(address.AbsoluteUri); }
                            catch (Exception x) when (x is InvalidOperationException or COMException) { }
                        });
                        break;
                    // Register, Helpdesk, Privacy: in the pilot's browser.
                    case EmbeddedSignIn.PopupMove.Browser:
                        Popups.Add(address);
                        _host._opener.OpenClicked(address);
                        break;
                }
            };
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.PermissionRequested += (_, e) => (e.State, e.Handled) = (CoreWebView2PermissionState.Deny, true);
            core.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
            core.BasicAuthenticationRequested += (_, e) => e.Cancel = true;
            core.ServerCertificateErrorDetected += (_, e) => e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
            core.ProcessFailed += (_, e) =>
            {
                if (e.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited
                    or CoreWebView2ProcessFailedKind.RenderProcessExited) || Closed) return;
                Closed = true;
                _ended(PageEnd.Crashed);
                _host._post?.Invoke(Release);
            };
        }

        private void Starting(object? sender, CoreWebView2NavigationStartingEventArgs e)
        {
            var own = _own && !e.IsRedirected;
            if (!e.IsRedirected) _own = false;
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var address))
            {
                e.Cancel = true;
                return;
            }
            // wayPoint's own notice, drawn from a string: let through once.
            if (_notice && address.Scheme is "data" or "about")
            {
                (_notice, _noticeUp) = (false, true);
                (_document, _navigating, _navigation) = (_document + 1, true, e.NavigationId);
                return;
            }
            // The notice's own choice, and only from the notice: a page can't take it.
            if (address == EmbeddedSignIn.UseBrowser)
            {
                e.Cancel = true;
                if (_noticeUp && _request.Browser is { } browser) browser();
                return;
            }
            // A provider that refuses a browser inside another program: stopped, and the window says what to do instead.
            if (EmbeddedSignIn.Refuses(address) is { } provider)
            {
                e.Cancel = true;
                Notice(provider);
                return;
            }
            var inFront = _form is { Visible: true } form && GetForegroundWindow() == form.Handle;
            var there = _host.AtTheWindow?.Invoke() ?? (inFront && RecentInput());
            var pressed = _host.PressedSinceAsked();
            var clicked = PageRules.ByThePilot(e.IsUserInitiated, e.IsRedirected, own, there, there, _acted);
            var verdict = _document == 0 && address.AbsoluteUri == "about:blank" ? PageVerdict.Load : _request.Rules.Page(address, clicked);
            if (verdict == PageVerdict.Load)
            {
                _noticeUp = false;
                if (clicked && pressed) _reopened = false;
                (_document, _navigating, _navigation) = (_document + 1, true, e.NavigationId);
                _asked = e.Uri.Split('#')[0];
                return;
            }
            e.Cancel = true;
            if (verdict == PageVerdict.Browser) _host._opener.OpenClicked(address);
            // Sent to another site's sign-in: said, with Back and the way to the pilot's browser, rather than nothing.
            else if (EmbeddedSignIn.Explains(address, _shown && _form is { Visible: true })) Elsewhere(address);
        }

        private void Elsewhere(Uri address)
        {
            Refused.Add(address.Host);
            _host._log?.Invoke($"The window stopped a move to another site ({address.Host}) and said so.");
            _host._post?.Invoke(() =>
            {
                try
                {
                    if (Closed || _core is not { } core) return;
                    _notice = true;
                    core.NavigateToString(EmbeddedSignIn.ElsewherePage(_request.Account ?? EmbeddedSignIn.Unnamed, address, _request.Browser is not null));
                }
                catch (Exception x) when (x is InvalidOperationException or COMException) { }
            });
        }

        /// <summary>Shows the notice for a provider that refuses this window; Back to sign-in returns to the page before it.</summary>
        private void Notice(string provider)
        {
            Refused.Add(provider);
            _host._log?.Invoke($"The window stopped a {provider} sign-in: {provider} refuses browsers inside other apps.");
            _host._post?.Invoke(() =>
            {
                try
                {
                    if (Closed || _core is not { } core) return;
                    _notice = true;
                    core.NavigateToString(EmbeddedSignIn.Page(provider, _request.Account ?? EmbeddedSignIn.Unnamed, _request.Browser is not null));
                }
                catch (Exception x) when (x is InvalidOperationException or COMException) { }
            });
        }

        private void Navigate(Uri address)
        {
            _own = true;
            _core!.Navigate(address.AbsoluteUri);
        }

        // 401, 403 and 429 would come again, and 422 is a form to go on with: opening the start afresh helps with none of them.
        internal static bool OpeningAgainHelps(int status, bool success) => status == 0 ? !success : status >= 400 && status is not (401 or 403 or 422 or 429);

        private async Task Reopen(bool byThePilot)
        {
            var document = _document;
            // Asked again after the wait. An own navigation that has not started yet brings another page anyway.
            bool Stuck() => !Closed && _core is not null && document == _document && !_navigating && !_own && _failed && _check != document
                && (!_everActed || byThePilot && _request.OnlyTurnsPages) && (byThePilot || !_reopened && _reopens < MostReopens);
            if (_reopening || !Stuck()) return;
            _reopening = true;
            try
            {
                if (_request.Turn is { } turn && !await turn() || !Stuck()) return;
                _host._log?.Invoke(_status == 0 ? "The window opens its start again: the page did not load." : $"The window opens its start again: the page answered {_status}.");
                if (!byThePilot) (_reopened, _reopens) = (true, _reopens + 1);
                Navigate(_request.Start);
            }
            // The browser may have gone a moment before it says so.
            catch (Exception x) when (x is InvalidOperationException or COMException) { }
            finally { _reopening = false; }
        }

        private void Follow(bool front)
        {
            if (Closed || _form is not { IsDisposed: false } form) return;
            if (!_shown || !_host.MayShow())
            {
                if (form.Visible) form.Hide();
                return;
            }
            // Not before the browser is up: a form shown early takes the focus and a taskbar entry for nothing.
            if (_controller is null) return;
            var (shown, behind) = (form.Visible, _behind);
            if (!shown)
            {
                form.Behind = behind;
                // Windows activates one that is shown maximised, whatever it is told.
                if (behind) form.WindowState = FormWindowState.Normal;
                form.Show();
                Interlocked.Increment(ref _host._shows);
            }
            // Made while its window was hidden, the browser stays switched off and sized for the hidden window: the
            // pilot would see an empty frame. Switched on and fitted each time the window is on the screen.
            try
            {
                if (_controller is { } browser)
                {
                    if (!browser.IsVisible) browser.IsVisible = true;
                    var fit = new Rectangle(Point.Empty, form.ClientSize);
                    if (browser.Bounds != fit) browser.Bounds = fit;
                }
            }
            catch (Exception x) when (x is InvalidOperationException or COMException) { }
            // A window behind wayPoint kept on top would never be seen. Set on the shown window: Windows drops it on a
            // window that was never shown.
            var top = _host.OnTop();
            if (behind)
            {
                // TopMost would activate it.
                if ((GetWindowLong(form.Handle, ExtendedStyle) & OnTopStyle) != 0 != top)
                {
                    // Windows now and then ignores "on top" for a window just shown, says it worked, and goes on ignoring it until "not on top" was asked.
                    SetWindowPos(form.Handle, -2, 0, 0, 0, 0, SamePlace | NotActive);
                    if (top) SetWindowPos(form.Handle, -1, 0, 0, 0, 0, SamePlace | NotActive);
                }
            }
            else if (form.TopMost != top) form.TopMost = top;
            if (front || !shown)
            {
                if (!behind && form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
                // Its screen may have gone while it was hidden.
                if (!WindowPlace.OnAScreen(form.Bounds, form.DeviceDpi))
                {
                    var work = Screen.PrimaryScreen!.WorkingArea;
                    form.Location = new(work.X + (work.Width - form.Width) / 2, work.Y + (work.Height - form.Height) / 2);
                }
                if (!behind) form.Activate();
            }
        }

        /// <summary>The size the page itself reads; only read, nothing on the page is changed or hidden.</summary>
        internal const string PageSizeScript = "JSON.stringify([document.documentElement.scrollWidth, document.documentElement.scrollHeight])";

        /// <summary>How often the window was fitted to its page, for the tests.</summary>
        internal int Fits;

        /// <summary>On the UI thread: grows the window to its page, at the window's own scale, within 90% of its screen.</summary>
        internal async Task FitAsync()
        {
            try
            {
                if (Closed || _core is not { } core || _controller is not { } browser || _form is not { IsDisposed: false } form) return;
                var json = await core.ExecuteScriptAsync(PageSizeScript);
                if (Closed || _form is not { IsDisposed: false } || JsonSerializer.Deserialize<string>(json) is not { } text
                    || JsonSerializer.Deserialize<int[]>(text) is not [var width, var height]) return;
                var work = Screen.FromControl(form).WorkingArea;
                var fitted = Fitted(form.Bounds, form.ClientSize, new(width, height), browser.RasterizationScale * browser.ZoomFactor, work);
                if (fitted != form.Bounds) form.Bounds = fitted;
                Fits++;
            }
            // The browser or the page may have gone a moment before it says so.
            catch (Exception x) when (x is InvalidOperationException or COMException or JsonException) { }
        }

        /// <summary>
        /// The window that shows a page of <paramref name="page"/> CSS pixels without a scrollbar: never smaller than it is, at
        /// most 90% of the working area, and centred on it when it changes.
        /// </summary>
        internal static Rectangle Fitted(Rectangle window, Size client, Size page, double scale, Rectangle work)
        {
            var frame = window.Size - client;
            var cap = new Size(work.Width * 9 / 10, work.Height * 9 / 10);
            var wanted = new Size(
                Math.Max(window.Width, (int)Math.Ceiling(page.Width * scale) + frame.Width),
                Math.Max(window.Height, (int)Math.Ceiling(page.Height * scale) + frame.Height));
            var size = new Size(Math.Min(wanted.Width, Math.Max(cap.Width, Math.Min(window.Width, work.Width))),
                Math.Min(wanted.Height, Math.Max(cap.Height, Math.Min(window.Height, work.Height))));
            if (size == window.Size) return window;
            return new(work.X + (work.Width - size.Width) / 2, work.Y + (work.Height - size.Height) / 2, size.Width, size.Height);
        }

        public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
        {
            if (Closed || _host._post is null) return Task.FromResult<PageAnswer?>(null);
            var done = new TaskCompletionSource<PageAnswer?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _host._post(async () =>
            {
                try { done.TrySetResult(await Ask(command, acts, document)); }
                catch (Exception e)
                {
                    _host._log?.Invoke($"The page could not be asked: {e.GetType().Name}");
                    done.TrySetResult(null);
                }
            });
            // A post after the UI loop has ended is dropped: nobody waits for it for ever.
            return Capped(done.Task);
        }

        private static async Task<PageAnswer?> Capped(Task<PageAnswer?> asked)
        {
            try { return await asked.WaitAsync(AskCap); }
            catch (TimeoutException) { return null; }
        }

        private async Task<PageAnswer?> Ask(string command, bool acts, int? wanted)
        {
            if (Closed || _core is not { } core || _document == 0) return null;
            if (wanted is { } d && (d != _document || _navigating)) return null;
            var document = _document;
            var address = new Uri(core.Source);
            if (_navigating) return new(document, address, null);
            if (_check == document) return new(document, address, null) { Check = true };
            // By the status alone: an error page may look like any page of the site.
            if (_status is >= 500 and <= 599) return new(document, address, null) { Down = true };
            if (acts) _acted = _everActed = true;
            var json = await core.ExecuteScriptAsync($"({_request.Script})({command})");
            // An answer from a page that has gone says nothing about the new one.
            return new(document, address, json == "null" || (!acts && document != _document) ? null : json);
        }

        /// <summary>What of the browser's own helpers is on: every one is to be off.</summary>
        public Task<IReadOnlyDictionary<string, bool>?> SettingsAsync()
        {
            var done = new TaskCompletionSource<IReadOnlyDictionary<string, bool>?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _host._post!(() => done.TrySetResult(_core?.Settings is not { } s ? null : new Dictionary<string, bool>
            {
                ["devTools"] = s.AreDevToolsEnabled, ["hostObjects"] = s.AreHostObjectsAllowed, ["webMessages"] = s.IsWebMessageEnabled,
                ["passwordSaving"] = s.IsPasswordAutosaveEnabled, ["autofill"] = s.IsGeneralAutofillEnabled,
            }));
            return done.Task;
        }

        public void Go(Uri address) => _host._post?.Invoke(() =>
        {
            _wanted = address;
            try { if (!Closed && _core is not null) Navigate(address); }
            // The browser may have gone a moment before it says so.
            catch (Exception x) when (x is InvalidOperationException or COMException) { }
        });

        public void ShowBehind()
        {
            if (!_shown) (_behind, _shown) = (true, true);
            _host._post?.Invoke(() => Follow(front: false));
        }

        public void Front()
        {
            (_behind, _shown) = (false, true);
            _host._post?.Invoke(() => Follow(front: true));
        }

        public void Again()
        {
            (_behind, _shown) = (false, true);
            _host._post?.Invoke(() =>
            {
                Follow(front: true);
                _reopened = false;
                _ = Reopen(byThePilot: true);
            });
        }

        public void Hide()
        {
            _shown = false;
            _host._post?.Invoke(() => Follow(front: false));
        }

        public void Name(string? title)
        {
            _name = title;
            _host._post?.Invoke(() => { if (_form is { IsDisposed: false } form) form.Text = _name ?? _request.Title; });
        }

        public void Close()
        {
            Closed = true;
            _host._post?.Invoke(Release);
        }

        /// <summary>On the UI thread. It accepts a form Windows Forms has destroyed already.</summary>
        /// <summary>
        /// The page window's frame: the wayPoint diamond as its icon, as wayPoint's own window has, and a title that says what
        /// it is for. The icon goes with the form.
        /// </summary>
        internal static PageForm NewForm(string title)
        {
            var icon = TrayIcon.Draw();
            var form = new PageForm
            {
                Text = title, Icon = icon, Size = new Size(1100, 820), StartPosition = FormStartPosition.CenterScreen, ShowInTaskbar = true,
            };
            form.Disposed += (_, _) => icon.Dispose();
            return form;
        }

        internal sealed class PageForm : Form
        {
            public bool Behind;
            protected override bool ShowWithoutActivation => Behind;
        }

        internal void Release()
        {
            Closed = true;
            var (timer, controller, form) = (_timer, _controller, _form);
            (_timer, _controller, _core, _form) = (null, null, null, null);
            try
            {
                timer?.Dispose();
                controller?.Close();
                form?.Dispose();
            }
            catch (Exception e) when (e is InvalidOperationException or COMException)
            {
                _host._log?.Invoke($"Closing the window failed: {e.GetType().Name}");
            }
            lock (_host._windows) _host._windows.Remove(this);
        }
    }
}
