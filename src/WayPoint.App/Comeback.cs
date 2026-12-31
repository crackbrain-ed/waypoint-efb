using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>
/// wayPoint starts once more after it ended against its will. A second run of the same file holds the other end of a pipe:
/// a wayPoint that is asked to end says so first, and a pipe that ends without a word is a crash.
/// </summary>
internal sealed class Comeback
{
    public const string Switch = "--watch-for-a-crash", FileName = "crashes.txt";
    /// <summary>A test run has nobody watching but where the test asks for it.</summary>
    public const string TestVariable = "WAYPOINT_TEST_COMES_BACK";
    internal static readonly TimeSpan Between = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan GoneWithin = TimeSpan.FromSeconds(60), LeavesWithin = TimeSpan.FromSeconds(3);
    // An installer or Windows that ends every wayPoint ends this run too within that time.
    private static readonly TimeSpan Settles = TimeSpan.FromSeconds(2);
    private const string Time = "yyyy-MM-ddTHH:mm:ssZ";

    private readonly Process _watcher;
    private readonly object _gate = new();
    private bool _left;

    private Comeback(Process watcher) => _watcher = watcher;

    /// <summary>The installed wayPoint with the real sim. One that is run from a folder is ended and replaced by whoever builds it.</summary>
    internal static bool Wanted(AppOptions options, string? program, bool test, bool asked) =>
        program is not null && Path.IsPathFullyQualified(program) && Path.GetFileNameWithoutExtension(program) == typeof(Comeback).Assembly.GetName().Name
        && (test ? asked : options.Sim == SimSourceKind.Real && WindowsStartEntry.Installed(program));

    /// <returns>Null: nobody watches, and a crash ends wayPoint for good.</returns>
    public static Comeback? Begin(AppOptions options, string[] args, Action<string> log)
    {
        var program = Environment.ProcessPath;
        if (!Wanted(options, program, UnseenWindows.Test, Environment.GetEnvironmentVariable(TestVariable) == "1")) return null;
        // Its own output: it would hold open the one of whoever started wayPoint.
        var start = new ProcessStartInfo(program!)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in new[] { Switch, options.DataFolder, $"{Environment.ProcessId}" }.Concat(args)) start.ArgumentList.Add(arg);
        try { return new(Process.Start(start)!); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            log($"After a crash wayPoint stays closed: nobody watches ({e.GetType().Name}).");
            return null;
        }
    }

    /// <summary>The end is wanted. Said before anything ends, on any thread, as often as it comes.</summary>
    public void Leave()
    {
        lock (_gate)
        {
            if (_left) return;
            _left = true;
            try
            {
                _watcher.StandardInput.BaseStream.WriteByte(1);
                _watcher.StandardInput.BaseStream.Flush();
            }
            // It has gone already.
            catch (Exception e) when (e is IOException or InvalidOperationException) { }
        }
    }

    /// <summary>Waits until the other run has let go of the program's files: an update replaces them.</summary>
    public void End(Action<string> log)
    {
        Leave();
        if (!_watcher.WaitForExit(LeavesWithin)) log("The run that watches for a crash has not ended yet.");
        _watcher.Dispose();
    }

    /// <summary>The whole of the second run.</summary>
    /// <returns>Null: this start is an ordinary one.</returns>
    public static int? Run(string[] args)
    {
        if (args is not [Switch, var folder, var id, .. var its] || !int.TryParse(id, out var number)) return null;
        var log = new FileLog(folder);
        using var watched = Watched(number);
        using var word = Console.OpenStandardInput();
        Watch(word, () => watched?.WaitForExit(GoneWithin) != false, () => GetSystemMetrics(ShuttingDown) != 0, Settles, folder, TimeProvider.System, log.Write, () =>
        {
            try { Again(Environment.ProcessPath!, its).Dispose(); }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException) { log.Write($"wayPoint could not start itself again ({e.GetType().Name})."); }
        });
        return 0;
    }

    /// <param name="word">Gives a byte when the end is wanted, and ends without one with the wayPoint that is watched.</param>
    /// <param name="gone">Waits for that wayPoint's end; false when it is still there.</param>
    internal static void Watch(Stream word, Func<bool> gone, Func<bool> windowsEnds, TimeSpan settles, string folder, TimeProvider clock, Action<string> log, Action again)
    {
        if (word.ReadByte() != -1 || !gone()) return;
        Thread.Sleep(settles);
        if (windowsEnds()) return;
        if (!May(folder, clock.GetUtcNow()))
        {
            log("wayPoint ended without being asked to, and stays closed: it is the second time in 10 minutes, or the times are not known.");
            return;
        }
        log("wayPoint ended without being asked to, and starts again.");
        again();
    }

    /// <summary>Keeps the time of this crash, and says whether wayPoint may start again: once in ten minutes, and only when the times before it were read and this one is kept.</summary>
    internal static bool May(string folder, DateTimeOffset now)
    {
        var file = Path.Combine(folder, FileName);
        var (known, before) = (true, new List<DateTimeOffset>());
        try
        {
            var lines = File.ReadAllLines(file);
            known = lines.Length > 0;
            foreach (var line in lines)
                if (DateTimeOffset.TryParseExact(line, Time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)) before.Add(at);
                else known = false;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { known = false; }
        try { File.WriteAllLines(file, before.Where(t => t <= now && now - t < Between).Append(now).Select(t => t.UtcDateTime.ToString(Time, CultureInfo.InvariantCulture))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        // A time ahead of now is a clock that was set back: how long ago it was is not known.
        return known && before.All(t => now - t >= Between);
    }

    /// <summary>The program's own file by its full path, as this run was started from it, and nothing that is looked for.</summary>
    internal static Process Again(string program, IEnumerable<string> args)
    {
        // Windows adds an ".exe" of its own to a path where no file is.
        if (!File.Exists(program)) throw new FileNotFoundException();
        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        foreach (var arg in AppRestart.Again([.. args]).Append(AppOptions.BackSwitch)) start.ArgumentList.Add(arg);
        return Process.Start(start)!;
    }

    private static Process? Watched(int id)
    {
        try
        {
            var process = Process.GetProcessById(id);
            // Held from here on: its number can be another program's later.
            _ = process.SafeHandle;
            return process;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { return null; }
    }

    private const int ShuttingDown = 0x2000;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
