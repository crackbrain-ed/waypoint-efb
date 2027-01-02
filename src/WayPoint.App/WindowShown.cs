using System.Runtime.InteropServices;

namespace WayPoint.App;

/// <summary>The one call that brings another program's window back to the screen for a press of wayPoint's.</summary>
internal static class WindowShown
{
    /// <summary>Windows' "show, and don't activate": what is in front keeps the keyboard.</summary>
    private const int NoActivate = 4;

    public static void Behind(nint window) => ShowWindow(window, NoActivate);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint window, int command);
}
