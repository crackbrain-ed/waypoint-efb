using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The cards held for the sim, and what goes to Windows after all. The app in the sim is a stand-in that asks.</summary>
public sealed class CardDeckTests
{
    private const string Sender = "XEXA_APP", Words = "secretwords contact me";

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
    private static SimCard Card(string tag, ToastKind kind = ToastKind.AtcOnline, bool inWindows = false) => new(tag, kind, $"Title {tag}", $"Text {tag}") { InWindows = inWindows };
    private static string[] Titles(CardDeck deck, double at) => [.. Asked(deck, at).Select(c => c.Title[6..])];

    /// <summary>What an app gets that has asked long enough. Its questions before fetched nothing.</summary>
    private static IReadOnlyList<CardView> Asked(CardDeck deck, double at)
    {
        foreach (var before in new[] { 12, 8, 4 }) deck.Asked(S(at - before), _ => false);
        return deck.Asked(S(at), _ => true);
    }

    [Fact]
    public void An_app_that_has_just_begun_to_ask_gets_no_card_and_after_a_break_the_time_counts_anew()
    {
        var deck = new CardDeck();
        void Begins(double at)
        {
            deck.Show(Card("a", ToastKind.WrongAltimeter, inWindows: true), S(at));
            foreach (var after in new[] { 0, 4, 8, 9.9 })
            {
                Assert.Empty(deck.Asked(S(at + after), _ => true));
                Assert.Equal((true, false), (deck.Alive(S(at + after)), deck.Settled(S(at + after))));
            }
            Assert.True(deck.Settled(S(at + 10)));
            Assert.Single(deck.Asked(S(at + 10), _ => true));
        }
        Begins(0);
        // Five seconds are no break.
        Assert.Single(deck.Asked(S(15), _ => true));
        Begins(20.1);
    }

    /// <summary>What is late, and is in Windows then.</summary>
    private static IReadOnlyList<string> Sent(CardDeck deck, double at)
    {
        var late = deck.Late(S(at));
        foreach (var tag in late) deck.Sent(tag);
        return late;
    }

    [Fact]
    public void A_late_plain_card_leaves_the_deck_and_a_red_one_stays_and_is_named_until_it_is_sent()
    {
        var deck = new CardDeck();
        deck.Show(Card("plain", ToastKind.AtcMessage), S(0));
        deck.Show(Card("red", ToastKind.OffNetwork), S(0));
        Assert.Equal(["plain", "red"], deck.Late(S(6)));
        Assert.Equal(["red"], deck.Late(S(7)));
        // The app is back in time for both. Seen in the sim, the red one is not late.
        Assert.Equal(["red"], Titles(deck, 20));
        Assert.Empty(deck.Late(S(21)));
        // Silent again, and its 60 seconds go by: it holds still, and is not in Windows.
        Assert.Equal(["red"], deck.Late(S(40)));
        Assert.Equal(["red"], Sent(deck, 70));
        Assert.Empty(deck.Late(S(71)));
        Assert.Empty(Titles(deck, 90));
    }

    [Theory]
    [InlineData("p1 p2 p3 p4", "p2 p3 p4")]
    [InlineData("r1 p1 p2 p3", "r1 p2 p3")]
    [InlineData("p1 r1 r2 p2", "r1 r2 p2")]
    [InlineData("r1 r2 r3 r4", "r2 r3 r4")]
    // The new one is the only plain one, and a red one goes last.
    [InlineData("r1 r2 r3 p1", "r1 r2 r3")]
    public void A_fourth_card_takes_the_oldest_away_and_a_red_one_last(string shown, string left)
    {
        var deck = new CardDeck();
        foreach (var tag in shown.Split(' ')) deck.Show(Card(tag, tag[0] == 'r' ? ToastKind.OffNetwork : ToastKind.AtcAhead), S(0));
        Assert.Equal(left.Split(' '), Titles(deck, 1));
        // The one that went was never on the screen.
        Assert.Equal(shown.Split(' ').Except(left.Split(' ')), Sent(deck, 1));
        Assert.Empty(deck.Late(S(1)));
    }

