using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Tracking;
using static WayPoint.Tests.StageSnapshotTests;

namespace WayPoint.Tests;

/// <summary>Where each action stands, as an open ask tells it: the core's own state, never ahead of it and nothing else.</summary>
public sealed class AskActivityTests
{
    private const string Marker = "MARKER <b>name 900123</b>";

    private static string Camel(Enum at) => JsonNamingPolicy.CamelCase.ConvertName(at.ToString());
    private static AskView Ask(Drive drive, string id) => drive.Snapshot.Flight!.Asks.Single(a => a.Id == id);
    private static JsonObject Sent(AskActivity activity) => JsonSerializer.SerializeToNode(activity, Snapshot.Json)!.AsObject();

    /// <summary>Every state of the three that go by a page, told to a session with a text of the page beside it.</summary>
    private static IEnumerable<(Enum At, bool Works, AskView Ask, Drive Drive)> EveryStep()
    {
        using var booking = State("vamsys-window-working");
        foreach (var at in Enum.GetValues<BookingAt>())
        {
            BookingStep step = new(at, Marker, Marker, Marker);
            booking.Session.Booking(booking.Session.FlightId!, step, booking.Snapshot.Now);
            yield return (at, step.Works, Ask(booking, "makePlan"), booking);
        }
        using var making = State("plan-window-working");
        foreach (var at in Enum.GetValues<MakingAt>())
        {
            MakingStep step = new(at, Marker, Marker, Marker);
            making.Session.Making(making.Session.FlightId!, step);
            yield return (at, step.Works, Ask(making, "makePlan"), making);
        }
        using var filing = State("vatsim-file-working");
        foreach (var at in Enum.GetValues<FilingAt>())
        {
            FilingStep step = new(at, Marker, Marker, Marker);
            filing.Session.FilingStepped(filing.Session.FlightId!, step);
            yield return (at, step.Works, Ask(filing, "submitFiling"), filing);
        }
    }

    [Fact]
    public void Risk_1_every_state_is_sent_with_three_fields_and_nothing_a_page_showed()
    {
        var told = 0;
        foreach (var (at, _, ask, drive) in EveryStep())
        {
            var sent = Sent(ask.Activity!);
            Assert.Empty(sent.Select(p => p.Key).Except(["at", "since", "slowAfter"]));
            Assert.DoesNotContain("MARKER", sent.ToJsonString());
            Assert.DoesNotContain(drive.Log, line => line.Contains("MARKER"));
            Assert.Equal(Camel(at), sent["at"]!.GetValue<string>());
            told++;
        }
        Assert.Equal(Enum.GetValues<BookingAt>().Length + Enum.GetValues<MakingAt>().Length + Enum.GetValues<FilingAt>().Length, told);
    }

    [Fact]
    public void Risk_2_the_state_sent_is_the_one_the_words_are_made_of()
    {
        HashSet<string> lines = [];
        foreach (var (at, works, ask, _) in EveryStep())
        {
            Assert.Equal(Camel(at), ask.Activity!.At);
            // The window's word of today, for the same look: at work here only where it says so there.
            Assert.True(works == ask.Window is "working" || at is BookingAt.Booked, $"{at}: {ask.Window}");
            Assert.Equal(at is BookingAt.Booked or BookingAt.NoPlanYet, ask.Window == "booked");
            if (works) Assert.True(lines.Add(ask.Line), $"{at} has words of its own");
        }
    }

    [Fact]
    public void Risk_2_a_booking_that_was_pressed_and_not_seen_is_not_said_to_be_booked_also_after_a_restart()
    {
        using var drive = State("vamsys-window-pressed");
        Assert.Equal("pressed", Ask(drive, "makePlan").Activity!.At);
        drive.Session.Booking(drive.Session.FlightId!, new(BookingAt.CantTell), drive.Snapshot.Now);
        Assert.Equal("cantTell", Ask(drive, "makePlan").Activity!.At);
        drive.BookedInWindow();
        Assert.Equal("booked", Ask(drive, "makePlan").Activity!.At);
        drive.Restart();
        Assert.Equal("noPlanYet", Ask(drive, "makePlan").Activity!.At);
    }

