using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Tracking;

namespace WayPoint.Tests;

/// <summary>Invented logs only.</summary>
public sealed class PegasusReportTests : IDisposable
{
    private const string Start = "Starting Pegasus 0.0";
    private const string Tracking = "Telemetry recording started for booking #900001";
    private const string Report = "Sending PIREP";

    private readonly TempFolder _folder = new();
    private readonly List<string> _log = [];
    public void Dispose() => _folder.Dispose();

    private string Day(int day) => Path.Combine(_folder.Path, $"pegasus202601{day:00}.log");

    private void Write(int day, params string[] lines) =>
        File.WriteAllText(Day(day), string.Concat(lines.Select(l => $"2026-01-{day:00} 10:00:00 [INF] {l}\r\n")));

    private PegasusVerdict Read(Func<string?> folder) => PegasusOn.Verdict(new DailyLogFiles("pegasus", "Pegasus", folder, _log.Add));
    private PegasusVerdict Read(string? folder = null) => Read(() => folder ?? _folder.Path);

    [Theory]
    [InlineData(PegasusVerdict.NoFlight, Start)]
    [InlineData(PegasusVerdict.SendUnproven, Tracking, Report)]
    [InlineData(PegasusVerdict.NotReported, Report, Tracking)]
    [InlineData(PegasusVerdict.NotReported, Start, Tracking, "SimConnect quit")]
    [InlineData(PegasusVerdict.NotReported, Tracking, Report, Tracking)]
    [InlineData(PegasusVerdict.NoFlight, Tracking, Report, Start)]
    [InlineData(PegasusVerdict.NotReported, Tracking, "Flight Phase: Cruise")]
    [InlineData(PegasusVerdict.SendUnproven, Report, "Flight Phase: Completed")]
    [InlineData(PegasusVerdict.SendUnproven, Report, "Error: the upload failed")]
    [InlineData(PegasusVerdict.SendUnproven, Report, "A line nobody has seen before")]
    [InlineData(PegasusVerdict.CantTell, Start, "Flight Phase: CockpitPreparation")]
    [InlineData(PegasusVerdict.CantTell, Report, "Flight Phase: Cruise")]
    [InlineData(PegasusVerdict.SendUnproven, "Flight Phase: Cruise", Report)]
    [InlineData(PegasusVerdict.CantTell, "Posrep 4 recording started")]
    [InlineData(PegasusVerdict.CantTell, "nothing of note")]
    public void The_newest_decisive_line_says_what_it_holds(PegasusVerdict verdict, params string[] lines)
    {
        Write(10, lines);
        Assert.Equal(verdict, Read());
    }

    /// <summary>The flight is taken up behind these lines, and left its stand at 10:00Z.</summary>
    [Theory]
    [InlineData(true, "2026-01-10 12:30:00.250 +02:00 [INF] Sending PIREP")]
    [InlineData(true, "2026-01-10 11:00:01 +01:00 [INF] Flight Phase: TaxiIn", "2026-01-10 11:30:00 +01:00 [INF] Sending PIREP", "a line that goes on")]
    [InlineData(false, "2026-01-10 11:59:59.000 +02:00 [INF] Sending PIREP")]
    [InlineData(false, "2026-01-10 12:00:00.000 +02:00 [INF] Sending PIREP")]
    [InlineData(false, "2026-01-10 11:00:00 +02:00 [INF] Sending PIREP", "2026-01-10 12:20:00 +02:00 [INF] Flight Phase: Completed")]
    [InlineData(false, "2026-01-10 10:30:00 [INF] Sending PIREP")]
    [InlineData(false, "Sending PIREP")]
    [InlineData(false, "2026-01-10 12:30:00 +02:00 [INF] Sending PIREP", "2026-01-10 12:40:00 +02:00 [INF] Telemetry recording started")]
    [InlineData(false, "2026-01-10 12:30:00 +02:00 [INF] Sending PIREP", "2026-01-10 12:40:00 +02:00 [INF] Flight Phase: Climb")]
    [InlineData(false, "2026-01-10 12:30:00 +02:00 [INF] Sending PIREP", "2026-01-10 12:40:00 +02:00 [INF] Flight Phase: TaxiOut")]
    public async Task Risk_1_only_a_line_later_than_off_blocks_is_this_flights_report(bool sent, params string[] lines)
    {
        File.WriteAllLines(Day(10), lines);
        var log = new DailyLogFiles("pegasus", "Pegasus", () => _folder.Path, _log.Add);
        var tracking = new FlightTracking(log, PegasusOn.Registry(log).Filler<IFlightTracker>()!);
        var offBlocks = new DateTimeOffset(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);
        TrackerSign[] told = sent ? [TrackerSign.ReportSending] : [];
        Assert.Equal(told, (await tracking.ReadAsync("f", default, offBlocks: offBlocks)).Signs);
        // Once only, and never for a flight followed from its gate on.
        Assert.Empty((await tracking.ReadAsync("f", default, offBlocks: offBlocks)).Signs);
        Assert.Empty((await tracking.ReadAsync("g", default)).Signs);
        Assert.Empty((await tracking.ReadAsync("g", default, offBlocks: offBlocks)).Signs);
    }

