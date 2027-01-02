using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Lock;
using WayPoint.Core.Session;
using WayPoint.Tests.Net;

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
    public void A_flight_that_stays_open_until_it_is_ended_is_one_ask()
    {
        var flown = Load("vatsim-connect");
        Assert.Equal(OpenAsks.Count(flown) + 1, OpenAsks.Count(flown with { Flight = flown.Flight! with { StaysOpen = "Parked at XEXC, not XEXB." } }));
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

    /// <summary>What was left open before the flight was over is asked no more.</summary>
    [Theory]
    [InlineData("completePegasus", 1)]
    [InlineData("startPegasus", 0)]
    [InlineData("connect", 0)]
    public void Of_a_flight_that_is_over_only_what_is_done_at_the_stand_counts(string id, int count)
    {
        var over = Load("vamsys-complete", n =>
        {
            var asks = n["flight"]!["asks"]!.AsArray();
            foreach (var ask in asks) ask!["state"] = "done";
            (asks[0]!["id"], asks[0]!["state"]) = (id, "current");
        });
        Assert.Equal((count, count), (OpenAsks.Count(over), OpenAsks.ForPilot(over).Count()));
    }

    [Fact]
    public void Messages_are_counted_beside_the_asks()
    {
        var snapshot = Load("vatsim-connect");
        Assert.Equal((0, 0), (OpenAsks.Messages(snapshot), OpenAsks.Messages(Load("start-empty"))));
        FlightAlert Alert(string id, WayPoint.Core.Notifications.ToastKind kind, string body = "Body") => new(id, kind, "Title", body, DateTimeOffset.UnixEpoch);
        var told = snapshot with
        {
            Flight = snapshot.Flight! with
            {
                Alerts = [Alert("msg:1", WayPoint.Core.Notifications.ToastKind.AtcMessage), Alert("msg:2", WayPoint.Core.Notifications.ToastKind.AtcMessage),
                    // Read before the lock, and one that came while locked.
                    Alert("pilot:1", WayPoint.Core.Notifications.ToastKind.PilotMessage), Alert("pilot:2", WayPoint.Core.Notifications.ToastKind.PilotMessage, ""),
                    Alert("off", WayPoint.Core.Notifications.ToastKind.OffNetwork)],
            },
        };
        Assert.Equal(3, OpenAsks.Messages(told));
        Assert.Equal(OpenAsks.Count(snapshot), OpenAsks.Count(told));
    }

    [Fact]
    public void An_interrupted_flight_asks_one_question_until_the_pilot_goes_on_with_it()
    {
        Assert.Equal(1, OpenAsks.Count(Load("interrupted-sim-closed")));
        Assert.Equal(0, OpenAsks.Count(Load("resume-waiting")));
    }

    public static TheoryData<string> Kept => [.. Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots"), "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!)];

    [Theory]
    [MemberData(nameof(Kept))]
    public void Every_kept_state_counts_what_asks_the_pilot(string name)
    {
        var snapshot = Load(name);
        Assert.Equal(Rule7.Asking(snapshot), OpenAsks.Count(snapshot));
    }

    [Fact]
    public void What_wayPoint_is_at_is_no_question_and_every_other_word_of_an_ask_is_one()
    {
        foreach (var (name, id, words) in new[]
        {
            ("vamsys-window-opening", "makePlan", Waits.Booking), ("plan-window-working", "makePlan", Waits.Making), ("vatsim-file-working", "submitFiling", Waits.Filing),
            ("vatsim-connect", "connect", Waits.Client), ("vamsys-pegasus-start", "startPegasus", Waits.Tracker),
        })
            foreach (var word in words.Keys)
            {
                var snapshot = Load(name, n =>
                {
                    foreach (var ask in n["flight"]!["asks"]!.AsArray()) ask!["state"] = (string?)ask["id"] == id ? "current" : "done";
                    var its = n["flight"]!["asks"]!.AsArray().Single(a => (string?)a!["id"] == id)!;
                    (its["activity"], its["line"], its["countdown"], its["anyway"]) = (new JsonObject { ["at"] = word }, "Example line.", null, null);
                });
                Assert.True(Rule7.Asking(snapshot) == OpenAsks.Count(snapshot), $"{id}, {word}");
            }
    }

    /// <summary>One ask is open, in this state, with its step beside it.</summary>
    private static Snapshot At(string name, string id, string? word, JsonObject step, string? until = null, bool mine = true) => Load(name, n =>
    {
        foreach (var ask in n["flight"]!["asks"]!.AsArray()) ask!["state"] = (string?)ask["id"] == id ? "current" : "done";
        var its = n["flight"]!["asks"]!.AsArray().Single(a => (string?)a!["id"] == id)!.AsObject();
        foreach (var key in new[] { "activity", "window", "countdown", "anyway", "until", "stalled" }) its.Remove(key);
        if (word is not null) its["activity"] = new JsonObject { ["at"] = word };
        if (until is not null) its["until"] = until;
        its["line"] = "Example line.";
        // Else the page asks for the sim beside it.
        n["sim"]!["state"] = "running";
        step["outs"] = new JsonArray();
        step["once"] = false;
        step["since"] ??= Now;
        (n["now"], n["steps"]) = (Now, new JsonArray(step));
        foreach (var key in new[] { "connectForMe", "fileForMe", "bookForMe", "makePlan" }) n["setup"]![key] = mine;
    });

    private const string Now = "2026-01-10T10:03:00+00:00", Before = "2026-01-10T10:02:59+00:00", After = "2026-01-10T10:03:01+00:00";

    private static void Counts(int count, Snapshot s) => Assert.Equal((count, count), (OpenAsks.Count(s), Rule7.Asking(s)));

    [Theory]
    [InlineData("vatsim-connect", "connect", "connect", "tryingAgain", "simNotReady", 0)]
    [InlineData("vatsim-connect", "connect", "connect", "needsYou", "simNotReady", 1)]
    [InlineData("vatsim-disconnect", "disconnect", "disconnect", "needsYou", "refused", 1)]
    public void A_client_that_finds_the_sim_not_ready_asks_once_wayPoint_tries_no_more(string name, string ask, string step, string state, string why, int count) =>
        Counts(count, At(name, ask, "simNotReady", new() { ["step"] = step, ["state"] = state, ["why"] = why }));

    [Theory]
    [InlineData("vatsim-file-working", "submitFiling", "file", null, 1)]
    [InlineData("vatsim-file-working", "submitFiling", "file", After, 0)]
    [InlineData("vatsim-file-working", "submitFiling", "file", Before, 1)]
    [InlineData("vamsys-window-opening", "makePlan", "book", null, 1)]
    [InlineData("plan-window-working", "makePlan", "plan", null, 1)]
    public void A_site_at_its_limit_waits_only_until_the_time_wayPoint_goes_on(string name, string ask, string step, string? until, int count) =>
        Counts(count, At(name, ask, "limited", new() { ["step"] = step, ["state"] = "waiting", ["on"] = "siteLimit" }, until));

    [Fact]
    public void A_filing_that_waits_for_the_networks_data_is_no_question() =>
        Counts(0, At("vatsim-file-working", "submitFiling", "unread", new() { ["step"] = "file", ["state"] = "waiting", ["on"] = "feed" }));

    [Theory]
    [InlineData("vatsim-connect", "connect", "connect", 59, true, 0)]
    [InlineData("vatsim-connect", "connect", "connect", 60, true, 1)]
    [InlineData("vatsim-connect", "connect", "connect", 59, false, 1)]
    [InlineData("vatsim-file-working", "submitFiling", "file", 59, true, 0)]
    [InlineData("vamsys-window-opening", "makePlan", "book", 59, true, 0)]
    [InlineData("vamsys-window-opening", "makePlan", "book", 59, false, 1)]
    [InlineData("plan-window-working", "makePlan", "plan", 59, true, 0)]
    public void A_step_wayPoint_is_about_to_begin_is_no_question(string name, string ask, string step, int seconds, bool mine, int count) =>
        Counts(count, At(name, ask, null, new() { ["step"] = step, ["state"] = "needsYou", ["why"] = "notBegun", ["since"] = DateTimeOffset.Parse(Now).AddSeconds(-seconds).ToString("O") }, mine: mine));

    [Fact]
    public void A_time_away_and_a_jumpseat_count_while_they_wait_for_the_pilot()
    {
        foreach (var step in Waits.Away.Keys)
        {
            var away = Load("vatsim-away", n => n["flight"]!["away"]!["step"] = step);
            Assert.True(Rule7.Asking(away) == OpenAsks.Count(away), step);
        }
        foreach (var at in Enum.GetValues<WayPoint.Core.Booking.JumpseatAt>())
        {
            var seat = Load("vamsys-jumpseat");
            seat = seat with { Jumpseat = new(at, "XEXA") };
            Assert.True(Rule7.Asking(seat) == OpenAsks.Count(seat), at.ToString());
        }
    }
}
