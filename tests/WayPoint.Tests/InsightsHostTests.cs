using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using WayPoint.Core.Recording;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The Insights routes over a real host: the view, every refusal and what survives a restart.</summary>
public sealed class InsightsHostTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private Task<Host> Start(int flights, Func<IFlightStore, IFlightStore>? wrap = null)
    {
        using (var store = FlightStore.Open(_folder.Db))
            for (var day = flights; day >= 1; day--)
                if (store.Load("f" + day) is null) DebriefSessionTests.Store(store, "f" + day, day, source: "replay");
        return Host.Start(new QuietSource(), "none", folder: new TempFolder(),
            store: _ => wrap?.Invoke(FlightStore.Open(_folder.Db)) ?? FlightStore.Open(_folder.Db));
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Post(Host host, string path, object? body)
    {
        using var response = body is string raw
            ? await host.Http.PostAsync(path, new StringContent(raw, Encoding.UTF8, "application/json"))
            : await host.Http.PostAsJsonAsync(path, body);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    private static async Task<JsonElement> View(Host host) => await host.Http.GetFromJsonAsync<JsonElement>("/api/insights");

    [Fact]
    public async Task The_view_holds_every_page()
    {
        await using var host = await Start(12);
        var view = await View(host);
        Assert.Equal(("insights 1", "draft 1", 12), (view.GetProperty("method").GetString(),
            view.GetProperty("scoreMethod").GetString(), view.GetProperty("flights").GetInt32()));
        foreach (var name in new[] { "now", "unreadable", "through", "band", "home", "you", "types", "airports", "evenings", "logbook", "coaching" })
            Assert.True(view.TryGetProperty(name, out _), name);
        Assert.Equal("f1", view.GetProperty("logbook")[0].GetProperty("id").GetString());
        Assert.False(view.GetProperty("coaching").GetProperty("open").GetBoolean());
    }

    public static TheoryData<string, object?, int, int, string, string> Refusals() => new()
    {
        { "goals", new { goals = new[] { new { id = "aiming" } }, version = "" }, 20, 400, "bad-goal", "Pick one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "stable" }, new { id = "stable" } }, version = "" }, 20, 400, "bad-goal", "Pick one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "stable" }, new { id = "descent" }, new { id = "pushback" } }, version = "" }, 20, 400, "bad-goal", "Pick one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "rate" } }, version = "" }, 20, 400, "bad-goal", "Pick one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "rate", from = 0, to = 100 } }, version = "" }, 20, 400, "bad-goal", "Pick one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "stable" } }, version = "" }, 19, 409, "goals-not-yet", "Goals start after 20 flights." },
        { "goals", new { goals = new[] { new { id = "stable" } }, version = "old" }, 20, 409, "coaching-changed", "Your goals have changed since this page showed them. Nothing was saved: check them and try again." },
        { "mutes", new { topic = "inBand", forGood = true }, 20, 400, "bad-topic", "wayPoint doesn't know that note. Nothing was changed." },
        { "mutes/remove", new { topic = "nothing" }, 20, 400, "bad-topic", "wayPoint doesn't know that note. Nothing was changed." },
        { "mutes", new { topic = "slowEarlier" }, 20, 400, "bad-request", "wayPoint didn't understand that. Nothing was changed." },
        { "goals", "{ nonsense", 20, 400, "bad-request", "wayPoint didn't understand that. Nothing was changed." },
        { "goals", "{\"goals\":[null],\"version\":\"\"}", 20, 400, "bad-request", "wayPoint didn't understand that. Nothing was changed." },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task A_refused_goal_changes_nothing(string path, object? body, int flights, int status, string code, string message)
    {
        using (var store = FlightStore.Open(_folder.Db))
        {
            store.SaveCoaching("goal", [new("goal", "pushback", At(0), null, null, null)]);
            store.SaveCoaching("mute", [new("mute", "descentLate", At(0), null, null, null)]);
        }
        await using var host = await Start(flights);
        using var file = FlightStore.Open(_folder.Db);
        var before = file.LoadCoaching();

        var (got, answer) = await Post(host, "/api/insights/" + path, body);
        var error = answer.GetProperty("error");
        Assert.Equal(((HttpStatusCode)status, code, message), (got, error.GetProperty("code").GetString(), error.GetProperty("message").GetString()));
        Assert.Equal(before, file.LoadCoaching());
    }

    [Fact]
    public async Task Goals_are_saved_against_the_version_shown_and_survive_a_restart()
    {
        object Choice(string version) => new { goals = new object[] { new { id = "rate", from = 100, to = 250 }, new { id = "stable" } }, version };
        {
            await using var host = await Start(20);
            var coaching = (await View(host)).GetProperty("coaching");
            var shown = coaching.GetProperty("version").GetString()!;
            Assert.True(coaching.GetProperty("open").GetBoolean());
            var (status, saved) = await Post(host, "/api/insights/goals", Choice(shown));
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal(["rate", "stable"], saved.GetProperty("goals").EnumerateArray().Select(g => g.GetProperty("id").GetString()));
            // A second page that still shows the old goals.
            Assert.Equal(HttpStatusCode.Conflict, (await Post(host, "/api/insights/goals", Choice(shown))).Status);
            var (muted, view) = await Post(host, "/api/insights/mutes", new { topic = "slowEarlier", forGood = false });
            Assert.Equal((HttpStatusCode.OK, "slowEarlier"), (muted, view.GetProperty("muted")[0].GetProperty("topic").GetString()));
        }
        await using var again = await Start(20);
        var held = (await View(again)).GetProperty("coaching");
        Assert.All(held.GetProperty("goals").EnumerateArray(), g => Assert.True(g.GetProperty("chosen").GetBoolean()));
        Assert.Equal((100d, 250d), (held.GetProperty("goals")[0].GetProperty("from").GetDouble(), held.GetProperty("goals")[0].GetProperty("to").GetDouble()));
        Assert.Equal(1, held.GetProperty("muted").GetArrayLength());

        var (removed, after) = await Post(again, "/api/insights/mutes/remove", new { topic = "slowEarlier" });
        Assert.Equal((HttpStatusCode.OK, 0), (removed, after.GetProperty("muted").GetArrayLength()));
        var (cleared, pick) = await Post(again, "/api/insights/goals", new { goals = Array.Empty<object>(), version = after.GetProperty("version").GetString() });
        Assert.Equal(HttpStatusCode.OK, cleared);
        Assert.All(pick.GetProperty("goals").EnumerateArray(), g => Assert.False(g.GetProperty("chosen").GetBoolean()));
    }

    private sealed class NoLogbook(IFlightStore inner, bool read) : Wrapped(inner)
    {
        public override IReadOnlyList<EarlierFlight> LoadCompleted(string source) =>
            read ? throw new StoreException("store-unreadable", "no") : base.LoadCompleted(source);
        public override void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) => throw new StoreException("store-unavailable", "no");
    }

    [Theory]
    [InlineData(true, "wayPoint can't read the flight file.")]
    [InlineData(false, "wayPoint can't save that. Nothing was changed.")]
    public async Task A_file_that_cant_be_read_or_written_says_so(bool read, string message)
    {
        await using var host = await Start(1, inner => new NoLogbook(inner, read));
        using var response = read ? await host.Http.GetAsync("/api/insights")
            : await host.Http.PostAsJsonAsync("/api/insights/mutes", new { topic = "slowEarlier", forGood = true });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var error = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error");
        Assert.Equal(("store-unavailable", message), (error.GetProperty("code").GetString(), error.GetProperty("message").GetString()));
    }
}
