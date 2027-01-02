using System.Runtime.InteropServices;

namespace WayPoint.App;

/// <summary>Keeps a window over the others, or no longer, without activating it.</summary>
internal static class OnTop
{
    private const int ExtendedStyle = -20, Style = 0x8;
    private const uint SamePlace = 0x1 | 0x2, NotActive = 0x10;

    /// <summary>Asks Windows how it is, not Form.TopMost: that one says what was wanted, and setting it activates the window.</summary>
    public static void Set(IntPtr window, bool on)
    {
        if ((GetWindowLong(window, ExtendedStyle) & Style) != 0 == on) return;
        // On a busy PC Windows ignores "on top" for a window just shown, says it worked, and may go on so until "not on top" was asked.
        SetWindowPos(window, -2, 0, 0, 0, 0, SamePlace | NotActive);
        if (on) SetWindowPos(window, -1, 0, 0, 0, 0, SamePlace | NotActive);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
