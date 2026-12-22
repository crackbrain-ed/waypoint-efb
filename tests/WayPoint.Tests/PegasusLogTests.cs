using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;

namespace WayPoint.Tests;

public sealed class PegasusLogTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly List<string> _log = [];

    public void Dispose() => _folder.Dispose();

    private string Day(string name) => Path.Combine(_folder.Path, name);
    private PegasusReader Reader(string? folder = null) => new(Files(() => folder ?? _folder.Path));
    private DailyLogFiles Files(Func<string?> folder, Action<string>? log = null) => new("pegasus", "Pegasus", folder, log ?? _log.Add);
    private static TrackerSign? Sign(string line) => new PegasusPlugin().Hear([line]).Is(out var signs) && signs.Count > 0 ? signs.Single() : null;
    private static IReadOnlyList<TrackerSign> Signs(TrackerRead read) => read.Signs;

    [Theory]
    [InlineData("2026-01-10 [INF] Telemetry recording started for booking #1", TrackerSign.TrackingStarted)]
    [InlineData("Sending PIREP", TrackerSign.ReportSending)]
    [InlineData("Flight Phase: CockpitPreparation", TrackerSign.OnGround)]
    [InlineData("Flight Phase: Pushback", TrackerSign.OnGround)]
    [InlineData("Flight Phase: TaxiOut", TrackerSign.OnGround)]
    [InlineData("Flight Phase: Takeoff", TrackerSign.Flying)]
    [InlineData("Flight Phase: Climb", TrackerSign.Flying)]
    [InlineData("Flight Phase: Cruise", TrackerSign.Flying)]
    [InlineData("Flight Phase: Descent", TrackerSign.Flying)]
    [InlineData("Flight Phase: Approach", TrackerSign.Flying)]
    [InlineData("Flight Phase: Final Approach", TrackerSign.Flying)]
    [InlineData("Flight Phase: Landing", TrackerSign.Flying)]
    [InlineData("Flight Phase: TaxiIn", TrackerSign.Flying)]
    [InlineData("Flight Phase: Completed", TrackerSign.Completed)]
    [InlineData("12:00 Flight could not be started", TrackerSign.StartFailed)]
    public void The_phrases_of_the_log_are_signs(string line, TrackerSign sign) => Assert.Equal(sign, Sign(line));

    [Theory]
    [InlineData("Flight Phase: Shutdown")]
    [InlineData("Flight Phase: Something New")]
    [InlineData("SimConnect open")]
    [InlineData("")]
    public void Other_lines_say_nothing(string line) => Assert.Null(Sign(line));

    [Fact]
    public void A_new_flight_starts_at_the_end()
    {
        File.WriteAllText(Day("pegasus20260110.log"), "Telemetry recording started\nFlight Phase: Climb\n");
        var reader = Reader();
        Assert.Equal(new TrackerRead(true, []), reader.Read("flight-1"));
        File.AppendAllText(Day("pegasus20260110.log"), "Flight Phase: Cruise\n");
        Assert.Equal([TrackerSign.Flying], Signs(reader.Read("flight-1")));
        Assert.Empty(reader.Read("flight-1").Signs);
        File.AppendAllText(Day("pegasus20260110.log"), "Sending PIREP\n");
        // Another flight starts at the end again: the line before it is not counted.
        Assert.Empty(reader.Read("flight-2").Signs);
    }

    [Fact]
    public void A_half_written_line_waits_for_its_end_and_a_huge_one_is_dropped()
    {
        File.WriteAllText(Day("pegasus20260110.log"), "");
        var reader = Reader();
        reader.Read("f");
        File.AppendAllText(Day("pegasus20260110.log"), "Telemetry recording");
        Assert.Empty(reader.Read("f").Signs);
        File.AppendAllText(Day("pegasus20260110.log"), " started\n");
        Assert.Equal([TrackerSign.TrackingStarted], Signs(reader.Read("f")));
        File.AppendAllText(Day("pegasus20260110.log"), new string('x', 70_000) + " Sending PIREP\nSending PIREP\n");
        Assert.Equal([TrackerSign.ReportSending], Signs(reader.Read("f")));
    }

    [Fact]
    public void A_shorter_file_is_read_again_from_its_start()
    {
        File.WriteAllText(Day("pegasus20260110.log"), "Flight Phase: Cruise\nFlight Phase: Cruise\n");
        var reader = Reader();
        reader.Read("f");
        File.WriteAllText(Day("pegasus20260110.log"), "Sending PIREP\n");
        Assert.Equal([TrackerSign.ReportSending], Signs(reader.Read("f")));
    }

    [Fact]
    public void A_new_days_file_finishes_the_old_one_then_starts_from_its_beginning()
    {
        File.WriteAllText(Day("pegasus20260110.log"), "");
        var reader = Reader();
        reader.Read("f");
        File.AppendAllText(Day("pegasus20260110.log"), "Telemetry recording started\n");
        File.WriteAllText(Day("pegasus20260111.log"), "Flight Phase: Pushback\nSending PIREP\n");
        Assert.Equal([TrackerSign.TrackingStarted, TrackerSign.OnGround, TrackerSign.ReportSending], Signs(reader.Read("f")));
    }

    [Fact]
    public void A_day_rollover_waits_for_an_old_file_that_cannot_be_read()
    {
        var old = Day("pegasus20260110.log");
        File.WriteAllText(old, "");
        var reader = Reader();
        reader.Read("f");
        File.AppendAllText(old, "Telemetry recording started\n");
        File.WriteAllText(Day("pegasus20260111.log"), "Sending PIREP\n");
        TrackerRead held;
        using (new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.None)) held = reader.Read("f");
        Assert.False(held.Readable);
        Assert.Empty(held.Signs);
        Assert.Equal([TrackerSign.TrackingStarted, TrackerSign.ReportSending], Signs(reader.Read("f")));
        Assert.Empty(reader.Read("f").Signs);
    }

    [Fact]
    public void A_day_rollover_finishes_an_old_file_longer_than_one_read()
    {
        var old = Day("pegasus20260110.log");
        File.WriteAllText(old, "");
        var reader = Reader();
        reader.Read("f");
        var filler = string.Concat(Enumerable.Repeat(new string('x', 60) + "\n", 20_000));
        Assert.True(filler.Length > 1_000_000);
        File.AppendAllText(old, filler + "Telemetry recording started\n");
        File.WriteAllText(Day("pegasus20260111.log"), "Sending PIREP\n");
        var all = new List<TrackerSign>();
        for (var i = 0; i < 10; i++) all.AddRange(Signs(reader.Read("f")));
        Assert.Equal([TrackerSign.TrackingStarted, TrackerSign.ReportSending], all);
    }

    [Fact]
    public void Other_names_are_ignored_and_the_newest_wins()
    {
        File.WriteAllText(Day("pegasus20260110.log"), "");
        File.WriteAllText(Day("pegasus-old.log"), "");
        File.WriteAllText(Day("pegasus99999999.txt"), "");
        var reader = Reader();
        reader.Read("f");
        File.AppendAllText(Day("pegasus99999999.txt"), "Sending PIREP\n");
        File.AppendAllText(Day("pegasus-old.log"), "Sending PIREP\n");
        Assert.Empty(reader.Read("f").Signs);
    }

    [Fact]
    public void The_file_is_never_locked()
    {
        var path = Day("pegasus20260110.log");
        using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            writer.Write("Flight Phase: Cruise\n"u8);
            writer.Flush();
            var reader = Reader();
            reader.Read("f");
            writer.Write("Sending PIREP\n"u8);
            writer.Flush();
            Assert.Equal([TrackerSign.ReportSending], Signs(reader.Read("f")));
            // Between reads nothing is held: Pegasus may rename or delete the file.
            File.Move(path, Day("renamed.txt"));
            File.Delete(Day("renamed.txt"));
        }
        Assert.Empty(_log);
    }

    [Fact]
    public void A_folder_that_cannot_be_listed_is_unreadable_and_the_first_listing_that_works_is_the_first_look()
    {
        var folder = Path.Combine(_folder.Path, "later");
        var reader = Reader(folder);
        Assert.False(reader.Read("f").Readable);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "pegasus20260110.log"), "Sending PIREP\n");
        Assert.Equal(new TrackerRead(true, []), reader.Read("f"));
        File.AppendAllText(Path.Combine(folder, "pegasus20260110.log"), "Flight Phase: Climb\n");
        Assert.Equal([TrackerSign.Flying], Signs(reader.Read("f")));
    }

    [Fact]
    public void A_file_that_appears_after_the_first_look_is_read_from_its_start()
    {
        var reader = Reader();
        Assert.True(reader.Read("f").Readable);
        File.WriteAllText(Day("pegasus20260110.log"), "Telemetry recording started\n");
        Assert.Equal([TrackerSign.TrackingStarted], Signs(reader.Read("f")));
    }

    [Fact]
    public void Nothing_of_a_line_is_kept()
    {
        var log = new List<string>();
        File.WriteAllText(Day("pegasus20260110.log"), "");
        var reader = new PegasusReader(Files(() => _folder.Path, log.Add));
        reader.Read("f");
        File.AppendAllText(Day("pegasus20260110.log"), File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "pegasus", "pegasus20260110.log")));
        var read = reader.Read("f");
        Assert.NotEmpty(read.Signs);
        var text = string.Join('\n', log) + read;
        Assert.DoesNotContain("7654321", text);
        Assert.DoesNotContain("Example Pilot", text);
        // A failing read names only the exception type.
        using var holder = new FileStream(Day("pegasus20260111.log"), FileMode.Create, FileAccess.Write, FileShare.None);
        reader.Read("f");
        Assert.DoesNotContain(_folder.Path, string.Join('\n', log));
    }

    [Fact]
    public void The_fixture_log_plays_its_lines_on_the_replay_clock_and_drops_those_before_the_first_look()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "pegasus", "example.jsonl");
        var elapsed = TimeSpan.FromSeconds(10);
        var log = new PegasusReader(new FixtureProgramLog(path, () => elapsed));
        Assert.Empty(log.Read("f").Signs);
        elapsed = TimeSpan.FromSeconds(150);
        Assert.Equal([TrackerSign.OnGround, TrackerSign.TrackingStarted, TrackerSign.OnGround], Signs(log.Read("f")));
        elapsed = TimeSpan.FromSeconds(2850);
        var shutdown = Signs(log.Read("f"));
        Assert.Contains(TrackerSign.Completed, shutdown);
        Assert.DoesNotContain(TrackerSign.ReportSending, shutdown);
        elapsed = TimeSpan.FromSeconds(3100);
        Assert.Equal([TrackerSign.ReportSending], Signs(log.Read("f")));
        elapsed = TimeSpan.FromSeconds(3200);
        Assert.Empty(log.Read("g").Signs);
    }

    [Fact]
    public void An_older_file_is_not_read_when_todays_disappears()
    {
        File.WriteAllText(Day("pegasus20260110.log"), "Sending PIREP\n");
        File.WriteAllText(Day("pegasus20260111.log"), "");
        var reader = Reader();
        reader.Read("f");
        File.Delete(Day("pegasus20260111.log"));
        Assert.Empty(reader.Read("f").Signs);
    }

    [Fact]
    public void A_changed_folder_is_read_from_its_end()
    {
        var folder = Path.Combine(_folder.Path, "a");
        var other = Path.Combine(_folder.Path, "b");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(folder, "pegasus20260110.log"), "");
        File.WriteAllText(Path.Combine(other, "pegasus20260111.log"), "Sending PIREP\n");
        var current = folder;
        var reader = new PegasusReader(Files(() => current));
        reader.Read("f");
        current = other;
        Assert.Empty(reader.Read("f").Signs);
        File.AppendAllText(Path.Combine(other, "pegasus20260111.log"), "Flight Phase: Climb\n");
        Assert.Equal([TrackerSign.Flying], Signs(reader.Read("f")));
    }

    [Fact]
    public void A_file_that_stays_unreadable_is_logged_once()
    {
        File.WriteAllText(Day("pegasus20260110.log"), "");
        var reader = Reader();
        reader.Read("f");
        using (new FileStream(Day("pegasus20260110.log"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.False(reader.Read("f").Readable);
            Assert.False(reader.Read("f").Readable);
        }
        Assert.Single(_log);
        Assert.True(reader.Read("f").Readable);
        using (new FileStream(Day("pegasus20260110.log"), FileMode.Open, FileAccess.Read, FileShare.None)) reader.Read("f");
        Assert.Equal(2, _log.Count);
    }
}