    [Fact]
    public void Each_kind_stays_as_long_as_it_is_said()
    {
        var stays = new Dictionary<ToastKind, int?>
        {
            [ToastKind.AtcMessage] = 30, [ToastKind.PilotMessage] = 30, [ToastKind.OffNetwork] = 60, [ToastKind.WrongAltimeter] = null, [ToastKind.AtcAhead] = 15, [ToastKind.AtcOnline] = 10,
            [ToastKind.Countdown] = null, [ToastKind.NeedsYou] = 20, [ToastKind.Away] = 30, [ToastKind.FlightDone] = 20,
            [ToastKind.Landing] = 20, [ToastKind.TopOfDescent] = 15, [ToastKind.ArrivalChanged] = 20, [ToastKind.StandReady] = 15, [ToastKind.Test] = 10,
        };
        // Updates and the tray's words are Windows' only.
        Assert.Equal(Enum.GetValues<ToastKind>().Except([ToastKind.Update, ToastKind.Tray]).Order(), stays.Keys.Order());
        foreach (var (kind, seconds) in stays)
        {
            var deck = new CardDeck();
            deck.Show(Card("a", kind), S(100));
            Assert.Single(Titles(deck, 100 + (seconds ?? 100_000) - 0.1));
            if (seconds is { } s) Assert.Empty(Titles(deck, 100 + s));
            deck.Hide("a");
            Assert.Empty(Titles(deck, 200_000));
        }
    }

    [Fact]
    public void The_same_tag_again_is_one_card_with_the_new_words_a_new_number_and_its_time_anew()
    {
        var deck = new CardDeck(7);
        deck.Show(new("a", ToastKind.AtcMessage, "1 message is waiting", "x"), S(0));
        Assert.Equal([new CardView(7, "atcMessage", "1 message is waiting", "x")], Asked(deck, 1));
        deck.Show(new("a", ToastKind.AtcMessage, "2 messages are waiting", "x"), S(20));
        CardView[] now = [new(8, "atcMessage", "2 messages are waiting", "x")];
        Assert.Equal(now, Asked(deck, 21));
        Assert.Equal(now, Asked(deck, 49));
        Assert.Empty(Asked(deck, 50));
    }

    [Fact]
    public void The_app_is_there_for_five_seconds_after_it_asked()
    {
        var deck = new CardDeck();
        Assert.False(deck.Alive(S(0)));
        deck.Asked(S(10), _ => true);
        Assert.True(deck.Alive(S(15)));
        Assert.False(deck.Alive(S(15.1)));
    }

    [Fact]
    public void A_card_the_app_did_not_fetch_in_five_seconds_goes_to_Windows_once_and_never_one_that_is_there()
    {
        var deck = new CardDeck();
        deck.Asked(S(0), _ => true);
        deck.Show(Card("new"), S(1));
        deck.Show(Card("told", inWindows: true), S(1));
        Assert.Empty(deck.Late(S(6)));
        Assert.Equal(["new"], deck.Late(S(6.1)));
        Assert.Empty(deck.Late(S(8)));
        Assert.Empty(deck.Late(S(400)));
    }

    [Fact]
    public void A_card_that_went_unseen_is_told_and_one_taken_away_is_not()
    {
        var deck = new CardDeck();
        deck.Show(Card("over"), S(0));
        deck.Show(Card("gone"), S(0));
        deck.Hide("gone");
        // Nobody looked in between: the PC slept.
        Assert.Equal(["over"], deck.Late(S(500)));
        Assert.Empty(deck.Late(S(501)));
    }

    [Theory]
    [InlineData(ToastKind.WrongAltimeter, true)]
    [InlineData(ToastKind.OffNetwork, true)]
    [InlineData(ToastKind.AtcMessage, false)]
    public void A_red_card_that_holds_goes_to_Windows_once_when_the_app_falls_silent(ToastKind kind, bool told)
    {
        foreach (var inWindows in new[] { false, true })
        {
            var deck = new CardDeck();
            deck.Show(Card("a", kind, inWindows), S(0));
            for (var at = 1; at <= 10; at++)
            {
                Assert.Single(Titles(deck, at));
                Assert.Empty(deck.Late(S(at)));
            }
            Assert.Equal(told && !inWindows ? 1 : 0, Enumerable.Range(11, 80).Sum(at => Sent(deck, at).Count));
        }
    }

