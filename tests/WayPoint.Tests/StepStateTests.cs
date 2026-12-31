using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Tracking;
using WayPoint.Tests.Net;
using static WayPoint.Tests.StageSnapshotTests;

namespace WayPoint.Tests;

public sealed class StepStateTests
{
    private const string Marker = "MARKER <b>name 900123</b>";

    private static IEnumerable<object> Every<T>() where T : struct, Enum => Enum.GetValues<T>().Cast<object>();

    /// <summary>The words a view sends, as the net's table holds them: its own tests fail when the core sends another.</summary>
    private static IEnumerable<object> Words(string field) =>
        JsonNode.Parse(StateTable.Text())!["words"]![field]!.AsArray().Select(w => (object)w!.GetValue<string>());

    private static readonly object[] AskCases = [StepCase.NotBegun, StepCase.Made, StepCase.SeenDone, StepCase.SaidDone, StepCase.LeftOut];

    /// <summary>Each step with every state the machines behind it can give.</summary>
    private static IEnumerable<(StepId Step, object State)> EveryState() => new (StepId, IEnumerable<object>)[]
    {
        (StepId.Look, Every<LookAt>()), (StepId.Book, Every<BookingAt>()), (StepId.Plan, Every<MakingAt>()), (StepId.File, Every<FilingAt>()),
        (StepId.Connect, Every<ClientAt>()), (StepId.Disconnect, Every<ClientAt>()),
        (StepId.TrackerRefresh, Every<TrackerHandling.State>()), (StepId.TrackerStart, Every<TrackerHandling.State>()),
        (StepId.TrackerComplete, Every<TrackerHandling.State>()), (StepId.Report, Every<TrackerHandling.State>()),
        (StepId.Program, Words("flight.starting.tools[].state")), (StepId.AppsHeld, Words("flight.starting.heldFor")),
        (StepId.SimReady, Words("flight.starting.sim")),
        (StepId.Recording, Every<RecorderState>()), (StepId.Recording, Every<InterruptionCause>()),
        (StepId.ClosePrograms, Words("closing.state")), (StepId.ClosePrograms, ["waiting", "leftOpen"]),
        (StepId.Book, [.. AskCases, StepCase.PressUnknown, StepCase.NothingThere]), (StepId.Plan, [.. AskCases, StepCase.PlanToCome]),
        (StepId.File, [.. AskCases, StepCase.PressUnknown, StepCase.NothingThere, StepCase.SignInExpired, StepCase.SignInExpiredAgain]),
        (StepId.AppsHeld, [StepCase.WaitsForLeftOut]),
        (StepId.Program, [StepCase.Made, StepCase.SeenDone, StepCase.SaidDone, StepCase.LeftOut, StepCase.SimStarting, StepCase.WaitsForSim, StepCase.SwitchedOff]),
        (StepId.TrackerRefresh, [.. AskCases, StepCase.PressUnknown, StepCase.NothingThere, StepCase.NotRunning]),
        (StepId.TrackerStart, [.. AskCases, StepCase.PressUnknown, StepCase.NothingThere, StepCase.NotRunning]),
        (StepId.TrackerComplete, [.. AskCases, StepCase.PressUnknown]), (StepId.Report, [.. AskCases, StepCase.PressUnknown]),
        (StepId.Connect, [.. AskCases, StepCase.CallsignTaken, StepCase.CutBySim, StepCase.CutByFiling, StepCase.CutByScreen, StepCase.TriesOver]), (StepId.Disconnect, AskCases),
        (StepId.EndQuestion, [StepCase.NotAsPlanned]),
        (StepId.ClosePrograms, [StepCase.Made, StepCase.SeenDone, StepCase.SaidDone, StepCase.LeftOut, StepCase.FlightNotFinished]),
    }.SelectMany(m => m.Item2.Select(s => (m.Item1, s)));

    [Fact]
    public void Risk_1_every_state_of_every_machine_has_its_row()
    {
        Assert.Empty(EveryState().Where(s => StepTable.Of(s.Step, s.State) is null).Select(s => $"{s.Step}: {s.State}"));
        // A case that is new in the table is listed here too, so that it can't go again unseen.
        Assert.Empty(StepTable.Rows.Keys.Except(EveryState()));
        Assert.Empty(Enum.GetValues<StepId>().Except(StepTable.Rows.Keys.Select(k => k.Step)));
        Assert.Empty(Enum.GetValues<StepCase>().Except(StepTable.Rows.Keys.Select(k => k.State).OfType<StepCase>()));
    }

    private static StepState Told(Drive drive, StepId step, string? program = null) => drive.Snapshot.Steps!.Single(s => s.Step == step && s.Program == program);

