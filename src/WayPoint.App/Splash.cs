using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

namespace WayPoint.App;

/// <summary>What wayPoint's own window asks of the splash, from its thread.</summary>
internal interface ISplash
{
    /// <summary>False from the end on, at the latest when its longest time is over, even when its own thread stands still.</summary>
    bool Standing { get; }

    /// <summary>What is missing to the shortest time it stands.</summary>
    TimeSpan Hold { get; }

    /// <summary>Takes it off the screen now. Never waits. Any thread may ask, more than once.</summary>
    void End();
}

/// <summary>What a start is, for whether it shows the splash.</summary>
/// <param name="First">It is the one instance of its data folder, not a start that only calls the running one.</param>
/// <param name="ShowsWindow">It opens wayPoint's window. One with --tray does not.</param>
/// <param name="Unseen">A test's or a script's start.</param>
internal sealed record SplashStart(bool First, bool ShowsWindow, bool Unseen);

/// <summary>
/// The small window with the start picture, there while the program and its page start. It has a thread of its own, which
/// can't keep the program running: the start never waits for it. It never takes the focus and is in no list of windows.
/// </summary>
internal sealed class Splash : ISplash, IDisposable
{
    public const string Title = "wayPoint is starting";
    /// <summary>A window that is there for less reads as a fault of the screen.</summary>
    public static readonly TimeSpan Shortest = TimeSpan.FromMilliseconds(700);
    public static readonly TimeSpan Longest = TimeSpan.FromSeconds(6);

    private readonly Action<string> _log;
    private readonly Look _look;
    private readonly long _began = Stopwatch.GetTimestamp();
    private readonly object _gate = new();
    private long _painted;
    private Window? _window;
    private volatile bool _over;

    /// <summary>What the splash needs to know, asked on its own thread.</summary>
    /// <param name="Place">Where it stands, in physical pixels.</param>
    /// <param name="Still">The finished picture at once.</param>
    /// <param name="Refused">This start has none after all: another program fills that screen, or holds wayPoint's port.</param>
    internal sealed record Seen(Rectangle Place, bool Dark, bool Still, bool Refused);

    /// <param name="Ask">Reads what the splash needs.</param>
    /// <param name="Draw">Draws a moment; a test puts its own here.</param>
    internal sealed record Look(Func<Seen> Ask, Action<Graphics, Size, double, SplashDrawing.Colours, SplashFont, bool> Draw)
    {
        /// <summary>Runs on the splash's thread once its window is on the screen.</summary>
        public Action? Shown { get; init; }
    }

    private Splash(Look look, Action<string> log) => (_look, _log) = (look, log);

    public static bool Wanted(SplashStart start) => start is { First: true, ShowsWindow: true, Unseen: false };

    /// <summary>Starts it, or gives null for a start that has none. Returns at once.</summary>
    /// <param name="port">The port wayPoint will ask for: when it is taken the start ends with a message instead.</param>
    /// <param name="shown">Runs on the splash's thread once its first frame is on the screen.</param>
    public static Splash? Begin(SplashStart start, string dataFolder, int port, Action<string> log, Action? shown = null) =>
        Wanted(start) ? Begin(new Look(() => Ask(dataFolder, port), SplashDrawing.Draw) { Shown = shown }, log) : null;

