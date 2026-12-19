using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The three Windows notifications of content-guide §29, through a fake sender: nothing reaches Windows.</summary>
public class ToastTests
{
    private sealed class FakeToasts : IToastSender
    {
        public List<Toast> Shown { get; } = [];
        public List<string> Hidden { get; } = [];
        public void Show(Toast toast) => Shown.Add(toast);
        public void Hide(string tag) => Hidden.Add(tag);
    }

    private static readonly NotificationSettings AllOn = new();

    /// <summary>The flight of vatsim-connect, with the connect ask as given.</summary>
    private static Snapshot Connect(Action<JsonNode>? ask = null, Action<JsonNode>? flight = null)
    {
        var node = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots", "vatsim-connect.json")))!;
        var connect = node["flight"]!["asks"]!.AsArray().Single(a => (string?)a!["id"] == "connect")!;
        ask?.Invoke(connect);
        flight?.Invoke(node["flight"]!);
        return JsonSerializer.Deserialize<Snapshot>(node.ToJsonString(), Snapshot.Json)!;
    }

    private static Snapshot Counting(int round, int left) => Connect(a => a["countdown"] = new JsonObject { ["round"] = round, ["secondsLeft"] = left });
    private static Snapshot Quiet() => Connect(a => a["state"] = "seen");