    [Fact]
    public void A_state_keeps_the_time_it_began_until_it_changes()
    {
        using var drive = State("vamsys-window-working");
        var began = drive.Snapshot.Now;
        Assert.Equal(began, Ask(drive, "makePlan").Activity!.Since);
        drive.Wait(20);
        Assert.Equal(began, Ask(drive, "makePlan").Activity!.Since);
        drive.Window(BookingAt.Aircraft).Wait(5);
        Assert.Equal(began, Ask(drive, "makePlan").Activity!.Since);
        drive.Window(BookingAt.Setting);
        Assert.Equal(began.AddSeconds(25), Ask(drive, "makePlan").Activity!.Since);
        drive.Wait(3).Window(BookingAt.Aircraft);
        Assert.Equal(began.AddSeconds(28), Ask(drive, "makePlan").Activity!.Since);
    }

    [Fact]
    public void The_limit_is_the_core_s_own_for_each_state_and_only_where_wayPoint_waits_for_something()
    {
        var (booking, making, filing) = (new BookingLimits(), new PlanStepLimits(), new FilingLimits());
        var limits = new Dictionary<Enum, TimeSpan>
        {
            [BookingAt.Opening] = booking.Load, [BookingAt.Finding] = booking.Load, [BookingAt.FormOpening] = booking.Load,
            [BookingAt.Aircraft] = booking.Trouble, [BookingAt.Setting] = booking.Trouble, [BookingAt.Checking] = booking.Trouble,
            [BookingAt.Pressed] = booking.Booked, [MakingAt.Working] = making.Load, [MakingAt.Pressed] = making.Briefing,
            [FilingAt.Checking] = TimeSpan.FromSeconds(60), [FilingAt.Working] = filing.Load, [FilingAt.Pressed] = filing.Confirm,
        };
        foreach (var (at, _, ask, _) in EveryStep())
            Assert.Equal(limits.TryGetValue(at, out var limit) ? (int?)limit.TotalSeconds : null, ask.Activity!.SlowAfter);
    }

    // ---- The network's client

    private static readonly ClientState Off = new ClientState.Disconnected(), On = new ClientState.Connected("XAMPLE1", "XTWN");
    private static ClientFacts Ready => new(true, Off, true, "XAMPLE1", "XTWN", false, true, true, true, true, false, false, true, false);
    private static ClientFacts Parked => Ready with { Link = On, BeforeOffBlocks = false, OnStand = true, ParkedEnginesOff = true };

    private static (ClientHandling Handling, Func<ClientFacts, int, ClientAt?> Look) Client(bool connect)
    {
        ClientHandling handling = new("f", false, false, Support.Client);
        var at = TimeSpan.Zero;
        return (handling, (facts, looks) =>
        {
            for (var i = 0; i < looks; i++) handling.Step(facts, at += TimeSpan.FromSeconds(1));
            return handling.At(connect);
        });
    }

    [Fact]
    public void Risk_2_a_connect_is_counted_sent_and_connected_only_when_the_client_says_so()
    {
        var (handling, look) = Client(true);
        Assert.Null(handling.At(true));
        Assert.Equal(ClientAt.Counting, look(Ready, 10));
        Assert.Null(handling.At(false));
        Assert.Equal(ClientAt.Sent, look(Ready, 1));
        handling.Answered(true, ClientAnswer.Taken);
        Assert.Equal(ClientAt.Sent, look(Ready, 5));
        Assert.Equal(ClientAt.Connected, look(Ready with { Link = On }, 1));
        Assert.Equal(ClientAt.NoFeed, look(Ready with { Link = On }, 180));
        Assert.Equal((30, 180, null), ((int)ClientHandling.Longest(ClientAt.Sent)!.Value.TotalSeconds, (int)ClientHandling.Longest(ClientAt.Connected)!.Value.TotalSeconds,
            ClientHandling.Longest(ClientAt.Counting)));
    }

