using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Report;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

public sealed class ReportFactsTests : IDisposable
{
    private static readonly Version Windows = new(10, 0, 26100, 0);
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static string Folder => Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots");
    private static JsonNode Node(string name) => JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, name)))!;
    private static Snapshot Snap(JsonNode node) => node.Deserialize<Snapshot>(Snapshot.Json)!;

    private static IReadOnlyList<ReportFact> From(Snapshot snapshot, params string[] log) =>
        ReportFacts.From(snapshot, "1.0.8", true, Windows, true, log.Select(l => new LogEntry("10:00:00", l.Split('\n'))).ToList(), Support.Programs, WayPoint.App.Services.ReportWords);

    private static string? Text(IReadOnlyList<ReportFact> facts, string id) => facts.SingleOrDefault(f => f.Id == id)?.Text;

    [Fact]
    public void The_facts_of_a_stopped_booking()
    {
        var node = Node("vamsys-window-stopped.json");
        node["stage"]!["id"] = "prepare";
        node["sessions"] = new JsonObject { ["simbrief"] = "signedIn", ["vamsys"] = "signedOut" };
        var facts = ReportFacts.From(Snap(node), "1.0.8", false, Windows, false, [], Support.Programs, WayPoint.App.Services.ReportWords);
        Assert.Equal(["version", "windows", "flight", "step", "shown", "sim", "tools", "signIns", "recording", "seenFrom"], facts.Select(f => f.Id));
        Assert.Equal("1.0.8 (folder)", Text(facts, "version"));
        Assert.Equal("10.0.26100", Text(facts, "windows"));
        Assert.Equal("vamsysVatsim, prepare, replay", Text(facts, "flight"));
        Assert.StartsWith("makePlan, current, window stopped", Text(facts, "step"));
        Assert.Equal("simbrief signedIn, vamsys signedOut", Text(facts, "signIns"));
        Assert.Equal("phone or tablet", Text(facts, "seenFrom"));
        Assert.Equal(new ReportFact("version", "wayPoint", "1.0.8 (installer)"), ReportFacts.Version("1.0.8", true));
    }

    [Fact]
    public void Without_a_flight_there_is_no_step()
    {
        var facts = From(Snap(Node("start-recent.json")));
        Assert.Equal("none open, replay", Text(facts, "flight"));
        Assert.Null(Text(facts, "step"));
        Assert.Null(Text(facts, "shown"));
        Assert.Null(Text(facts, "starting"));
    }

    [Fact]
    public void The_pilots_own_apps_are_counted_and_not_named()
    {
        var node = Node("starting-one-failed.json");
        node["flight"]!["starting"] = JsonNode.Parse("""
            { "live": false, "coversSim": true, "sim": "closed", "tools": [
              { "id": "msfs2024", "state": "running", "why": null },
              { "id": "vpilot", "state": "didntStart", "why": "needsAdmin" },
              { "id": "pegasus", "state": "didntStart", "why": "zorvak" },
              { "id": "zorvaktool", "state": "running", "why": null, "name": "Zorvak Tool" },
              { "id": "gsx", "state": "running", "why": null, "name": "Zorvak Tool" },
              { "id": "quorbex", "state": "left", "why": "off", "name": "Quorbex" },
              { "id": "activeSky", "state": "zorvak", "why": null } ] }
            """);
        Assert.Equal("sim closed, msfs2024 running, vpilot didntStart (needsAdmin), pegasus didntStart, own apps 2 running and 1 left", Text(From(Snap(node)), "starting"));
    }

    [Fact]
    public void What_is_shown_has_no_number_and_start_the_rest_is_not_shown()
    {
        var node = Node("vamsys-window-stopped.json");
        var ask = node["flight"]!["asks"]!.AsArray().Single(a => (string?)a!["state"] == "current")!;
        ask["title"] = "Generate the plan";
        ask["line"] = "Flight number is 48 on SimBrief's page, and wayPoint sent 482. Departure is 09:05Z.";
        Assert.Equal("Generate the plan | Flight number is … on SimBrief's page, and wayPoint sent …. Departure is ….", Text(From(Snap(node)), "shown"));
        (ask["id"], ask["title"]) = ("startRest", "Start Sky Dolly");
        var facts = From(Snap(node));
        Assert.Null(Text(facts, "shown"));
        Assert.StartsWith("startRest, current", Text(facts, "step"));
    }

    [Fact]
    public void A_value_outside_its_list_is_left_out()
    {
        var node = Node("vamsys-window-stopped.json");
        node["flight"]!["start"]!["scenario"] = "zorvak";
        node["sessions"] = new JsonObject { ["simbrief"] = "zorvak" };
        node["tools"] = JsonNode.Parse("""[{ "id": "zorvak", "state": "running" }, { "id": "gsx", "state": "zorvak" }, { "id": "vpilot", "state": "running" }]""");
        var ask = node["flight"]!["asks"]!.AsArray().Single(a => (string?)a!["state"] == "current")!;
        ask["window"] = "zorvak";
        var facts = From(Snap(node));
        Assert.Equal("replay", Text(facts, "flight"));
        Assert.Null(Text(facts, "signIns"));
        Assert.Equal("vpilot running", Text(facts, "tools"));
        Assert.DoesNotContain("window", Text(facts, "step"));
        ask["id"] = "zorvak";
        Assert.Null(Text(From(Snap(node)), "step"));
    }

    [Fact]
    public void The_newest_eight_entries_that_say_something_went_wrong()
    {
        var snapshot = Snap(Node("sim-off.json"));
        var lines = Enumerable.Range(1, 12).SelectMany(i => new[] { $"Reading the log failed: {i}", "Started well" }).Append("ZORVAK\nrefused-by-zorvak").ToArray();
        var facts = From(snapshot, lines).Where(f => f.Name == "Log").ToList();
        Assert.Equal(Enumerable.Range(1, 8).Select(i => $"log{i}"), facts.Select(f => f.Id));
        Assert.Equal(Enumerable.Range(5, 8).Select(i => $"10:00:00 Reading the log failed: {i}"), facts.Select(f => f.Text));
    }

    [Fact]
    public void An_entry_is_cut_to_six_lines_of_160_characters()
    {
        var entry = string.Join('\n', Enumerable.Repeat(string.Join(' ', Enumerable.Repeat("failed", 60)), 9));
        var lines = Text(From(Snap(Node("sim-off.json")), entry), "log1")!["10:00:00 ".Length..].Split('\n');
        Assert.Equal(6, lines.Length);
        Assert.All(lines, l => Assert.Equal(160, l.Length));
    }

    /// <summary>Invented personal values, each in pieces of which none may come out.</summary>
    internal static readonly string[] Marks =
    [
        "QZK482V", "1987654", "Zorvak", "Quillmoth", "zorvakq", "quorbex", "203.0.113.77", "krellwyn", "X-QZVB", "BKQ77213",
        "3fb1c9e07a5d42886b0fce913d7a64f2580be1c7", "XQZB", "XWVJ", "Quandrel", "Vexnacht", "drummolek", "wq8zzk1f", "Zephyrjet",
    ];
    private static string UserPath => $@"C:\{"Users"}\zorvakq\quorbex.dat";

    internal static readonly string[] MarkedLines =
    [
        "Started at http://127.0.0.1:1/",
        "Reading the plan of QZK482V failed: Zorvak Quillmoth, 1987654",
        $"The file {UserPath} could not be read",
        "The address 203.0.113.77 refused it, and krellwyn.example refused zorvak@krellwyn.example",
        "The key 3fb1c9e07a5d42886b0fce913d7a64f2580be1c7 was refused by https://krellwyn.example/in?user=zorvakq&id=1987654",
        "The jumpseat to XQZB failed: BKQ77213, X-QZVB",
        "The event Quandrel Vexnacht can't be read",
        "Starting quorbex failed: --profile=drummolek -token wq8zzk1f",
        "Notification (Example): QZK482V refused | Zephyrjet from XWVJ to XQZB | Zorvak",
        $"Crashed: System.IO.FileNotFoundException: Could not find '{UserPath}'\r\n   at WayPoint.App.Example.Run(String path) in {UserPath}:line 12\r\nQZK 482 XQZB",
    ];

    internal static Snapshot Marked(string fixture)
    {
        var node = Node(fixture);
        foreach (var name in new[] { "name", "lastName" }) node["sim"]![name] = "Zephyrjet X-QZVB";
        node["recorder"]!["problem"] = UserPath;
        foreach (var name in new[] { "unsentReport", "unsentReportFlight", "unsentReportTracker", "stillConnected" }) node[name] = "QZK482V";
        node["airlineAirport"] = JsonNode.Parse("""{ "icao": "XQZB", "at": "2026-01-10T10:00:00Z" }""");
        node["appNotices"] = JsonNode.Parse("""[{ "key": "quorbex", "id": "quorbex", "name": "Quorbex", "kind": "failed", "why": "drummolek" }]""");
        node["setup"]!["featured"] = "Quandrel Vexnacht";
        if (node["flight"] is not JsonObject flight) return Snap(node);
        foreach (var name in new[] { "id", "staticId" }) flight[name] = "3fb1c9e07a5d42886b0fce913d7a64f2580be1c7";
        if (flight["start"] is { } start) (start["from"], start["to"]) = ("XWVJ", "XQZB");
        flight["simBriefProfile"] = "Zorvak Quillmoth";
        flight["pegasusNotStarted"] = "QZK482V";
        flight["messages"] = null;
        foreach (var ask in flight["asks"]?.AsArray() ?? [])
        {
            ask!["title"] = "Book QZK482V with Zephyrjet to XQZB";
            ask["line"] = $"Zorvak Quillmoth (1987654), zorvak@krellwyn.example: {UserPath} --profile=drummolek wq8zzk1f can't be read. Quandrel Vexnacht, BKQ77213.";
            ask["fact"] = "QZK482V";
            ask["open"] = "Open krellwyn.example";
        }
        if (flight["starting"]?["tools"] is JsonArray tools)
            tools.Add(JsonNode.Parse("""{ "id": "quorbex", "state": "didntStart", "why": "drummolek", "name": "Quorbex", "hasOptions": true }"""));
        return Snap(node);
    }

    /// <summary>No mark, and no four characters of one in a row.</summary>
    internal static void NoneOf(IEnumerable<string> marks, IReadOnlyList<ReportFact> facts)
    {
        var said = string.Join('\n', facts.Select(f => $"{f.Id} {f.Name} {f.Text}"));
        foreach (var mark in marks)
            for (var i = 0; i + 4 <= mark.Length; i++)
                Assert.DoesNotContain(mark.Substring(i, 4), said, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Sec16: from a real log file and a snapshot to the facts.</summary>
    [Theory]
    [InlineData("vamsys-window-stopped.json", false)]
    [InlineData("starting-one-failed.json", false)]
    [InlineData("vatsim-cruise.json", true)]
    [InlineData("vamsys-jumpseat.json", true)]
    [InlineData("start-recent.json", true)]
    public void Nothing_personal_comes_out_of_a_snapshot_or_a_log(string fixture, bool fromPc)
    {
        var log = new FileLog(_folder.Path);
        foreach (var line in MarkedLines) log.Write(line);
        var tail = log.Tail();
        // The marks are really there, or nothing is proven.
        Assert.All(Marks, m => Assert.Contains(m, tail));
        var run = LastRun.Parse(tail);
        Assert.True(run.Crashed);
        Assert.Equal(MarkedLines.Length, run.Entries.Count);

        var facts = ReportFacts.From(Marked(fixture), "1.0.8", true, Windows, fromPc, run.Entries, Support.Programs, WayPoint.App.Services.ReportWords);
        NoneOf([.. Marks, UserPath], facts);
        // Each line by itself too: only the newest eight are taken.
        Assert.All(run.Entries, e => NoneOf([.. Marks, UserPath], ReportFacts.From(Marked(fixture), "1.0.8", true, Windows, fromPc, [e], Support.Programs, WayPoint.App.Services.ReportWords)));
        NoneOf(Marks, [ReportFacts.Version("1.0.8", true)]);
        // And what is left is still of use.
        Assert.Equal(8, facts.Count(f => f.Name == "Log"));
        Assert.EndsWith("at WayPoint.App.Example.Run(String path) in …\n…", facts[^1].Text);
        Assert.Contains("Crashed: System.IO.FileNotFoundException: Could not find '…'", facts[^1].Text);
        if (facts.SingleOrDefault(f => f.Id == "shown") is { } shown) Assert.Contains("can't be read", shown.Text);
    }

    private static IEnumerable<JsonValue> Strings(JsonNode? node) => node switch
    {
        JsonObject o => o.SelectMany(p => Strings(p.Value)),
        JsonArray a => a.SelectMany(Strings),
        JsonValue v when v.GetValueKind() == JsonValueKind.String => [v],
        _ => [],
    };

    /// <summary>The words of the closed lists that are no words of a sentence.</summary>
    private static readonly HashSet<string> Closed =
    [
        "vamsysVatsim", "vamsysOffline", "simbriefVatsim", "simbriefOffline", "justFly", "replay", "real",
        "prepare", "taxiOut", "climb", "cruise", "descent", "approach", "taxiIn", "onStand", "off", "running", "paused", "noData",
        "startRest", "startActiveSky", "startMsfs", "startVpilot", "startPegasusApp", "jumpseat", "makePlan", "submitFiling", "refreshPegasus",
        "loadAtOrigin", "startPegasus", "connect", "completePegasus", "disconnect", "current", "working", "waiting", "stopped", "booked", "limited",
        "msfs2024", "gsx", "any2gsx", "activeSky", "simbrief", "vpilot", "pegasus", "notRunning", "cantTell", "starting", "wasRunning", "didntStart",
        "withSim", "planRead", "noPlan", "left", "closed", "notReady", "notSeen", "needsAdmin", "noFile", "refused", "gone",
        "checking", "signedIn", "signedOut", "idle", "recording", "failed",
    ];

    /// <summary>Every snapshot the tests have: what of its strings comes out is of a closed list, or all listed words.</summary>
    [Fact]
    public void Every_string_of_every_snapshot_that_comes_out_may()
    {
        var checkedStrings = 0;
        foreach (var file in Directory.EnumerateFiles(Folder, "*.json"))
        {
            var node = Node(Path.GetFileName(file));
            var said = string.Join('\n', From(Snap(node)).Select(f => f.Text));
            foreach (var text in Strings(node).Select(v => v.GetValue<string>()).Distinct().Where(t => t.Length > 0 && Regex.IsMatch(said, $"(?<![A-Za-z0-9]){Regex.Escape(t)}(?![A-Za-z0-9])")))
            {
                checkedStrings++;
                Assert.True(Closed.Contains(text) || ReportWords.Clean(text) == text, $"{Path.GetFileName(file)}: {text}");
            }
        }
        Assert.True(checkedStrings > 500, $"{checkedStrings}");
    }

    /// <summary>Each string in turn is made a mark, one at a time, so that the others still lead to every fact.</summary>
    [Theory]
    [InlineData("vamsys-window-stopped.json")]
    [InlineData("starting-one-failed.json")]
    [InlineData("vatsim-connect.json")]
    [InlineData("start-signed-out.json")]
    public void Any_string_replaced_by_a_mark_stays_out(string fixture)
    {
        var node = Node(fixture);
        var replaced = 0;
        foreach (var value in Strings(node).ToList())
        {
            JsonValue mark = JsonValue.Create("Zorvak"), old = value;
            var text = old.GetValue<string>();
            old.ReplaceWith(mark);
            try
            {
                NoneOf(["Zorvak"], From(Snap(node)));
                replaced++;
            }
            // A date or a word of a fixed list: it can hold nothing else.
            catch (JsonException) { }
            finally { mark.ReplaceWith(JsonValue.Create(text)); }
        }
        Assert.True(replaced > 20, $"{replaced}");
    }

    [Fact]
    public void The_last_Pegasus_shape_goes_in_as_written_and_a_changed_one_not_at_all()
    {
        var snapshot = Snap(Node("vamsys-window-stopped.json"));
        var first = WayPoint.Plugins.Pegasus.PegasusShapes.Describe(Looks.Empty);
        var last = WayPoint.Plugins.Pegasus.PegasusShapes.Describe(Looks.Pilot());
        var facts = From(snapshot, "Pegasus look: " + first, "Pegasus: page not known", "Pegasus look: " + last);
        Assert.Equal(last, Text(facts, "pegasusLook"));
        Assert.Null(Text(From(snapshot, "Pegasus look: " + last.Replace("line=same", "line=XEXA")), "pegasusLook"));
        Assert.Null(Text(From(snapshot, "Pegasus: page not known"), "pegasusLook"));
    }
}
