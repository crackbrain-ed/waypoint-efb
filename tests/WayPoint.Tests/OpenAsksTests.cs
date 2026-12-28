using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Lock;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

public class OpenAsksTests
{
    private static Snapshot Load(string name, Action<JsonNode>? change = null)
    {
        var node = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots", name + ".json")))!;
        change?.Invoke(node);
        return JsonSerializer.Deserialize<Snapshot>(node.ToJsonString(), Snapshot.Json)!;
    }

    private static void AsksAre(JsonNode node, params string[] states)
    {
        var asks = node["flight"]!["asks"]!.AsArray();
        for (var i = 0; i < states.Length && i < asks.Count; i++) asks[i]!["state"] = states[i];
    }

    /// <summary>The question before a flight counts as one, and one the airline's page asks too. What the list shows by itself does not.</summary>
    [Fact]
    public void What_was_found_before_a_flight_is_one_ask()
    {
        FoundRow row = new(FoundCase.PlanProven, FoundPress.FlyBooking, [FoundPress.AnotherFlight]);
        FoundPlaceView place = new(FoundPlace.Airline, FoundPlaceAt.Read);
        var now = DateTimeOffset.UnixEpoch;
        int Of(FoundView? found) => OpenAsks.Count(Load("start-empty") with { Flight = null, Found = found });
        Assert.Equal([0, 0, 1, 1, 0], [Of(null), Of(new([], [row])), Of(new([place], [row, row])), Of(new([place], []) { Since = now }), Of(new([place], []) { Since = now, Until = now })]);
    }

    [Fact]
    public void No_flight_has_no_asks() => Assert.Equal(0, OpenAsks.Count(Load("start-empty")));

    [Fact]
    public void A_started_flight_waiting_for_a_sim_that_is_off_asks_to_start_it()
    {
        var snapshot = Load("started-sim-off");
        Assert.Equal(1, OpenAsks.Count(snapshot));
        Assert.Equal(0, OpenAsks.Count(Load("started-sim-off", n => n["sim"]!["state"] = "running")));
    }

    [Theory]
    [InlineData("starting-stopped-halfway")]
    [InlineData("starting-sim-closed")]
    [InlineData("starting-ask")]
    public void Start_the_rest_counts_once_whatever_is_missing(string name)
    {
        var snapshot = Load(name);
        Assert.Equal(1 + snapshot.Flight!.Asks.Count(a => a.State is "current" or "waiting" && a.Id != "startRest" && !a.InRest && !a.Id.StartsWith("onStand")),
            OpenAsks.Count(snapshot));
        Assert.Contains(snapshot.Flight.Asks, a => a.InRest);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void The_sim_is_not_counted_twice_while_the_run_speaks_for_it(bool covers, int count)
    {
        var snapshot = Load("started-sim-off");
        var run = new WayPoint.Core.Starting.StartingView(true, covers, []);
        Assert.Equal(count, OpenAsks.Count(snapshot with { Flight = snapshot.Flight! with { Starting = run } }));
    }

    [Fact]
    public void An_open_flight_counts_current_and_waiting_asks_except_disconnect()
    {
        var snapshot = Load("vatsim-connect");
        var open = snapshot.Flight!.Asks.Count(a => a.State is "current" or "waiting" && a.Id != "disconnect");
        Assert.True(open > 0);
        Assert.Equal(open + (snapshot.Flight.Start is not null && !snapshot.Flight.Active && snapshot.Sim.State == SimState.Off ? 1 : 0),
            OpenAsks.Count(snapshot));
        var closed = Load("vatsim-connect", n => AsksAre(n, Enumerable.Repeat("done", 8).ToArray()));
        Assert.Equal(0, OpenAsks.Count(closed) - (closed.Flight!.Start is not null && !closed.Flight.Active && closed.Sim.State == SimState.Off ? 1 : 0));
    }

    [Fact]
    public void Quiet_does_not_lower_the_count()
    {
        var plain = Load("vatsim-connect");
        var quiet = Load("vatsim-connect", n => n["flight"]!["quiet"] = true);
        Assert.Equal(OpenAsks.Count(plain), OpenAsks.Count(quiet));
    }

    [Fact]
    public void A_completed_flight_counts_only_an_open_disconnect_until_closed()
    {
        var disconnecting = Load("vatsim-disconnect");
        Assert.Equal(1, OpenAsks.Count(disconnecting));
        var closed = Load("vatsim-disconnect", n => n["flight"]!["closed"] = true);
        Assert.Equal(0, OpenAsks.Count(closed));
        var done = Load("vatsim-disconnect", n => AsksAre(n, Enumerable.Repeat("done", 8).ToArray()));
        Assert.Equal(0, OpenAsks.Count(done));
        Assert.Equal(0, OpenAsks.Count(Load("vatsim-debrief")));
    }

    [Fact]
    public void An_airline_flight_on_stand_counts_both_of_its_open_asks_until_it_is_closed()
    {
        static void Open(JsonNode n)
        {
            var asks = n["flight"]!["asks"]!.AsArray();
            foreach (var ask in asks) ask!["state"] = (string?)ask["id"] == "completePegasus" ? "current" : "done";
            var disconnect = asks.Single(a => (string?)a!["id"] == "completePegasus")!.DeepClone();
            disconnect["id"] = "disconnect";
            asks.Add(disconnect);
        }
        var snapshot = Load("vamsys-complete", Open);
        Assert.Equal(2, snapshot.Flight!.Asks.Count(a => a.State == "current"));
        Assert.Equal(2, OpenAsks.Count(snapshot));
        Assert.Equal(0, OpenAsks.Count(Load("vamsys-complete", n => { Open(n); n["flight"]!["closed"] = true; })));
    }

    [Fact]
    public void Messages_are_counted_beside_the_asks()
    {
        var snapshot = Load("vatsim-connect");
        Assert.Equal((0, 0), (OpenAsks.Messages(snapshot), OpenAsks.Messages(Load("start-empty"))));
        FlightAlert Alert(string id, WayPoint.Core.Notifications.ToastKind kind) => new(id, kind, "Title", "Body", DateTimeOffset.UnixEpoch);
        var told = snapshot with
        {
            Flight = snapshot.Flight! with
            {
                Alerts = [Alert("msg:1", WayPoint.Core.Notifications.ToastKind.AtcMessage), Alert("msg:2", WayPoint.Core.Notifications.ToastKind.AtcMessage),
                    Alert("off", WayPoint.Core.Notifications.ToastKind.OffNetwork)],
            },
        };
        Assert.Equal(2, OpenAsks.Messages(told));
        Assert.Equal(OpenAsks.Count(snapshot), OpenAsks.Count(told));
    }

    [Fact]
    public void An_interrupted_flight_counts_nothing()
    {
        Assert.Equal(0, OpenAsks.Count(Load("interrupted-sim-closed")));
    }
}
