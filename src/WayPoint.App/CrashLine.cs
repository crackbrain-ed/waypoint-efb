using WayPoint.Core.Report;

namespace WayPoint.App;

/// <summary>Writes a crash into the log and changes nothing else: what the pilot sees and how the program ends stay as they were.</summary>
internal static class CrashLine
{
    /// <summary>Called on the thread of the windows, as Windows Forms keeps its handler per thread.</summary>
    /// <param name="first">Run before anything is shown or ended: the splash goes.</param>
    public static void Watch(Action<string> log, Action? first = null)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Try(() => first?.Invoke());
            Try(() => log($"Crashed: {e.ExceptionObject}"));
        };
        // An exception on the windows' thread never gets there: Windows Forms catches it and asks the pilot.
        Application.ThreadException += (_, e) =>
        {
            Try(() => first?.Invoke());
            Try(() => log($"Crashed: {e.Exception}"));
            Ask(e.Exception);
            Try(() => log(LastRun.WentOn));
        };
    }

    /// <summary>
    /// What Windows Forms does while nobody handles the exception: its own dialog, then Continue goes on and Quit ends the
    /// program at once, so this returns after Continue only.
    /// </summary>
    private static void Ask(Exception exception)
    {
        using var dialog = new ThreadExceptionDialog(exception);
        if (dialog.ShowDialog() != DialogResult.Abort) return;
        Application.Exit();
        Environment.Exit(0);
    }

    private static void Try(Action write)
    {
        // Whatever goes wrong here must not stand in the place of the crash.
        try { write(); }
        catch (Exception) { }
    }
}
