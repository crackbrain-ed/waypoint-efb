using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Tests.Net;

namespace WayPoint.Tests;

/// <summary>The three Windows notifications, through a fake sender: nothing reaches Windows.</summary>
public class ToastTests
{
    private sealed class FakeToasts : IToastSender
    {
        public List<Toast> Shown { get; } = [];
        public List<string> Hidden { get; } = [];
        public bool Works = true;
        public bool Show(Toast toast)
        {
            if (Works) Shown.Add(toast);
            return Works;
        }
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

    private static Snapshot Counting(int round, int left)
    {
        var shown = Connect(a => a["countdown"] = new JsonObject { ["round"] = round, ["secondsLeft"] = left });
        // What the client is called is not sent to the page, so the fixture has no name.
        return shown with { Flight = shown.Flight! with { Asks = [.. shown.Flight.Asks.Select(a => a.Countdown is { } c ? a with { Countdown = c with { Names = Support.Client } } : a)] } };
    }

    private static Snapshot Quiet() => Connect(a => a["state"] = "seen");

    // What the tracker is called and what became of the report are not sent to the page either.
    private static Snapshot Done(double? rate = 182.4) => Reported(new(ReportIs.Sent, SaidBy.TrackerLog, Support.At(0)), rate);
    private static Snapshot Reported(FlightReport? report, double? rate = 182.4) => Arrived(rate) is var shown ? shown with { Flight = shown.Flight! with { TrackedIn = "Pegasus", ReportValue = report } } : null!;