    /// <summary>By what the alert says of itself: both have the same words here.</summary>
    [Fact]
    public void On_the_network_again_is_a_card_of_its_own_look_and_not_a_red_one()
    {
        var rig = new Rig();
        rig.Settle();
        rig.Look(With(Alert("off", ToastKind.OffNetwork), Alert("late", ToastKind.OffNetwork) with { Connected = true }));
        Assert.Equal(["offNetwork", "connected"], rig.Cards.Asked().Select(c => c.Look));
        // The app falls silent: only the lost connection goes to Windows after all.
        rig.Pass(10, asks: false);
        Assert.EndsWith("-off", Assert.Single(rig.Told).Tag);

        // In Windows both are what they were.
        var windows = new Rig(NotifyWhere.Windows);
        windows.Look(With(Alert("off", ToastKind.OffNetwork), Alert("late", ToastKind.OffNetwork) with { Connected = true }));
        Assert.Equal(2, windows.Told.Count);
        Assert.Equal(WindowsToasts.Xml(windows.Told[0]), WindowsToasts.Xml(windows.Told[1]));
        windows = new(NotifyWhere.Windows) { On = new(OffNetwork: false) };
        windows.Look(With(Alert("late", ToastKind.OffNetwork) with { Connected = true }));
        Assert.Empty(windows.Told);

        // A fourth card takes it before the red one.
        var deck = new CardDeck();
        deck.Show(Card("off", ToastKind.OffNetwork), S(0));
        deck.Show(Card("late", ToastKind.OffNetwork) with { Connected = true }, S(0));
        foreach (var tag in new[] { "p1", "p2" }) deck.Show(Card(tag), S(0));
        Assert.Equal(["off", "p1", "p2"], Titles(deck, 1));

        // It goes sooner than the lost connection, which stays 60 seconds.
        deck = new();
        deck.Show(Card("late", ToastKind.OffNetwork) with { Connected = true }, S(0));
        Assert.Single(Titles(deck, 19.9));
        Assert.Empty(Titles(deck, 20));
    }

    /// <summary>N2-R6.</summary>
    [Fact]
    public void Five_hundred_alerts_in_a_second_leave_three_cards()
    {
        var deck = new CardDeck();
        for (var n = 0; n < 500; n++) deck.Show(new($"a{n}", ToastKind.AtcMessage, new string('t', 5000), new string('w', 5000)), S(n / 500.0));
        var cards = Asked(deck, 1);
        Assert.Equal(3, cards.Count);
        Assert.All(cards, c => Assert.True(c.Title.Length <= ToastRules.TitleLength && c.Text.Length <= ToastRules.BodyLength));
    }

    [Fact]
    public void Nothing_written_out_has_a_word_of_a_card()
    {
        var card = new SimCard("alert-1", ToastKind.AtcMessage, Sender, Words) { InWindows = true };
        Assert.Equal("AtcMessage alert-1", card.ToString());
        Assert.Equal("atcMessage 5", new CardView(5, "atcMessage", Sender, Words).ToString());
        var log = new List<string>();
        var logged = new LoggedCards(log.Add);
        logged.Show(card);
        logged.Hide(card.Tag);
        Assert.Equal(["Card: AtcMessage alert-1", "Card taken away: alert-1"], log);
    }

    [Theory]
    [InlineData("FlightSimulator2024", true)]
    [InlineData("FlightSimulator", false)]
    [InlineData("example", false)]
    public void The_sim_is_known_by_the_name_of_its_process(string process, bool sim) => Assert.Equal(sim, Foreground.IsSim(process));

