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

    /// <summary>Each step with every state the machines behind it can give.</summary>
    private static IEnumerable<(StepId Step, object State)> EveryState() => new (StepId, IEnumerable<object>)[]
    {
        (StepId.Book, Every<BookingAt>()), (StepId.Plan, Every<MakingAt>()), (StepId.File, Every<FilingAt>()),
        (StepId.Connect, Every<ClientAt>()), (StepId.Disconnect, Every<ClientAt>()),
        (StepId.TrackerRefresh, Every<TrackerHandling.State>()), (StepId.TrackerStart, Every<TrackerHandling.State>()),
        (StepId.TrackerComplete, Every<TrackerHandling.State>()), (StepId.Report, Every<TrackerHandling.State>()),
        (StepId.Program, Words("flight.starting.tools[].state")), (StepId.AppsHeld, Words("flight.starting.heldFor")),
        (StepId.SimReady, Words("flight.starting.sim")),
        (StepId.Recording, Every<RecorderState>()), (StepId.Recording, Every<InterruptionCause>()),
        (StepId.ClosePrograms, Words("closing.state")), (StepId.ClosePrograms, ["waiting", "leftOpen"]),
    }.SelectMany(m => m.Item2.Select(s => (m.Item1, s)));

    [Fact]
    public void Risk_1_every_state_of_every_machine_has_its_row()
    {
        Assert.Empty(EveryState().Where(s => StepTable.Of(s.Step, s.State) is null).Select(s => $"{s.Step}: {s.State}"));
        Assert.Empty(Enum.GetValues<StepId>().Except(StepTable.Rows.Keys.Select(k => k.Step)));
        Assert.Empty(Enum.GetValues<StepCase>().Except(StepTable.Rows.Keys.Select(k => k.State).OfType<StepCase>()));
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
            r.Key.Step, Word = Word(r.Key.State), State = r.Value.At, r.Value.On, r.Value.Why, r.Value.Outs, Limit = (int?)r.Value.Limit?.TotalSeconds, r.Value.Tries, Once = StepTable.Once(r.Key.Step),
        }, Snapshot.Json)!.ToJsonString());
        var table = "[\n" + string.Join(",\n", rows.Select(r => "  " + r)) + "\n]\n";
        if (Environment.GetEnvironmentVariable("WAYPOINT_UPDATE_FIXTURES") == "1") File.WriteAllText(Path.Combine(Source("snapshots"), "..", "steps", "table.json"), table);
        Assert.Equal(table, File.ReadAllText(Path.Combine(Source("snapshots"), "..", "steps", "table.json")).ReplaceLineEndings("\n"));
    }
}
