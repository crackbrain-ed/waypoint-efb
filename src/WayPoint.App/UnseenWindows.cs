using System.Runtime.InteropServices;

namespace WayPoint.App;

/// <summary>
/// For the test suite only: its windows stay real (place, size, full screen) but are not drawn, so a run does not flash
/// over whatever is on the screen. Set through the environment, which the programs a test starts inherit.
/// </summary>
internal static class UnseenWindows
{
    public const string Variable = "WAYPOINT_TEST_UNSEEN_WINDOWS";
    private const int CloakAttribute = 13;

    /// <summary>For a test's start on a desktop no screen shows: the windows are drawn, and all else stays as in a test run.</summary>
    public const string Drawn = "drawn";

    /// <summary>A test run whose windows are not drawn.</summary>
    internal static readonly bool On = Environment.GetEnvironmentVariable(Variable) == "1";

    /// <summary>A test run: no notification reaches Windows, and nothing is written into its settings.</summary>
    internal static readonly bool Test = On || Environment.GetEnvironmentVariable(Variable) == Drawn;

    public static void Apply(Form form)
    {
        if (!On) return;
        // Again for each handle: WinForms makes a new one when some styles change.
        form.HandleCreated += (_, _) => Cloak(form.Handle, true);
        if (form.IsHandleCreated) Cloak(form.Handle, true);
    }

    /// <summary>
    /// A cloaked window is open and draws, and is not seen. It sends the window no message, so any thread of the program
    /// may ask. A test run's cloak is never lifted.
    /// </summary>
    public static void Cloak(IntPtr window, bool on)
    {
        if (On && !on) return;
        var value = on ? 1 : 0;
        _ = DwmSetWindowAttribute(window, CloakAttribute, ref value, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
