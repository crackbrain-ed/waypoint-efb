using System.Text.Json.Nodes;
using WayPoint.Core.Setup;
using static WayPoint.Tests.PinnedFlightTests;
using static WayPoint.Tests.PinnedUnsentReportTests;

namespace WayPoint.Tests;

/// <summary>K1.1, for what wayPoint does itself: Pegasus, the filing, vPilot and the backup of the logbook, each on its stand-in.</summary>
public sealed class PinnedHandledTests
{
    /// <summary>
    /// The airline flight on VATSIM on which wayPoint works everything itself: it prepares, completes and submits in Pegasus,
    /// files, connects and disconnects vPilot, and copies the logbook. Then the debrief of that flight.
    /// </summary>
    [Fact]
    public async Task What_wayPoint_does_itself_goes_in_the_order_it_did()
    {
        var hands = new PinnedHands("handled");
        await using var run = await PinnedRun.Start(ByItself, hands: hands);
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        var (told, asked) = await Handled(run, hands, 3000);

        var debrief = Masked(await run.Get($"/api/flights/{run.FlightId}/debrief"), run.FlightId!);
        // The line of points is in flight-vamsysVatsim.json already.
        debrief["profile"] = "there";
        run.Programs.Runs(ProgramId.Msfs2024, false);
        await run.Pass(90);
        PinnedFile.Check("handled-vamsysVatsim", new JsonObject
        {
            ["asked"] = asked, ["told"] = told, ["closed"] = PinnedFile.Of(run.Programs.Closed), ["closing"] = (await run.State())["closing"]?.DeepClone(),
            ["backups"] = run.Backups(), ["outsideCalls"] = PinnedFile.Of(run.Outside.Asked.GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count())),
            ["debrief"] = debrief,
        });
    }
}

/// <summary>K1.1, for what did not go through: the report that may not be sent and the backup without room.</summary>
public sealed class PinnedUnsentReportTests
{
    /// <summary>A report whose Submit was not seen to go through and a backup without room, up to "It's sent" and "Not now".</summary>
    [Fact]
    public async Task What_is_said_of_a_report_and_a_backup_that_did_not_go_through()
    {
        var hands = new PinnedHands("send-fails", freeBytes: 1);
        await using var run = await PinnedRun.Start(ByItself, hands: hands);
        foreach (var tool in Support.Programs.All) run.Programs.Runs(tool, true);
        var (told, _) = await Handled(run, hands, 3000);
        async Task<JsonNode> Said()
        {
            var state = await run.State();
            return Masked(new JsonObject(new[] { "unsentReport", "unsentReportFlight", "backup" }.Select(k => KeyValuePair.Create(k, state[k]?.DeepClone()))), run.FlightId!);
        }
        var after = new JsonObject { ["onStand"] = await Said() };
        await run.Post($"/api/flights/{run.FlightId}/next", new { disconnect = false });
        after["done"] = await Said();
        await run.Post($"/api/flights/{run.FlightId}/report/sent");
        await run.Post("/api/backup/leave");
        after["itsSentAndLeaveIt"] = await Said();
        PinnedFile.Check("unsent-report", new JsonObject
        {
            // The flight up to the stand is in the other pin.
            ["told"] = new JsonArray(told.Where(t => t!["second"]!.GetValue<int>() >= OnStand).Select(t => t!.DeepClone()).ToArray()), ["after"] = after,
            ["backups"] = run.Backups(),
        });
    }

    private const int OnStand = 2800;

    internal static SetupSettings ByItself => PinnedRun.Everything with
    {
        HandleTracker = true, SubmitReport = true, FileForMe = true, ConnectForMe = true, BackUp = true,
    };

    /// <summary>The whole flight: what the page was told of the asks, the report and the backup, each time it changed, and what was asked of whom.</summary>
    internal static async Task<(JsonArray Told, JsonArray Asked)> Handled(PinnedRun run, PinnedHands hands, int until)
    {
        var (told, asked) = (new JsonArray(), new JsonArray());
        JsonNode? before = null;
        await Fly(run, Tools.VamsysVatsim, Support.Example(), until: until, pilot: false, each: async second =>
        {
            foreach (var what in hands.Asked()) asked.Add(PinnedFile.Of(new { second, what = what.Replace(run.FlightId ?? "-", "{flight}") }));
            var now = Told(await run.State());
            if (JsonNode.DeepEquals(before, now)) return;
            told.Add(new JsonObject { ["second"] = second, ["changed"] = Masked(Changed(before, now)!, run.FlightId ?? "-") });
            before = now;
        });
        return (told, asked);
    }

    /// <summary>The asks by their id, the countdowns without the second they stand at, the report and the backup.</summary>
    private static JsonObject Told(JsonNode state)
    {
        var flight = state["flight"] as JsonObject;
        var told = new JsonObject
        {
            ["asks"] = new JsonObject((flight?["asks"]?.AsArray() ?? []).Select(a => KeyValuePair.Create(a!["id"]!.GetValue<string>(), (JsonNode?)a.DeepClone()))),
            ["report"] = flight?["report"]?.DeepClone(), ["pegasus"] = state["pegasus"]?.DeepClone(), ["backup"] = state["backup"]?.DeepClone(),
        };
        void Without(JsonNode? node)
        {
            if (node is JsonObject o)
            {
                o.Remove("secondsLeft");
                foreach (var (_, value) in o) Without(value);
            }
            else if (node is JsonArray a) foreach (var value in a) Without(value);
        }
        Without(told);
        return told;
    }

    internal static JsonNode Masked(JsonNode said, string id) => JsonNode.Parse(said.ToJsonString().Replace(id, "{flight}"))!;
}
