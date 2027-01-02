using System.Globalization;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>
/// The pilot's own end of wayPoint, from the tray or by closing the window. What would be lost is asked about in one question.
/// Windows, an update and a reset end wayPoint without coming by here.
/// </summary>
/// <param name="reasons">Each says what an end loses now, or null for nothing.</param>
/// <param name="ask">Shows the question; true to exit, false to keep wayPoint open, null when wayPoint ended over it.</param>
internal sealed class ExitQuestion(IReadOnlyList<Func<Task<string?>>> reasons, Func<IReadOnlyList<string>, bool?> ask, Action exit, Action<string> log)
{
    private static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(5);
    private bool _asking;

    /// <param name="kept">The pilot keeps wayPoint open.</param>
    public async void Press(Action? kept = null)
    {
        if (_asking) return;
        _asking = true;
        try
        {
            var lost = new List<string>();
            foreach (var reason in reasons)
            {
                // No answer holds nobody back: the last save says in the log how it went.
                try { if (await reason().WaitAsync(AnswerWait) is { } text) lost.Add(text); }
                catch (Exception e) { log($"Exit: what would be lost is not known ({e.GetType().Name})."); }
            }
            bool? go = true;
            try { go = lost.Count == 0 ? true : ask(lost); }
            catch (Exception e) { log($"Exit: the question could not be shown ({e.GetType().Name})."); }
            if (go == true) exit();
            else if (go == false) kept?.Invoke();
        }
        finally { _asking = false; }
    }

    /// <param name="last">When the flight was saved last; null for never.</param>
    public static string NotSaved(DateTimeOffset? last, DateTimeOffset now)
    {
        const string gone = "That can't be taken back.";
        if (last?.UtcDateTime is not { } at) return $"Your flight is not saved yet, and wayPoint keeps trying to save it. It is lost when you exit. {gone}";
        var when = at.ToString(at.Date == now.UtcDateTime.Date ? "HH:mm'Z'" : "d MMM, HH:mm'Z'", CultureInfo.InvariantCulture);
        return $"Your flight was last saved at {when}, and wayPoint keeps trying to save it. What came after is lost when you exit. {gone}";
    }

    public static string EndOpen(EndLeftOpen end)
    {
        var report = end.Callsign.Length == 0 ? "Your report" : $"The report for {end.Callsign}";
        if (end.MayBeSent) return $"{report} may already be sent. Look in {end.Tracker} before you exit.";
        return end switch
        {
            { Asks: true, Report: true } => $"{report} waits for your answer. wayPoint asks again when you start it.",
            { Asks: true } => "How your flight ended waits for your answer. wayPoint asks again when you start it.",
            { Sends: true } => $"{report} was not seen as sent. wayPoint doesn't send it once you exit.",
            _ => $"{report} was not seen as sent. Look in {end.Tracker} before you exit.",
        };
    }
}

/// <summary>The question's window. Enter, Escape and its close button keep wayPoint open.</summary>
internal sealed class ExitWindow : Form
{
    private readonly bool _dark;
    private bool _ended;

    /// <returns>Null: Windows, an update or a reset closed it.</returns>
    public static bool? Ask(IReadOnlyList<string> lost)
    {
        using var window = new ExitWindow(lost, DesktopWindow.WindowsIsDark());
        return window.ShowDialog() == DialogResult.OK ? true : window._ended ? null : false;
    }

    internal ExitWindow(IReadOnlyList<string> lost, bool dark)
    {
        _dark = dark;
        int Scaled(int units) => units * DeviceDpi / 96;
        var colours = dark ? BarColours.Dark : BarColours.Light;
        var family = SystemFonts.MessageBoxFont!.FontFamily;
        var (plain, strong) = (new Font(family, Scaled(15), GraphicsUnit.Pixel), new Font(family, Scaled(20), FontStyle.Bold, GraphicsUnit.Pixel));
        (Text, AutoScaleMode, StartPosition) = ("wayPoint", AutoScaleMode.None, FormStartPosition.CenterScreen);
        (FormBorderStyle, MaximizeBox, MinimizeBox, TopMost) = (FormBorderStyle.FixedSingle, false, false, true);
        (BackColor, ForeColor, Font, AutoSize, AutoSizeMode) = (colours.Back, colours.Text, plain, true, AutoSizeMode.GrowAndShrink);

        var rows = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(Scaled(24)) };
        Label Says(string text, Font font) => new() { Text = text, Font = font, AutoSize = true, UseMnemonic = false, MaximumSize = new(Scaled(420), 0), Margin = new(0, 0, 0, Scaled(12)) };
        rows.Controls.Add(Says("Exit wayPoint?", strong));
        foreach (var text in lost) rows.Controls.Add(Says(text, plain));

        Button Press(string text, DialogResult result, Color back, Color fore, Color line)
        {
            var button = new Button { Text = text, DialogResult = result, AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = fore, Padding = new(Scaled(10), Scaled(6), Scaled(10), Scaled(6)), Margin = new(0, Scaled(8), Scaled(12), 0) };
            button.FlatAppearance.BorderColor = line;
            return button;
        }
        // The accent of the pages, light and dark.
        var (accent, onAccent) = dark ? (Color.FromArgb(0x8C, 0xCB, 0xFF), Color.FromArgb(0x06, 0x12, 0x1C)) : (Color.FromArgb(0x0A, 0x57, 0x9C), Color.White);
        var keep = Press("Keep wayPoint open", DialogResult.Cancel, accent, onAccent, accent);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        buttons.Controls.AddRange([keep, Press("Exit wayPoint", DialogResult.OK, colours.Back, colours.Text, colours.Text)]);
        rows.Controls.Add(buttons);
        Controls.Add(rows);
        (AcceptButton, CancelButton, ActiveControl) = (keep, keep, keep);
        var icon = Icon = TrayIcon.Draw();
        FormClosing += (_, e) => _ended |= e.CloseReason is CloseReason.ApplicationExitCall or CloseReason.WindowsShutDown;
        Disposed += (_, _) => { plain.Dispose(); strong.Dispose(); icon.Dispose(); };
        UnseenWindows.Apply(this);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DesktopWindow.DarkFrame(Handle, _dark);
    }

    /// <summary>Else it could stand behind a wayPoint kept on top: TopMost may be ignored for a window just shown.</summary>
    protected override void OnShown(EventArgs e)
    {
        OnTop.Set(Handle, true);
        base.OnShown(e);
    }
}