    private static Snapshot Done(double? rate = 182.4) => Connect(a => a["state"] = "seen", f =>
    {
        f["asks"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "completePegasus", ["state"] = "seen", ["kind"] = "seen", ["title"] = "Complete the flight in Pegasus", ["line"] = "",
            ["raisedAt"] = "2026-12-14T22:00:00Z",
        });
        f["figures"]!["takeOffAt"] = "2026-12-14T19:40:00Z";
        f["figures"]!["landedAt"] = "2026-12-14T22:11:00Z";
        if (rate is { } r) f["figures"]!["touchdown"] = new JsonObject { ["at"] = "2026-12-14T22:11:00Z", ["rateFpm"] = r };
    });

    private static (ToastRules Rules, FakeToasts Sent) Started(Snapshot first)
    {
        var rules = new ToastRules();
        Assert.Empty(rules.Look(first, AllOn, inFront: false));
        return (rules, new FakeToasts());
    }

    private static void Apply(IEnumerable<ToastChange> changes, FakeToasts sent)
    {
        foreach (var change in changes)
            if (change is ToastChange.Show s) sent.Show(s.Toast); else sent.Hide(((ToastChange.Hide)change).Tag);
    }

    [Fact]
    public void What_is_there_at_the_first_look_is_never_told()
    {
        var rules = new ToastRules();
        Assert.Empty(rules.Look(Connect(), AllOn, inFront: false));
        Assert.Empty(rules.Look(Connect(), AllOn, inFront: false));
    }

    [Fact]
    public void An_ask_only_the_pilot_can_answer_is_told_with_its_title_and_Open_wayPoint()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Connect(), AllOn, inFront: false), sent);
        var toast = Assert.Single(sent.Shown);
        Assert.Equal(ToastKind.NeedsYou, toast.Kind);
        Assert.Equal("wayPoint needs you", toast.Title);
        Assert.StartsWith("Connect to VATSIM in vPilot.", toast.Body);
        Assert.True(toast.Body.Length <= ToastRules.BodyLength);
        Assert.Equal([new ToastButton("Open wayPoint", "open")], toast.Buttons);
        // Answered: it is taken away.
        Apply(rules.Look(Quiet(), AllOn, inFront: false), sent);
        Assert.Equal([toast.Tag], sent.Hidden);
    }

    [Fact]
    public void Nothing_is_shown_while_the_window_is_in_front_and_it_is_not_told_later()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Connect(), AllOn, inFront: true), sent);
        Apply(rules.Look(Connect(), AllOn, inFront: false), sent);
        Assert.Empty(sent.Shown);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void Each_kind_has_its_own_switch(bool needs, bool countdown, bool done)
    {
        var on = new NotificationSettings(needs, countdown, done);
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Connect(), on, false), sent);
        Apply(rules.Look(Counting(1, 10), on, false), sent);
        Apply(rules.Look(Done(), on, false), sent);
        Assert.Equal(new[] { needs, countdown, done }.Count(b => b), sent.Shown.Count);
        Assert.Equal(needs, sent.Shown.Any(t => t.Kind == ToastKind.NeedsYou));
        Assert.Equal(countdown, sent.Shown.Any(t => t.Kind == ToastKind.Countdown));
        Assert.Equal(done, sent.Shown.Any(t => t.Kind == ToastKind.FlightDone));
    }

    [Fact]
    public void A_countdown_says_what_wayPoint_does_has_Stop_and_goes_when_it_ends()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Counting(2, 10), AllOn, false), sent);
        // Told once a round, not each second.
        Apply(rules.Look(Counting(2, 9), AllOn, false), sent);
        var toast = Assert.Single(sent.Shown);
        Assert.Equal(ToastKind.Countdown, toast.Kind);
        Assert.Equal("Connecting vPilot in 10 s", toast.Title);
        Assert.Equal("XMP123 goes on VATSIM unless you stop it.", toast.Body);
        Assert.Equal(["Stop", "Open wayPoint"], toast.Buttons.Select(b => b.Label));
        Assert.Equal(new ToastPress.Stop("example", 2), ToastPress.Parse(toast.Buttons[0].Action));
        Apply(rules.Look(Quiet(), AllOn, false), sent);
        Assert.Equal([toast.Tag], sent.Hidden);
    }

    [Fact]
    public void Flight_done_has_the_landing_rate_and_the_flight_time_and_opens_the_debrief()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Done(), AllOn, false), sent);
        var toast = Assert.Single(sent.Shown);
        Assert.Equal("Flight done · XMP123", toast.Title);
        Assert.Equal("Report sent through Pegasus. Landing 182 ft/min, flight time 2 h 31 min.", toast.Body);
        Assert.Equal(new ToastPress.Debrief("example"), ToastPress.Parse(Assert.Single(toast.Buttons).Action));
    }

    [Fact]
    public void A_landing_rate_not_read_says_cant_tell()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Done(rate: null), AllOn, false), sent);
        Assert.Contains("Landing can't tell", Assert.Single(sent.Shown).Body);
    }

    [Fact]
    public void Titles_and_bodies_keep_to_the_guides_lengths()
    {
        Assert.True(ToastRules.Clip(new string('a', 30) + " " + new string('b', 30), 40).Length <= 40);
        Assert.EndsWith("…", ToastRules.Clip("one two three four five six seven eight nine ten eleven", 20));
        Assert.Equal("short", ToastRules.Clip("short", 40));
    }

    [Theory]
    [InlineData("open", "Open")]
    [InlineData("debrief:f-1", "Debrief")]
    [InlineData("stop:3:f:1", "Stop")]
    [InlineData("stop:x:f", null)]
    [InlineData("run:calc", null)]
    [InlineData("", null)]
    public void Only_presses_wayPoint_wrote_are_read(string arguments, string? kind)
    {
        Assert.Equal(kind, ToastPress.Parse(arguments)?.GetType().Name);
        if (arguments.StartsWith("stop:3")) Assert.Equal(new ToastPress.Stop("f:1", 3), ToastPress.Parse(arguments));
    }

    [Fact]
    public void The_notification_xml_escapes_and_carries_every_button()
    {
        var toast = new Toast("t", ToastKind.Countdown, "Connecting vPilot in 10 s", "A & B <go>", [new("Stop", "stop:1:f"), new("Open wayPoint", "open")]);
        var xml = System.Xml.Linq.XDocument.Parse(WindowsToasts.Xml(toast));
        Assert.Equal("open", xml.Root!.Attribute("launch")!.Value);
        Assert.Equal(["Connecting vPilot in 10 s", "A & B <go>"], xml.Descendants("text").Select(t => t.Value));
        Assert.Equal(["stop:1:f", "open"], xml.Descendants("action").Select(a => a.Attribute("arguments")!.Value));
        Assert.All(xml.Descendants("action"), a => Assert.Equal("foreground", a.Attribute("activationType")!.Value));
    }

    [Fact]
    public async Task The_service_sends_through_its_sender_and_Stop_reaches_the_session()
    {
        var hub = new SnapshotHub();
        var stops = new List<(string, int)>();
        var opened = new List<WindowOpen>();
        var sent = new FakeToasts();
        var service = new ToastService(hub, () => AllOn, () => false, _ => { }, (id, round) => { stops.Add((id, round)); return Task.CompletedTask; }, opened.Add)
            { Sender = sent };
        service.Look(Quiet());
        service.Look(Counting(4, 10));
        var toast = Assert.Single(sent.Shown);
        service.Pressed(toast.Buttons[0].Action);
        service.Pressed(toast.Buttons[1].Action);
        service.Pressed("debrief:example");
        service.Pressed("something else");
        Assert.Equal([("example", 4)], stops);
        Assert.Equal([new WindowOpen("flight"), new WindowOpen("debrief", "example")], opened);
        await service.DisposeAsync();
    }
}