    [Fact]
    public void The_program_puts_the_cards_together_and_a_test_run_sends_none()
    {
        var program = File.ReadAllText(Path.Combine(BuildOutputTests.Root(), "src", "WayPoint.App", "Program.cs"));
        Assert.Contains("new SimCards(() => hub.Latest.AircraftLoaded, () => !pin.AnyUnlocked, TimeProvider.System)", program);
        Assert.Contains("SimInFront = Foreground.IsSim, CardPossible = cards.Possible, CardSender = UnseenWindows.Test ? new LoggedCards(log.Write) : cards, TestCards = cards", program);
    }

    // From here with the service that tells, as the program puts them together.

    private static FlightAlert Alert(string id, ToastKind kind, string title = "Example", string body = "An example.") => new(id, kind, title, body, DateTimeOffset.UnixEpoch);

    private static Snapshot With(params FlightAlert[] alerts) => Of(_ => { }, alerts);

    private static Snapshot Of(Action<JsonNode> connect, params FlightAlert[] alerts)
    {
        var node = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots", "vatsim-connect.json")))!;
        var ask = node["flight"]!["asks"]!.AsArray().Single(a => (string?)a!["id"] == "connect")!;
        ask["state"] = "seen";
        connect(ask);
        var s = JsonSerializer.Deserialize<Snapshot>(node.ToJsonString(), Snapshot.Json)!;
        return s with
        {
            AircraftLoaded = true,
            Flight = s.Flight! with { Alerts = alerts, Asks = [.. s.Flight.Asks.Select(a => a.Countdown is { } c ? a with { Countdown = c with { Names = Support.Client } } : a)] },
        };
    }

    private sealed class Rig : IToastSender
    {
        private Snapshot _now = With();
        public List<Toast> Told { get; } = [];
        public List<string> Standing { get; } = [];
        public List<string> Log { get; } = [];
        public ManualClock Clock { get; } = new();
        public bool Ours, SimInFront = true, Locked;
        public NotificationSettings On = new();
        public SimCards Cards { get; }
        public ToastService Service { get; }

        public Rig(NotifyWhere where = NotifyWhere.Automatic)
        {
            On = On with { Where = where };
            Cards = new(() => _now.AircraftLoaded, () => Locked, Clock);
            Service = new(new SnapshotHub(), () => On, () => Ours, () => Locked, Log.Add, (_, _) => Task.CompletedTask, _ => { })
                { Sender = this, CardSender = Cards, SimInFront = () => SimInFront, CardPossible = Cards.Possible };
            Service.Look(_now);
        }

        public void Look(Snapshot now) => Service.Look(_now = now);

        /// <summary>The app has asked for as long as it must.</summary>
        public void Settle() => Pass(11, asks: true);

        /// <summary>Seconds go by. The app asks in each, or is silent.</summary>
        public void Pass(int seconds, bool asks)
        {
            for (var n = 0; n < seconds; n++)
            {
                Clock.Advance(TimeSpan.FromSeconds(1));
                if (asks) Cards.Asked();
                Service.Watch();
            }
        }

        public bool Show(Toast toast)
        {
            Told.Add(toast);
            Standing.Remove(toast.Tag);
            Standing.Add(toast.Tag);
            return true;
        }
        public void Hide(string tag) => Standing.Remove(tag);
    }

    [Fact]
    public void With_the_app_there_it_is_a_card_and_when_it_is_silent_Windows_has_it_once()
    {
        var rig = new Rig();
        rig.Settle();
        rig.Look(With(Alert("a", ToastKind.AtcAhead)));
        rig.Pass(20, asks: true);
        Assert.Empty(rig.Told);
        rig.Look(With(Alert("b", ToastKind.AtcAhead)));
        rig.Pass(5, asks: false);
        Assert.Empty(rig.Told);
        rig.Pass(60, asks: false);
        Assert.EndsWith("-b", Assert.Single(rig.Told).Tag);
        // Silent now: the next goes there at once.
        rig.Look(With(Alert("c", ToastKind.AtcAhead)));
        Assert.Equal(2, rig.Told.Count);
        Assert.Empty(rig.Cards.Asked());
    }

