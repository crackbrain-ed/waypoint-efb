using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Nothing of what Pegasus writes leaves the reader: only the kind of each line.</summary>
public sealed class PegasusPrivacyTests
{
    /// <summary>What wayPoint is told of a real page is all it could write down: no name of a button and no text of the window is in it.</summary>
    [Theory]
    [InlineData("pilot")]
    [InlineData("booking")]
    [InlineData("flight")]
    [InlineData("end")]
    public void Nothing_of_a_real_page_leaves_the_window(string page)
    {
        var elements = RealPages.Page(page).With("Marker Button", "HeaderControl").With("\uF123", "FlightView").Saying("EXA001", "MARKER1");
        // A flight of wayPoint's own, so that the page's is another's.
        foreach (var flight in new[] { RealPages.Flight, new("MARKER1", "XEXA", "XEXB") })
        {
            var look = elements.Look(flight);
            var told = look.Told();
            Assert.True(WayPoint.Core.Tracking.LookWords.Are(told.Words), told.Words);
            var all = Regex.Unescape(JsonSerializer.Serialize(told)) + told + JsonSerializer.Serialize(look) + look;
            string[] needles = [.. elements.Where(e => e.Kind is ElementKind.Text || (e.Kind is ElementKind.Button && e.Control is null)).Select(e => e.Name)
                // Counted under its own word, "Cancels".
                .Where(n => n is not ("" or "Cancel")),
                "MARKER1", "Marker", "XEXA", "XEXB"];
            Assert.All(needles, n => Assert.DoesNotContain(n, all, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Nothing_of_a_Pegasus_line_reaches_the_database_the_log_the_api_or_the_live_channel()
    {
        var lines = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "pegasus", "pegasus20260110.log"));
        string[] needles = [.. Regex.Matches(lines, "[0-9]{6,}").Select(m => m.Value).Distinct(),
            "Example Pilot", "Telemetry recording started", "Sending PIREP", "Flight Phase:"];
        Assert.Contains("8200417", needles);
        foreach (var needle in needles) Assert.Contains(needle, lines);

        using var folder = new TempFolder();
        using var pegasus = new TempFolder();
        var logs = Directory.CreateDirectory(Path.Combine(pegasus.Path, "MarkerUser", "MarkerLogs")).FullName;
        needles = [.. needles, "MarkerUser", "MarkerLogs"];
        var day = Path.Combine(logs, "pegasus20260110.log");
        File.WriteAllText(day, "");
        var fileLog = new FileLog(folder.Path);
        fileLog.Write("Started at http://127.0.0.1:1/");
        var found = new StringBuilder();
        {
            var pumped = VamsysRunTests.AtTheStart();
            await using var host = await Host.Start(pumped, folder: folder, pegasus: new DailyLogFiles("pegasus", "Pegasus", () => logs, fileLog.Write), tee: fileLog.Write);
            await VamsysRunTests.SetUp(host);
            var id = (await host.Ok("/api/flights", VamsysRunTests.Booking())).GetProperty("flight").GetProperty("id").GetString()!;
            await host.Until(Calls.ReadIdle);
            found.Append(await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" }));
            await host.Until(s => s.GetProperty("flight").Ask("makePlan") == "seen");
            found.Append(await host.Ok($"/api/flights/{id}/asks/loadAtOrigin/skip"));
            var open = await host.Until(s => s.GetProperty("flight").Ask("startPegasus") is "current" or "waiting");
            found.Append(open);
            // The first look.
            await host.PollLocal();
            using var socket = await host.Socket();
            File.AppendAllText(day, lines);

            // Held for one poll, so the reader writes its own line. The host's own poll can hold the file for a moment.
            FileStream? held = null;
            for (var tries = 0; held is null; tries++)
            {
                try { held = new FileStream(day, FileMode.Open, FileAccess.Read, FileShare.None); }
                catch (IOException) when (tries < 200) { await Task.Delay(10); }
            }
            using (held) await host.PollLocal();
            await host.PollLocal();

            var closed = await host.Until(s => s.GetProperty("flight").Ask("startPegasus") == "seen");
            Assert.Contains("Tracking started in Pegasus", closed.ToString());
            // A control: the state answer holds the pick.
            Assert.Contains("X-EXMP", closed.ToString());
            // The other answers were taken before a Pegasus line was written.
            found.Append(await host.Ok($"/api/flights/{id}/asks/refreshPegasus/done"));
            for (JsonElement message = default; message.ValueKind == JsonValueKind.Undefined
                || message.GetProperty("flight").Ask("startPegasus") != "seen";)
            {
                message = await Host.Read(socket);
                found.Append(message);
            }
            foreach (var (pattern, methods) in host.Routes())
            {
                if (!methods.Contains("GET")) continue;
                using var response = await host.Http.GetAsync(pattern.Replace("{id}", id));
                found.Append(await response.Content.ReadAsStringAsync());
            }
            // The problem report, X13: what wayPoint puts into it of this run, its log included.
            var report = (await host.Http.GetFromJsonAsync<JsonElement>("/api/report/facts?kind=problem")).ToString();
            Assert.Contains("The Pegasus log was not read: IOException", report);
            found.Append(report);
            found.Append(string.Join('\n', host.Log));
        }

        var database = new StringBuilder();
        var log = "";
        foreach (var file in Directory.EnumerateFiles(folder.Path, "*", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file, Encoding.Latin1);
            found.Append(text);
            if (file.EndsWith(".sqlite", StringComparison.Ordinal)) database.Append(text);
            if (file.EndsWith("waypoint.log", StringComparison.Ordinal)) log = text;
        }
        // Controls: the search sees the database and the log, and the reader did write its own line.
        Assert.Contains("X-EXMP", database.ToString());
        Assert.Contains("The Pegasus log was not read", log);
        var all = found.ToString();
        foreach (var needle in needles) Assert.DoesNotContain(needle, all);
    }
}
