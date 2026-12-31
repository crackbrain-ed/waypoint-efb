using System.Text.RegularExpressions;
using WayPoint.Core.Report;

namespace WayPoint.App;

/// <summary>Writes a crash into the log and changes nothing else: what the pilot sees and how the program ends stay as they were.</summary>
internal static partial class CrashLine
{
    /// <summary>Called on the thread of the windows, as Windows Forms keeps its handler per thread.</summary>
    /// <param name="first">Run before anything is shown or ended: the splash goes.</param>
    /// <param name="quit">Run when the pilot chose to end the program in the dialog.</param>
    public static void Watch(Action<string> log, Action? first = null, Action? quit = null)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Written(e.ExceptionObject, log, first);
        // An exception on the windows' thread never gets there: Windows Forms catches it and asks the pilot.
        Application.ThreadException += (_, e) =>
            Caught(e.Exception, log, first, x => Ask(x, quit));
    }

    /// <param name="ask">Shows the dialog and returns when the program goes on.</param>
    internal static void Caught(Exception exception, Action<string> log, Action? first, Action<Exception> ask)
    {
        Written(exception, log, first);
        ask(exception);
        Try(() => log(LastRun.WentOn));
    }

    internal static void Written(object exception, Action<string> log, Action? first)
    {
        Try(() => first?.Invoke());
        Try(() => log($"Crashed: {NoUser($"{exception}")}"));
    }

    [GeneratedRegex(@"(?<=[\\/]Users[\\/])[^\\/:*?""'<>|\r\n]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UserFolder();

    /// <summary>A path in an exception's words may hold the pilot's Windows name.</summary>
    internal static string NoUser(string text)
    {
        var own = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (own.Length > 0) text = text.Replace(own, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        return UserFolder().Replace(text, "...");
    }

    /// <summary>
    /// What Windows Forms does while nobody handles the exception: its own dialog, then Continue goes on and Quit ends the
    /// program at once, so this returns after Continue only.
    /// </summary>
    private static void Ask(Exception exception, Action? quit)
    {
        using var dialog = new ThreadExceptionDialog(exception);
        if (dialog.ShowDialog() != DialogResult.Abort) return;
        quit?.Invoke();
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
