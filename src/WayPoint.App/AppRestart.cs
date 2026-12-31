using System.ComponentModel;
using System.Diagnostics;

namespace WayPoint.App;

/// <summary>After a reset is asked: a new wayPoint with the same start, then this one closes the normal way.</summary>
internal static class AppRestart
{
    /// <summary>The same start, but the reset is done once, and the pilot who pressed it sees the window.</summary>
    internal static IEnumerable<string> Again(string[] args) =>
        args.Where(a => !a.Equals("--reset", StringComparison.OrdinalIgnoreCase) && !AppOptions.IsTray(a));

    /// <param name="end">wayPoint's own end, which first says that it is wanted.</param>
    public static void Restart(string[] args, Action end, Action<string> log)
    {
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            foreach (var arg in Again(args)) start.ArgumentList.Add(arg);
            Process.Start(start);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // The reset is still done at the next start the pilot makes.
            log($"Reset: wayPoint could not start itself again ({e.GetType().Name}); it is done at the next start.");
        }
        end();
    }
}