    [Fact]
    public void The_start_may_be_in_an_older_file()
    {
        Write(8, Start);
        Write(9, "nothing");
        Write(10, "nothing");
        Assert.Equal(PegasusVerdict.NoFlight, Read());
        Write(9, Tracking);
        Assert.Equal(PegasusVerdict.NotReported, Read());
    }

    [Fact]
    public void A_phase_line_in_a_newer_file_than_the_start_cant_tell()
    {
        Write(9, Start);
        Write(10, "Flight Phase: Pushback");
        Assert.Equal(PegasusVerdict.CantTell, Read());
    }

    [Fact]
    public void Files_of_other_names_are_not_read()
    {
        Write(9, Start);
        File.WriteAllText(Path.Combine(_folder.Path, "pegasus-crash.log"), Tracking + "\n");
        File.WriteAllText(Path.Combine(_folder.Path, "pegasus20260110.log.bak"), Tracking + "\n");
        Assert.Equal(PegasusVerdict.NoFlight, Read());
    }

    [Fact]
    public void An_unterminated_last_line_is_not_read_yet()
    {
        File.WriteAllText(Day(10), Tracking + "\n" + Report);
        Assert.Equal(PegasusVerdict.NotReported, Read());
    }

    [Fact]
    public void A_log_cut_off_after_the_send_line_still_holds_the_send()
    {
        File.WriteAllText(Day(10), Tracking + "\n" + Report + "\nFlight Phase: Compl");
        Assert.Equal(PegasusVerdict.SendUnproven, Read());
    }

    [Fact]
    public void A_locked_file_cant_tell()
    {
        Write(9, Start);
        Write(10, Report);
        using var held = new FileStream(Day(10), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(PegasusVerdict.CantTell, Read());
    }

    [Fact]
    public void A_file_Pegasus_holds_open_for_writing_is_read()
    {
        Write(10, Report);
        using var held = new FileStream(Day(10), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        Assert.Equal(PegasusVerdict.SendUnproven, Read());
    }

    [Fact]
    public void A_missing_or_unknown_folder_and_an_empty_one_cant_tell()
    {
        Assert.Equal(PegasusVerdict.CantTell, Read(Path.Combine(_folder.Path, "none")));
        Assert.Equal(PegasusVerdict.CantTell, Read(() => null));
        Assert.Equal(PegasusVerdict.CantTell, Read(() => throw new InvalidOperationException()));
        Assert.Equal(PegasusVerdict.CantTell, Read());
    }

    [Fact]
    public void Only_14_files_are_walked()
    {
        Write(1, Start);
        for (var day = 2; day <= 14; day++) Write(day, "nothing");
        Assert.Equal(PegasusVerdict.NoFlight, Read());
        Write(15, "nothing");
        Assert.Equal(PegasusVerdict.CantTell, Read());
    }

    [Fact]
    public void Only_8_MB_are_walked()
    {
        var filler = string.Concat(Enumerable.Repeat(new string('x', 1023) + "\n", 8 * 1024));
        File.WriteAllText(Day(10), Start + "\n" + filler);
        Assert.Equal(PegasusVerdict.CantTell, Read());
        File.WriteAllText(Day(10), filler + Start + "\n");
        Assert.Equal(PegasusVerdict.NoFlight, Read());
    }

    [Fact]
    public void Nothing_of_a_line_reaches_the_log()
    {
        Write(10, "Telemetry recording started for booking #8200417 by Example Pilot 7654321");
        Read();
        using (new FileStream(Day(10), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Read();
        var line = Assert.Single(_log);
        Assert.DoesNotContain("8200417", line);
        Assert.DoesNotContain(_folder.Path, line);
    }

    [Fact]
    public void The_fixture_answers_from_the_lines_written_so_far()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "pegasus", "example.jsonl");
        var at = 0d;
        var report = new FixtureProgramLog(path, () => TimeSpan.FromSeconds(at));
        Assert.Equal(PegasusVerdict.CantTell, PegasusOn.Verdict(report));
        at = 2865;
        Assert.Equal(PegasusVerdict.NotReported, PegasusOn.Verdict(report));
        at = 2900;
        Assert.Equal(PegasusVerdict.SendUnproven, PegasusOn.Verdict(report));
        Assert.Equal(PegasusVerdict.CantTell, PegasusOn.Verdict(new FixtureProgramLog(path + ".none", () => TimeSpan.Zero)));
    }
}