    [Fact]
    public void Risk_2_a_disconnect_is_counted_sent_and_over_only_when_the_client_says_so()
    {
        var (handling, look) = Client(false);
        Assert.Equal(ClientAt.Counting, look(Parked, 10));
        Assert.Null(handling.At(true));
        Assert.Equal(ClientAt.Sent, look(Parked, 1));
        Assert.Equal(ClientAt.Disconnected, look(Parked with { Link = Off }, 1));
    }

    [Theory]
    [InlineData(ClientAnswer.AlreadyConnected, ClientAt.AlreadyConnected)]
    [InlineData(ClientAnswer.SimNotReady, ClientAt.SimNotReady)]
    [InlineData(ClientAnswer.NoAnswer, ClientAt.NoAnswer)]
    [InlineData(ClientAnswer.Failed, ClientAt.Failed)]
    public void Each_end_of_a_connect_is_named(ClientAnswer answer, ClientAt at)
    {
        var (handling, look) = Client(true);
        look(Ready, 11);
        handling.Answered(true, answer);
        Assert.Equal(at, handling.At(true));
    }

    [Fact]
    public void A_stop_a_silence_and_a_command_not_saved_are_named()
    {
        var (stopped, look) = Client(true);
        look(Ready, 3);
        Assert.True(stopped.Stop(1));
        Assert.Equal(ClientAt.Stopped, stopped.At(true));
        var (silent, wait) = Client(true);
        Assert.Equal(ClientAt.NoEvent, wait(Ready, 41));
        silent.NotRecorded(true);
        Assert.Equal(ClientAt.NotRecorded, silent.At(true));
    }

    [Fact]
    public void Every_end_the_client_s_steps_know_has_a_name_to_be_sent()
    {
        var ends = typeof(ClientHandling).GetNestedType("End", BindingFlags.NonPublic)!.GetEnumNames();
        Assert.Equal(ends.Where(e => e != "None").Concat(["Counting", "Disconnected"]).Order(), Enum.GetNames<ClientAt>().Order());
    }

    // ---- The tracker

    [Fact]
    public void Risk_2_the_report_is_not_done_before_its_second_press_is_through()
    {
        using var drive = State("pegasus-complete-countdown");
        AskActivity Now() => Ask(drive, "completePegasus").Activity!;
        Assert.Equal(("counting", null), (Now().At, Now().SlowAfter));
        drive.Handle(Looks.Completed, 11);
        Assert.Equal(("pressed", 10), (Now().At, Now().SlowAfter));
        drive.Handle(Looks.Summary);
        Assert.Equal(("counting", null), (Now().At, Now().SlowAfter));
        Assert.Equal("submit", drive.Snapshot.Tracker!.Step);
        drive.Handle(Looks.Summary, 11);
        Assert.Equal(("pressed", 30), (Now().At, Now().SlowAfter));
        drive.Handle(Looks.Summary, 40);
        Assert.Equal(("stopped", null), (Now().At, Now().SlowAfter));
        // Without its own press the second is the pilot's: still not done.
        using var send = State("pegasus-send");
        Assert.Equal("waiting", Ask(send, "completePegasus").Activity!.At);
    }

