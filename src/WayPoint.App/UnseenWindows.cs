using System.Runtime.InteropServices;

namespace WayPoint.App;

/// <summary>
/// For the test suite only: its windows stay real (place, size, full screen) but are not drawn, so a run does not flash
/// over whatever is on the screen. Set through the environment, which the programs a test starts inherit.
/// </summary>
internal static class UnseenWindows
{
    public const string Variable = "WAYPOINT_TEST_UNSEEN_WINDOWS";
    private const int Cloak = 13;

    /// <summary>A test run: windows are not drawn, and no notification reaches Windows.</summary>
    internal static readonly bool On = Environment.GetEnvironmentVariable(Variable) == "1";

    public static void Apply(Form form)
    {
        if (!On) return;
        // Again for each handle: WinForms makes a new one when some styles change.
        form.HandleCreated += (_, _) => Hide(form.Handle);
        if (form.IsHandleCreated) Hide(form.Handle);
    }

    private static void Hide(IntPtr window)
    {
        var yes = 1;
        _ = DwmSetWindowAttribute(window, Cloak, ref yes, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
