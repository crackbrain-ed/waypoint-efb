using System.Diagnostics;
using WayPoint.Core.Lock;

namespace WayPoint.App;

/// <summary>The tray icon with Open and Exit. The icon is drawn here, so no asset is shipped.</summary>
public sealed class TrayIcon : IDisposable
{
    /// <summary>The program's one end. Only Program calls it, after it has said that the end is wanted.</summary>
    internal static void End() => Application.Exit();

    private readonly NotifyIcon _icon;
    private readonly Icon _drawing;
    private readonly Form _owner;

    /// <param name="open">Open and double click: show wayPoint.</param>
    /// <param name="exit">Exit in the menu.</param>
    public TrayIcon(Action open, Action exit, Action<string> log, PinLock pin)
    {
        _drawing = Draw();
        // A small invisible window of wayPoint's own: Windows' confirmation needs a window to belong to.
        _owner = new Form { ShowInTaskbar = false, Opacity = 0, Size = new Size(0, 0), FormBorderStyle = FormBorderStyle.None };
        _ = _owner.Handle;
        OnWindowsEnd(_owner, () => WindowsEnds?.Invoke());
        var menu = new ContextMenuStrip();
        var items = new TrayMenu(pin, new WindowsConfirmation(() => _owner.Handle), Tell, open, exit);
        void Fill()
        {
            menu.Items.Clear();
            foreach (var (text, go) in items.Items()) menu.Items.Add(text, null, (_, _) => go());
        }
        // Filled once now and again on opening: Windows Forms cancels the opening of an empty menu.
        Fill();
        menu.Opening += (_, e) => { Fill(); e.Cancel = false; };
        _icon = new NotifyIcon { Icon = _drawing, Text = "wayPoint", ContextMenuStrip = menu, Visible = true };
        _icon.DoubleClick += (_, _) => open();
    }

    /// <summary>Takes the words and the balloon, and says which way they go; none: the balloon.</summary>
    internal Func<string, Action<string>, Task>? Way { get; set; }

    /// <summary>Windows shuts down or the pilot signs out, for certain. Windows may end the program as soon as this returns.</summary>
    internal Action? WindowsEnds { get; set; }

    internal static void OnWindowsEnd(Form form, Action ends) =>
        form.FormClosed += (_, e) => { if (e.CloseReason == CloseReason.WindowsShutDown) ends(); };

    public void Tell(string text)
    {
        if (Way is { } way) _ = way(text, Balloon);
        else Balloon(text);
    }

    private void Balloon(string text) => _icon.ShowBalloonTip(5000, "wayPoint", text, ToolTipIcon.Info);

    /// <summary>The page in the browser, for when wayPoint's own window can't be used.</summary>
    public static void OpenPage(string url, Action<string> log)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            log($"The browser could not be opened: {e.Message}");
        }
    }

    /// <summary>The wayPoint diamond, from the icon built into the program.</summary>
    internal static Icon Draw()
    {
        using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("wayPoint.ico")!;
        return new Icon(stream);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _owner.Dispose();
        _drawing.Dispose();
    }
}