    [Fact]
    public void A_press_on_the_way_stands_for_the_first_open_ask_alone()
    {
        TrackerLogFacts log = new(true, false, 0, 0, 0);
        TrackerFacts facts = new(false, true, true, true, false, true, false, true, false, true, true, true, true, log, true, null, null) { RefreshAsk = true, StartAsk = true };
        var steps = Enum.GetValues<TrackerStep>().ToHashSet();
        TrackerHandling handling = new("f", "the tracker", steps, _ => false);
        Assert.Null(handling.Words.StandsAt(AskId.TrackerRefresh));
        var at = TimeSpan.Zero;
        (TrackerHandling.State, TrackerHandling.State) Look(PegasusLookOf look, int looks, bool seen = true)
        {
            for (var i = 0; i < looks; i++)
                if (handling.Step(facts with { Look = look(), ScreenSeen = seen }, at += TimeSpan.FromSeconds(1)) is { } press)
                    handling.Answered(press.Step, new(PressResult.Pressed), at);
            return (handling.Words.StandsAt(AskId.TrackerRefresh)!.At, handling.Words.StandsAt(AskId.TrackerStart)!.At);
        }

        Assert.Equal((TrackerHandling.State.Held, TrackerHandling.State.Waiting), Look(() => Looks.Notice.Told(), 1, seen: false));
        Assert.Equal((TrackerHandling.State.Counting, TrackerHandling.State.Waiting), Look(() => Looks.Notice.Told(), 1));
        Assert.Equal((TrackerHandling.State.Pressed, TrackerHandling.State.Waiting), Look(() => Looks.Notice.Told(), 10));
        Assert.Equal(TrackerRules.WindowWait, handling.Words.StandsAt(AskId.TrackerRefresh)!.Longest);
        Assert.Equal((TrackerHandling.State.Counting, TrackerHandling.State.Waiting), Look(() => Looks.Empty.Told(), 1));
        Assert.Equal((TrackerHandling.State.Pressed, TrackerHandling.State.Waiting), Look(() => Looks.Empty.Told(), 10));
        // The booking shows: the refresh is through, and Next is the start's.
        Assert.Equal((TrackerHandling.State.Done, TrackerHandling.State.Counting), Look(() => Looks.Pilot().Told(), 1));
    }

    private delegate TrackerLook PegasusLookOf();

    // ---- What it must not do

    [Fact]
    public void Risk_3_asking_where_it_stands_presses_nothing_and_changes_no_press()
    {
        List<string> Run(bool asked)
        {
            List<string> said = [];
            ClientHandling client = new("f", false, false, Support.Client);
            TrackerHandling tracker = new("f", "the tracker", Enum.GetValues<TrackerStep>().ToHashSet(), _ => false);
            TrackerFacts facts = new(true, true, true, true, false, false, true, false, true, true, true, true, true, new(true, true, 1, 0, 0), true, null, null) { CompleteAsk = true, EndedAsPlanned = true };
            for (var i = 1; i <= 60; i++)
            {
                var at = TimeSpan.FromSeconds(i);
                if (client.Step(Ready, at) is { } command) said.Add($"{i} {command}");
                if (tracker.Step(facts with { Look = (i < 20 ? Looks.Completed : Looks.Summary).Told(), LogAtLook = facts.Log }, at) is { } press)
                {
                    said.Add($"{i} {press.Step}");
                    tracker.Answered(press.Step, new(PressResult.Pressed), at);
                }
                if (!asked) continue;
                for (var n = 0; n < 5; n++) _ = (client.At(true), client.At(false), tracker.Words);
            }
            return said;
        }
        var run = Run(true);
        Assert.Equal(3, run.Count);
        Assert.Equal(Run(false), run);
    }

    [Fact]
    public void Risk_3_looking_at_the_snapshot_again_writes_nothing_down()
    {
        using var drive = State("vamsys-window-pressed");
        var (events, generation) = (drive.Log.Count, drive.Session.Generation);
        var first = JsonSerializer.Serialize(drive.Snapshot, Snapshot.Json);
        for (var i = 0; i < 20; i++) Assert.Equal(first, JsonSerializer.Serialize(drive.Snapshot, Snapshot.Json));
        Assert.Equal((events, generation), (drive.Log.Count, drive.Session.Generation));
    }

