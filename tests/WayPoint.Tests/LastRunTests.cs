using System.Text;
using WayPoint.App;
using WayPoint.Core.Report;

namespace WayPoint.Tests;

public sealed class LastRunTests : IDisposable
{
    private const string Crash = "Crashed: System.InvalidOperationException: example\r\n   at WayPoint.App.Example.Run()";
    private readonly TempFolder _folder = new();
    private readonly FileLog _log;
    private string File => Path.Combine(_folder.Path, "logs", "waypoint.log");

    public LastRunTests() => _log = new(_folder.Path);

    public void Dispose() => _folder.Dispose();

    private LastRun Read(params string[] lines)
    {
        foreach (var line in lines) _log.Write(line);
        return LastRun.Parse(_log.Tail());
    }

    [Fact]
    public void A_crash_is_the_line_without_a_normal_end()
    {
        var run = Read("Started at http://127.0.0.1:1/", "Stopped.", "Started at http://127.0.0.1:1/", "Reading VATSIM failed: IOException", Crash);
        Assert.True(run.Crashed);
        Assert.Equal(["Started at http://127.0.0.1:1/", "Reading VATSIM failed: IOException", "Crashed: System.InvalidOperationException: example"],
            run.Entries.Select(e => e.Lines[0]));
        Assert.Equal("   at WayPoint.App.Example.Run()", run.Entries[^1].Lines[1]);
        Assert.Matches("^[0-9]{2}:[0-9]{2}:[0-9]{2}$", run.Entries[0].Time);
        // This start's own lines before its "Started at" change nothing, and after it the run before is gone.
        Assert.True(Read("Airports: 3 from an example").Crashed);
        Assert.False(Read("Started at http://127.0.0.1:1/").Crashed);
    }

    [Theory]
    // A normal end; a reset's restart and an update's restart end the same way.
    [InlineData("Stopped.")]
    [InlineData("Reset: Settings asked; wayPoint restarts into the first run.", "Stopped.")]
    [InlineData("Updates: restarting to put it in.", "Stopped.")]
    // A power cut, Task Manager, Windows closing.
    [InlineData("Reading VATSIM failed: IOException")]
    // The pilot went on after Windows Forms' question, and ended it later.
    [InlineData(Crash, "Stopped.")]
    // The same, and then Windows closed.
    [InlineData(Crash, "Went on after it.", "Reading VATSIM failed: IOException")]
    // A second start that was refused writes into the same log.
    [InlineData("wayPoint is running. Close it from the tray first, then start it with --reset.")]
    // The words inside another line are no crash.
    [InlineData("Notification (Example): Crashed: example")]
    public void Anything_else_is_no_crash(params string[] lines) =>
        Assert.False(Read(["Started at http://127.0.0.1:1/", .. lines]).Crashed);

    [Theory]
    // While starting, before that start's own "Started at".
    [InlineData("Stopped.", "Airports: 3 from an example", Crash)]
    // Went on after one, not after the next.
    [InlineData(Crash, "Went on after it.", Crash)]
    public void The_last_crash_counts_by_what_follows_it(params string[] lines) =>
        Assert.True(Read(["Started at http://127.0.0.1:1/", .. lines]).Crashed);

    [Fact]
    public void A_log_that_is_missing_empty_or_without_a_start_says_no_crash()
    {
        Assert.Equal("", _log.Tail());
        Assert.Empty(LastRun.Parse("").Entries);
        // Rotated: the start stands in the older file. Its entries are still this run's.
        var rotated = Read(Crash);
        Assert.False(rotated.Crashed);
        Assert.Single(rotated.Entries);
    }

    [Fact]
    public void A_rotated_log_is_read_from_its_new_beginning()
    {
        _log.Write("Started at http://127.0.0.1:1/");
        using (var file = new FileStream(File, FileMode.Append)) file.Write(Encoding.UTF8.GetBytes(new string('x', 5_000_001) + "\r\n"));
        var run = Read(Crash);
        Assert.True(System.IO.File.Exists(File + ".old"));
        Assert.Single(run.Entries);
        Assert.False(run.Crashed);
        // Between the move and the next line there is no file.
        System.IO.File.Delete(File);
        Assert.Equal("", _log.Tail());
    }

    [Fact]
    public void The_tail_begins_at_a_whole_line_wherever_it_is_cut()
    {
        Read("Started at http://127.0.0.1:1/", "Zoë – 東京 😀 failed", "Stopped.");
        var all = _log.Tail();
        var lines = all.Split('\n');
        for (var bytes = 1; bytes <= new FileInfo(File).Length; bytes++)
        {
            var tail = _log.Tail(bytes);
            Assert.DoesNotContain('\uFFFD', tail);
            Assert.EndsWith(tail, all);
            Assert.True(tail == all || lines.Any(l => tail == "" || tail.StartsWith(l, StringComparison.Ordinal)));
        }
        // The last line alone, with a little of the one before.
        Assert.EndsWith("Stopped.\r\n", _log.Tail(40));
        Assert.Single(_log.Tail(40).TrimEnd().Split('\n'));
    }

    [Fact]
    public void A_log_somebody_else_writes_or_locks_is_no_fault()
    {
        _log.Write("Started at http://127.0.0.1:1/");
        using (new FileStream(File, FileMode.Append, FileAccess.Write, FileShare.Read)) Assert.Contains("Started at", _log.Tail());
        using (new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.None)) Assert.Equal("", _log.Tail());
    }

    [Fact]
    public async Task Reading_while_lines_are_written_gives_whole_lines()
    {
        var writing = Task.Run(() => { for (var i = 0; i < 300; i++) _log.Write("Zoë failed"); });
        while (!writing.IsCompleted) Assert.All(LastRun.Parse(_log.Tail(2_000)).Entries, e => Assert.Equal(["Zoë failed"], e.Lines));
        await writing;
    }
}