    internal static Splash Begin(Look look, Action<string> log)
    {
        var splash = new Splash(look, log);
        var thread = new Thread(splash.Run) { IsBackground = true, Name = "Splash" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return splash;
    }

    public bool Standing => !_over && Since < Longest;

    public TimeSpan Hold
    {
        get
        {
            // Not on the screen yet: there is nothing to hold a ready page for.
            if (_over || Volatile.Read(ref _painted) == 0) return TimeSpan.Zero;
            var missing = Shortest - Since;
            return missing > TimeSpan.Zero ? missing : TimeSpan.Zero;
        }
    }

    /// <summary>The time since the first painted frame; before it, since the start.</summary>
    private TimeSpan Since => Stopwatch.GetElapsedTime(Volatile.Read(ref _painted) is var painted and not 0 ? painted : _began);

    public void End()
    {
        Window? window;
        lock (_gate)
        {
            if (_over) return;
            _over = true;
            window = _window;
            // Off the screen without its thread's help, which may be busy.
            if (window is not null) UnseenWindows.Cloak(window.Place, true);
        }
        // Its thread closes it when it comes to it; nobody waits for that.
        try { window?.BeginInvoke(window.Close); }
        catch (InvalidOperationException) { } // Closed already.
    }

    public void Dispose() => End();

    private void Run()
    {
        try
        {
            var seen = _look.Ask();
            if (seen.Refused || _over) return;
            using var font = new SplashFont();
            using var form = new Window(this, seen, font);
            form.FormClosed += (_, _) => _over = true;
            _ = form.Handle;
            form.Show();
            // Painted before it is seen: no frame of it is ever empty.
            form.Refresh();
            lock (_gate)
            {
                // Too late: from its longest time on wayPoint's window is shown, and nothing comes over it.
                if (_over || Since >= Longest) return;
                Volatile.Write(ref _painted, Stopwatch.GetTimestamp());
                (form.Place, _window) = (form.Handle, form);
                UnseenWindows.Cloak(form.Handle, false);
            }
            form.Begin();
            _look.Shown?.Invoke();
            Application.Run(form);
        }
        catch (Exception e) { Failed(e); }
        finally { _over = true; }
    }

    private void Failed(Exception e)
    {
        var told = _over;
        End();
        if (!told) _log($"The start picture ended early: {e.GetType().Name}");
    }

    /// <summary>What this PC says at the start, only read.</summary>
    /// <param name="Dark">Windows' own theme for programs.</param>
    /// <param name="Animated">Windows' own "Animation effects".</param>
    /// <param name="Front">The window in front; null when there is none.</param>
    /// <param name="PortTaken">Another program holds wayPoint's port.</param>
    internal sealed record Pc(bool Dark, bool Animated, Front? Front, bool PortTaken);

    /// <param name="Ours">It belongs to this program.</param>
    internal sealed record Front(Rectangle Area, string Name, int Style, bool Ours);

    /// <summary>
    /// What the page drew last goes before Windows' theme; less movement holds when either asks for it. None at all beside a
    /// taken port, or over another program that fills the splash's screen, as a sim does.
    /// </summary>
    /// <param name="screen">All of the screen the splash would stand on.</param>
    internal static Seen Decide(SavedWindow? saved, Rectangle place, Rectangle screen, Pc pc) => new(place,
        saved?.Theme is { } theme ? theme == "dark" : pc.Dark,
        saved?.LessMovement == true || !pc.Animated,
        pc.PortTaken || pc.Front is { Ours: false } front && Fills(screen, front.Area, front.Name, front.Style));

    internal static Seen Ask(string dataFolder, int port)
    {
        var saved = new WindowFile(dataFolder, _ => { }).Load();
        var place = DesktopWindow.SplashPlace(saved);
        return Decide(saved, place, Screen.FromRectangle(place).Bounds, new(DesktopWindow.WindowsIsDark(), Animated(), InFront(), Taken(port)));
    }

    private static bool Taken(int port)
    {
        try { return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(l => l.Port == port); }
        catch (NetworkInformationException) { return false; }
    }

    /// <summary>Windows' own "Animation effects". What can't be read counts as on, as in the browser.</summary>
    private static bool Animated() => !SystemParametersInfo(0x1042, 0, out var on, 0) || on != 0;

    private static Front? InFront()
    {
        var front = GetForegroundWindow();
        if (front == IntPtr.Zero || front == GetShellWindow() || !GetWindowRect(front, out var area)) return null;
        _ = GetWindowThreadProcessId(front, out var process);
        var name = new StringBuilder(64);
        _ = GetClassName(front, name, name.Capacity);
        return new(Rectangle.FromLTRB(area.Left, area.Top, area.Right, area.Bottom), name.ToString(), GetWindowLong(front, -16), process == (uint)Environment.ProcessId);
    }

    /// <summary>
    /// Whether a window fills the screen as a sim does. The desktop fills it too and is none; so does a maximised window over a
    /// taskbar that hides itself, which has a caption.
    /// </summary>
    internal static bool Fills(Rectangle screen, Rectangle window, string name, int style) =>
        name is not ("Progman" or "WorkerW") && (style & 0x00C00000) != 0x00C00000 && window.Contains(screen);

    /// <summary>
    /// The window itself: no caption, no entry in the taskbar or in Alt+Tab, never activated, never on top. It is made
    /// cloaked and uncloaked by <see cref="Run"/>.
    /// </summary>
    private sealed class Window : Form
    {
        private const int ToolWindow = 0x80, NoActivate = 0x08000000, MouseActivate = 0x21, ScaleChanged = 0x02E0, NoActivateAnswer = 3;
        private readonly Splash _splash;
        private readonly SplashFont _font;
        private readonly bool _still;
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };
        private SplashDrawing.Colours _colours;

        /// <summary>Its handle, for any thread.</summary>
        public IntPtr Place;

        public Window(Splash splash, Seen seen, SplashFont font)
        {
            (_splash, _font, _still) = (splash, font, seen.Still);
            _colours = seen.Dark ? SplashDrawing.Dark : SplashDrawing.Light;
            Text = Title;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            BackColor = _colours.Ground;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            Bounds = seen.Place;
            _timer.Tick += (_, _) => Step();
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var with = base.CreateParams;
                with.ExStyle |= ToolWindow | NoActivate;
                return with;
            }
        }

        public void Begin() => Step();

        /// <summary>Every 16 ms while the picture is drawn; once more when the longest time is over.</summary>
        private void Step()
        {
            _timer.Stop();
            var since = _splash.Since;
            if (_splash._over || since >= Longest)
            {
                _splash.End();
                return;
            }
            var drawn = _still || since.TotalMilliseconds >= SplashDrawing.End;
            Invalidate();
            _timer.Interval = drawn ? Math.Max(1, (int)(Longest - since).TotalMilliseconds) : 16;
            _timer.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UnseenWindows.Cloak(Handle, true);
            // Windows 11 rounds the corners and draws the line around them itself; before it the line is painted.
            var (round, line) = (2, ColorTranslator.ToWin32(_colours.Edge ?? _colours.Ground));
            if (DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int)) == 0 && DwmSetWindowAttribute(Handle, 34, ref line, sizeof(int)) == 0)
                _colours = _colours with { Edge = null };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var at = Volatile.Read(ref _splash._painted) == 0 ? 0 : _splash.Since.TotalMilliseconds;
            _splash._look.Draw(e.Graphics, ClientSize, at, _colours, _font, _still);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _splash.End();
        }

        protected override void WndProc(ref Message m)
        {
            // Whatever goes wrong here ends the picture and nothing else: Windows Forms would ask the pilot.
            try
            {
                if (m.Msg == MouseActivate) m.Result = NoActivateAnswer;
                // Made at its screen's scale already.
                else if (m.Msg != ScaleChanged) base.WndProc(ref m);
            }
            catch (Exception e)
            {
                _splash.Failed(e);
                // Else Windows asks for the same painting again and again until it is closed.
                ValidateRect(m.HWnd, IntPtr.Zero);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool ValidateRect(IntPtr window, IntPtr area);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Edges area);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int most);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] private static extern bool SystemParametersInfo(uint action, uint with, out int value, uint how);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
