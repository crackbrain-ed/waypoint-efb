using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>
/// The example flight as 1.0.17 and 1.0.18 left it in the file, one stored file each, at the first start of this version and at the
/// second. The files hold every row those versions wrote but the metrics and most of the track.
/// </summary>
public sealed class OlderFlightsTests : ReportKeptSetUp
{
    private readonly ToastRules _rules = new();
    private readonly List<string> _told = [];
    private JsonObject _was = [];

    /// <summary>Puts the older version's file in place and starts this version on it, without the sim.</summary>
    private void Update(string version, string name, Action<JsonObject>? change = null, bool open = true, Action<JsonNode>? tables = null)
    {
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "older-flights", version, name + ".json")))!;
        _now = (int)file["now"]!;
        tables?.Invoke(file["tables"]!);
        file = JsonNode.Parse(file.ToJsonString())!;
        using (var db = new SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            db.Open();
            foreach (var table in (string[])["flights", .. file["tables"]!.AsObject().Select(t => t.Key).Where(t => t != "flights")])
                foreach (var row in file["tables"]![table]!.AsArray().Select(r => r!.AsObject()))
                {
                    if (table == "flights")
                    {
                        _was = JsonNode.Parse((string)row["detector_state"]!)!.AsObject();
                        change?.Invoke(_was);
                        row["detector_state"] = _was.ToJsonString();
                    }
                    if (table == "plans") row["raw_json"] = Plans.Text((string)row["raw_json"]!);
                    using var command = db.CreateCommand();
                    command.CommandText = $"INSERT OR REPLACE INTO {table} ({string.Join(',', row.Select(c => c.Key))}) VALUES ({string.Join(',', row.Select((_, i) => "$" + i))})";
                    foreach (var (value, i) in row.Select((c, i) => (c.Value!.AsValue(), i)))
                        command.Parameters.AddWithValue("$" + i, value.GetValueKind() == JsonValueKind.String ? (string)value! : value.TryGetValue(out long whole) ? whole : (double)value);
                    command.ExecuteNonQuery();
                }
        }
        if ((string?)file["reminder"] is { } kept) File.WriteAllText(Kept, kept);
        _now += 600;
        _clock.Advance(At(_now) - _clock.GetUtcNow());
        _store.Dispose();
        if (!open) return;
        _session = Open(_store = FlightStore.Open(_folder.Db));
        Look();
    }

    private void Look() => _told.AddRange(_rules.Look(Snap(), new(), inFront: false).OfType<ToastChange.Show>().Select(t => t.Toast.Title));

    private string Id => (string)Column("id");
    private object Column(string name)
    {
        using var db = new SqliteConnection($"Data Source={_folder.Db};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = $"SELECT {name} FROM flights";
        return command.ExecuteScalar()!;
    }

    private JsonObject State => JsonNode.Parse((string)Column("detector_state"))!.AsObject();

    /// <summary>What the file says of the flight now that it did not say then. An empty field that a later version added is none.</summary>
    private static string Changed(JsonObject was, JsonObject now) =>
        string.Join(' ', was.Select(v => v.Key).Union(now.Select(v => v.Key)).Where(key => !Same(was[key], now[key])));

    private static bool Same(JsonNode? was, JsonNode? now) => was is JsonObject old && now is JsonObject its
        ? old.Select(v => v.Key).Union(its.Select(v => v.Key)).All(key => Same(old[key], its[key])) : JsonNode.DeepEquals(was, now);

    private static SimSample[] Samples => [.. Example().Signals().OfType<SimSampled>().Select(s => s.Sample)];
    private static SimSample Gate => Samples[0];

    private void Sim(int seconds, Func<int, SimSample> sample, bool connect = false)
    {
        if (connect)
        {
            _session.Handle(new SimConnected(At(++_now), "MSFS 2024"));
            _session.Handle(new SimFlightLoaded(At(_now), false, true));
            _session.Handle(new SimRunning(At(_now), true));
        }
        for (var i = 0; i < seconds; i++)
        {
            _parked = sample(i);
            Second();
            Look();
        }
    }

    private InterruptionView? Question => Snap().Flight?.Interruption;
    private FlightStatus? Status => Snap().Flight?.Status;

    /// <param name="asks">What the page asks: Resume, or about the report (whether it may be out).</param>
    /// <param name="adds">What the first start writes into the flight's state. No value that was there is another one after it, but for the segment that begins.</param>
    [Theory]
    [InlineData("1.0.17", "gate", "resume", "interrupted", "Segment SegmentCause OwnLast")]
    [InlineData("1.0.18", "gate", "resume", "interrupted", "Segment SegmentCause OwnLast")]
    [InlineData("1.0.17", "air", "resume", "interrupted", "Segment SegmentCause OwnLast OnlyRestartHid")]
    [InlineData("1.0.18", "air", "resume", "interrupted", "Segment SegmentCause OwnLast OnlyRestartHid")]
    [InlineData("1.0.17", "taxi-in", "resume", "interrupted", "Segment SegmentCause OwnLast")]
    [InlineData("1.0.18", "taxi-in", "resume", "interrupted", "Segment SegmentCause OwnLast")]
    [InlineData("1.0.17", "air-interrupted", "resume", "interrupted", "OwnLast ReportMarks")]
    [InlineData("1.0.18", "air-interrupted", "resume", "interrupted", "OwnLast ReportMarks")]
    [InlineData("1.0.17", "air-back-at-gate", "resume", "interrupted", "OwnLast Elsewhere ReportMarks")]
    [InlineData("1.0.18", "air-back-at-gate", "resume", "interrupted", "OwnLast Elsewhere ReportMarks")]
    [InlineData("1.0.17", "stand-after-restart", "resume", "interrupted", "OwnLast StoodInOlder")]
    [InlineData("1.0.18", "stand-after-restart", "resume", "interrupted", "OwnLast StoodInOlder")]
    [InlineData("1.0.18", "stand-after-sim-closed", "resume", "interrupted", "OwnLast StoodInOlder ReportMarks")]
    [InlineData("1.0.17", "report-open", "report, may be sent", "completed", "Report")]
    [InlineData("1.0.18", "report-open", "report, may be sent", "completed", "Report")]
    [InlineData("1.0.18", "report-tried", "report, may be sent", "completed", "Report")]
    [InlineData("1.0.18", "report-sent", "nothing", "completed", "")]
    [InlineData("1.0.18", "done", "nothing", "completed", "")]
    public void Each_is_asked_about_once_told_never_and_kept_as_it_was(string version, string name, string asks, string status, string adds)
    {
        Update(version, name);
        string Asks() => Snap().Flight switch { null => "nothing", { Interruption: not null } => "resume", { Report: { } r } => r.MayBeSent ? "report, may be sent" : "report", _ => "a flight" };
        var (first, stages) = (State, Column("(SELECT count(*) FROM stage_changes)"));
        Assert.Equal((asks, status, adds), (Asks(), (string)Column("status"), Changed(_was, first)));

        Restart();
        Look();
        Assert.Equal((asks, status, "", stages), (Asks(), (string)Column("status"), Changed(first, State), Column("(SELECT count(*) FROM stage_changes)")));
        Assert.Null(first["End"]);
        // With the aircraft on the stand and Pegasus ready for the report.
        if (asks != "nothing") Log(TrackerSign.Completed);
        SimAgain();
        Assert.Null(Turns(End(), 90));
        Look();
        Assert.Empty(_told);
        // An answered one is not held: the aircraft in the sim is a new flight. One never tried is still shown by Pegasus, so it was not sent.
        Assert.Equal(asks == "nothing" ? "a flight" : name == "report-open" ? "report" : asks, Asks());
    }

    [Fact]
    public void A_stand_kept_without_its_airport_opens_as_it_is()
    {
        Update("1.0.18", "air", state => state["Places"] = new JsonArray(new JsonObject { ["Seq"] = 1, ["Name"] = "Parking 25" }));
        var stand = Assert.Single(Snap().Flight!.KeptPlaces!);
        Assert.Equal((S.TaxiOut, "Parking 25", null), (stand.Stage, stand.Name, stand.Airport));
    }

    /// <summary>Set back by MSFS, read by the older version there or not: it landed nowhere, and Resume waits for the flight's own place.</summary>
    [Theory]
    [InlineData("1.0.17", "air")]
    [InlineData("1.0.18", "air")]
    [InlineData("1.0.18", "air-interrupted")]
    [InlineData("1.0.17", "air-back-at-gate")]
    [InlineData("1.0.18", "air-back-at-gate")]
    public void In_the_air_when_last_read_the_departure_gate_is_no_landing(string version, string name)
    {
        Update(version, name);
        var last = _store.LoadTrack(Id).Last(r => r.Segment == 0).Sample;
        Sim(10, _ => Gate, connect: true);
        Assert.True(Question!.Elsewhere is { SeenInAir: true });
        Assert.Equal(CommandResult.Ok, _session.Resume(Id, At(_now)));
        Sim(60, _ => Gate);
        Assert.Equal((FlightStatus.Interrupted, null), (Status, State["End"]));
        Assert.DoesNotContain(Snap().Flight!.Stages, s => s.Id is S.TaxiIn or S.OnStand);

        _session.Handle(new SimFlightLoaded(At(_now), false, false));
        Sim(5, i => last with { Latitude = last.Latitude + i * 1e-4 });
        Assert.Equal(FlightStatus.Open, Status);
        _session.Shutdown(At(_now));
        Assert.DoesNotContain(_store.LoadTrack(Id).Where(r => r.At > At(200)), r => r.Sample.Latitude == Gate.Latitude && r.Sample.Longitude == Gate.Longitude);
    }

    /// <summary>One that MSFS cut off under the older version, which kept no mark of that, has its report left to the pilot.</summary>
    [Theory]
    [InlineData("air", 1317, true)]
    [InlineData("air-interrupted", 670, false)]
    public void Flown_on_to_its_stand_it_arrives_and_only_a_flight_MSFS_left_alone_is_sent(string name, int read, bool sends)
    {
        Update("1.0.18", name);
        var rest = Samples[read..];
        Sim(5, i => rest[i], connect: true);
        Assert.Equal(CommandResult.Ok, _session.Resume(Id, At(_now)));
        Sim(rest.Length - 5, i => rest[i + 5]);
        Log(TrackerSign.Completed);
        var stored = _store.Load(Id)!;
        Assert.Equal((FlightStatus.Completed, EndKind.Arrived, sends), (Status, stored.State.End!.Kind, stored.State.End.Final));
        Assert.Equal(sends ? null : new ReportMarks(Interrupted: true), stored.State.ReportMarks);
        Assert.Equal(sends ? TrackerStep.Complete : null, Turns(End(), 90));
        if (!sends) Assert.Equal(CommandResult.ReportYours, _session.SendReport(Id, At(_now)));
    }

    /// <summary>Landed under the older version's question: only Resume was missing. This version did not see the end, so nothing goes out before "Send it".</summary>
    [Theory]
    [InlineData("1.0.17", "stand-after-restart", true)]
    [InlineData("1.0.18", "stand-after-restart", true)]
    [InlineData("1.0.18", "stand-after-restart", true, true)]
    [InlineData("1.0.18", "stand-after-sim-closed", false)]
    public void Parked_under_the_question_it_arrived_and_its_report_waits_for_the_pilot(string version, string name, bool sends, bool restarted = false)
    {
        Update(version, name);
        if (restarted) Restart();
        SimAgain();
        Assert.Equal(CommandResult.Ok, _session.Resume(Id, At(_now)));
        Log(TrackerSign.Completed);
        Assert.Equal((FlightStatus.Completed, EndKind.Arrived), (Status, _store.Load(Id)!.State.End!.Kind));
        Assert.Null(Turns(End(), 90));
        Assert.Equal(new ReportView(sends, false, true, sends ? null : Snap().Flight!.Report!.Held), Snap().Flight!.Report);
        Assert.Equal(sends ? CommandResult.Ok : CommandResult.ReportYours, _session.SendReport(Id, At(_now)));
        Assert.Equal(sends ? TrackerStep.Complete : null, Turns(End()));
    }

    /// <summary>This version read it land and park under the question: one more restart takes nothing from its report.</summary>
    [Fact]
    public void Parked_under_the_question_of_this_version_its_report_goes_out_as_always()
    {
        Update("1.0.18", "air");
        Sim(Samples.Length - 1317, i => Samples[1317 + i], connect: true);
        Assert.Equal((FlightStatus.Interrupted, true), (Status, (bool)State["Stopped"]!));
        Restart();
        SimAgain();
        Assert.Equal(CommandResult.Ok, _session.Resume(Id, At(_now)));
        Log(TrackerSign.Completed);
        Assert.Equal((FlightStatus.Completed, false), (Status, Snap().Flight!.Report!.AfterRestart));
        Assert.Equal(TrackerStep.Complete, Turns(End(), 90));
    }

    /// <summary>Left parked back at its departure, it is flown again after Resume: this version sees that end.</summary>
    [Fact]
    public void Flown_on_after_Resume_its_end_is_not_one_from_before()
    {
        Update("1.0.18", "stand-after-restart", state => state["Detector"]!["Longitude"] = -25.0);
        Sim(5, _ => Gate, connect: true);
        Assert.Equal(CommandResult.Ok, _session.Resume(Id, At(_now)));
        Assert.Equal((FlightStatus.Open, EndKind.Returned), (Status, _store.Load(Id)!.State.End!.Kind));
        Assert.Null(Turns(End(), 5));
        Sim(Samples.Length, i => Samples[i]);
        Assert.Equal((FlightStatus.Completed, false), (Status, Snap().Flight!.Report!.AfterRestart));
    }

    [Fact]
    public void The_cause_kept_with_the_flight_alone_marks_what_MSFS_cut_off()
    {
        Update("1.0.18", "air-interrupted", state => state.Remove("SegmentCause"));
        Assert.True((bool?)State["ReportMarks"]?["Interrupted"]);
    }

    /// <summary>Loaded at the gate, then at the flight's last place again, all read by the older version.</summary>
    [Fact]
    public void What_was_read_elsewhere_ends_with_the_first_reading_back_at_its_place()
    {
        var back = 0L;
        Update("1.0.18", "air-back-at-gate", state => state["Segment"] = 2, tables: tables =>
        {
            var rows = tables["track_samples"]!.AsArray();
            var again = rows.Last(r => (int)r!["segment"]! == 0)!.DeepClone();
            (again["seq"], again["segment"], again["at"]) = (600, 2, back = (long)rows[^1]!["at"]! + 60_000);
            rows.Add(again);
        });
        var apart = Assert.Single(_store.Load(Id)!.State.Elsewhere!);
        Assert.Equal((1, DateTimeOffset.FromUnixTimeMilliseconds(back)), (apart.Segment, apart.Until));
    }

    /// <summary>Its stand is read by this version, so its end is judged and its report goes out as always.</summary>
    [Fact]
    public void On_the_taxi_in_it_ends_as_any_other()
    {
        Update("1.0.18", "taxi-in");
        SimAgain();
        Assert.Equal(CommandResult.Ok, _session.Resume(Id, At(_now)));
        Sim(10, _ => Samples[^1]);
        Log(TrackerSign.Completed);
        Assert.Equal((FlightStatus.Completed, EndKind.Arrived, true), (Status, _store.Load(Id)!.State.End!.Kind, _store.Load(Id)!.State.End!.Final));
        Assert.Equal(TrackerStep.Complete, Turns(End()));
    }

    /// <summary>It keeps its meaning and gets no end, but nothing closes the programs over its open report.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Completed_elsewhere_with_its_report_open_no_program_is_closed_by_itself(bool elsewhere)
    {
        Update("1.0.18", "report-open", state => { if (elsewhere) state["Detector"]!["Latitude"] = 60.0; });
        Assert.Equal((elsewhere, null), (_session.EndWaits, State["End"]));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(Id, At(_now)));
        Assert.False(_session.EndWaits);
    }

    [Theory]
    [InlineData(false, FlightStatus.Completed, EndKind.Arrived)]
    [InlineData(true, FlightStatus.Open, EndKind.Returned)]
    public void Without_an_airline_one_left_parked_elsewhere_stays_open_after_Resume(bool elsewhere, FlightStatus status, EndKind kind)
    {
        Update("1.0.18", "stand-after-restart", state => { if (elsewhere) state["Detector"]!["Longitude"] = Gate.Longitude; }, tables: tables =>
        {
            tables["flights"]![0]!["scenario"] = Tools.SimBriefOffline;
            foreach (var row in tables["track_samples"]!.AsArray().TakeLast(2))
                if (elsewhere) row!["longitude"] = Gate.Longitude;
        });
        SimAgain();
        Assert.Equal(CommandResult.Ok, _session.Resume(Id, At(_now)));
        Assert.Equal((status, kind, elsewhere), (Status, _store.Load(Id)!.State.End!.Kind, _session.EndWaits));
        if (elsewhere) Assert.Equal(CommandResult.Ok, _session.End(Id, At(_now)));
        Assert.Null(Snap().UnsentReportFlight);
    }

    [Fact]
    public void Ended_at_the_gate_nobody_says_that_it_was_not_flown()
    {
        Update("1.0.18", "gate");
        Assert.Equal(CommandResult.Ok, _session.EndAsIncomplete(Id, At(_now)));
        Assert.Equal((FlightStatus.Incomplete, null), (_store.Load(Id)!.Status, _store.Load(Id)!.State.End));
    }

    [Theory]
    [InlineData("a field this version doesn't know")]
    [InlineData("without fields it knows")]
    public void Other_fields_change_nothing(string how)
    {
        Update("1.0.18", "air", state =>
        {
            if (how.StartsWith("a field", StringComparison.Ordinal)) state["Later"] = new JsonObject { ["Kind"] = 99 };
            else foreach (var name in (string[])["Flown", "Kept", "Aways", "MovedUnseen", "SimStartedAt", "Values"]) state.Remove(name);
        });
        Sim(10, _ => Gate, connect: true);
        Assert.Equal((FlightStatus.Interrupted, true), (Status, Question!.Elsewhere is { SeenInAir: true }));
        Assert.Empty(_told);
    }

    /// <summary>Nothing is guessed and nothing written: the page asks for a backup, as for any file that can't be read.</summary>
    [Fact]
    public void With_a_damaged_field_the_file_is_left_as_it_is()
    {
        Update("1.0.18", "air", open: false, change: state => state["Detector"]!["Grounded"] = "perhaps");
        var bytes = File.ReadAllBytes(_folder.Db);
        for (var i = 0; i < 2; i++)
        {
            _session = Open(new ReopeningStore(() => _store = FlightStore.Open(_folder.Db)));
            _session.Tick(At(_now));
            Assert.Equal((null, true, "store-unreadable"), (Snap().Flight, _session.StoreDamaged, Snap().Recorder.Problem));
            Sim(30, _ => Gate, connect: true);
            _session.Shutdown(At(_now));
        }
        Assert.Equal(bytes, File.ReadAllBytes(_folder.Db));
        Assert.Empty(_told);
    }
}
