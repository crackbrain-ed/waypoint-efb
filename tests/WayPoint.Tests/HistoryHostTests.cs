using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http;
using WayPoint.App;
using WayPoint.Core.Network;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The history routes over a real host, on invented answers.</summary>
public sealed class HistoryHostTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();
    public void Dispose() => _folder.Dispose();

    /// <summary>A sim that says nothing, on a clock the test moves.</summary>
    private sealed class StillSource(TimeProvider clock) : ISimSource
    {
        public SimSourceKind Kind => SimSourceKind.Replay;
        public TimeProvider Clock => clock;
        public Task RunAsync(ChannelWriter<SimSignal> sink, CancellationToken ct) => Task.Delay(Timeout.Infinite, ct);
    }

    private async Task<Host> Start(INetworkHistorySource? past = null, Func<IFlightStore, IFlightStore>? wrap = null,
        string fixture = "normal", bool id = true, FlownNetwork? on = null)
    {
        var host = await Host.Start(new StillSource(_clock), "none", folder: _folder, past: past, vatsimHistory: fixture, pastOn: on,
            store: f => wrap?.Invoke(FlightStore.Open(f.Db)) ?? FlightStore.Open(f.Db));
        if (id && (await Get(host, "/api/setup")).Body.GetProperty("vatsimId").ValueKind == JsonValueKind.Null)
            await host.Setup("vatsim", new { value = NetFacts.Cid });
        return host;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Get(Host host, string path)
    {
        using var response = await host.Http.GetAsync(path);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Post(Host host, string path, object? body = null)
    {
        using var response = await host.Http.PostAsJsonAsync(path, body ?? new { });
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    /// <summary>What is brought in says which network it is from. VATSIM's is "VATSIM", as 1.0.12 stored it for every one.</summary>
    [Theory]
    [InlineData(null, "VATSIM")]
    [InlineData("Example Net", "Example Net")]
    public async Task What_is_brought_in_is_kept_with_the_network_it_came_from(string? network, string stored)
    {
        await using var host = await Start(on: network is null ? null : new(OnVatsim.Id, network, TimeSpan.FromSeconds(15)));
        await BringIn(host);
        Assert.Equal([stored], Stored().Select(s => s.Source).Distinct());
        Assert.Equal(4, Stored().Count);
    }

    private static (HttpStatusCode, string?, string?) Refusal((HttpStatusCode Status, JsonElement Body) answer)
    {
        var error = answer.Body.GetProperty("error");
        return (answer.Status, error.GetProperty("code").GetString(), error.GetProperty("message").GetString());
    }

    private static async Task<JsonElement> Settled(Host host)
    {
        for (var i = 0; i < 500; i++)
        {
            var (_, view) = await Get(host, "/api/history");
            if (view.GetProperty("state").GetString() != "reading") return view;
            await Task.Delay(10);
        }
        throw new TimeoutException("The read did not end.");
    }

    private static async Task<JsonElement> Read(Host host)
    {
        Assert.Equal(HttpStatusCode.Accepted, (await Post(host, "/api/history/read")).Status);
        return await Settled(host);
    }

    private static async Task<JsonElement> BringIn(Host host)
    {
        var view = await Read(host);
        var (status, after) = await Post(host, "/api/history/bring-in",
            new { preview = view.GetProperty("preview").GetProperty("stamp").GetString() });
        Assert.Equal(HttpStatusCode.OK, status);
        return after;
    }

    private static int Int(JsonElement view, string part, string name) => view.GetProperty(part).GetProperty(name).GetInt32();

    private async Task<string> Version(Host host) => (await Get(host, "/api/setup")).Body.GetProperty("version").GetString()!;

    private List<ImportedSession> Stored()
    {
        using var store = FlightStore.Open(_folder.Db);
        return store.LoadImported("replay").ToList();
    }

    [Fact]
    public async Task Nothing_is_read_until_the_press()
    {
        await using var host = await Start();
        foreach (var path in new[] { "/api/history", "/api/insights", "/api/setup", "/api/state" })
            Assert.Equal(HttpStatusCode.OK, (await Get(host, path)).Status);
        await host.PollNetwork();
        await host.PollLocal();

        Assert.Empty(host.Vatsim.Reads);
        await Read(host);
        Assert.Equal(["history-filings", "stats", "history"], host.Vatsim.Reads.Select(r => r.Kind));
    }

    [Fact]
    public async Task A_preview_stores_nothing()
    {
        await using var host = await Start();

        var view = await Read(host);

        Assert.Equal(("preview", JsonValueKind.Null), (view.GetProperty("state").GetString(), view.GetProperty("kept").ValueKind));
        Assert.Equal((4, 4, 3, 1, 1), (Int(view, "preview", "sessions"), Int(view, "preview", "new"), Int(view, "preview", "withRoute"),
            Int(view, "preview", "controllers"), Int(view, "preview", "unfinished")));
        Assert.Equal(230.4, view.GetProperty("preview").GetProperty("pilotHours").GetDouble());
        Assert.Equal(JsonValueKind.Null, view.GetProperty("preview").GetProperty("incomplete").ValueKind);
        Assert.Empty(Stored());
    }

    [Fact]
    public async Task The_second_press_stores_it_once_and_it_counts_and_can_be_removed()
    {
        await using var host = await Start();

        var after = await BringIn(host);

        Assert.Equal((4, 4, "idle"), (after.GetProperty("added").GetInt32(), Int(after, "kept", "sessions"), after.GetProperty("state").GetString()));
        Assert.Equal(4, (await Get(host, "/api/insights")).Body.GetProperty("imported").GetProperty("sessions").GetInt32());

        _clock.Advance(TimeSpan.FromSeconds(30));
        var again = await Read(host);
        Assert.Equal((4, 0, 0), (Int(again, "preview", "sessions"), Int(again, "preview", "new"), Int(again, "preview", "gainRoute")));

        var (status, removed) = await Post(host, "/api/history/remove");
        Assert.Equal((HttpStatusCode.OK, JsonValueKind.Null), (status, removed.GetProperty("kept").ValueKind));
        // The held preview is counted against what is stored now.
        Assert.Equal(4, Int(removed, "preview", "new"));
        Assert.Empty(Stored());
    }

    [Fact]
    public async Task A_restart_forgets_the_preview_and_keeps_what_was_brought_in()
    {
        {
            await using var host = await Start();
            await BringIn(host);
            _clock.Advance(TimeSpan.FromSeconds(30));
            await Read(host);
        }
        await using var again = await Start();
        var (_, view) = await Get(again, "/api/history");
        Assert.Equal(("idle", 4), (view.GetProperty("state").GetString(), Int(view, "kept", "sessions")));
    }

    [Fact]
    public async Task A_second_read_fills_the_routes()
    {
        var past = new HandHistory().With(3);
        past.Filings.AddRange(Enumerable.Range(1, 3).Select(n => new HistoryFiling(n.ToString(), "XAMPLE1", "XEXA", "XEXB", T0.AddDays(-n))));
        past.Fails["filings"] = NoAnswerReason.Timeout;
        await using var host = await Start(past);
        Assert.Equal("VATSIM's flight plans were not read, so no session has a route yet.",
            (await Read(host)).GetProperty("preview").GetProperty("incomplete").GetString());
        await BringIn0(host);

        past.Fails.Clear();
        _clock.Advance(TimeSpan.FromSeconds(30));
        var view = await Read(host);

        Assert.Equal((0, 3), (Int(view, "preview", "new"), Int(view, "preview", "gainRoute")));
        await Post(host, "/api/history/bring-in", new { preview = view.GetProperty("preview").GetProperty("stamp").GetString() });
        Assert.All(Stored(), s => Assert.Equal("XEXA", s.Session.From));
    }

    private static async Task BringIn0(Host host)
    {
        var (_, view) = await Get(host, "/api/history");
        await Post(host, "/api/history/bring-in", new { preview = view.GetProperty("preview").GetProperty("stamp").GetString() });
    }

    [Theory]
    [InlineData(NoAnswerReason.Refused, "VATSIM refused the reading. Try again later.")]
    [InlineData(NoAnswerReason.Unreachable, "No connection to VATSIM. If your internet works, try again later.")]
    [InlineData(NoAnswerReason.BadAnswer, "VATSIM's answer was not read. Correct your VATSIM ID in Settings, Accounts if it is wrong.")]
    public async Task A_read_with_no_session_fails_with_a_sentence(NoAnswerReason why, string sentence)
    {
        var past = new HandHistory().With(3);
        past.Fails["history:0"] = why;
        await using var host = await Start(past);

        var view = await Read(host);

        Assert.Equal(("failed", sentence), (view.GetProperty("state").GetString(), view.GetProperty("problem").GetString()));
    }

    [Fact]
    public async Task At_a_limit_the_reading_says_whose_it_is_and_from_when()
    {
        var past = new HandHistory { Held = new(WayPoint.Core.Outside.OutsideWhy.Count, DateTimeOffset.UtcNow.AddHours(1), TimeSpan.FromHours(1), "Invented limit.") }.With(3);
        past.Fails["history:0"] = NoAnswerReason.Refused;
        await using var host = await Start(past);
        var view = await Read(host);
        Assert.Equal(("failed", "Invented limit."), (view.GetProperty("state").GetString(), view.GetProperty("problem").GetString()));
    }

    [Fact]
    public async Task A_read_cut_short_offers_what_came_and_says_why()
    {
        await using var host = await Start(fixture: "refused");

        var view = await Read(host);

        Assert.Equal("This is not all of it: VATSIM refused after 100 of 240 sessions. Bringing in again later adds the rest.",
            view.GetProperty("preview").GetProperty("incomplete").GetString());
    }

    [Fact]
    public async Task A_very_long_history_is_read_and_brought_in()
    {
        await using var host = await Start(fixture: "very-long");

        var after = await BringIn(host);

        Assert.Equal(5000, after.GetProperty("added").GetInt32());
    }

    [Fact]
    public async Task Each_refusal_says_its_own()
    {
        var past = new HandHistory().With(1);
        await using var host = await Start(past, id: false);
        Assert.Equal((HttpStatusCode.Conflict, "history-no-id", "Save your VATSIM ID in Settings, Accounts first."),
            Refusal(await Post(host, "/api/history/read")));
        await host.Setup("vatsim", new { value = NetFacts.Cid });
        Assert.Equal((HttpStatusCode.Conflict, "history-changed", "That preview is no longer current. Nothing was brought in: look again."),
            Refusal(await Post(host, "/api/history/bring-in", new { preview = "old" })));

        past.Hangs = "history:0";
        await Post(host, "/api/history/read");
        Assert.Equal((HttpStatusCode.Conflict, "history-running", "wayPoint is already reading your VATSIM history."),
            Refusal(await Post(host, "/api/history/read")));
        var (_, dropped) = await Post(host, "/api/history/drop");
        Assert.Equal("idle", dropped.GetProperty("state").GetString());
        Assert.Equal((HttpStatusCode.Conflict, "history-wait", "wayPoint waits between two reads of VATSIM. Try again in a few minutes."),
            Refusal(await Post(host, "/api/history/read")));
        Assert.Equal((HttpStatusCode.BadRequest, "bad-request", "wayPoint didn't understand that. Nothing was changed."),
            Refusal(await Post(host, "/api/setup/vatsim", new { value = "9000002", version = await Version(host), history = "x" })));
    }

    /// <summary>A refusal that names a network names the one that was asked.</summary>
    [Fact]
    public void A_refusal_names_the_network_that_was_asked()
    {
        static string Of(HistoryResult result, string network) => JsonSerializer.Serialize(((IValueHttpResult)HistoryRoutes.Refusal(result, network)).Value);
        var named = Enum.GetValues<HistoryResult>().Where(r => r != HistoryResult.Ok).Where(r => Of(r, "Example Net").Contains("Example Net")).ToList();
        Assert.Equal([HistoryResult.NotInUse, HistoryResult.NoId, HistoryResult.Running, HistoryResult.Wait, HistoryResult.Question, HistoryResult.NotRemoved], named.Order());
        Assert.All(Enum.GetValues<HistoryResult>(), r => Assert.Equal(Of(r, "VATSIM"), Of(r, "Example Net").Replace("Example Net", "VATSIM")));
    }

    [Fact]
    public async Task An_old_preview_is_refused()
    {
        await using var host = await Start();
        var first = (await Read(host)).GetProperty("preview").GetProperty("stamp").GetString();
        _clock.Advance(TimeSpan.FromSeconds(30));
        await Read(host);

        Assert.Equal("history-changed", Refusal(await Post(host, "/api/history/bring-in", new { preview = first })).Item2);
        Assert.Empty(Stored());
    }

    [Fact]
    public async Task An_id_changed_after_the_read_refuses_the_preview()
    {
        await using var host = await Start();
        var stamp = (await Read(host)).GetProperty("preview").GetProperty("stamp").GetString();
        await host.Setup("vatsim", new { value = "9000002" });

        Assert.Equal("history-changed", Refusal(await Post(host, "/api/history/bring-in", new { preview = stamp })).Item2);
        Assert.Equal("idle", (await Get(host, "/api/history")).Body.GetProperty("state").GetString());
        Assert.Empty(Stored());
    }

    [Fact]
    public async Task A_changed_id_stops_a_running_read()
    {
        var past = new HandHistory().With(1);
        past.Hangs = "history:0";
        await using var host = await Start(past);
        await Post(host, "/api/history/read");

        await host.Setup("vatsim", new { value = "9000002" });

        Assert.Equal("idle", (await Get(host, "/api/history")).Body.GetProperty("state").GetString());
    }

    [Theory]
    [InlineData("vatsim", "9000002", "keep", "9000002", 4)]
    [InlineData("vatsim", "9000002", "remove", "9000002", 0)]
    [InlineData("vatsim/skip", null, "keep", null, 4)]
    [InlineData("vatsim/skip", null, "remove", null, 0)]
    public async Task Changing_the_id_asks_and_then_does_as_told(string route, string? value, string choice, string? saved, int left)
    {
        await using var host = await Start();
        await BringIn(host);
        var version = await Version(host);

        Assert.Equal((HttpStatusCode.Conflict, "history-question", "Your imported VATSIM history is still here. Choose what happens to it."),
            Refusal(await Post(host, "/api/setup/" + route, new { value, version })));
        Assert.Equal((NetFacts.Cid, 4), ((await Get(host, "/api/setup")).Body.GetProperty("vatsimId").GetString(), Stored().Count));

        var (status, view) = await Post(host, "/api/setup/" + route, new { value, version, history = choice });
        Assert.Equal((HttpStatusCode.OK, saved, left), (status, view.GetProperty("vatsimId").GetString(), Stored().Count));
    }

    [Fact]
    public async Task Changing_the_id_to_the_same_one_or_without_rows_asks_nothing()
    {
        await using var host = await Start();
        Assert.Equal(HttpStatusCode.OK, (await Post(host, "/api/setup/vatsim", new { value = "9000002", version = await Version(host) })).Status);
        await BringIn(host);
        Assert.Equal(HttpStatusCode.OK, (await Post(host, "/api/setup/vatsim", new { value = "9000002", version = await Version(host) })).Status);
        Assert.Equal("bad-vatsim-id", Refusal(await Post(host, "/api/setup/vatsim", new { value = "x", version = await Version(host) })).Item2);
    }

    [Fact]
    public async Task A_stale_setup_version_removes_nothing()
    {
        await using var host = await Start();
        await BringIn(host);

        Assert.Equal("setup-changed",
            Refusal(await Post(host, "/api/setup/vatsim", new { value = "9000002", version = "old", history = "remove" })).Item2);

        Assert.Equal((NetFacts.Cid, 4), ((await Get(host, "/api/setup")).Body.GetProperty("vatsimId").GetString(), Stored().Count));
    }

    private sealed class Locked(IFlightStore inner) : Wrapped(inner)
    {
        public bool Reads, Writes;
        private static StoreException No() => new("store-unavailable", "no");
        public override IReadOnlyList<ImportedSession> LoadImported(string origin) => Reads ? throw No() : base.LoadImported(origin);
        public override int SaveImported(string origin, string source, IReadOnlyList<HistorySession> sessions, DateTimeOffset at) =>
            Writes ? throw No() : base.SaveImported(origin, source, sessions, at);
        public override int RemoveImported(string origin) => Writes ? throw No() : base.RemoveImported(origin);
    }

    [Fact]
    public async Task A_file_that_cant_be_read_or_written_says_so_and_keeps_the_preview()
    {
        Locked file = null!;
        await using var host = await Start(wrap: inner => file = new Locked(inner));
        await BringIn(host);
        _clock.Advance(TimeSpan.FromSeconds(30));
        var stamp = (await Read(host)).GetProperty("preview").GetProperty("stamp").GetString();

        file.Writes = true;
        var cantSave = (HttpStatusCode.ServiceUnavailable, "store-unavailable", "wayPoint can't save that. Nothing was changed.");
        Assert.Equal(cantSave, Refusal(await Post(host, "/api/history/bring-in", new { preview = stamp })));
        Assert.Equal(cantSave, Refusal(await Post(host, "/api/history/remove")));
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "history-not-removed",
                "Your VATSIM ID is saved, but the imported history couldn't be removed. Remove it in the Logbook, on Flights."),
            Refusal(await Post(host, "/api/setup/vatsim", new { value = "9000002", version = await Version(host), history = "remove" })));
        Assert.Equal("9000002", (await Get(host, "/api/setup")).Body.GetProperty("vatsimId").GetString());

        file.Reads = true;
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "store-unavailable", "Your flights file was not read."),
            Refusal(await Get(host, "/api/history")));
        // A file that can't be read asks no question: the rows stay.
        Assert.Equal(HttpStatusCode.OK, (await Post(host, "/api/setup/vatsim", new { value = "9000003", version = await Version(host) })).Status);
    }

    [Fact]
    public async Task The_id_is_in_no_log_line()
    {
        await using var host = await Start();
        await BringIn(host);
        await Post(host, "/api/history/remove");

        Assert.Contains(host.Log, l => l.Contains("brought in"));
        Assert.Contains(host.Log, l => l.Contains("removed"));
        Assert.DoesNotContain(host.Log, l => l.Contains(NetFacts.Cid) || l.Contains("vatsim.net"));
    }

    [Fact]
    public async Task The_program_stops_during_a_read_and_stores_nothing()
    {
        var past = new HandHistory().With(1);
        past.Hangs = "history:0";
        {
            await using var host = await Start(past);
            await Post(host, "/api/history/read");
        }
        Assert.Empty(Stored());
    }
}