    [Fact]
    public void A_booking_is_made_by_wayPoint_only_where_it_pressed()
    {
        using var pressed = State("vamsys-window-working");
        var (id, now) = (pressed.Session.FlightId!, pressed.Snapshot.Now);
        // Nothing is told to the job here.
        var job = pressed.Session.BookingJobFor(id, null!)!;
        Assert.True(pressed.Session.MayBook(id, job.Site, job.Values, now));
        Assert.Equal(StepAt.Done, Told(pressed.BookedInWindow(), StepId.Book).State);
        using var seen = State("vamsys-window-working").BookedInWindow();
        Assert.Equal(StepAt.DoneByHand, Told(seen, StepId.Book).State);
    }

    [Fact]
    public void A_program_waits_for_the_one_before_it_once_the_sim_is_ready()
    {
        using var ready = State("starting-tools");
        Assert.Equal(StepOn.EarlierProgram, Told(ready, StepId.Program, ProgramId.Pegasus).On);
        using var early = State("starting-waits-sim");
        Assert.Equal(StepOn.Sim, Told(early, StepId.Program, "beyondatc").On);
    }

    [Fact]
    public void A_program_that_came_up_after_it_failed_was_started_by_the_pilot()
    {
        using var drive = State("starting-one-failed").Look(ProgramId.Pegasus);
        Assert.Equal(StepAt.NeedsYou, Told(drive, StepId.Program, ProgramId.VPilot).State);
        drive.Look(ProgramId.VPilot).After(10);
        Assert.Equal(StepAt.DoneByHand, Told(drive, StepId.Program, ProgramId.VPilot).State);
        Assert.Equal(StepAt.Done, Told(drive, StepId.Program, ProgramId.ActiveSky).State);
    }

    [Fact]
    public void A_program_wayPoint_started_that_comes_up_late_is_not_called_the_pilots()
    {
        using var late = State("starting-tools").After(40);
        Assert.Equal(StepWhy.NotSeen, Told(late, StepId.Program, ProgramId.VPilot).Why);
        late.Look(ProgramId.VPilot).After(10);
        Assert.Equal(StepAt.Done, Told(late, StepId.Program, ProgramId.VPilot).State);
        using var restarted = State("starting-tools").Back().Look(ProgramId.VPilot).After(10);
        Assert.Equal(StepAt.Done, Told(restarted, StepId.Program, ProgramId.VPilot).State);
    }

    [Fact]
    public void A_program_that_left_and_came_back_without_wayPoint_was_started_by_the_pilot()
    {
        using var drive = State("starting-tools").After(40).Look(ProgramId.VPilot).Back();
        Assert.Equal(StepAt.NeedsYou, Told(drive, StepId.Program, ProgramId.VPilot).State);
        drive.Look(ProgramId.VPilot).After(10);
        Assert.Equal(StepAt.DoneByHand, Told(drive, StepId.Program, ProgramId.VPilot).State);
    }

    [Fact]
    public void A_program_that_starts_with_the_sim_is_not_done_before_it_was_seen()
    {
        using var drive = State("starting-waits-sim").Linked().Look().AppAnswer("rex-atmos-core", WayPoint.Core.Apps.AppStartResult.StartedBySim);
        drive.Play(300);
        Assert.True(drive.Snapshot.Flight!.Active);
        Assert.Equal(StepAt.Waiting, Told(drive, StepId.Program, "rex-atmos-core").State);
    }

    [Fact]
    public void A_connect_that_was_cut_names_what_cut_it()
    {
        using var locked = State("vatsim-connect-countdown").Clients(1, screen: false);
        Assert.Equal(StepOn.Screen, Told(locked, StepId.Connect).On);
        using var gone = State("vatsim-connect-countdown").Close().Clients(1);
        Assert.Equal(StepOn.Sim, Told(gone, StepId.Connect).On);
    }

    [Fact]
    public void A_filing_that_no_longer_agrees_is_what_a_connect_waits_for()
    {
        ClientFacts facts = new(true, new WayPoint.Core.Plugins.Contracts.ClientState.Disconnected(), true, "XAMPLE1", "XTWN", false, true, true, true, true, false, false, true, false);
        ClientHandling handling = new("f", false, false, Support.Client);
        handling.Step(facts, TimeSpan.Zero);
        handling.Step(facts with { FilingAgrees = false }, TimeSpan.FromSeconds(1));
        Assert.Equal(StepCase.CutByFiling, handling.CutBy);
    }

