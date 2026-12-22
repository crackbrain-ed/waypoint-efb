using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestFramework("WayPoint.Tests.RunThatCleansUp", "WayPoint.Tests")]

namespace WayPoint.Tests;

/// <summary>A folder of a test's own. Whoever makes one disposes it, after what uses it: one that nobody disposed fails the run.</summary>
internal sealed class TempFolder : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private readonly string[]? _browsers;

    /// <param name="browser">
    /// A browser keeps its profile in it. The browser's processes end a moment after the window or program they belong to and
    /// write until then, so the folder is deleted once they have gone. The test does not wait for that; the end of the run does.
    /// </param>
    public TempFolder(bool browser = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        : this(RunFolder.This, browser ? Processes.Browsers : null, file, line) { }

    /// <param name="browsers">The process names that may keep the folder after its owner is done with it.</param>
    public TempFolder(RunFolder run, string[]? browsers = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        (_browsers, MadeAt) = (browsers, $"{System.IO.Path.GetFileName(file)}:{line}");
        Path = run.Add(this);
    }

    public string Path { get; }
    public string Db => System.IO.Path.Combine(Path, "waypoint.sqlite");
    public string MadeAt { get; }
    public bool Disposed { get; private set; }

    /// <summary>Done when the folder is deleted, or when the browser did not let go of it within the limit.</summary>
    public Task Gone { get; private set; } = Task.CompletedTask;

    /// <summary>Without a browser this throws when something still has a file of the folder open: the test did not close it.</summary>
    public void Dispose()
    {
        var again = Disposed;
        Disposed = true;
        if (_browsers is null) RunFolder.Delete(Path);
        else if (!again) Gone = Task.Run(() => DeleteAfter(_browsers));
    }

    private async Task DeleteAfter(string[] browsers)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < Limit; await Task.Delay(200))
            if (!Processes.Name(browsers, Path) && RunFolder.Deleted(Path)) return;
        // Still held: the end of the run tries again.
    }
}

/// <summary>
/// The one folder in %TEMP% that holds all folders of a run. Its file "held" is open, shared with nobody, for as long as the
/// run lives, however that ends; so a folder whose file can be opened belongs to no run any more.
/// </summary>
internal sealed class RunFolder
{
    private const string Prefix = "waypoint-testrun-", HeldName = "held";

    private static readonly Lazy<RunFolder> Own = new(() =>
    {
        var run = new RunFolder(System.IO.Path.GetTempPath());
        // What killed runs left. Beside the tests: nobody waits for it, and what it does not finish a later run does.
        _ = Task.Run(() => RemoveLeftovers(System.IO.Path.GetTempPath()));
        return run;
    });

    /// <summary>This test process's own.</summary>
    public static RunFolder This => Own.Value;
    /// <summary>The same, when any test made a folder.</summary>
    public static RunFolder? Made => Own.IsValueCreated ? Own.Value : null;

    private readonly ConcurrentQueue<TempFolder> _folders = new();
    private readonly FileStream _held;
    private int _count;

