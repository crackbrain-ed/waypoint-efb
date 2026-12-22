using System.Diagnostics;

namespace WayPoint.Tests;

/// <summary>What a run leaves in %TEMP%, and what it never touches there. Every case has a %TEMP% of its own.</summary>
public sealed class TempFoldersTests : IDisposable
{
    private readonly TempFolder _temp = new();
    public void Dispose() => _temp.Dispose();

    private string In(params string[] parts) => Path.Combine([_temp.Path, .. parts]);
    private string[] Left => Directory.GetFileSystemEntries(_temp.Path);

    /// <summary>As a killed run leaves it: its file is there, and nobody has it open.</summary>
    private string Killed(string name = "waypoint-testrun-0123456789ab")
    {
        Directory.CreateDirectory(In(name, "1"));
        File.WriteAllText(In(name, "held"), "");
        File.WriteAllText(In(name, "1", "settings.json"), "{}");
        return In(name);
    }

    private static void Link(string at, string to)
    {
        using var made = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", at, to]) { CreateNoWindow = true, RedirectStandardOutput = true })!;
        made.StandardOutput.ReadToEnd();
        made.WaitForExit();
        Assert.Equal(0, made.ExitCode);
    }

    [Fact]
    public async Task A_run_whose_folders_were_all_disposed_leaves_nothing_and_says_nothing()
    {
        var run = new RunFolder(_temp.Path);
        var folder = new TempFolder(run);
        File.WriteAllText(folder.Db, "x");
        Assert.Equal(run.Path, Path.GetDirectoryName(folder.Path));
        folder.Dispose();
        Assert.False(Directory.Exists(folder.Path));

        Assert.Empty(await run.End());
        Assert.Empty(Left);
    }

    [Fact]
    public async Task A_folder_nobody_disposed_is_removed_and_named()
    {
        var run = new RunFolder(_temp.Path);
        foreach (var _ in new int[2]) File.WriteAllText(new TempFolder(run, null, @"C:\Example\SomeTests.cs", 7).Db, "x");

        var left = await run.End();
        Assert.Equal("Nobody disposed the temp folders made at SomeTests.cs:7 (2x)", RunThatCleansUp.Undisposed(left));
        Assert.Empty(Left);
    }

    /// <summary>A store or a log that a test did not close is that test's fault, and stays one.</summary>
    [Fact]
    public async Task A_folder_with_a_file_that_stays_open_is_refused()
    {
        var run = new RunFolder(_temp.Path);
        var folder = new TempFolder(run);
        using (File.Create(folder.Db)) Assert.ThrowsAny<IOException>(folder.Dispose);
        folder.Dispose();
        Assert.Empty(await run.End());
        Assert.Empty(Left);
    }

    /// <summary>As a virus scanner has a fresh file, also one that lets it be deleted meanwhile.</summary>
    [Theory]
    [InlineData(FileShare.None)]
    [InlineData(FileShare.ReadWrite | FileShare.Delete)]
    public async Task A_file_that_is_let_go_within_the_limit_is_no_refusal(FileShare share)
    {
        var run = new RunFolder(_temp.Path);
        var folder = new TempFolder(run);
        var scanned = new FileStream(folder.Db, FileMode.CreateNew, FileAccess.Write, share);
        // On a thread of its own: a busy thread pool could let go too late.
        var scanner = new Thread(() => { Thread.Sleep(300); scanned.Dispose(); });
        scanner.Start();
        folder.Dispose();
        Assert.False(Directory.Exists(folder.Path));
        scanner.Join();
        Assert.Empty(await run.End());
        Assert.Empty(Left);
    }

    [Fact]
    public async Task What_nobody_disposed_is_named_and_the_folder_goes_also_when_a_delete_went_wrong()
    {
        var run = new RunFolder(_temp.Path);
        _ = new TempFolder(run, null, @"C:\Example\SomeTests.cs", 7);
        var folder = new TempFolder(run, ["cmd"]);
        folder.Dispose();
        await folder.Gone;
        folder.Gone = Task.FromException(new InvalidOperationException("example"));

        Assert.Equal(["SomeTests.cs:7"], await run.End());
        Assert.Equal("example", run.Fault?.Message);
        Assert.Empty(Left);
    }

    /// <summary>An IDE runs the tests again in the same process.</summary>
    [Fact]
    public async Task A_second_run_in_the_same_process_has_a_folder_of_its_own()
    {
        var runs = new CurrentRun(_temp.Path);
        Assert.Null(runs.Take());
        var first = runs.Folder;
        Assert.Same(first, runs.Folder);
        Assert.Same(first, runs.Take());
        await first.End();

        var second = runs.Folder;
        Assert.NotEqual(first.Path, second.Path);
        // Held as the first was: no other run may remove it.
        RunFolder.RemoveLeftovers(_temp.Path);
        Assert.Equal([second.Path], Left);
        await runs.Take()!.End();
        Assert.Empty(Left);
    }

