using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WayPoint.Tests;

/// <summary>The program, the real hidden window and the invented pages: what is read of the airline's lists.</summary>
[Collection(WebView2Tests.Lists)]
public sealed class AirlineListsWholeWayTests
{
    private static async Task<JsonElement> View(Host host) => (await host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists"));

    private static async Task<JsonElement> Until(Host host, Func<JsonElement, bool> done, int seconds = 100)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var view = await View(host);
            if (done(view)) return view;
            Assert.True(DateTime.UtcNow < until, $"{view}\n{string.Join('\n', host.Log)}\n{string.Join(',', host.FakeBooking.Presses)}");
            await Task.Delay(100);
        }
    }

    private static string At(JsonElement view) => view.GetProperty("at").GetString()!;

    private static async Task<JsonElement> ReadAll(Host host, string at = "ready", int seconds = 100)
    {
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Post("/api/airline/read", new { again = false });
        return await Until(host, v => At(v) == at, seconds);
    }

    private static Task<(HttpStatusCode Status, JsonElement Body)> Aircraft(Host host, JsonElement view)
    {
        var first = view.GetProperty("flights")[0];
        return host.Post("/api/airline/aircraft", new
        {
            to = first.GetProperty("to").GetString(), callsign = first.GetProperty("callsign").GetString(),
            departs = first.GetProperty("departs").GetString(), version = view.GetProperty("version").GetString(),
        });
    }

    private static bool FleetReady(JsonElement view) =>
        view.TryGetProperty("fleet", out var f) && f.ValueKind == JsonValueKind.Object && At(f) == "ready";

    private static List<string?> Callsigns(JsonElement view) =>
        view.GetProperty("flights").EnumerateArray().Select(f => f.GetProperty("callsign").GetString()).ToList();

    [RuntimeFact]
    public async Task Every_page_is_read_and_then_one_flights_aircraft()
    {
        using var ui = new UiThread();
        using var folder = new TempFolder(browser: true);
        await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "two-pages", booksForMe: true);
        var view = await ReadAll(host);
        Assert.Equal(["XAMPLE101", "XAMPLE102", "XAMPLE103"], Callsigns(view));
        Assert.Equal("XEXA", view.GetProperty("from").GetString());
        Assert.Equal(["Next"], host.FakeBooking.Presses.Where(p => p == "Next"));

        var (status, _) = await Aircraft(host, view);
        Assert.Equal(HttpStatusCode.Accepted, status);
        view = await Until(host, FleetReady);
        var fleet = view.GetProperty("fleet");
        Assert.Equal(["X-EXMP", "X-OTHR"], fleet.GetProperty("aircraft").EnumerateArray().Select(a => a.GetProperty("registration").GetString()));
        // The form has no figures before an aircraft is chosen, and reading chooses none.
        Assert.False(fleet.TryGetProperty("figures", out var figures) && figures.ValueKind != JsonValueKind.Null);
        // Reading books nothing.
        Assert.Equal(0, host.FakeBooking.Created);
        // The whole of what reading presses: the next page, the row's Dispatch and the aircraft field. Preview and
        // Jumpseat stand beside them on this page.
        Assert.Equal(["Next", "Dispatch", "Search aircraft or registration…"], host.FakeBooking.Presses);
        // What was read is in no log.
        Assert.DoesNotContain(host.Log, l => l.Contains("XAMPLE") || l.Contains("X-EXMP") || l.Contains("XEXA"));
    }

    [RuntimeTheory]
    [InlineData("ok", 1)]
    [InlineData("other-airline", 0)]
    public async Task A_flight_picked_from_the_list_is_booked_at_that_airline_alone(string mode, int created)
    {
        using var ui = new UiThread();
        using var folder = new TempFolder(browser: true);
        await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: mode, booksForMe: true);
        var flight = (await ReadAll(host)).GetProperty("flights")[0];
        await host.Dispatched(new
        {
            scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
            row = new { callsign = flight.GetProperty("callsign").GetString(), departs = flight.GetProperty("departs").GetString() },
        });
        string Ask(JsonElement s) => s.GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan").GetRawText();
        JsonElement state = default;
        try { state = await host.Until(s => created == 1 ? host.FakeBooking.Created == 1 : Ask(s).Contains("is open at another airline"), 90); }
        catch (Exception) { Assert.Fail($"{Ask(await host.State())}\n{string.Join('\n', host.Log)}"); }
        await QuickClock.Passes(1);
        Assert.Equal((created, created), (host.FakeBooking.Created, host.FakeBooking.Presses.Count(p => p == "Create Booking")));
        // Checked against the list's airline, and the username is said nowhere.
        Assert.DoesNotContain(host.Log, l => l.Contains("airline not checked"));
        Assert.DoesNotContain(host.Log.Append(await host.Http.GetStringAsync("/api/state")).Append(await host.Http.GetStringAsync("/api/airline/lists")),
            t => t.Contains("EXA0000") || t.Contains("EXB0001") || t.Contains("Personname"));
        foreach (var file in Directory.GetFiles(host.DataFolder, "*", SearchOption.TopDirectoryOnly))
        {
            string text;
            try
            {
                using var open = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                text = new StreamReader(open, System.Text.Encoding.Latin1).ReadToEnd();
            }
            // The flight file's journal lives only while a save runs: gone since the folder was listed, it holds nothing.
            catch (FileNotFoundException) when (file.EndsWith("-journal", StringComparison.Ordinal)) { continue; }
            Assert.False(text.Contains("EXA0000") || text.Contains("EXB0001"), file);
        }
    }

    [RuntimeFact]
    public async Task Try_again_within_the_limit_after_another_airline_says_from_when_and_goes_on_then()
    {
        using var ui = new UiThread();
        using var folder = new TempFolder(browser: true);
        var clock = new ManualClock();
        await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "other-airline", booksForMe: true,
            outside: new WayPoint.Core.Outside.OutsideCalls(null, clock, _ => { }, OutsideLimits.Sites));
        var flight = (await ReadAll(host)).GetProperty("flights")[0];
        var id = (await host.Dispatched(new
        {
            scenario = "vamsysOffline", from = "XEXA", to = "XEXB", registration = "X-EXMP", aircraftType = "XTWN", departureTime = "11:00",
            row = new { callsign = flight.GetProperty("callsign").GetString(), departs = flight.GetProperty("departs").GetString() },
        })).GetProperty("flight").GetProperty("id").GetString();
        async Task Says(string words)
        {
            string Ask(JsonElement s) => s.GetProperty("flight").GetProperty("asks").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "makePlan").GetRawText();
            try { await host.Until(s => Ask(s).Contains(words), 60); }
            catch (Exception) { Assert.Fail($"{words}\n{Ask(await host.State())}\n{string.Join('\n', host.Log)}"); }
        }
        await Says("is open at another airline");
        await host.Ok($"/api/flights/{id}/booking/retry");
        await Says("It can press again at 10:02Z");
        clock.Advance(TimeSpan.FromMinutes(2));
        await host.Ok($"/api/flights/{id}/plan/open");
        await Says("is open at another airline");
        Assert.Equal(0, host.FakeBooking.Created);
    }

    [RuntimeFact]
    public async Task A_page_of_another_shape_is_unreadable_and_nothing_is_pressed()
    {
        using var ui = new UiThread();
        using var folder = new TempFolder(browser: true);
        await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "changed", booksForMe: true);
        var view = await ReadAll(host, "unreadable");
        Assert.Empty(view.GetProperty("flights").EnumerateArray());
        Assert.Empty(host.FakeBooking.Presses);
    }

    [RuntimeFact]
    public async Task A_very_long_list_and_fleet_are_cut_at_what_is_kept()
    {
        using var ui = new UiThread();
        using var folder = new TempFolder(browser: true);
        await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "very-long", booksForMe: true);
        var view = await ReadAll(host, seconds: 300);
        Assert.Equal((1000, true), (view.GetProperty("flights").GetArrayLength(), view.GetProperty("cut").GetBoolean()));
        await Aircraft(host, view);
        view = await Until(host, FleetReady);
        Assert.Equal(300, view.GetProperty("fleet").GetProperty("aircraft").GetArrayLength());
    }

    [RuntimeFact]
    public async Task A_flight_without_a_time_is_kept_apart_from_the_same_callsign_with_one()
    {
        using var ui = new UiThread();
        using var folder = new TempFolder(browser: true);
        await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "no-times", booksForMe: true);
        var view = await ReadAll(host);
        Assert.Equal(["XAMPLE101", "XAMPLE101", "XAMPLE102"], Callsigns(view));
        Assert.Equal("XEXA", view.GetProperty("from").GetString());
        Assert.Equal([false, true, false], view.GetProperty("flights").EnumerateArray()
            .Select(f => f.TryGetProperty("departs", out var d) && d.ValueKind == JsonValueKind.String));
        // The first row: its own aircraft are read, though another row has its callsign.
        await Aircraft(host, view);
        view = await Until(host, FleetReady);
        Assert.Equal(2, view.GetProperty("fleet").GetProperty("aircraft").GetArrayLength());
    }

    [RuntimeFact]
    public async Task A_list_without_a_booking_names_its_airport_and_the_pilot()
    {
        using var ui = new UiThread();
        using var folder = new TempFolder(browser: true);
        await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "no-booking", booksForMe: true);
        var view = await ReadAll(host);
        Assert.Equal(["XAMPLE109"], Callsigns(view));
        Assert.Equal(("XEXA", false, null, true), (view.GetProperty("from").GetString(), view.GetProperty("cut").GetBoolean(), host.Lists.View.Open, host.Lists.Pilot is not null));
    }

    [RuntimeFact]
    public async Task An_open_booking_is_said_with_its_route_and_reading_it_presses_nothing()
    {
        using var ui = new UiThread();
        using var folder = new TempFolder(browser: true);
        await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "open-booking", booksForMe: true);
        var view = await ReadAll(host);
        Assert.Equal(2, view.GetProperty("flights").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, view.GetProperty("from").ValueKind);
        Assert.All(view.GetProperty("flights").EnumerateArray(), f => Assert.Equal(JsonValueKind.Null, f.GetProperty("from").ValueKind));
        var open = view.GetProperty("open");
        Assert.Equal(("XEXA", "XEXC", "Example Coast Airport"),
            (open.GetProperty("from").GetString(), open.GetProperty("to").GetString(), open.GetProperty("listName").GetString()));
        // Security c: two pages were looked at, and nothing on them was clicked.
        Assert.Empty(host.FakeBooking.Presses);
        Assert.Equal(0, host.FakeBooking.Created);
        // The pilot's window opens on the booking, not on the list of additional flights.
        await host.Post("/api/airline/open", new { });
        var until = DateTime.UtcNow.AddSeconds(60);
        while (!host.Log.Any(l => l.StartsWith("vAMSYS window: page")) && DateTime.UtcNow < until) await Task.Delay(100);
        Assert.Equal("vAMSYS window: page another page", host.Log.First(l => l.StartsWith("vAMSYS window: page")));
        Assert.Empty(host.FakeBooking.Presses);
    }

    [RuntimeFact]
    public async Task A_list_without_From_and_zone_says_neither()
    {
        using var ui = new UiThread();
        using var folder = new TempFolder(browser: true);
        await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: "no-from", booksForMe: true);
        var view = await ReadAll(host);
        Assert.Equal(["XAMPLE101", "XAMPLE102"], Callsigns(view));
        Assert.All(view.GetProperty("flights").EnumerateArray(), f => Assert.False(f.TryGetProperty("from", out var v) && v.ValueKind != JsonValueKind.Null));
    }
}