    public RunFolder(string temp)
    {
        Path = NewPath(temp);
        Directory.CreateDirectory(Path);
        _held = new FileStream(System.IO.Path.Combine(Path, HeldName), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
    }

    public string Path { get; }

    private static string NewPath(string temp) => System.IO.Path.Combine(temp, Prefix + Guid.NewGuid().ToString("N")[..12]);

    public string Add(TempFolder folder)
    {
        _folders.Enqueue(folder);
        return Directory.CreateDirectory(System.IO.Path.Combine(Path, Interlocked.Increment(ref _count).ToString())).FullName;
    }

    /// <summary>Removes the run's folder with all that is left in it, after the last test.</summary>
    /// <returns>Where the folders that nobody disposed were made.</returns>
    public async Task<IReadOnlyList<string>> End()
    {
        var left = _folders.Where(f => !f.Disposed).Select(f => f.MadeAt).ToList();
        await Task.WhenAll(_folders.Select(f => f.Gone));
        _held.Dispose();
        // Windows may hold a file a moment longer. What stays after that, a later run removes.
        for (var i = 0; i < 20 && Directory.Exists(Path) && !RemoveEnded(Path); i++) await Task.Delay(100);
        return left;
    }

    /// <summary>
    /// Removes the folders of runs that were killed. Neither age nor name decides: the run's own file must be free, and Windows
    /// must let the folder be renamed, which it refuses while any process has something in it open.
    /// </summary>
    public static void RemoveLeftovers(string temp)
    {
        foreach (var path in Directory.GetDirectories(temp, Prefix + "*")) RemoveEnded(path);
    }

    private static bool RemoveEnded(string path)
    {
        try
        {
            if (!Regex.IsMatch(System.IO.Path.GetFileName(path), $"^{Prefix}[0-9a-f]{{12}}$")
                || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return false;
            // Without this file the folder is no run's, or that of one that starts at this moment.
            using (new FileStream(System.IO.Path.Combine(path, HeldName), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            // The new name is as the old: if this is cut short, a later run goes on.
            var mine = NewPath(System.IO.Path.GetDirectoryName(path)!);
            Directory.Move(path, mine);
            foreach (var folder in Directory.GetDirectories(mine)) Delete(folder);
            // Last, as it is what says that the run has ended.
            File.Delete(System.IO.Path.Combine(mine, HeldName));
            Directory.Delete(mine);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Deletes a folder. A link in it goes, what it points to stays: links are deleted by themselves and never looked into.</summary>
    public static void Delete(string path)
    {
        if (!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) Unlink(path);
        Directory.Delete(path, true);

        static void Unlink(string folder)
        {
            foreach (var inner in new DirectoryInfo(folder).GetDirectories())
                if (inner.Attributes.HasFlag(FileAttributes.ReparsePoint)) inner.Delete();
                else Unlink(inner.FullName);
        }
    }

    public static bool Deleted(string path)
    {
        try { Delete(path); return true; }
        catch (DirectoryNotFoundException) { return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

/// <summary>Which processes were started on a folder. They are only looked at, never ended.</summary>
internal static class Processes
{
    public static readonly string[] Browsers = ["msedgewebview2", "msedge"];

    /// <summary>
    /// Whether a process of these names has the folder on its command line, as every process of a browser has its profile. The
    /// folder's name is this run's own, so another program's browser, the pilot's or another run's, never counts.
    /// </summary>
    public static bool Name(string[] names, string folder)
    {
        // From the run's folder on: the way to it can be spelled in more than one way. "\1" is not "\12".
        var ours = new Regex(Regex.Escape(Path.Combine(Path.GetFileName(Path.GetDirectoryName(folder)!), Path.GetFileName(folder))) + "(?![0-9])", RegexOptions.IgnoreCase);
        var found = false;
        foreach (var process in names.SelectMany(Process.GetProcessesByName))
            using (process) found = found || ours.IsMatch(CommandLine(process.Id));
        return found;
    }

    /// <summary>Empty for a process that has ended or that this user may not ask: neither is one of ours.</summary>
    private static string CommandLine(int id)
    {
        const int asked = 0x1000, commandLine = 60, size = 0x11000;
        var process = OpenProcess(asked, false, id);
        if (process == 0) return "";
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            // A UNICODE_STRING, its text behind it: the length in bytes first, the address of the text at 8.
            if (NtQueryInformationProcess(process, commandLine, buffer, size, out _) != 0) return "";
            return Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, 8), (ushort)Marshal.ReadInt16(buffer) / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            CloseHandle(process);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(int access, bool inherit, int id);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int what, IntPtr answer, int size, out int written);
}

/// <summary>xUnit's own run, and after its last test the end of the run's folder: with any filter, and once.</summary>
public sealed class RunThatCleansUp(IMessageSink diagnostics) : XunitTestFramework(diagnostics)
{
    protected override ITestFrameworkExecutor CreateExecutor(AssemblyName assembly) =>
        new Executor(assembly, SourceInformationProvider, DiagnosticMessageSink);

    private sealed class Executor(AssemblyName assembly, ISourceInformationProvider sources, IMessageSink diagnostics)
        : XunitTestFrameworkExecutor(assembly, sources, diagnostics)
    {
        protected override async void RunTestCases(IEnumerable<IXunitTestCase> testCases, IMessageSink sink, ITestFrameworkExecutionOptions options)
        {
            using var runner = new Runner(TestAssembly, testCases, DiagnosticMessageSink, sink, options);
            await runner.RunAsync();
        }
    }

    private sealed class Runner(ITestAssembly assembly, IEnumerable<IXunitTestCase> cases, IMessageSink diagnostics, IMessageSink sink, ITestFrameworkExecutionOptions options)
        : XunitTestAssemblyRunner(assembly, cases, diagnostics, sink, options)
    {
        protected override async Task<RunSummary> RunTestCollectionsAsync(IMessageBus bus, CancellationTokenSource cancel)
        {
            var summary = await base.RunTestCollectionsAsync(bus, cancel);
            if (RunFolder.Made is not { } run) return summary;
            try
            {
                var left = await run.End();
                // Only a missing Dispose fails the run, which is the same every time. A folder that Windows did not let go is just said.
                if (left.Count > 0 && !cancel.IsCancellationRequested)
                {
                    Fail(bus, Of(left[0]), Undisposed(left));
                    summary.Failed++;
                    summary.Total++;
                }
                if (Directory.Exists(run.Path)) DiagnosticMessageSink.OnMessage(new DiagnosticMessage("Still held, for a later run to remove: {0}", run.Path));
            }
            catch (Exception e) { DiagnosticMessageSink.OnMessage(new DiagnosticMessage("The run's folder was not removed: {0}", e)); }
            return summary;
        }

        /// <summary>Told as one more test, whole from its start: the runner has forgotten the tests that are over.</summary>
        private static void Fail(IMessageBus bus, IXunitTestCase at, string why)
        {
            var (test, all, method) = (new XunitTest(at, "Every temp folder is disposed"), (ITestCase[])[at], at.TestMethod);
            bus.QueueMessage(new TestCollectionStarting(all, method.TestClass.TestCollection));
            bus.QueueMessage(new TestClassStarting(all, method.TestClass));
            bus.QueueMessage(new TestMethodStarting(all, method));
            bus.QueueMessage(new TestCaseStarting(at));
            bus.QueueMessage(new TestStarting(test));
            bus.QueueMessage(new TestFailed(test, 0, null, new XunitException(why)));
            bus.QueueMessage(new TestFinished(test, 0, null));
            bus.QueueMessage(new TestCaseFinished(at, 0, 1, 1, 0));
            bus.QueueMessage(new TestMethodFinished(all, method, 0, 1, 1, 0));
            bus.QueueMessage(new TestClassFinished(all, method.TestClass, 0, 1, 1, 0));
            bus.QueueMessage(new TestCollectionFinished(all, method.TestClass.TestCollection, 0, 1, 1, 0));
        }

        /// <summary>
        /// The runner counts a failure only at a test: a cleanup failure of the whole run is just a line in its log. This takes a
        /// test of the file the folder was made in, if the run had one.
        /// </summary>
        private IXunitTestCase Of(string madeAt) =>
            TestCases.FirstOrDefault(c => c.TestMethod.TestClass.Class.Name.EndsWith("." + madeAt.Split('.')[0], StringComparison.Ordinal)) ?? TestCases.First();
    }

    internal static string Undisposed(IEnumerable<string> madeAt) =>
        "Nobody disposed the temp folders made at " + string.Join(", ", madeAt.GroupBy(m => m).OrderBy(g => g.Key).Select(g => $"{g.Key} ({g.Count()}x)"));
}