    [Theory]
    [InlineData("cruise")]
    [InlineData("plan-cruise")]
    [InlineData("vatsim-cruise")]
    public void Risk_4_a_flight_in_cruise_sends_none_of_it(string name)
    {
        using var drive = State(name);
        var sent = JsonSerializer.SerializeToNode(drive.Snapshot, Snapshot.Json)!;
        Assert.DoesNotContain("activity", Keys(sent));
        Assert.True(JsonNode.DeepEquals(sent["flight"]!["asks"], Pinned(name)["flight"]!["asks"]));
    }

    [Fact]
    public void Risk_4_an_ask_that_is_closed_or_not_wayPoint_s_has_none()
    {
        using var drive = State("vamsys-window-working");
        Assert.NotNull(Ask(drive, "makePlan").Activity);
        drive.Read("vamsys.json");
        Assert.NotNull(Ask(drive, "makePlan").ClosedAt);
        Assert.All(drive.Snapshot.Flight!.Asks, a => Assert.Null(a.Activity));
        // With every switch off the asks are the pilot's.
        using var own = State("vatsim-connect");
        Assert.All(own.Snapshot.Flight!.Asks, a => Assert.Null(a.Activity));
    }

    [Fact]
    public void Risk_5_every_pinned_activity_holds_only_a_state_a_time_and_a_number()
    {
        var names = Enum.GetNames<BookingAt>().Concat(Enum.GetNames<MakingAt>()).Concat(Enum.GetNames<FilingAt>()).Concat(Enum.GetNames<ClientAt>())
            .Concat(Enum.GetNames<TrackerHandling.State>()).Select(JsonNamingPolicy.CamelCase.ConvertName).ToHashSet();
        HashSet<string> seen = [];
        foreach (var file in Directory.GetFiles(Path.Combine(Root(), "tests", "fixtures"), "*.json", SearchOption.AllDirectories))
        {
            // The pinned flights hold what changed since the look before: a field that did not is not there, and one that went is "gone".
            var changes = Path.GetFileName(Path.GetDirectoryName(file)) == "pin";
            foreach (var activity in Named(Read(file), "activity"))
            {
                var sent = activity.AsObject();
                Assert.Empty(sent.Select(p => p.Key).Except(["at", "since", "slowAfter"]));
                bool Left(string key) => changes && (sent[key] is null || sent[key]!.ToJsonString() == "\"gone\"");
                Assert.True(Left("at") || names.Contains(sent["at"]!.GetValue<string>()), file);
                Assert.True(Left("since") || sent["since"]!.AsValue().TryGetValue<DateTimeOffset>(out _), file);
                Assert.True(Left("slowAfter") || sent["slowAfter"] is null || sent["slowAfter"]!.GetValue<int>() > 0, file);
                if (!changes) seen.Add(sent["at"]!.GetValue<string>());
            }
        }
        // Each state wayPoint works in is in a file the page is tested with.
        Assert.Empty(new[]
        {
            "opening", "finding", "formOpening", "aircraft", "setting", "checking", "pressed", "booked", "working", "reading", "counting", "sent",
        }.Except(seen));
    }

    private static JsonNode? Read(string file)
    {
        try { return JsonNode.Parse(File.ReadAllText(file)); }
        // Some files are broken on purpose.
        catch (JsonException) { return null; }
    }

    private static JsonNode Pinned(string name) => Read(Path.Combine(Root(), "tests", "fixtures", "snapshots", name + ".json"))!;

    private static IEnumerable<JsonNode> Named(JsonNode? node, string key) => node switch
    {
        JsonObject o => o.SelectMany(p => p.Key == key && p.Value is JsonObject its ? [its] : Named(p.Value, key)),
        JsonArray a => a.SelectMany(v => Named(v, key)),
        _ => [],
    };

    private static IEnumerable<string> Keys(JsonNode? node) => node switch
    {
        JsonObject o => o.SelectMany(p => Keys(p.Value).Prepend(p.Key)),
        JsonArray a => a.SelectMany(Keys),
        _ => [],
    };
}