    [Fact]
    public void While_the_app_starts_and_when_it_starts_again_in_flight_Windows_has_what_the_sim_would_clear_away()
    {
        var rig = new Rig();
        rig.Pass(10, asks: true);
        Assert.Equal((true, false), (rig.Cards.Alive, rig.Cards.Possible(With())));
        rig.Look(With(Alert("a", ToastKind.AtcAhead)));
        Assert.EndsWith("-a", Assert.Single(rig.Told).Tag);
        rig.Pass(1, asks: true);
        Assert.Empty(rig.Cards.Asked());
        rig.Look(With(Alert("held", ToastKind.WrongAltimeter)));
        Assert.Single(rig.Cards.Asked());
        Assert.Single(rig.Told);

        // The app is gone and starts again: what still holds is in Windows by then, and a card only once the sim has cleared its screen.
        rig.Pass(6, asks: false);
        Assert.EndsWith("-held", rig.Told[^1].Tag);
        rig.Look(With(Alert("held", ToastKind.WrongAltimeter), Alert("b", ToastKind.AtcAhead)));
        for (var n = 0; n < 10; n++)
        {
            rig.Pass(1, asks: true);
            Assert.Empty(rig.Cards.Asked());
        }
        rig.Look(With(Alert("held", ToastKind.WrongAltimeter), Alert("c", ToastKind.AtcAhead)));
        Assert.Equal(4, rig.Told.Count);
        rig.Pass(1, asks: true);
        Assert.Equal("wrongAltimeter", Assert.Single(rig.Cards.Asked()).Look);
        rig.Pass(5, asks: true);
        Assert.Equal(4, rig.Told.Count);
    }

