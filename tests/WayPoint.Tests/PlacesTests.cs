using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Tests;

/// <summary>Where a notification goes: Windows, a card in the sim, both or neither. Two fake senders: nothing reaches either place.</summary>
public sealed class PlacesTests
{
    private const string Sender = "XEXA_APP", Words = "secretwords contact me";

    private sealed class FakeToasts : IToastSender
    {
        public List<Toast> Shown { get; } = [];
        public List<string> Hidden { get; } = [];
        public bool Breaks;
        public bool Show(Toast toast)
        {
            if (Breaks) throw new InvalidOperationException(toast.Title);
            Shown.Add(toast);
            return true;
        }
        public void Hide(string tag) => Hidden.Add(tag);
    }

    private sealed class FakeCards : ICardSender
    {
        public List<SimCard> Shown { get; } = [];
        public List<string> Hidden { get; } = [];
        public bool Breaks;
        public void Show(SimCard card)
        {
            if (Breaks) throw new InvalidOperationException(card.Title);
            Shown.Add(card);
        }
        public void Hide(string tag) => Hidden.Add(tag);
    }

    private static readonly NotifyWhere[] Choices = Enum.GetValues<NotifyWhere>();
    private static readonly ToastKind[] Flights =
    [
        ToastKind.AtcMessage, ToastKind.OffNetwork, ToastKind.WrongAltimeter, ToastKind.Away, ToastKind.PilotMessage, ToastKind.AtcAhead, ToastKind.AtcOnline,
        ToastKind.Landing, ToastKind.TopOfDescent, ToastKind.ArrivalChanged, ToastKind.StandReady,
    ];

    // Eight columns: the sim in front, a card possible, stepped away, counted 000, 001, 010, 011, 100, 101, 110, 111. W Windows, C card.
    private static readonly Dictionary<NotifyWhere, string> Told = new()
    {
        [NotifyWhere.Automatic] = "W W W W W W C WC",
        [NotifyWhere.Windows] = "W W W W W W W W",
        [NotifyWhere.Sim] = "W W C WC W W C WC",
        [NotifyWhere.Both] = "W W WC WC W W WC WC",
    };
    private static readonly Dictionary<NotifyWhere, string> InWindowsToo = new()
    {
        [NotifyWhere.Automatic] = "W W W W W W WC WC",
        [NotifyWhere.Windows] = "W W W W W W W W",
        [NotifyWhere.Sim] = "W W WC WC W W WC WC",
        [NotifyWhere.Both] = "W W WC WC W W WC WC",
    };
    private const string OnlyWindows = "W W W W W W W W", Nowhere = "- - - - - - - -";

    private static string Row(ToastKind kind, NotifyWhere where, bool ours, bool locked) => string.Join(" ", Enumerable.Range(0, 8).Select(n =>
    {
        var place = Places.Of(kind, where, new(ours, (n & 4) != 0, (n & 2) != 0, (n & 1) != 0), locked);
        return place.Any ? (place.Windows ? "W" : "") + (place.Card ? "C" : "") : "-";
    }));

    [Fact]
    public void Every_kind_goes_where_the_choice_and_the_four_facts_say()
    {
        foreach (var kind in Enum.GetValues<ToastKind>())
            foreach (var where in Choices)
            {
                var row = kind switch
                {
                    ToastKind.Update or ToastKind.Tray => OnlyWindows,
                    ToastKind.Countdown or ToastKind.NeedsYou or ToastKind.Away => InWindowsToo[where],
                    _ => Told[where],
                };
                foreach (var locked in new[] { false, true }) Assert.Equal((kind, where, row), (kind, where, Row(kind, where, ours: false, locked)));
                Assert.Equal((kind, where, Nowhere), (kind, where, Row(kind, where, ours: true, locked: false)));
                // The lock screen in front tells nothing, so a flight's alert is told by Windows.
                Assert.Equal((kind, where, Flights.Contains(kind) ? InWindowsToo[where] : Nowhere), (kind, where, Row(kind, where, ours: true, locked: true)));
            }
    }