    private static Snapshot Arrived(double? rate) => Connect(a => a["state"] = "seen", f =>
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
    public void The_body_is_the_asks_line_and_never_its_title_again()
    {
        AskView ask = new("refreshPegasus", "current", "done", "Refresh Pegasus", "wayPoint needs you: press Continue in Pegasus.", Support.At(0), null, null);
        Assert.Equal("Press Continue in Pegasus.", ToastRules.NeedsBody(ask));
        Assert.Equal("Your booking is ready.", ToastRules.NeedsBody(ask with { Line = "Your booking is ready." }));
        var start = ask with { Title = "Start the flight in Pegasus" };
        Assert.Equal("Start the flight in Pegasus now, or press Done if it is tracking.", ToastRules.NeedsBody(start with { Line = "wayPoint needs you: start the flight in Pegasus now, or press Done if it is tracking." }));
        // Of a start that may be made the whole of it is told: to look first, and why.
        foreach (var line in new[] { "The flight may already be started. Look in vAMSYS Pegasus first.", "Look in vAMSYS Pegasus first. It may already be tracking." })
            Assert.Equal(line, ToastRules.NeedsBody(start with { Line = line }));
        foreach (var line in new[] { "wayPoint doesn't know if the plan was filed. Look on myVATSIM first.", "wayPoint did not file: the flight or its plan changed. Look on myVATSIM first." })
            Assert.Equal(line, ToastRules.NeedsBody(ask with { Line = line + " File your plan on the form only if none is there." }));
        Assert.Equal("Press Next there.", ToastRules.NeedsBody(start with { Line = "Start the flight in Pegasus. Press Next there." }));
        foreach (var line in new[] { "", "wayPoint needs you: start the flight in Pegasus." })
            Assert.Equal("wayPoint goes on after that.", ToastRules.NeedsBody(start with { Line = line }));
        Assert.Equal("Start the flight in Pegasus2.", ToastRules.NeedsBody(start with { Line = "Start the flight in Pegasus2." }));
    }

    /// <summary>What does not fit is left out by whole sentences: "it is not booked" never ends as "it is".</summary>
    [Fact]
    public void A_long_line_keeps_its_whole_sentences()
    {
        var ninety = new string('a', 40) + ". " + new string('b', 47) + ".";
        Assert.Equal(ninety, ToastRules.Fit(ninety + " And more.", 90));
        Assert.Equal(ninety[..41], ToastRules.Fit(ninety, 89));
        Assert.Equal("one two three four…", ToastRules.Fit("one two three four five six.", 20));
        Assert.Equal("Seven eight. Nine.", ToastRules.Fit("one two three four five six. Seven eight. Nine.", 20));
    }

    /// <summary>What wayPoint does not do is told whole or not at all, on the notification and on the card in the sim.</summary>
    [Fact]
    public void A_promise_is_never_cut_inside_its_sentence()
    {
        string[] promises = ["sends no report", "did not press", "presses nothing", "books nothing"];
        var kept = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots"), "*.json")
            .SelectMany(f => JsonNode.Parse(File.ReadAllText(f))!["flight"]?["asks"]?.AsArray().Select(a => (string)a!["line"]!) ?? []);
        string[] told =
        [
            "This flight did not end at its planned airport, so wayPoint sends no report. Finish it in Pegasus yourself.",
            "Not known if you landed at your planned airport, so wayPoint sends no report. Finish it in Pegasus yourself.",
            "vAMSYS is open at another airline, so wayPoint did not press. Change to this flight's airline there, then press Try again.",
            "vAMSYS is at another airline, so wayPoint can't look and books nothing. Switch to this flight's airline there.",
        ];
        AskView ask = new("completePegasus", "current", "done", "Complete the flight in Pegasus", "", Support.At(0), null, null);
        foreach (var line in kept.Concat(told).Distinct())
        {
            var body = ToastRules.NeedsBody(ask with { Line = line });
            var card = Cards.Of(new("needs", ToastKind.NeedsYou, ask.Title, body, [])).Text;
            foreach (var text in new[] { body, card })
                if (text.EndsWith('…')) Assert.DoesNotContain(promises, p => line.Contains(p, StringComparison.Ordinal));
        }
        Assert.Equal("Not known if you landed at your planned airport, so wayPoint sends no report.", ToastRules.NeedsBody(ask with { Line = told[1] }));
        foreach (var line in new[] { "Your report may already be sent. Look in vAMSYS Pegasus before you press anything.", "wayPoint pressed Complete Flight in vAMSYS Pegasus. Look there before you press anything." })
            Assert.Equal(line, ToastRules.NeedsBody(ask with { Line = line }));
        Assert.Equal(told[0][..76], Cards.Of(new("needs", ToastKind.NeedsYou, ask.Title, ToastRules.NeedsBody(ask with { Line = told[0] }), [])).Text);
    }

    /// <summary>Every ask of the kept answers, as it stands and with the longest product names there are, each as one word.</summary>
    [Fact]
    public void Every_kept_ask_fits_its_notification_and_says_nothing_twice()
    {
        static string[] Words(string text) => [.. text.ToLowerInvariant().Split([' ', '.', ',', ':', '?'], StringSplitOptions.RemoveEmptyEntries)];
        static IEnumerable<string> Threes(string text) => Words(text) is var w ? Enumerable.Range(0, Math.Max(0, w.Length - 2)).Select(i => string.Join(' ', w[i..(i + 3)])) : [];
        var kept = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots"), "*.json")
            .SelectMany(f => JsonNode.Parse(File.ReadAllText(f))!["flight"]?["asks"]?.AsArray().Select(a => a!) ?? [])
            .Where(a => (string?)a["state"] == "current").ToList();
        Assert.Equal(["connect"], kept.Where(a => a["countdown"] is not null).Select(a => (string?)a["id"]).Distinct());
        foreach (var node in kept.Where(a => (string?)a["window"] != "working"))
            foreach (var longest in new[] { false, true })
            {
                string Text(string field) => longest ? ((string)node[field]!).Replace("Pegasus", "vAMSYS-Pegasus").Replace("Active Sky", "REX-Atmos-Core") : (string)node[field]!;
                var shown = Connect(a => { a["title"] = Text("title"); a["line"] = Text("line"); });
                var toast = Assert.Single(ToastRules.Wanted(shown), t => t.Kind == ToastKind.NeedsYou);
                // A title with a long name in it is cut at a word.
                if (Text("title").Length <= ToastRules.TitleLength) Assert.Equal(Text("title"), toast.Title);
                else Assert.StartsWith(toast.Title[..^1] + " ", Text("title"));
                Assert.InRange(toast.Title.Length, 1, ToastRules.TitleLength);
                Assert.InRange(toast.Body.Length, 1, ToastRules.BodyLength);
                // "Start the flight in Pegasus now, or ..." is one sentence with the title in it, and stays whole.
                if (!toast.Body.StartsWith($"{toast.Title} now, or ", StringComparison.Ordinal)) Assert.Empty(Threes(toast.Title).Intersect(Threes(toast.Body)));
                Assert.InRange(Cards.Of(toast).Text.Length, 1, ToastRules.BodyLength);
            }
    }

    [Fact]
    public void What_is_there_at_the_first_look_is_never_told()
    {
        var rules = new ToastRules();
        Assert.Empty(rules.Look(Connect(), AllOn, inFront: false));
        Assert.Empty(rules.Look(Connect(), AllOn, inFront: false));
    }

    [Fact]
    public void What_wayPoint_does_itself_is_not_told_until_the_pilot_must_act()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Connect(a => a["window"] = "working"), AllOn, inFront: false), sent);
        Assert.Empty(sent.Shown);
        Apply(rules.Look(Connect(), AllOn, inFront: false), sent);
        Assert.Single(sent.Shown);
    }

    [Fact]
    public void What_the_page_alone_says_is_never_a_notification()
    {
        FlightAlert alert = new("a", ToastKind.ArrivalChanged, "Title", "Body", Support.At(0));
        Snapshot With(FlightAlert a, bool quiet) => Quiet() is var s ? s with { Flight = s.Flight! with { Quiet = quiet, Alerts = [a] } } : null!;
        Assert.Empty(Started(Quiet()).Rules.Look(With(alert with { OnPage = true }, true), AllOn, inFront: false));
        Assert.Empty(Started(Quiet()).Rules.Look(With(alert with { OnPage = true }, false), AllOn, inFront: false));
        Assert.Single(Started(Quiet()).Rules.Look(With(alert, false), AllOn, inFront: false));
    }

    [Fact]
    public void In_a_critical_phase_an_ask_waits_and_is_told_once_after_it_and_a_countdown_is_never_unseen()
    {
        static Snapshot Busy(Snapshot s) => s with { Flight = s.Flight! with { Quiet = true } };
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Busy(Connect()), AllOn, inFront: false), sent);
        Assert.Empty(sent.Shown);
        Apply(rules.Look(Connect(), AllOn, inFront: false), sent);
        Apply(rules.Look(Connect(), AllOn, inFront: false), sent);
        Assert.Equal(ToastKind.NeedsYou, Assert.Single(sent.Shown).Kind);
        // Told before, it is not taken away.
        Apply(rules.Look(Busy(Connect()), AllOn, inFront: false), sent);
        Assert.Empty(sent.Hidden);
        // Answered meanwhile, it is never told.
        (rules, sent) = Started(Quiet());
        Apply(rules.Look(Busy(Connect()), AllOn, inFront: false), sent);
        Apply(rules.Look(Quiet(), AllOn, inFront: false), sent);
        Assert.Empty(sent.Shown);
        Apply(rules.Look(Busy(Counting(1, 9)), AllOn, inFront: false), sent);
        Assert.Equal(ToastKind.Countdown, Assert.Single(sent.Shown).Kind);
    }

    [Fact]
    public void A_tracker_lost_in_flight_is_told_once_per_loss_and_waits_for_the_end_of_a_critical_phase()
    {
        static Snapshot Gone(int at, bool quiet = false) => Quiet() is var s ? s with { Flight = s.Flight! with { TrackedIn = "Pegasus", Quiet = quiet, TrackerGone = new(Support.At(at)) } } : null!;
        var (rules, sent) = Started(Quiet());
        void Look(Snapshot s) => Apply(rules.Look(s, AllOn, inFront: false), sent);
        Look(Gone(60, quiet: true));
        Assert.Empty(sent.Shown);
        Look(Gone(60));
        Look(Gone(60));
        var toast = Assert.Single(sent.Shown);
        Assert.Equal((ToastKind.NeedsYou, "Pegasus is not running", $"Since {Support.At(60).UtcDateTime:HH:mm}Z."), (toast.Kind, toast.Title, toast.Body));
        Look(Quiet());
        Assert.Equal([toast.Tag], sent.Hidden);
        Look(Gone(300));
        Assert.Equal(2, sent.Shown.Count);
    }

    [Fact]
    public void An_ask_only_the_pilot_can_answer_is_told_with_its_title_and_Open_wayPoint()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Connect(), AllOn, inFront: false), sent);
        var toast = Assert.Single(sent.Shown);
        Assert.Equal(ToastKind.NeedsYou, toast.Kind);
        Assert.Equal(("Connect to VATSIM in vPilot", "Paste the callsign and the type, then press Connect."), (toast.Title, toast.Body));
        Assert.StartsWith("needs-example-connect-", toast.Tag);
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
    public void A_report_told_before_an_emergency_is_not_told_again_after_it()
    {
        var (rules, begun) = (new ToastRules(), Reported(new(ReportIs.MayBeSent, SaidBy.TrackerLog, Support.At(0))));
        rules.Look(Quiet(), AllOn, false);
        Assert.IsType<ToastChange.Show>(Assert.Single(rules.Look(begun, AllOn, false)));
        Assert.IsType<ToastChange.Hide>(Assert.Single(rules.Look(begun with { Flight = begun.Flight! with { Emergency = new(Support.At(0), EmergencyBy.Pilot, [], null) } }, AllOn, false)));
        Assert.Empty(rules.Look(begun, AllOn, false));
        Assert.Empty(rules.Look(Done(), AllOn, false));
    }

    [Fact]
    public void Flight_done_has_the_landing_rate_and_the_flight_time_and_opens_the_debrief()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Done(), AllOn, false), sent);
        var toast = Assert.Single(sent.Shown);
        Assert.Equal("Flight done · XMP123", toast.Title);
        Assert.Equal("Report sent through Pegasus. Landing 182 ft/min, air time 2 h 31 min.", toast.Body);
        Assert.Equal(new ToastPress.Debrief("example"), ToastPress.Parse(Assert.Single(toast.Buttons).Action));
        // The log's line alone does not say that it went through.
        (rules, sent) = Started(Quiet());
        Apply(rules.Look(Reported(new(ReportIs.MayBeSent, SaidBy.TrackerLog, Support.At(0), true)), AllOn, false), sent);
        Assert.Equal("Pegasus started sending your report. Landing 182 ft/min, air time 2 h 31 min.", Assert.Single(sent.Shown).Body);
        // The window went on showing the flight after that line: what was told is taken away.
        Apply(rules.Look(Reported(new(ReportIs.MayBeSent, SaidBy.TrackerLog, Support.At(0), true, StillThere: true)), AllOn, false), sent);
        Assert.Equal([sent.Shown[0].Tag], sent.Hidden);
        // Nothing more is said of it until the report is proven, and then that, once.
        Apply(rules.Look(Reported(new(ReportIs.MayBeSent, SaidBy.TrackerLog, Support.At(0), true)), AllOn, false), sent);
        Assert.Single(sent.Shown);
        for (var i = 0; i < 2; i++) Apply(rules.Look(Done(), AllOn, false), sent);
        Assert.Equal([sent.Shown[0].Tag, sent.Shown[0].Tag], sent.Shown.Select(t => t.Tag));
        Assert.StartsWith("Report sent through Pegasus.", sent.Shown[1].Body);
        // Proven while it is still told, it is not told anew.
        (rules, sent) = Started(Quiet());
        foreach (var state in new[] { Reported(new(ReportIs.MayBeSent, SaidBy.TrackerLog, Support.At(0), true)), Done(), Quiet(), Done() }) Apply(rules.Look(state, AllOn, false), sent);
        Assert.Single(sent.Shown);
    }

    /// <summary>The ask closed, and the report is not out, or nobody knows.</summary>
    [Theory]
    [InlineData(null, SaidBy.WayPoint)]
    [InlineData(ReportIs.NotSent, SaidBy.WayPoint)]
    [InlineData(ReportIs.MayBeSent, SaidBy.WayPoint)]
    [InlineData(ReportIs.None, SaidBy.Pilot)]
    public void Without_a_report_that_went_out_the_flight_is_not_told_as_done(ReportIs? value, SaidBy by) =>
        Assert.Empty(Started(Quiet()).Rules.Look(Reported(value is { } its ? new(its, by, Support.At(0)) : null), AllOn, false));

    public static TheoryData<string> Kept => [.. Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots"), "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!)];

    /// <summary>Every kept state: the pilot is told of the current ask where it can be answered, of no other, and of none in a critical phase.</summary>
    [Theory]
    [MemberData(nameof(Kept))]
    public void The_pilot_is_needed_only_where_something_can_be_pressed(string name)
    {
        var s = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots", name + ".json")), Snapshot.Json)!;
        var asked = Waits.Questions(s).Where(q => q is { First: true, Begins: false }).Select(q => q.At).Concat(Waits.All(s).Where(w => w is { First: true, Pilot: true }).Select(w => w.At));
        var told = Started(Quiet()).Rules.Look(s, AllOn, false).OfType<ToastChange.Show>().Where(c => c.Toast.Kind == ToastKind.NeedsYou && !c.Toast.Tag.EndsWith("-end", StringComparison.Ordinal)).Select(c => $"ask {c.Toast.Tag.Split('-')[^2]}");
        Assert.Equal(asked.Where(at => at.StartsWith("ask ", StringComparison.Ordinal) && s.Flight is not { Quiet: true }), told);
    }

    /// <summary>wayPoint is at it, or begins in a moment. Once it is the pilot's it is told, and taken away when wayPoint goes on.</summary>
    [Theory]
    [InlineData("sent")]
    [InlineData("connected")]
    [InlineData(null)]
    public void What_wayPoint_is_at_is_told_when_it_becomes_the_pilots(string? at)
    {
        Snapshot At(string? word) => Connect(a => { if (word is not null) a["activity"] = new JsonObject { ["at"] = word }; }) is var s
            ? s with { Setup = s.Setup with { ConnectForMe = true }, Steps = [.. s.Steps!.Select(x => word is "sent" or "connected" && x.Step == StepId.Connect ? x with { State = StepAt.Waiting } : x)] } : null!;
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(At(at), AllOn, false), sent);
        Assert.Empty(sent.Shown);
        foreach (var word in new[] { "noAnswer", "noAnswer", "sent", "noAnswer" }) Apply(rules.Look(At(word), AllOn, false), sent);
        Assert.Equal([Assert.Single(sent.Shown).Tag], sent.Hidden);
    }

    /// <summary>What a restart finds open is old, also where wayPoint would begin it and does not. What it takes on and can't end is new.</summary>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public void An_ask_found_open_after_a_restart_is_told_only_once_wayPoint_was_at_it(bool takenOn, int told)
    {
        var begins = Connect() is var s ? s with { Setup = s.Setup with { ConnectForMe = true } } : null!;
        var (rules, sent) = Started(begins);
        if (takenOn) Apply(rules.Look(Counting(1, 9), AllOn with { Countdown = false }, false), sent);
        Apply(rules.Look(begins with { Now = begins.Now.AddMinutes(2) }, AllOn, false), sent);
        Assert.Equal(told, sent.Shown.Count);
    }

    /// <summary>A report that was the pilot's before the start is old until wayPoint is at it again. One that becomes the pilot's after it is told.</summary>
    [Theory]
    [InlineData("over", "waiting stopped stopped", 0)]
    [InlineData("over", "waiting counting pressed stopped stopped", 1)]
    [InlineData("interrupted", "waiting stopped stopped", 1)]
    [InlineData("under way", "waiting stopped stopped", 1)]
    public void A_report_left_to_the_pilot_before_a_restart_is_not_told_again(string found, string then, int told)
    {
        Snapshot At(string word, FlightStatus status, ReportView? report) => Connect(a => a["state"] = "seen", f => f["asks"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "completePegasus", ["state"] = "current", ["kind"] = "open", ["title"] = "Complete the flight in Pegasus", ["line"] = "Press Complete Flight, then Submit there.",
            ["raisedAt"] = "2026-12-14T22:00:00Z", ["activity"] = new JsonObject { ["at"] = word },
        })) is var s ? s with { Flight = s.Flight! with { Status = status, Report = report, Asks = [.. s.Flight.Asks.Select(a => a.Activity is null ? a : a with { LeftTo = word == "stopped" ? LeftTo.Pilot : LeftTo.WayPoint })] } } : null!;
        var over = At("waiting", FlightStatus.Completed, new(false, false, true));
        var (rules, sent) = Started(found switch
        {
            "over" => over, "interrupted" => over with { Flight = over.Flight! with { Status = FlightStatus.Interrupted, Report = null } }, _ => Quiet(),
        });
        foreach (var word in then.Split(' ')) Apply(rules.Look(At(word, FlightStatus.Completed, new(false, false, found != "under way")), AllOn, false), sent);
        Assert.Equal(told, sent.Shown.Count);
    }

    [Fact]
    public void The_pilots_own_Stop_is_not_told_back()
    {
        var stopped = Connect(a => a["activity"] = new JsonObject { ["at"] = "stopped" });
        Assert.Single(Started(Quiet()).Rules.Look(stopped, AllOn, false));
        Assert.Empty(Started(Quiet()).Rules.Look(stopped with { Flight = stopped.Flight! with { Asks = [.. stopped.Flight.Asks.Select(a => a with { StoppedByPilot = true })] } }, AllOn, false));
    }

    /// <summary>A locked screen shows it, so it has no callsign; and with the ask for the report open it is still the only one.</summary>
    [Theory]
    [InlineData(EndWhy.Diverted, true, "XEXC", "Send the report?", "You landed at XEXC, not at XEXB. Until you answer, nothing is sent.")]
    [InlineData(EndWhy.Returned, true, "XEXA", "Send the report?", "You turned back to XEXA. Until you answer, nothing is sent.")]
    [InlineData(EndWhy.AwayFromAirport, false, null, "End this flight?", "You landed away from any airport. Until you answer, nothing is closed or disconnected.")]
    [InlineData(EndWhy.LandingUnseen, true, "XEXB", "Send the report?", "Until you answer, nothing is sent, closed or disconnected.")]
    [InlineData(EndWhy.LandingUnseen, true, "XEXB", "Send the report?", "Until you answer, nothing is sent or closed.", true)]
    [InlineData(EndWhy.Returned, false, "XEXA", "End this flight?", "You turned back to XEXA. Until you answer, nothing is closed.", true)]
    public void The_question_at_the_end_is_told_once_without_the_callsign_and_goes_with_any_answer(EndWhy why, bool asksReport, string? landed, string title, string body, bool first = false)
    {
        Snapshot With(EndQuestionView? end) => Connect(a => { a["id"] = "completePegasus"; a["title"] = "Complete the flight in Pegasus"; }) is var s
            ? s with { Flight = s.Flight! with { StaysOpen = "Parked at XEXC, not XEXB.", EndQuestion = end } } : null!;
        EndQuestionView asked = new(why, asksReport, false) { Landed = landed, Planned = "XEXB", Tracker = "Pegasus", DisconnectsFirst = first };
        foreach (var after in new[] { asked with { Later = true }, asked with { SendItAt = DateTimeOffset.UnixEpoch } })
        {
            var (rules, sent) = Started(Quiet());
            for (var i = 0; i < 2; i++) Apply(rules.Look(With(asked), AllOn, false), sent);
            var toast = Assert.Single(sent.Shown);
            Assert.Equal((ToastKind.NeedsYou, title, body), (toast.Kind, toast.Title, toast.Body));
            Assert.DoesNotContain(With(null).Flight!.Values!.Callsign!.Value!, $"{toast.Title} {toast.Body} {Cards.Of(toast).Title} {Cards.Of(toast).Text}");
            Apply(rules.Look(With(after), AllOn, false), sent);
            Assert.Equal([toast.Tag], sent.Hidden);
            Assert.Single(sent.Shown);
        }
        // Asked before wayPoint came back after a crash: no second sound.
        Assert.Empty(Started(With(asked)).Rules.Look(With(asked), AllOn, false));
    }

    private static Snapshot Parks(int? at = null, int? done = null, bool goes = false, bool held = true) => Quiet() is var s ? s with
    {
        Flight = held ? s.Flight : null, DisconnectGoes = goes,
        ParkedDisconnect = at is null && done is null ? null : new("example", "vPilot", s.Flight!.Values!.Callsign!.Value!) { At = at is { } a ? Support.At(a) : null, DoneAt = done is { } d ? Support.At(d) : null },
    } : null!;

    /// <summary>It comes with wayPoint in front too: another page may be open there. A locked screen shows it, so it has no callsign. After it the same notification says what was done, without a sound.</summary>
    [Theory]
    [InlineData(true, false), InlineData(false, false), InlineData(true, true), InlineData(false, true)]
    public void The_warning_before_the_disconnect_is_told_once_and_changes_without_a_sound_when_it_is_done(bool held, bool front)
    {
        var (rules, sent) = Started(Parks(held: held));
        void Look(Snapshot s) => Apply(rules.Look(s, AllOn, front), sent);
        for (var i = 0; i < 3; i++) Look(Parks(at: 120 + i, held: held));
        var toast = Assert.Single(sent.Shown);
        Assert.Equal((ToastKind.Countdown, "Still connected", $"wayPoint disconnects vPilot at {Support.At(120).UtcDateTime:HH:mm}Z.", false), (toast.Kind, toast.Title, toast.Body, toast.Silent));
        Assert.Equal([("Stay connected", new ToastPress.Stay("example")), ("Open wayPoint", new ToastPress.Open())], toast.Buttons.Select(b => (b.Label, ToastPress.Parse(b.Action)!)));
        Look(Parks(goes: true, held: held));
        for (var i = 0; i < 2; i++) Look(Parks(done: 121, held: held));
        Assert.Equal(2, sent.Shown.Count);
        var done = sent.Shown[1];
        Assert.Equal((toast.Tag, "Disconnected", $"wayPoint disconnected vPilot at {Support.At(121).UtcDateTime:HH:mm}Z.", true), (done.Tag, done.Title, done.Body, done.Silent));
        Assert.Empty(sent.Hidden);
        Assert.DoesNotContain("reminder", WindowsToasts.Xml(done));
        foreach (var one in sent.Shown) Assert.DoesNotContain(Quiet().Flight!.Values!.Callsign!.Value!, $"{one.Title} {one.Body} {Cards.Of(one).Title} {Cards.Of(one).Text}");
        Assert.Equal($"{toast.Body} Press Stay connected in wayPoint.", Cards.Of(toast).Text);
        Look(Parks(held: held));
        Assert.Equal([toast.Tag], sent.Hidden);
    }

    [Fact]
    public void With_Stay_connected_the_warning_goes_and_a_later_one_is_told_again()
    {
        var (rules, sent) = Started(Quiet());
        void Look(Snapshot s, bool front = false) => Apply(rules.Look(s, AllOn, front), sent);
        Look(Parks(at: 120), front: true);
        Look(Quiet(), front: true);
        Assert.Equal((1, 1), (sent.Shown.Count, sent.Hidden.Count));
        // Nobody was told: what was done alone is no news.
        Look(Parks(done: 130));
        Assert.Single(sent.Shown);
        Look(Quiet());
        Look(Parks(at: 500));
        Assert.Equal(2, sent.Shown.Count);
        // The old words don't stay in Windows, whatever is in front by then.
        Look(Parks(done: 500), front: true);
        Assert.Equal((3, 1, true), (sent.Shown.Count, sent.Hidden.Count, sent.Shown[2].Silent));
    }

    private static Snapshot Alerted(params FlightAlert[] alerts) => Quiet() is { } s ? s with { Flight = s.Flight! with { Alerts = alerts } } : null!;
    private static FlightAlert Alert(string id, ToastKind kind, string title = "EDDF_APP is calling you", string body = "WPT101 contact me") =>
        new(id, kind, title, body, DateTimeOffset.UnixEpoch);

    [Theory]
    [InlineData(ToastKind.AtcAhead)]
    [InlineData(ToastKind.AtcOnline)]
    [InlineData(ToastKind.AtcMessage)]
    [InlineData(ToastKind.PilotMessage)]
    [InlineData(ToastKind.OffNetwork)]
    [InlineData(ToastKind.WrongAltimeter)]
    [InlineData(ToastKind.Away)]
    public void An_alert_is_told_once_cut_to_length_and_only_with_its_switch_on(ToastKind kind)
    {
        var alerted = Alerted(Alert("a", kind, new string('t', 60), new string('b', 120)));
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(alerted, AllOn, false), sent);
        Apply(rules.Look(alerted, AllOn, false), sent);
        var toast = Assert.Single(sent.Shown);
        Assert.Equal(kind, toast.Kind);
        Assert.Equal((ToastRules.TitleLength, ToastRules.BodyLength), (toast.Title.Length, toast.Body.Length));
        Assert.Equal([new ToastButton("Open wayPoint", "open")], toast.Buttons);
        Apply(rules.Look(Quiet(), AllOn, false), sent);
        Assert.Equal([toast.Tag], sent.Hidden);

        var off = kind switch
        {
            ToastKind.AtcAhead => AllOn with { AtcAhead = false },
            ToastKind.AtcOnline => AllOn with { AtcOnline = false },
            ToastKind.AtcMessage => AllOn with { AtcMessages = false },
            ToastKind.PilotMessage => AllOn with { PilotMessages = false },
            ToastKind.OffNetwork => AllOn with { OffNetwork = false },
            ToastKind.WrongAltimeter => AllOn with { WrongAltimeter = false },
            _ => AllOn with { Away = false },
        };
        Assert.Empty(Started(Quiet()).Rules.Look(alerted, off, false));
    }

    [Fact]
    public void Locked_only_the_number_of_messages_is_told_and_nothing_more_after_the_unlock()
    {
        var one = Alert("msg:1", ToastKind.AtcMessage);
        var two = Alert("msg:2", ToastKind.AtcMessage);
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Alerted(one), AllOn, false, locked: true), sent);
        Apply(rules.Look(Alerted(one), AllOn, false, locked: true), sent);
        Assert.Equal(("1 message is waiting", "Unlock wayPoint to read it."), (Assert.Single(sent.Shown).Title, sent.Shown[0].Body));
        Apply(rules.Look(Alerted(two, one), AllOn, false, locked: true), sent);
        Assert.Equal(["1 message is waiting", "2 messages are waiting"], sent.Shown.Select(t => t.Title));
        Assert.Equal("Unlock wayPoint to read them.", sent.Shown[1].Body);
        Apply(rules.Look(Alerted(two, one), AllOn, false), sent);
        Assert.Equal(2, sent.Shown.Count);
        Assert.Equal([sent.Shown[0].Tag], sent.Hidden);
    }

    /// <summary>The page has a controller's message after the unlock. A pilot's stands nowhere else, so then it is told.</summary>
    [Fact]
    public void Locked_a_pilot_s_message_is_only_counted_and_after_the_unlock_it_is_told_once()
    {
        var (counted, pilots) = (Alert("pilot:1", ToastKind.PilotMessage, "", ""), Alert("pilot:2", ToastKind.PilotMessage, "WPT102", "secretwords"));
        var (rules, sent) = Started(Quiet());
        // With the switch for ATC off it still counts, and only it.
        var on = AllOn with { AtcMessages = false };
        for (var i = 0; i < 2; i++) Apply(rules.Look(Alerted(counted, Alert("msg:1", ToastKind.AtcMessage)), on, false, locked: true), sent);
        Assert.Equal((ToastKind.PilotMessage, "1 message is waiting", "Unlock wayPoint to read it."), (Assert.Single(sent.Shown).Kind, sent.Shown[0].Title, sent.Shown[0].Body));
        Apply(rules.Look(Alerted(counted), on, false), sent);
        Assert.Single(sent.Shown);
        for (var i = 0; i < 2; i++) Apply(rules.Look(Alerted(pilots), on, false), sent);
        Assert.Equal(["1 message is waiting", "WPT102"], sent.Shown.Select(t => t.Title));
        Assert.Equal([ToastRules.LockedMessages], sent.Hidden);
        // What was read before the lock is neither counted nor told again after it.
        Apply(rules.Look(Alerted(pilots), on, false, locked: true), sent);
        Apply(rules.Look(Alerted(pilots), on, false), sent);
        Assert.Equal(2, sent.Shown.Count);
    }

    [Fact]
    public void The_log_of_a_test_run_holds_no_words_of_a_message()
    {
        List<string> log = [];
        foreach (var kind in new[] { ToastKind.AtcMessage, ToastKind.PilotMessage }) new LoggedToasts(log.Add).Show(new("alert-1", kind, "WPT102", "secretwords", []));
        Assert.Equal(["Notification of an ATC message.", "Notification of another pilot's message."], log);
    }

    [Fact]
    public void A_message_told_with_its_text_is_taken_away_by_the_lock()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Alerted(Alert("msg:1", ToastKind.AtcMessage)), AllOn, false), sent);
        Apply(rules.Look(Alerted(Alert("msg:1", ToastKind.AtcMessage)), AllOn, false, locked: true), sent);
        Assert.Equal([Assert.Single(sent.Shown).Tag], sent.Hidden);
    }

    [Fact]
    public void With_the_window_in_front_the_page_tells_an_alert_and_on_the_lock_screen_the_notification_does()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Alerted(Alert("a", ToastKind.OffNetwork, "You are off VATSIM")), AllOn, inFront: true), sent);
        Assert.Empty(sent.Shown);
        var message = Alert("msg:1", ToastKind.AtcMessage);
        var off = Alert("b", ToastKind.OffNetwork, "You are off VATSIM");
        Apply(rules.Look(Alerted(message, off), AllOn, inFront: true, locked: true), sent);
        Apply(rules.Look(Alerted(message, off), AllOn, inFront: true), sent);
        Assert.Equal(["1 message is waiting", "You are off VATSIM"], sent.Shown.Select(t => t.Title));
        // An ask stays the bar's.
        Apply(Started(Quiet()).Rules.Look(Connect(), AllOn, inFront: true, locked: true), sent);
        Assert.Equal(2, sent.Shown.Count);
    }

    [Fact]
    public void A_cut_never_splits_a_character_and_what_XML_refuses_is_left_out()
    {
        var cut = ToastRules.Clip(new string('a', 18) + "\U0001F600\U0001F600", 20);
        Assert.Equal(new string('a', 18) + "…", cut);
        var toast = new Toast("t", ToastKind.AtcMessage, "a\u0001b\ud83d", "c\U0001F600\uffffd\ude00", []);
        var xml = System.Xml.Linq.XDocument.Parse(WindowsToasts.Xml(toast));
        Assert.Equal(["ab", "c\U0001F600d"], xml.Descendants("text").Select(t => t.Value));
    }

    [Fact]
    public void One_notification_Windows_refuses_is_dropped_alone_and_a_missing_notifier_switches_them_off()
    {
        List<string> log = [], sent = [];
        static Toast Named(string tag) => new(tag, ToastKind.Away, "t", "b", []);
        var toasts = new WindowsToasts(_ => { }, log.Add, () => 1, (_, t) =>
        {
            if (t.Tag == "bad") throw new ArgumentException();
            sent.Add(t.Tag);
            return 1;
        });
        Assert.False(toasts.Show(Named("bad")));
        Assert.True(toasts.Show(Named("good")));
        Assert.Equal(["good"], sent);
        Assert.Single(log);
        var asked = 0;
        var none = new WindowsToasts(_ => { }, log.Add, () => { asked++; throw new System.Runtime.InteropServices.COMException(); }, (_, _) => 1);
        Assert.False(none.Show(Named("a")));
        Assert.False(none.Show(Named("b")));
        Assert.Equal((1, 2), (asked, log.Count));
    }

    /// <summary>Only read, by a stand-in: nothing is shown, and what can't be read is said of neither.</summary>
    [Fact]
    public void What_Windows_settings_say_is_read_and_changes_nothing()
    {
        List<string> log = [];
        var setting = 0;
        var toasts = new WindowsToasts(_ => { }, log.Add, () => 1, (_, _) => throw new InvalidOperationException(), _ => setting >= 0 ? setting : throw new System.Runtime.InteropServices.COMException());
        foreach (var (now, shows) in new (int, bool?)[] { (0, true), (1, false), (2, false), (3, false), (4, false), (5, null), (-1, null), (0, true) })
        {
            setting = now;
            Assert.Equal((now, shows), (now, toasts.Shows()));
        }
        Assert.Empty(log);
        var none = new WindowsToasts(_ => { }, log.Add, () => throw new System.Runtime.InteropServices.COMException(), (_, _) => 1, _ => 0);
        Assert.Null(none.Shows());
    }

    [Fact]
    public void A_landing_rate_not_read_is_not_recorded()
    {
        var (rules, sent) = Started(Quiet());
        Apply(rules.Look(Done(rate: null), AllOn, false), sent);
        Assert.Contains("Landing not recorded", Assert.Single(sent.Shown).Body);
    }

    [Theory]
    [InlineData(65, "1 h 05 min")]
    [InlineData(42, "42 min")]
    public void The_air_time_has_two_figures_after_the_hour(int minutes, string words)
    {
        var flight = Done().Flight!;
        Assert.Equal(words, ToastRules.FlightTime(flight with { Figures = flight.Figures with { LandedAt = flight.Figures.TakeOffAt!.Value.AddMinutes(minutes) } }));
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
    [InlineData("stay:f-1", "Stay")]
    [InlineData("stay:", null)]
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

    /// <summary>C1-R2: a controller's words can't break out of the text, with the silent part beside them or without.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Silence_is_one_audio_element_whatever_the_title_holds(bool silent)
    {
        const string Markup = "</text><audio silent=\"false\" src='x'/> & \" ' <![CDATA[ ]]> <!-- <toast>";
        var toast = new Toast("t", ToastKind.AtcMessage, Markup, Markup, [new(Markup, "open")]) { Silent = silent };
        var xml = System.Xml.Linq.XDocument.Parse(WindowsToasts.Xml(toast));
        Assert.Equal([Markup, Markup], xml.Descendants("text").Select(t => t.Value));
        Assert.Equal(Markup, xml.Descendants("action").Single().Attribute("content")!.Value);
        if (!silent) Assert.Empty(xml.Descendants("audio"));
        else
        {
            var audio = Assert.Single(xml.Descendants("audio"));
            Assert.Equal((xml.Root, "silent=\"true\""), (audio.Parent, Assert.Single(audio.Attributes()).ToString()));
        }
    }

    /// <summary>C1.4: "Sound" is read with each notification, and takes none away.</summary>
    [Fact]
    public async Task With_the_sound_off_every_notification_is_sent_silent()
    {
        var (sent, sound) = (new FakeToasts(), false);
        await using var service = new ToastService(new SnapshotHub(), () => AllOn with { Sound = sound }, () => false, () => false, _ => { }, (_, _) => Task.CompletedTask, _ => { }) { Sender = sent };
        service.Look(Quiet());
        service.Look(Counting(4, 10));
        sound = true;
        service.Look(Done());
        Assert.Equal([(ToastKind.Countdown, true), (ToastKind.FlightDone, false)], sent.Shown.Select(t => (t.Kind, t.Silent)));
    }

    /// <summary>C1.4: the tray icon's words come silent with the sound off, and as the balloon where Windows takes no notification.</summary>
    [Theory]
    [InlineData(true, "windows", "balloon")]
    [InlineData(false, "windows", "silent")]
    [InlineData(false, "refused", "balloon")]
    [InlineData(false, "none", "balloon")]
    public async Task The_trays_words_are_always_told_once_and_silent_with_the_sound_off(bool sound, string sender, string way)
    {
        var (sent, balloons, opened) = (new FakeToasts { Works = sender != "refused" }, new List<string>(), new List<WindowOpen>());
        await using var service = new ToastService(new SnapshotHub(), () => AllOn with { Sound = sound }, () => true, () => true, _ => { }, (_, _) => Task.CompletedTask, opened.Add);
        if (sender != "none") service.Sender = sent;
        await service.TellAsync("The PIN is removed.", balloons.Add);
        Assert.Equal(way == "balloon" ? ["The PIN is removed."] : [], balloons);
        if (way == "balloon") Assert.Empty(sent.Shown);
        else
        {
            var toast = Assert.Single(sent.Shown);
            Assert.Equal(("wayPoint", "The PIN is removed.", true, 0), (toast.Title, toast.Body, toast.Silent, toast.Buttons.Count));
            service.Pressed(toast.Launch);
            Assert.Equal([new WindowOpen("flight")], opened);
        }
    }

    /// <summary>The start's own case: wayPoint's window waits behind the splash, unseen, and has even been given the focus.</summary>
    [Fact]
    public async Task While_the_splash_stands_a_notification_is_sent_and_nobody_watches()
    {
        var (standing, ours) = (true, true);
        var hub = new SnapshotHub { WindowShown = () => !standing };
        var page = hub.Subscribe(window: true);
        var sent = new FakeToasts();
        // As Program.cs puts them together.
        await using var service = new ToastService(hub, () => AllOn, () => !standing && ours, () => false, _ => { }, (_, _) => Task.CompletedTask, _ => { }) { Sender = sent };
        bool ScreenSeen() => hub.Watched || hub.DeviceWatched;
        service.Look(Quiet());
        service.Look(Counting(4, 10));
        Assert.Single(sent.Shown);
        Assert.False(ScreenSeen());
        var phone = hub.Subscribe(device: true);
        Assert.True(ScreenSeen());
        hub.Unsubscribe(phone);
        standing = false;
        Assert.True(ScreenSeen());
        hub.Unsubscribe(page);
        var program = File.ReadAllText(Path.Combine(Root(), "src", "WayPoint.App", "Program.cs"));
        Assert.Contains("() => splash?.Standing != true && Foreground.IsOurs()", program);
        Assert.Contains("worker.ScreenSeen = () => (hub.Watched && pin.AnyUnlocked) || hub.DeviceWatched;", program);
        Assert.Contains("hub.WindowShown = () => shown.OnScreen;", program);
    }

    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        return root!.FullName;
    }

    [Fact]
    public async Task The_service_sends_through_its_sender_and_Stop_reaches_the_session()
    {
        var hub = new SnapshotHub();
        var stops = new List<(string, int)>();
        var (opened, stays) = (new List<WindowOpen>(), new List<string>());
        var sent = new FakeToasts();
        var service = new ToastService(hub, () => AllOn, () => false, () => false, _ => { }, (id, round) => { stops.Add((id, round)); return Task.CompletedTask; }, opened.Add)
            { Sender = sent, Stay = id => { stays.Add(id); return id == "broken" ? throw new InvalidOperationException() : Task.FromResult(id == "example"); } };
        service.Look(Quiet());
        service.Look(Counting(4, 10));
        var toast = Assert.Single(sent.Shown);
        service.Pressed(toast.Buttons[0].Action);
        service.Pressed(toast.Buttons[1].Action);
        service.Pressed("debrief:example");
        service.Pressed("stay:example");
        service.Pressed("something else");
        Assert.Equal([("example", 4)], stops);
        Assert.Equal(["example"], stays);
        Assert.Equal([new WindowOpen("flight"), new WindowOpen("debrief", "example")], opened);
        // The notification is gone with the press: one that did not work opens the page.
        foreach (var id in new[] { "refused", "broken" })
        {
            opened.Clear();
            service.Pressed(ToastPress.StayAction(id));
            Assert.Equal([new WindowOpen("flight")], opened);
        }
        await service.DisposeAsync();
    }
}