    [Fact]
    public void Without_a_flight_loaded_no_card_is_possible_and_Windows_gets_it()
    {
        var rig = new Rig(NotifyWhere.Sim);
        rig.Settle();
        rig.Look(With(Alert("held", ToastKind.WrongAltimeter)));
        Assert.Single(rig.Cards.Asked());
        var menu = With(Alert("held", ToastKind.WrongAltimeter), Alert("a", ToastKind.AtcOnline)) with { AircraftLoaded = false };
        Assert.True(rig.Cards.Alive);
        Assert.False(rig.Cards.Possible(menu));
        rig.Look(menu);
        Assert.Empty(rig.Cards.Asked());
        Assert.EndsWith("-a", Assert.Single(rig.Told).Tag);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_countdown_is_told_in_Windows_exactly_once_whatever_the_app_does(bool steppedAway)
    {
        var rig = new Rig(NotifyWhere.Both);
        rig.Settle();
        var counting = Of(ask =>
        {
            ask["state"] = "current";
            ask["countdown"] = new JsonObject { ["round"] = 1, ["secondsLeft"] = 10 };
        });
        counting = counting with { Flight = counting.Flight! with { SteppedAway = steppedAway } };
        rig.Look(counting);
        Assert.Single(rig.Cards.Asked());
        rig.Pass(60, asks: false);
        rig.Look(counting);
        Assert.Equal(ToastKind.Countdown, Assert.Single(rig.Told).Kind);
    }

    [Theory]
    [InlineData(NotifyWhere.Both)]
    [InlineData(NotifyWhere.Sim)]
    public void Connection_lost_with_the_app_silent_after_ten_seconds_is_told_in_Windows_once(NotifyWhere where)
    {
        var rig = new Rig(where);
        rig.Settle();
        rig.Look(With(Alert("off", ToastKind.OffNetwork)));
        Assert.Equal(where == NotifyWhere.Both ? 1 : 0, rig.Told.Count);
        rig.Pass(10, asks: true);
        rig.Pass(50, asks: false);
        Assert.Single(rig.Told);
    }

    [Fact]
    public void Four_at_once_are_three_cards_and_the_one_never_shown_is_in_Windows()
    {
        var rig = new Rig();
        rig.Settle();
        rig.Look(With([.. Enumerable.Range(1, 4).Select(n => Alert($"a{n}", ToastKind.AtcAhead))]));
        Assert.Equal(3, rig.Cards.Asked().Count);
        Assert.Single(rig.Told);
    }

    [Fact]
    public void The_number_of_messages_told_again_stands_in_one_place_only()
    {
        var rig = new Rig { Locked = true, SimInFront = false };
        FlightAlert Message(int n) => Alert($"msg:{n}", ToastKind.AtcMessage, Sender, Words);
        rig.Settle();
        rig.Look(With(Message(1)));
        Assert.Equal(("1 message is waiting", 1), (Assert.Single(rig.Told).Title, rig.Standing.Count));
        // The sim comes to the front: now it is a card, and Windows keeps no old number.
        rig.SimInFront = true;
        rig.Look(With(Message(1), Message(2)));
        Assert.Equal(("2 messages are waiting", 0), (Assert.Single(rig.Cards.Asked()).Title, rig.Standing.Count));
        rig.Look(With(Message(1), Message(2), Message(3)));
        Assert.Equal("3 messages are waiting", Assert.Single(rig.Cards.Asked()).Title);
        // And back: no old card.
        rig.SimInFront = false;
        rig.Look(With(Message(1), Message(2), Message(3), Message(4)));
        Assert.Equal(("4 messages are waiting", 1), (rig.Told[^1].Title, rig.Standing.Count));
        Assert.Empty(rig.Cards.Asked());
    }

    [Fact]
    public void What_would_not_be_told_in_Windows_now_does_not_go_there_after_all()
    {
        foreach (var why in new[] { "wayPoint in front", "switched off", "locked", "nothing" })
        {
            var rig = new Rig();
            rig.Settle();
            rig.Look(With(Alert("msg:1", ToastKind.AtcMessage, Sender, Words)));
            rig.Ours = why == "wayPoint in front";
            rig.Locked = why == "locked";
            if (why == "switched off") rig.On = rig.On with { AtcMessages = false };
            rig.Pass(30, asks: false);
            Assert.Equal((why, why == "nothing" ? 1 : 0), (why, rig.Told.Count));
            Assert.Empty(rig.Log);
        }
    }

    [Theory]
    [InlineData(ToastKind.OffNetwork, 20)]
    [InlineData(ToastKind.OffNetwork, 100)]
    [InlineData(ToastKind.WrongAltimeter, 100)]
    public void A_red_card_the_app_never_got_reaches_Windows_once_when_wayPoint_leaves_the_front(ToastKind kind, int seconds)
    {
        var rig = new Rig();
        rig.Settle();
        rig.Look(With(Alert("a", kind)));
        rig.Ours = true;
        rig.Pass(seconds, asks: false);
        Assert.Empty(rig.Told);
        rig.Ours = false;
        rig.Pass(30, asks: false);
        Assert.Single(rig.Told);
        Assert.Empty(rig.Log);

        // No longer true meanwhile: nothing is told.
        rig = new();
        rig.Settle();
        rig.Look(With(Alert("a", kind)));
        rig.Ours = true;
        rig.Pass(seconds, asks: false);
        rig.Look(With());
        rig.Ours = false;
        rig.Pass(30, asks: false);
        Assert.Empty(rig.Told);
    }

    [Fact]
    public void A_card_that_went_to_Windows_does_not_come_to_the_sim_when_the_app_is_back()
    {
        var rig = new Rig();
        rig.Settle();
        rig.Look(With(Alert("a", ToastKind.AtcMessage)));
        rig.Pass(6, asks: false);
        Assert.Single(rig.Told);
        // 17 of its 30 seconds.
        rig.Settle();
        Assert.True(rig.Cards.Possible(With()));
        Assert.Empty(rig.Cards.Asked());
        Assert.Single(rig.Told);
    }

    [Fact]
    public async Task The_running_service_looks_by_itself()
    {
        var rig = new Rig();
        rig.Settle();
        rig.Look(With(Alert("a", ToastKind.AtcAhead)));
        rig.Service.Start();
        rig.Clock.Advance(TimeSpan.FromSeconds(6));
        for (var n = 0; n < 100 && rig.Told.Count == 0; n++) await Task.Delay(100);
        await rig.Service.DisposeAsync();
        Assert.Single(rig.Told);
    }
}
