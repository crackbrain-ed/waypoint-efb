using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace WayPoint.Tests;

/// <summary>
/// The program's DPI mode, set before any test makes a window. Without it a scaled screen gives virtualised pixels to
/// some tests and real ones to others, by what ran before.
/// </summary>
internal static class TestDpi
{
    [ModuleInitializer]
    internal static void Set()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        // Before the first window is made; a program a test starts inherits it.
        Environment.SetEnvironmentVariable(WayPoint.App.UnseenWindows.Variable, "1");
    }
}
