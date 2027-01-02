using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using static WayPoint.Tests.YoungListsTests;

namespace WayPoint.Tests;

public sealed class KeptListsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private string Kept => Path.Combine(_folder.Path, "replay", "vamsys-lists.json");
    private async Task Before(Func<Evening, Task>? more = null) { await using var e = await Evening.Open(_folder); await e.Fly(); await (more?.Invoke(e) ?? Task.CompletedTask); }
    private static async Task Read(Evening e, string at) { e.At = at; await e.Host.Post("/api/airline/read", new { again = true }); await e.Settle(); }
    private static async Task To(Evening e, string icao) => await (await e.Host.Command((s, _) => { s.MovedBefore(new(icao, e.Source.Hand.GetUtcNow())); return e.Host; })).Round();
    private static async Task<(bool Kept, string From, int Flights, string At)> Held(Evening e)
    {
        var lists = await e.Lists();
        return (lists.TryGetProperty("kept", out var kept) && kept.GetBoolean(), lists.GetProperty("from").GetString() ?? "", lists.GetProperty("flights").GetArrayLength(), lists.GetProperty("at").GetString()!);
    }

    private static bool SaysNone(JsonElement state) => state.TryGetProperty("found", out var found) && found.TryGetProperty("noBooking", out _);
    private string[] Airports() => [.. JsonNode.Parse(File.ReadAllText(Kept))!["airports"]!.AsArray().Select(a => (string)a!["icao"]!)];

    [Theory]
    [InlineData("nothing", 30, 0), InlineData("nothing", 61, 1), InlineData("nothing", 3 * 24 * 60, 1), InlineData("a flight was cancelled", 30, 1)]
    public async Task At_the_start_the_kept_flights_are_there_with_their_time_and_only_old_ones_are_looked_behind(string since, int minutes, int readings)
    {
        await Before(since == "nothing" ? null : async e => { await e.Later(1); await e.Host.Ok($"/api/flights/{await e.Dispatch()}/cancel"); });
        await using var e = await Evening.Open(_folder, minutes);
        Assert.Equal((true, "XEXA", 1, "none"), await Held(e));
        var (lists, now) = (await e.Lists(), e.Source.Hand.GetUtcNow());
        // The two clocks of the test are some looks apart.
        Assert.InRange(now - lists.GetProperty("readAt").GetDateTimeOffset(), TimeSpan.FromMinutes(minutes - 1), TimeSpan.FromMinutes(minutes));
        // Whose they are is told, and not that the pilot has that airline now.
        Assert.Equal(("Example Air", null), (lists.GetProperty("keptAirline").GetString(), lists.GetProperty("airline").GetProperty("name").GetString()));
        Assert.Equal(now.Date, lists.GetProperty("flights")[0].GetProperty("scheduledAt").GetDateTimeOffset().Date);
        await e.Fly();
        await e.Fly();
        Assert.Equal((readings == 0, readings), ((await Held(e)).Kept, e.Readings));
    }

    [Fact]
    public async Task A_kept_list_says_nothing_of_a_booking_or_of_where_the_pilot_is_and_Dispatch_reads_first()
    {
        await Before();
        await using var e = await Evening.Open(_folder, 2);
        e.Booked = true;
        await e.Fly();
        var state = await e.Host.State();
        Assert.Equal((0, false, "notKnown"), (e.Readings, SaysNone(state), FoundHostTests.Site.Bookings(state)));
        var (status, answer) = await e.Host.Post("/api/airline/jumpseat", new { icao = "XEXC", notThrough = false });
        Assert.Equal((HttpStatusCode.Conflict, "no-airport"), (status, answer.Code()));
        await e.Host.Ok("/api/flights", FoundHostTests.Dispatch);
        state = await e.Host.State();
        Assert.Equal((1, false, false), (e.Readings, SaysNone(state), FoundHostTests.Site.Flies(state)));
        await e.Within(s => FoundHostTests.Site.Question(s) is not null);
        Assert.All(e.Pages.Windows, w => Assert.Empty(w.Pressed));
    }

    [Fact]
    public async Task The_file_holds_the_flights_as_the_page_had_them_and_nothing_of_the_pilot()
    {
        await Before(async e =>
        {
            Assert.Equal(2, (await e.Lists()).GetProperty("airline").GetProperty("list").GetArrayLength());
            Assert.DoesNotContain(e.Host.Log, l => l.Contains("XEXB") || l.Contains("XMP12") || l.Contains("Example Air"));
        });
        var file = JsonNode.Parse(await File.ReadAllTextAsync(Kept))!;
        file["airports"]![0]!["readAt"] = "then";
        Assert.Equal("""{"version":1,"host":"airline.example","airline":"Example Air","airports":[{"icao":"XEXA","readAt":"then","cut":false,"rows":[{"to":"XEXB","from":"XEXA","flight":"XMP12","operator":"Example Air","types":"XTWN","departs":"10:05","arrives":"12:05","duration":"2:00","days":"Daily","zones":["UTC"]}]}]}""", file.ToJsonString());
    }

    [Theory]
    [InlineData("a booking is open"), InlineData("flights from two airports"), InlineData("longer than wayPoint reads")]
    public async Task A_list_that_is_not_that_of_one_airport_is_not_kept(string why)
    {
        await using var e = await Evening.Open(_folder);
        e.Booked = why == "a booking is open";
        if (why == "flights from two airports") e.Otherwise = page => page["rows"]!.AsArray().Add(JsonSerializer.SerializeToNode(Row("XEXC", "Daily", from: "XEXD")));
        if (why == "longer than wayPoint reads") e.Otherwise = page =>
        {
            var turned = e.Pages.Windows.Where(w => w.Request.OnlyTurnsPages).Sum(w => JumpseatRoutesTests.Airline.Count(w, "next!"));
            (page["more"], page["mark"]) = (true, $"{turned}");
            page["rows"] = new JsonArray([.. Enumerable.Range(0, 200).Select(i => { var row = JsonSerializer.SerializeToNode(Row("XEXB", "Daily"))!; row["flight"] = $"XMP{turned * 200 + i}"; return row; })]);
        };
        await e.Fly();
        var lists = await e.Lists();
        Assert.Equal(("ready", why == "longer than wayPoint reads", false), (lists.GetProperty("at").GetString(), lists.GetProperty("cut").GetBoolean(), File.Exists(Kept)));
    }

    [Theory]
    [InlineData("signed out"), InlineData("another address"), InlineData("the airline was changed elsewhere"), InlineData("the pilot presses to choose another airline")]
    public async Task Once_it_may_be_another_pilots_or_airlines_nothing_kept_is_left(string how)
    {
        await Before();
        await using var e = await Evening.Open(_folder, 61);
        Assert.Equal((true, "XEXA", 1, "none"), await Held(e));
        e.SignedOut = how == "signed out";
        if (how == "the airline was changed elsewhere") e.Otherwise = page => page["changed"] = true;
        if (how == "another address") await e.Host.Setup("airline", new { value = "another.example" });
        else if (how == "the pilot presses to choose another airline") await e.Host.Post("/api/airline/choose", new { });
        else await e.Host.Post("/api/airline/read", new { again = false });
        Assert.True(await e.Pages.Clock.Until(() => Task.FromResult(!File.Exists(Kept)), 30));
        await e.Host.Round();
        Assert.StartsWith("(False, , 0,", $"{await Held(e)}");
    }

    [Theory]
    [InlineData("switched", "XEXC"), InlineData("another pilot", "XEXC"), InlineData("the switch was cut short after its press", "")]
    public async Task What_was_read_before_a_switch_or_as_another_pilot_goes_from_the_file(string how, string left)
    {
        await using var e = await Evening.Open(_folder);
        await e.Fly();
        Assert.Equal(["XEXA"], Airports());
        e.At = "XEXC";
        bool Picked() => e.Pages.Windows.Any(w => JumpseatRoutesTests.Airline.Count(w, "pick!") > 0);
        e.Otherwise = page => (page["done"], page["pilot"]) = (true, how == "another pilot" ? "EXC0002" : Picked() ? "EXB0001" : "EXA0000");
        if (how == "another pilot") await e.Host.Post("/api/airline/read", new { again = true });
        else await e.Host.Post("/api/airline/switch", new { id = "902", name = "Sample Air" });
        if (left == "") { Assert.True(await e.Pages.Clock.Until(() => Task.FromResult(Picked()), 60)); await e.Host.Round(); e.Host.Lists.Stop(); }
        Assert.True(await e.Pages.Clock.Until(async () => { await e.Host.Round(); return (File.Exists(Kept) ? string.Join(' ', Airports()) : "") == left; }, 60), string.Join('\n', e.Host.Log));
    }

    private string[] OnDisk() => [.. Directory.EnumerateFiles(Path.GetDirectoryName(Kept)!, "vamsys-lists.json*").Select(f => Path.GetFileName(f))];

    [Theory]
    [InlineData(false), InlineData(true)]
    public async Task A_file_that_another_program_holds_is_shown_no_more_and_goes_once_it_is_let_go(bool restart)
    {
        await Before();
        var e = await Evening.Open(_folder, 61);
        try
        {
            using (File.Open(Kept, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                e.SignedOut = true;
                await e.Host.Post("/api/airline/read", new { again = false });
                Assert.True(await e.Pages.Clock.Until(() => Task.FromResult(OnDisk().Length == 2), 30));
                if (restart)
                {
                    await e.DisposeAsync();
                    e = await Evening.Open(_folder, 62);
                }
                await e.Host.Round();
                var (kept, _, flights, _) = await Held(e);
                Assert.Equal((false, 0, 2), (kept, flights, OnDisk().Length));
            }
            await e.Host.Round();
            await e.Host.Round();
            Assert.Empty(OnDisk());
        }
        finally { await e.DisposeAsync(); }
    }

    [Theory]
    [InlineData(false), InlineData(true)]
    public void While_a_file_that_is_to_go_is_held_nothing_of_it_is_given_and_the_next_list_is_kept_after_it(bool restart)
    {
        AirlineListsFile New() => new(_folder.Path, "vamsys", _ => { });
        KeptList Of(string icao) => new(icao, Support.At(0), false, [new("XEXZ", icao, null, null, null, null, null, null, null, [])]);
        string[] Left() => [.. Directory.EnumerateFiles(_folder.Path).Select(f => Path.GetFileName(f))];
        var (file, path) = (New(), Path.Combine(_folder.Path, "vamsys-lists.json"));
        file.Keep("airline.example", "Example Air", Of("XEXA"));
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            file.Drop();
            if (restart) file = New();
            Assert.Null(file.Load("airline.example", "XEXA"));
            file.Keep("airline.example", "Sample Air", Of("XEXB"));
            Assert.Null(file.Load("airline.example", "XEXB"));
        }
        file.Keep("airline.example", "Sample Air", Of("XEXB"));
        Assert.Equal((null, "Sample Air"), (file.Load("airline.example", "XEXA"), file.Load("airline.example", "XEXB")?.Airline));
        Assert.Equal(["vamsys-lists.json"], Left());
        // Held by one that can't be read either: whose it is, is not known.
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) file.Keep("airline.example", "Example Air", null);
        Assert.Null(file.Load("airline.example", "XEXB"));
        Assert.Empty(Left());
    }

    [Fact]
    public async Task An_airline_changed_while_wayPoint_was_closed_leaves_nothing_of_the_last_one_also_with_a_booking_open()
    {
        await Before();
        await using var e = await Evening.Open(_folder, 61);
        e.Booked = true;
        e.Otherwise = page => (page["pilot"], page["rows"]![0]!["operator"]) = ("EXB0001", "Sample Air");
        await e.Fly();
        Assert.Equal(((false, "XEXA", 1, "ready"), false), (await Held(e), File.Exists(Kept)));
    }

    [Theory]
    [InlineData("cut off in the middle", false), InlineData("of a version to come", false), InlineData("2,000 flights", false), InlineData("read in time to come", true)]
    [InlineData("a text longer than a page's", false), InlineData("another airline's address", false), InlineData("a flight from another airport", false)]
    public async Task A_file_that_can_not_be_believed_is_passed_over_and_the_airline_is_read_as_without_one(string how, bool stays)
    {
        await Before();
        var text = await File.ReadAllTextAsync(Kept);
        var file = JsonNode.Parse(text)!;
        var rows = file["airports"]![0]!["rows"]!.AsArray();
        if (how == "of a version to come") file["version"] = 2;
        if (how == "2,000 flights") for (var i = 1; i < 2000; i++) rows.Add(rows[0]!.DeepClone());
        if (how == "a text longer than a page's") rows[0]!["operator"] = new string('x', 61);
        if (how == "another airline's address") file["host"] = "another.example";
        if (how == "a flight from another airport") rows[0]!["from"] = "XEXD";
        if (how == "read in time to come") file["airports"]![0]!["readAt"] = "2099-01-01T00:00:00+00:00";
        await File.WriteAllTextAsync(Kept, how == "cut off in the middle" ? text[..(text.Length / 2)] : file.ToJsonString());
        await using var e = await Evening.Open(_folder, 5);
        Assert.Equal(((false, "", 0, "none"), stays), (await Held(e), File.Exists(Kept)));
        await e.Fly();
        Assert.Equal((false, "XEXA", 1, "ready"), await Held(e));
        Assert.Equal((1, text.Length), (e.Readings, (await File.ReadAllTextAsync(Kept)).Length));
    }

    [Theory]
    [InlineData("down"), InlineData("limit")]
    public async Task A_site_that_can_not_be_read_leaves_the_file_and_the_kept_flights_with_the_reason(string why)
    {
        await Before();
        var before = await File.ReadAllTextAsync(Kept);
        await using var e = await Evening.Open(_folder, 61);
        if (why == "down") e.Pages.Down = true;
        else e.Pages.Limit = OutsideHold.Refused("vAMSYS", e.Pages.Clock.GetUtcNow().AddMinutes(5), e.Pages.Clock.GetUtcNow());
        var (status, answer) = await e.Host.Post("/api/airline/read", new { again = false });
        await e.Settle();
        var (kept, from, flights, at) = await Held(e);
        Assert.Equal((true, "XEXA", 1, before), (kept, from, flights, await File.ReadAllTextAsync(Kept)));
        if (why == "limit") Assert.Equal((HttpStatusCode.Conflict, "too-early", "none"), (status, answer.Code(), at));
        else Assert.StartsWith("vAMSYS has a fault.", (await e.Lists()).GetProperty("limit").GetString());
    }

    [Fact]
    public async Task The_kept_flights_are_those_of_where_the_pilot_is_and_Fly_in_front_is_looked_behind_once()
    {
        await Before(e => Read(e, "XEXC"));
        Assert.Equal(["XEXC", "XEXA"], Airports());
        await using var e = await Evening.Open(_folder, 5);
        await e.Fly();
        Assert.Equal(((true, "XEXC", 1, "none"), 0), (await Held(e), e.Readings));
        await Read(e, "XEXC");
        e.Host.Lists.Happened();
        await To(e, "XEXA");
        Assert.Equal((true, "XEXA", 1, "none"), await Held(e));
        await e.Host.Post("/api/airline/read", new { again = true });
        Assert.True(e.Host.Lists.Busy);
        e.Host.Lists.Stop();
        await e.Host.Round();
        Assert.Equal(((true, "XEXA", 1, "none"), 2), (await Held(e), e.Readings));
        e.Host.Hub.Subscribe();
        // None is kept for there. The airline still has the pilot where they were: that is what is read, and no kept one takes its place.
        await To(e, "XEXD");
        await e.Settle();
        await To(e, "XEXA");
        await e.Settle();
        Assert.Equal(((false, "XEXC", 1, "ready"), 3), (await Held(e), e.Readings));
    }

    [Fact]
    public async Task Where_a_jumpseat_went_gives_way_to_a_later_reading_that_names_another_airport()
    {
        await Before(async e => { await To(e, "XEXC"); await Read(e, "XEXC"); });
        await using var e = await Evening.Open(_folder, 61);
        Task<string?> Moved() => e.Host.Command((s, _) => s.LastMoved?.To);
        Assert.Equal("XEXC", await Moved());
        await Read(e, "XEXD");
        Assert.Equal((null, "XEXD"), (await Moved(), (await Held(e)).From));
        Assert.DoesNotContain("XEXC", await File.ReadAllTextAsync(Kept.Replace("vamsys-lists", "vamsys-airport")));
    }

    [Fact]
    public void Eight_airports_are_kept_and_the_one_read_longest_ago_goes()
    {
        AirlineListsFile file = new(_folder.Path, "vamsys", Assert.Fail);
        string?[] Held(params string[] of) => [.. of.Select(icao => file.Load("airline.example", icao)?.Icao)];
        KeptList Of(int i) => new($"XEX{(char)('A' + i)}", Support.At(i), false, [new("XEXZ", $"XEX{(char)('A' + i)}", null, null, null, null, null, null, null, [])]);
        for (var i = 0; i < 9; i++) file.Keep("airline.example", "Example Air", Of(i));
        Assert.Equal([null, "XEXB", "XEXI"], Held("XEXA", "XEXB", "XEXI"));
        file.Keep("airline.example", "Example Air", Of(8) with { Rows = [] });
        Assert.Equal(["XEXB", null], Held("XEXB", "XEXI"));
    }

    [Theory]
    [InlineData(true), InlineData(false)]
    public async Task After_a_restart_the_kept_flights_of_before_a_jumpseat_are_not_shown_and_it_goes_with_the_airline(bool settled)
    {
        await using (var first = await JumpseatRoutesTests.Airline.Open(_folder))
        {
            first.Works = settled;
            await first.Begin();
            await (settled ? first.Until("done") : first.For(() => Task.FromResult(first.Submits == 1 ? "pressed" : null), "pressed"));
        }
        await using var a = await JumpseatRoutesTests.Airline.Open(_folder, read: false, later: 5);
        Assert.Equal(settled ? ("noWayBack", "XEXA") : ("placeUnknown", null), await a.NextFrom());
        Assert.Equal((settled ? "XEXA" : null, 0), (a.Host.Lists.View.From, a.Pages.Windows.Count));
        await a.Host.Setup("airline", new { value = "another.example" });
        Assert.Equal(("noFlight", null), await a.NextFrom());
    }

    [Fact]
    public void The_airports_file_of_the_version_before_is_read_and_ours_is_read_there()
    {
        AirlineAirportFile file = new(_folder.Path, "vamsys", _ => { });
        var (path, site) = (Path.Combine(_folder.Path, "vamsys-airport.json"), WayPoint.Core.Setup.AirlineSite.Parse("airline.example")!);
        File.WriteAllText(path, """{"host":"airline.example","icao":"XEXA","at":"2026-06-10T10:00:00+00:00"}""");
        Assert.Equal(("XEXA", null), (file.Load(site)!.Value.Airport.Icao, file.Load(site)!.Value.Moved));
        file.Save(site, new("XEXB", Support.T0), new("XEXC", Support.T0));
        Assert.Equal("XEXC", file.Load(site)!.Value.Moved!.To);
        Assert.StartsWith("""{"host":"airline.example","icao":"XEXB","at":"2026-""", File.ReadAllText(path));
    }
}