    [Fact]
    public void Without_a_card_nothing_is_lost_and_every_choice_is_Windows()
    {
        foreach (var kind in Enum.GetValues<ToastKind>())
            foreach (var where in Choices)
                foreach (var n in Enumerable.Range(0, 4))
                    Assert.Equal(new Place(true, false), Places.Of(kind, where, new(false, (n & 1) != 0, false, (n & 2) != 0)));
    }

    [Fact]
    public void The_flights_kinds_stand_last() =>
        Assert.Equal(Flights, Enum.GetValues<ToastKind>().Where(k => k >= ToastKind.AtcMessage));

    private static Snapshot With(params FlightAlert[] alerts) => Of(alerts, _ => { });

    private static Snapshot Of(FlightAlert[] alerts, Action<System.Text.Json.Nodes.JsonNode> flight)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots", "vatsim-connect.json")))!;
        node["flight"]!["asks"]!.AsArray().Single(a => (string?)a!["id"] == "connect")!["state"] = "seen";
        flight(node["flight"]!);
        var s = JsonSerializer.Deserialize<Snapshot>(node.ToJsonString(), Snapshot.Json)!;
        return s with { Flight = s.Flight! with { Alerts = alerts } };
    }

    private static FlightAlert Alert(string id, ToastKind kind, string title = "Example", string body = "An example.", bool loud = false) =>
        new(id, kind, title, body, DateTimeOffset.UnixEpoch, loud);

    private sealed class Sent
    {
        public FakeToasts Windows { get; } = new();
        public FakeCards Sim { get; } = new();
        public List<string> Log { get; } = [];
        public NotificationSettings On = new();
        public bool Ours, SimInFront, Locked, Possible = true;
        public ToastService Service { get; }

        public Sent(NotifyWhere where)
        {
            On = On with { Where = where };
            Service = new(new SnapshotHub(), () => On, () => Ours, () => Locked, Log.Add, (_, _) => Task.CompletedTask, _ => { })
                { Sender = Windows, CardSender = Sim, SimInFront = () => SimInFront, CardPossible = _ => Possible };
        }
    }

    [Theory]
    [InlineData(NotifyWhere.Automatic, true, 0, 1)]
    [InlineData(NotifyWhere.Automatic, false, 1, 0)]
    [InlineData(NotifyWhere.Windows, true, 1, 0)]
    [InlineData(NotifyWhere.Sim, false, 0, 1)]
    [InlineData(NotifyWhere.Both, false, 1, 1)]
    public void The_service_sends_where_the_rule_says_nothing_at_the_first_look_and_takes_away_from_both(NotifyWhere where, bool simInFront, int windows, int cards)
    {
        var sent = new Sent(where) { SimInFront = simInFront };
        sent.Service.Look(With(Alert("old", ToastKind.AtcAhead)));
        Assert.Equal((0, 0), (sent.Windows.Shown.Count, sent.Sim.Shown.Count));
        var both = With(Alert("old", ToastKind.AtcAhead), Alert("new", ToastKind.AtcOnline));
        sent.Service.Look(both);
        sent.Service.Look(both);
        Assert.Equal((windows, cards), (sent.Windows.Shown.Count, sent.Sim.Shown.Count));
        sent.Service.Look(With());
        var tag = sent.Windows.Shown.Select(t => t.Tag).Concat(sent.Sim.Shown.Select(c => c.Tag)).Distinct().Single();
        Assert.Equal([tag], sent.Windows.Hidden);
        Assert.Equal([tag], sent.Sim.Hidden);
    }

    [Fact]
    public void Stepped_away_is_read_from_the_flight_and_sends_to_Windows_too()
    {
        var sent = new Sent(NotifyWhere.Sim);
        sent.Service.Look(With());
        var told = With(Alert("a", ToastKind.AtcOnline));
        sent.Service.Look(told with { Flight = told.Flight! with { SteppedAway = true } });
        Assert.Equal((1, 1), (sent.Windows.Shown.Count, sent.Sim.Shown.Count));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_place_that_fails_takes_nothing_from_the_other_and_no_word_of_it_is_logged(bool windowsBreaks)
    {
        var sent = new Sent(NotifyWhere.Both);
        sent.Windows.Breaks = windowsBreaks;
        sent.Sim.Breaks = !windowsBreaks;
        sent.Service.Look(With());
        sent.Service.Look(With(Alert("a", ToastKind.AtcMessage, Sender, Words)));
        Assert.Equal(windowsBreaks ? (0, 1) : (1, 0), (sent.Windows.Shown.Count, sent.Sim.Shown.Count));
        Assert.Equal(["Notifications: InvalidOperationException."], sent.Log);
    }

    [Fact]
    public void Each_new_kind_is_told_with_its_switch_on_and_not_with_it_off()
    {
        (ToastKind Kind, NotificationSettings Off)[] kinds =
        [
            (ToastKind.Landing, new(Landing: false)), (ToastKind.TopOfDescent, new(TopOfDescent: false)),
            (ToastKind.ArrivalChanged, new(ArrivalChanged: false)), (ToastKind.StandReady, new(StandReady: false)),
        ];
        var all = With([.. kinds.Select(k => Alert(k.Kind.ToString(), k.Kind))]);
        ToastKind[] Shown(NotificationSettings on)
        {
            var rules = new ToastRules();
            rules.Look(With(), on, false);
            return [.. rules.Look(all, on, false).Cast<ToastChange.Show>().Select(s => s.Toast.Kind)];
        }
        Assert.Equal(kinds.Select(k => k.Kind), Shown(new()));
        foreach (var (kind, off) in kinds) Assert.Equal(kinds.Select(k => k.Kind).Where(k => k != kind), Shown(off));
    }

    /// <summary>N1-R1. The lock screen in front and another program in front.</summary>
    [Fact]
    public void Locked_both_places_get_the_number_of_messages_and_no_callsign_and_no_word()
    {
        foreach (var where in Choices)
            foreach (var ours in new[] { false, true })
            {
                var sent = new Sent(where) { Locked = true, Ours = ours };
                sent.Service.Look(With());
                sent.Service.Look(With([.. Enumerable.Range(1, 3).Select(n => Alert($"msg:{n}", ToastKind.AtcMessage, Sender, Words))]));
                Assert.Equal(where == NotifyWhere.Windows || where == NotifyWhere.Automatic ? 0 : 1, sent.Sim.Shown.Count);
                Assert.Equal(where == NotifyWhere.Sim && !ours ? 0 : 1, sent.Windows.Shown.Count);
                Assert.All(sent.Windows.Shown, t => Assert.Equal(("3 messages are waiting", "Unlock wayPoint to read them."), (t.Title, t.Body)));
                Assert.All(sent.Sim.Shown, c => Assert.Equal(("3 messages are waiting", "Unlock wayPoint to read them."), (c.Title, c.Text)));
                var all = JsonSerializer.Serialize(new { w = sent.Windows.Shown, s = sent.Sim.Shown, sent.Log });
                Assert.DoesNotContain(Sender, all);
                Assert.DoesNotContain("secretwords", all);
            }
    }

    /// <summary>N1-R3. The quiet rule stands before the place: what waits for Windows waits for the card.</summary>
    [Fact]
    public void In_the_take_off_roll_an_alert_that_is_not_loud_reaches_neither_and_after_it_the_chosen_places()
    {
        foreach (var where in Choices)
        {
            var (sent, alerts, rules) = (new Sent(where) { SimInFront = true }, new FlightAlerts(), new StageRules());
            Snapshot At(double knots) => With() is var s ? s with
            {
                Flight = s.Flight! with { Alerts = alerts.View(CriticalPhase.Holds(FlightStage.TaxiOut, new SimSample { OnGround = true, GroundSpeedKt = knots }, 0, rules) == true) },
            } : null!;
            sent.Service.Look(At(0));
            alerts.Raise(Alert("online", ToastKind.AtcOnline));
            alerts.Raise(Alert("off", ToastKind.OffNetwork, loud: true));
            sent.Service.Look(At(120));
            Assert.All(sent.Windows.Shown, t => Assert.Equal(ToastKind.OffNetwork, t.Kind));
            Assert.All(sent.Sim.Shown, c => Assert.Equal(ToastKind.OffNetwork, c.Kind));
            Assert.True(sent.Windows.Shown.Count + sent.Sim.Shown.Count > 0);
            sent.Service.Look(At(10));
            var (windows, card) = (where is NotifyWhere.Windows or NotifyWhere.Both, where != NotifyWhere.Windows);
            Assert.Equal((windows, card), (sent.Windows.Shown.Any(t => t.Kind == ToastKind.AtcOnline), sent.Sim.Shown.Any(c => c.Kind == ToastKind.AtcOnline)));
        }
    }

    /// <summary>N1-R5.</summary>
    [Fact]
    public void A_new_type_written_out_has_the_kind_and_the_tag_alone()
    {
        var toast = new Toast("alert-1", ToastKind.AtcMessage, Sender, Words, []) { CardTitle = Sender };
        Assert.Equal("AtcMessage alert-1", Cards.Of(toast).ToString());
        var show = new ToastChange.Show(toast, new(true, true)).ToString();
        Assert.Contains("AtcMessage alert-1", show);
        Assert.DoesNotContain(Sender, show);
        Assert.DoesNotContain("secretwords", show);
    }

    [Fact]
    public void A_card_has_the_notifications_words_and_says_where_to_press()
    {
        static (string, string) Card(ToastKind kind, string title, string body) => Cards.Of(new("t", kind, title, body, [])) is var c ? (c.Title, c.Text) : default;
        Assert.Equal(("ATC ahead in about 5 min", "XEXA_CTR 124.000"), Card(ToastKind.AtcAhead, "ATC ahead in about 5 min", "XEXA_CTR 124.000"));
        Assert.Equal(("Book your flight", "Sign in. Open wayPoint."), Card(ToastKind.NeedsYou, "Book your flight", "Sign in."));
        Assert.Equal(("Book your flight", "Sign in. Open wayPoint."), Card(ToastKind.NeedsYou, "Book your flight", "Sign in"));
        // Its own words name wayPoint: not said again.
        Assert.Equal("Open wayPoint, or press refresh in Pegasus yourself.", Card(ToastKind.NeedsYou, "Refresh Pegasus", "Open wayPoint, or press refresh in Pegasus yourself.").Item2);
        var full = Card(ToastKind.NeedsYou, "Book your flight", string.Join(" ", Enumerable.Repeat("word", 18))).Item2;
        Assert.True(full.Length <= ToastRules.BodyLength, full);
        Assert.EndsWith("… Open wayPoint.", full);
    }

    [Theory]
    [InlineData("connect", "Connecting vPilot shortly", " goes on VATSIM unless you stop it. Stop it in wayPoint.")]
    [InlineData("disconnect", "Disconnecting vPilot shortly", "wayPoint disconnects you from VATSIM. Press Stop in wayPoint to stay online.")]
    public void The_countdowns_card_has_no_seconds_and_says_where_Stop_is(string ask, string title, string text)
    {
        var s = Of([], f =>
        {
            var connect = f["asks"]!.AsArray().Single(a => (string?)a!["id"] == "connect")!;
            (connect["id"], connect["state"]) = (ask, "current");
            connect["countdown"] = new System.Text.Json.Nodes.JsonObject { ["round"] = 1, ["secondsLeft"] = 10 };
        });
        s = s with { Flight = s.Flight! with { Asks = [.. s.Flight.Asks.Select(a => a.Countdown is { } c ? a with { Countdown = c with { Names = Support.Client } } : a)] } };
        var toast = ToastRules.Wanted(s).Single(t => t.Kind == ToastKind.Countdown);
        Assert.EndsWith("in 10 s", toast.Title);
        var card = Cards.Of(toast);
        Assert.Equal(title, card.Title);
        Assert.EndsWith(text, card.Text);
        if (ask == "disconnect") Assert.Equal("wayPoint disconnects you from VATSIM. Press Stop to stay online.", toast.Body);
        Assert.True(card.Text.Length <= ToastRules.BodyLength);
    }
}
