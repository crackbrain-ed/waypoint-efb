using System.Diagnostics;

namespace WayPoint.Tests;

/// <summary>
/// The test program under a name of this run's own. The product looks for programs by name, so it can't see, count or
/// touch the test windows of another run, and that run can't touch these. The classes that open such windows still
/// run one after another: when a window closes, Windows may activate any other one, and a test here reads whether its
/// window was ever activated.
/// </summary>
[CollectionDefinition(Name)]
public sealed class WindowsProgramTests : ICollectionFixture<OwnTestWindow>
{
    public const string Name = "The test program";
}

/// <summary>This run's copy of the test program, made before the first test that opens it and removed after the last.</summary>
public sealed class OwnTestWindow : IDisposable
{
    /// <summary>The program as it is built. Never started under this name: another run's test would find it.</summary>
    public const string Built = "WayPoint.TestWindow";
    private const string Copies = Built + ".run-";

    /// <summary>The process name of this run's test windows.</summary>
    public static readonly string Name = NewName();
    public static readonly string Exe = Path.Combine(AppContext.BaseDirectory, Name + ".exe");

    private readonly FileStream _held;

    public OwnTestWindow()
    {
        RemoveLeftovers(AppContext.BaseDirectory);
        _held = Copy(Exe);
    }

    public void Dispose() => Remove(Exe, _held);

    public static string NewName() => Copies + Guid.NewGuid().ToString("N")[..12];

    /// <summary>
    /// Copies the program's exe, which finds its dll beside it by the name built into it. The returned handle is held as
    /// long as the copy is wanted: it lets the copy run, but nobody can delete it. It ends with this process however that
    /// ends, so a copy without one is a leftover.
    /// </summary>
    public static FileStream Copy(string to)
    {
        using var made = new FileStream(to, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
        using (var built = File.OpenRead(Path.Combine(AppContext.BaseDirectory, Built + ".exe"))) built.CopyTo(made);
        made.Flush();
        // Taken before the writing handle goes, so there is no moment without one.
        return new FileStream(to, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    }

    /// <summary>Lets the copy go and deletes it. Windows holds the file of a program for a moment after its end.</summary>
    public static void Remove(string copy, FileStream held)
    {
        held.Dispose();
        for (var i = 0; i < 50 && !Deleted(copy); i++) Thread.Sleep(100);
        // Still there: a later run removes it.
    }

    /// <summary>
    /// Deletes the copies of runs that were killed. Windows refuses to delete one that is held by its run or that a
    /// process runs, and those stay. No process is looked for or ended.
    /// </summary>
    public static void RemoveLeftovers(string folder)
    {
        foreach (var copy in Directory.GetFiles(folder, Copies + "*.exe")) Deleted(copy);
    }

    private static bool Deleted(string file)
    {
        try { File.Delete(file); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Ends a program the test itself started and waits until it is gone. On a busy PC Windows takes many seconds over that,
    /// and one that is still there is an open window to every test after it.
    /// </summary>
    public static void End(Process process)
    {
        using (process)
        {
            var id = process.Id;
            if (!process.HasExited) process.Kill();
            Assert.True(process.WaitForExit(90_000), $"The test window {id} was ended and is still there after 90 s.");
        }
    }

    /// <summary>Fails when a window of this run's name is open: nothing may then be closed, pressed or counted.</summary>
    public static void NoneOpen()
    {
        var open = Process.GetProcessesByName(Name);
        foreach (var process in open) process.Dispose();
        Assert.True(open.Length == 0, "A test window that this test did not open is running; nothing may be closed or pressed.");
    }
}

/// <summary>
/// A copy of the test program in a folder of a test's own, for its modes without a window ("told", "tray"): no window test sees or
/// waits for it. The folder's name holds spaces, and the part before the first one names a file as well.
/// </summary>
internal static class QuietTestProgram
{
    public static string In(string folder)
    {
        var home = Directory.CreateDirectory(Path.Combine(folder, "Example Tools & more")).FullName;
        foreach (var part in new[] { ".dll", ".runtimeconfig.json" })
            File.Copy(Path.Combine(AppContext.BaseDirectory, OwnTestWindow.Built + part), Path.Combine(home, OwnTestWindow.Built + part));
        File.WriteAllText(Path.Combine(home, "quiet"), "");
        File.WriteAllText(Path.Combine(folder, "Example.exe"), "not the one");
        var exe = Path.Combine(home, OwnTestWindow.NewName() + ".exe");
        File.Copy(Path.Combine(AppContext.BaseDirectory, OwnTestWindow.Built + ".exe"), exe);
        return exe;
    }
}

/// <summary>The copy itself: its own name, its guard, and what is left of it.</summary>
[Collection(WindowsProgramTests.Name)]
public sealed class OwnTestWindowTests
{
    private static async Task<Process> Tray(string exe)
    {
        var process = Process.Start(new ProcessStartInfo(exe, "tray") { RedirectStandardOutput = true, UseShellExecute = false })!;
        try { Assert.Equal("ready", await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20))); }
        catch { OwnTestWindow.End(process); throw; }
        return process;
    }

    [Fact]
    public async Task While_a_window_of_this_runs_name_is_open_no_test_of_the_closer_or_of_Pegasus_starts()
    {
        var open = await Tray(OwnTestWindow.Exe);
        try
        {
            Assert.Equal(OwnTestWindow.Name, open.ProcessName);
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => new WindowsToolCloserTests());
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => new WindowsPegasusWindowTests());
            Assert.False(open.HasExited);
        }
        finally { OwnTestWindow.End(open); }
        OwnTestWindow.NoneOpen();
    }

    [Fact]
    public async Task Another_runs_window_holds_nothing_up_and_its_file_stays_until_it_ended()
    {
        // As another run of these tests has it: a copy under a name of its own in the same folder.
        var exe = Path.Combine(AppContext.BaseDirectory, OwnTestWindow.NewName() + ".exe");
        var held = OwnTestWindow.Copy(exe);
        try
        {
            // Not running, but its run still wants it.
            OwnTestWindow.RemoveLeftovers(AppContext.BaseDirectory);
            Assert.True(File.Exists(exe));

            var other = await Tray(exe);
            try
            {
                OwnTestWindow.NoneOpen();
                // Its run was killed: the handle is gone, the window still there for its minute.
                held.Dispose();
                OwnTestWindow.RemoveLeftovers(AppContext.BaseDirectory);
                Assert.True(File.Exists(exe));
                Assert.False(other.HasExited);
            }
            finally { OwnTestWindow.End(other); }

            // Windows lets the file go a moment after the end.
            for (var i = 0; i < 50 && File.Exists(exe); i++)
            {
                OwnTestWindow.RemoveLeftovers(AppContext.BaseDirectory);
                await Task.Delay(100);
            }
            Assert.False(File.Exists(exe));
            // This run's own copy was never in danger.
            Assert.True(File.Exists(OwnTestWindow.Exe));
        }
        finally { OwnTestWindow.Remove(exe, held); }
    }

    /// <summary>The name as built is every run's: a program started or looked for under it would be shared again.</summary>
    [Fact]
    public void No_other_test_file_opens_the_test_program_under_the_name_it_is_built_with()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        var files = Directory.GetFiles(Path.Combine(root!.FullName, "tests", "WayPoint.Tests"), "*.cs")
            .Where(f => Path.GetFileName(f) != "OwnTestWindow.cs").ToList();
        Assert.NotEmpty(files);
        Assert.DoesNotContain(files, f => File.ReadAllText(f).Contains(OwnTestWindow.Built, StringComparison.OrdinalIgnoreCase));
    }
}