    [Fact]
    public void Each_try_can_have_a_wait_of_its_own()
    {
        StepRow row = new(StepAt.TryingAgain) { TryAfter = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5)] };
        Assert.Equal((4, 1, 2, 5), (row.Tries, row.Before(2)!.Value.Minutes, row.Before(3)!.Value.Minutes, row.Before(4)!.Value.Minutes));
        Assert.Null(row.Before(5));
        Assert.Null(new StepRow(StepAt.Working).Tries);
    }

    [Fact]
    public void A_clock_set_back_leaves_no_step_that_begins_later_than_now()
    {
        using var drive = State("vamsys-window-working");
        var now = drive.Snapshot.Now;
        var before = now.AddHours(-1);
        Assert.All(drive.Session.Snapshot(before).Steps!, s => Assert.Equal(before, s.Since));
        Assert.All(drive.Session.Snapshot(now).Steps!, s => Assert.Equal(before, s.Since));
    }

    /// <summary>A page's step told to a session with a text of the page in each of its fields.</summary>
    private static IEnumerable<(Drive Drive, StepId Step, object At)> EveryPageStep()
    {
        using var booking = State("vamsys-window-working");
        foreach (var at in Enum.GetValues<BookingAt>())
        {
            booking.Session.Booking(booking.Session.FlightId!, new(at, Marker, Marker, Marker), booking.Snapshot.Now);
            yield return (booking, StepId.Book, at);
        }
        using var making = State("plan-window-working");
        foreach (var at in Enum.GetValues<MakingAt>())
        {
            making.Session.Making(making.Session.FlightId!, new(at, Marker, Marker, Marker));
            yield return (making, StepId.Plan, at);
        }
        using var filing = State("vatsim-file-working");
        foreach (var at in Enum.GetValues<FilingAt>())
        {
            filing.Session.FilingStepped(filing.Session.FlightId!, new(at, Marker, Marker, Marker));
            yield return (filing, StepId.File, at);
        }
    }

    [Fact]
    public void Risk_2_a_text_of_a_page_or_a_window_never_gets_into_a_step()
    {
        static string[] Names<T>() where T : struct, Enum => [.. Enum.GetNames<T>().Select(JsonNamingPolicy.CamelCase.ConvertName)];
        var closed = new Dictionary<string, string[]>
        {
            ["step"] = Names<StepId>(), ["state"] = Names<StepAt>(), ["on"] = Names<StepOn>(), ["why"] = Names<StepWhy>(), ["outs"] = Names<StepOut>(),
        };
        foreach (var (drive, step, at) in EveryPageStep())
        {
            var snapshot = drive.Snapshot;
            var row = StepTable.Of(step, at)!;
            var told = snapshot.Steps!.Single(s => s.Step == step);
            Assert.True((row.At, row.On, row.Why) == (told.State, told.On, told.Why), $"{step}, {at}: {told}");
            var sent = JsonSerializer.SerializeToNode(snapshot.Steps, Snapshot.Json)!.AsArray();
            Assert.DoesNotContain("MARKER", sent.ToJsonString());
            HashSet<string> programs = [.. snapshot.Flight!.Starting?.Tools.Select(t => t.Id) ?? []];
            foreach (var (name, value) in sent.SelectMany(s => s!.AsObject()))
            {
                if (value!.GetValueKind() == JsonValueKind.String && name is not ("since" or "until" or "nextTry"))
                    Assert.Contains(value.GetValue<string>(), name == "program" ? programs : closed[name]);
                if (value is JsonArray outs) Assert.All(outs, o => Assert.Contains(o!.GetValue<string>(), closed[name]));
            }
        }
    }

    /// <summary>The page draws from this file, so a new row or another way on is seen there too.</summary>
    [Fact]
    public void The_kept_table_is_the_table()
    {
        static string Word(object state) => state is string word ? word : JsonNamingPolicy.CamelCase.ConvertName(state.ToString()!);
        var rows = StepTable.Rows.Select(r => JsonSerializer.SerializeToNode(new
        {
            r.Key.Step, Word = Word(r.Key.State), State = r.Value.At, r.Value.On, r.Value.Why, r.Value.Outs, Limit = (int?)(r.Value.Limit ?? r.Value.Before(2))?.TotalSeconds, r.Value.Tries, Once = StepTable.Once(r.Key.Step),
        }, Snapshot.Json)!.ToJsonString());
        var table = "[\n" + string.Join(",\n", rows.Select(r => "  " + r)) + "\n]\n";
        if (Environment.GetEnvironmentVariable("WAYPOINT_UPDATE_FIXTURES") == "1") File.WriteAllText(Path.Combine(Source("snapshots"), "..", "steps", "table.json"), table);
        Assert.Equal(table, File.ReadAllText(Path.Combine(Source("snapshots"), "..", "steps", "table.json")).ReplaceLineEndings("\n"));
    }
}