    [Fact]
    public async Task A_link_in_a_folder_goes_and_what_it_points_to_stays()
    {
        var outside = Directory.CreateDirectory(In("outside")).FullName;
        File.WriteAllText(Path.Combine(outside, "kept.txt"), "x");
        var run = new RunFolder(_temp.Path);
        using (var folder = new TempFolder(run)) Link(Path.Combine(folder.Path, "link"), outside);
        var forgotten = new TempFolder(run);
        Link(Path.Combine(forgotten.Path, "link"), outside);
        Assert.Single(await run.End());
        var killed = Killed();
        Link(Path.Combine(killed, "2"), outside);
        // The folder of a run is never a link itself.
        Link(In("waypoint-testrun-ba9876543210"), outside);
        File.WriteAllText(Path.Combine(outside, "held"), "");

        RunFolder.RemoveLeftovers(_temp.Path);

        Assert.Equal([In("outside"), In("waypoint-testrun-ba9876543210")], Left.Order());
        Assert.Equal(["held", "kept.txt"], Directory.GetFiles(outside).Select(Path.GetFileName).Order());
        Directory.Delete(In("waypoint-testrun-ba9876543210"));
    }

    [Fact]
    public async Task Another_run_that_is_alive_is_never_touched()
    {
        var other = new RunFolder(_temp.Path);
        var folder = new TempFolder(other);
        File.WriteAllText(folder.Db, "x");
        var mine = new RunFolder(_temp.Path);

        RunFolder.RemoveLeftovers(_temp.Path);
        await mine.End();

        Assert.Equal([other.Path], Left);
        Assert.True(File.Exists(folder.Db));
        folder.Dispose();
        await other.End();
        Assert.Empty(Left);
    }

    [Fact]
    public void Only_what_a_killed_run_surely_left_is_removed()
    {
        // The older tests' folders carry no proof, a run's folder without its file may be one that starts now, and the last is no run's name.
        string[] stay = ["waypoint-test-abcdef.xyz", "waypoint-testrun-aaaaaaaaaaaa", "waypoint-testrun-mine"];
        foreach (var name in stay)
        {
            Directory.CreateDirectory(In(name, "1"));
            Directory.SetLastWriteTimeUtc(In(name), DateTime.UtcNow.AddYears(-1));
        }
        File.WriteAllText(In(stay[2], "held"), "");
        Killed();

        RunFolder.RemoveLeftovers(_temp.Path);

        Assert.Equal(stay.Select(s => In(s)).Order(), Left.Order());
    }

    /// <summary>The run is gone, but a program it started still works in its folder, also with files it lets others delete.</summary>
    [Theory]
    [InlineData(FileShare.None)]
    [InlineData(FileShare.ReadWrite | FileShare.Delete)]
    public void A_killed_runs_folder_stays_whole_while_something_in_it_is_open(FileShare share)
    {
        var killed = Killed();
        Directory.CreateDirectory(Path.Combine(killed, "2"));
        using (new FileStream(Path.Combine(killed, "2", "log.txt"), FileMode.CreateNew, FileAccess.Write, share))
        {
            RunFolder.RemoveLeftovers(_temp.Path);
            Assert.Equal([killed], Left);
            Assert.True(File.Exists(Path.Combine(killed, "1", "settings.json")));
        }
        RunFolder.RemoveLeftovers(_temp.Path);
        Assert.Empty(Left);
    }

    /// <summary>A stand-in for the browser: a program that has the folder on its command line and ends when it is told to.</summary>
    [Fact]
    public async Task A_browsers_folder_waits_for_the_processes_started_on_it_and_for_no_other()
    {
        static Process On(string folder) => Process.Start(new ProcessStartInfo("cmd.exe", $"/d /k rem --user-data-dir=\"{folder}\\profile\"")
            { CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!;
        var run = new RunFolder(_temp.Path);
        var (one, two) = (new TempFolder(run, ["cmd"]), new TempFolder(run, ["cmd"]));
        using var browser = On(one.Path);
        // Its number begins as the first one's does.
        using var other = On(one.Path + "2");
        try
        {
            File.WriteAllText(one.Db, "x");
            two.Dispose();
            await two.Gone;
            Assert.False(Directory.Exists(two.Path));

            one.Dispose();
            await Task.Delay(1000);
            Assert.True(File.Exists(one.Db));
            Assert.False(browser.HasExited);

            browser.StandardInput.Close();
            await one.Gone;
            Assert.True(browser.HasExited);
            Assert.False(Directory.Exists(one.Path));
            Assert.False(other.HasExited);
        }
        finally
        {
            foreach (var process in new[] { browser, other })
            {
                process.StandardInput.Close();
                await process.WaitForExitAsync();
            }
        }
        Assert.Empty(await run.End());
        Assert.Empty(Left);
    }

    /// <summary>A folder made any other way has nobody who asks whether it was removed.</summary>
    [Fact]
    public void Tests_make_their_temp_folders_only_with_TempFolder()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        var files = Directory.GetFiles(Path.Combine(root!.FullName, "tests", "WayPoint.Tests"), "*.cs").Where(f => Path.GetFileName(f) != "TempFoldersTests.cs").ToList();
        Assert.NotEmpty(files);
        Assert.DoesNotContain(files, f => File.ReadAllText(f).Contains("CreateTempSubdirectory"));
    }
}
