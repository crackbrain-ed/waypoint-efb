using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The Insights routes over a real host: the view, every refusal and what survives a restart.</summary>
public sealed class InsightsHostTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    /// <summary>The file with so many flights, written once: twenty whole flights take a while.</summary>
    private static readonly Dictionary<(int, bool), byte[]> Written = [];

    /// <param name="workedOut">The flights' metrics are in the file, as after an earlier look: else the first request reads every
    /// sample of every flight, which took 20 of them past the client's 10 s on a busy PC. Only for a file not there yet.</param>
    private void Flights(int flights, bool workedOut = false)
    {
        var fresh = !File.Exists(_folder.Db);
        if (fresh && Written.TryGetValue((flights, workedOut), out var held))
        {
            File.WriteAllBytes(_folder.Db, held);
            return;
        }
        using (var store = QuickStore.Open(_folder.Db))
        {
            for (var day = flights; day >= 1; day--)
                if (store.Load("f" + day) is null) DebriefSessionTests.Store(store, "f" + day, day, source: "replay");
            if (fresh && workedOut)
            {
                var session = new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Replay, plugins: SimBriefPlugged.Quiet);
                Assert.Equal(flights, session.WorkOutBook().Count);
                Assert.All(Enumerable.Range(1, flights), day => Assert.NotEmpty(store.LoadMetrics("f" + day)));
            }
        }
        if (fresh) Written[(flights, workedOut)] = File.ReadAllBytes(_folder.Db);
    }

    private Task<Host> Start(int flights, Func<IFlightStore, IFlightStore>? wrap = null, bool workedOut = false)
    {
        Flights(flights, workedOut);
        return Host.Start(new QuietSource(), "none",
            store: _ => wrap?.Invoke(FlightStore.Open(_folder.Db)) ?? FlightStore.Open(_folder.Db));
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Post(Host host, string path, object? body)
    {
        using var response = body is string raw
            ? await host.Http.PostAsync(path, new StringContent(raw, Encoding.UTF8, "application/json"))
            : await host.Http.PostAsJsonAsync(path, body);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    /// <summary>The view once every flight is worked out.</summary>
    private static async Task<JsonElement> View(Host host)
    {
        for (var until = DateTime.UtcNow.AddSeconds(60); ; await Task.Delay(50))
        {
            var view = await host.Http.GetFromJsonAsync<JsonElement>("/api/insights");
            if (view.GetProperty("waiting").GetInt32() == 0) return view;
            Assert.True(DateTime.UtcNow < until, "still waiting");
        }
    }

    [Fact]
    public async Task The_view_holds_every_page()
    {
        // More than one turn of reading, and nothing worked out before.
        await using var host = await Start(6);
        var view = await View(host);
        Assert.Equal(("insights 1", "draft 3", 6), (view.GetProperty("method").GetString(),
            view.GetProperty("scoreMethod").GetString(), view.GetProperty("flights").GetInt32()));
        foreach (var name in new[] { "now", "unreadable", "through", "band", "home", "you", "types", "airports", "evenings", "logbook", "coaching",
            "last", "before", "flyNext", "answers", "chapters", "marks", "measures" })
            Assert.True(view.TryGetProperty(name, out _), name);
        Assert.Equal("f1", view.GetProperty("logbook")[0].GetProperty("id").GetString());
        Assert.False(view.GetProperty("coaching").GetProperty("open").GetBoolean());

        // It is packed for a browser that can unpack it.
        using var ranged = new HttpRequestMessage(HttpMethod.Get, "/api/insights/answer/landing?range=all") { Headers = { { "Accept-Encoding", "gzip" } } };
        Assert.Equal(["gzip"], (await host.Http.SendAsync(ranged)).Content.Headers.ContentEncoding);
        using var ask = new HttpRequestMessage(HttpMethod.Get, "/api/insights") { Headers = { { "Accept-Encoding", "gzip" } } };
        using var packed = await host.Http.SendAsync(ask);
        Assert.Equal(["gzip"], packed.Content.Headers.ContentEncoding);
        using var whole = new System.IO.Compression.GZipStream(await packed.Content.ReadAsStreamAsync(), System.IO.Compression.CompressionMode.Decompress);
        Assert.Equal(6, (await JsonSerializer.DeserializeAsync<JsonElement>(whole)).GetProperty("logbook").GetArrayLength());
    }

    private static JsonElement Latest(JsonElement view) => view.GetProperty("home").GetProperty("latest");

    [Fact]
    public async Task The_view_holds_the_debrief_of_the_newest_flight()
    {
        await using var host = await Start(2);
        var view = await View(host);
        var debrief = await host.Http.GetFromJsonAsync<JsonElement>("/api/flights/f1/debrief");
        Assert.Equal("f1", debrief.GetProperty("id").GetString());
        Assert.Equal(debrief.GetRawText(), Latest(view).GetRawText());
        var approach = view.GetProperty("home").GetProperty("form").GetProperty("approach");
        Assert.Equal((2, JsonValueKind.Null), (approach.GetProperty("last10").GetProperty("of").GetInt32(), approach.GetProperty("first10").ValueKind));
        Assert.True(view.GetProperty("you").GetProperty("next").TryGetProperty("streak", out _));
    }

    [Fact]
    public async Task No_flight_has_no_latest_debrief()
    {
        await using var host = await Start(0);
        var view = await View(host);
        Assert.Equal((0, JsonValueKind.Null), (view.GetProperty("flights").GetInt32(), Latest(view).ValueKind));
    }

    [Fact]
    public async Task An_incomplete_flight_and_an_imported_session_are_not_the_latest()
    {
        using (var store = QuickStore.Open(_folder.Db))
        {
            DebriefSessionTests.Store(store, "incomplete", 0, source: "replay", status: FlightStatus.Incomplete);
            store.SaveImported("replay", "VATSIM", [new("s1", "XMP12", At(90000), At(93600), "XEXA", "XEXB")], At(99999));
        }
        await using var host = await Start(1);
        var view = await View(host);
        Assert.Equal((1, "f1"), (view.GetProperty("flights").GetInt32(), Latest(view).GetProperty("id").GetString()));
        Assert.Equal(1, view.GetProperty("imported").GetProperty("sessions").GetInt32());
    }

    private sealed class NoTrack(IFlightStore inner, Exception fault) : Wrapped(inner)
    {
        public override IReadOnlyList<TrackRow> LoadTrack(string id) => id == "f1" ? throw fault : base.LoadTrack(id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_latest_debrief_that_cant_be_read_leaves_the_rest(bool foreseen)
    {
        // The metrics are kept from an earlier look, so the row stands without the track.
        await using (var first = await Start(3)) await View(first);
        await using var host = await Start(3, inner => new NoTrack(inner,
            foreseen ? new StoreException("store-unreadable", "no") : new ArgumentException("no")));
        var view = await View(host);
        Assert.Equal((3, "f1", JsonValueKind.Null),
            (view.GetProperty("flights").GetInt32(), view.GetProperty("logbook")[0].GetProperty("id").GetString(), Latest(view).ValueKind));
    }

    public static TheoryData<string, object?, int, int, string, string> Refusals() => new()
    {
        { "goals", new { goals = new[] { new { id = "aiming" } }, version = "" }, 20, 400, "bad-goal", "Choose one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "stable" }, new { id = "stable" } }, version = "" }, 20, 400, "bad-goal", "Choose one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "stable" }, new { id = "descent" }, new { id = "pushback" } }, version = "" }, 20, 400, "bad-goal", "Choose one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "flaps" } }, version = "" }, 20, 400, "bad-goal", "Choose one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "rate" } }, version = "" }, 20, 400, "bad-goal", "Choose one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "rate", from = 0, to = 100 } }, version = "" }, 20, 400, "bad-goal", "Choose one or two goals from the list. Nothing was changed." },
        { "goals", new { goals = new[] { new { id = "stable" } }, version = "" }, 9, 409, "goals-not-yet", "Goals start after 10 flights on one type, or 20 in all." },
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
        Flights(flights, workedOut: true);
        using (var store = QuickStore.Open(_folder.Db))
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
            await using var host = await Start(20, workedOut: true);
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

    private static async Task<(HttpStatusCode Status, string? Code, JsonElement Body)> Ask(Host host, string path, HttpMethod? method = null)
    {
        using var request = new HttpRequestMessage(method ?? HttpMethod.Get, path);
        using var response = await host.Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var body = text.StartsWith('{') ? JsonDocument.Parse(text).RootElement : default;
        return (response.StatusCode, body.ValueKind == JsonValueKind.Object && body.TryGetProperty("error", out var e) ? e.GetProperty("code").GetString() : null, body);
    }

    [Fact]
    public async Task The_page_of_every_answer_says_what_its_row_says_and_a_flight_has_its_page()
    {
        await using var host = await Start(20, workedOut: true);
        var rows = (await View(host)).GetProperty("answers").GetProperty("answers").EnumerateArray().ToList();
        Assert.Equal(12, rows.Count);
        var drawn = 0;
        foreach (var row in rows)
        {
            var (status, _, body) = await Ask(host, "/api/insights/answer/" + row.GetProperty("id").GetString());
            Assert.Equal((HttpStatusCode.OK, row.GetRawText()), (status, body.GetProperty("answer").GetRawText()));
            var page = body.GetProperty("page").ValueKind;
            if (row.GetProperty("state").GetString() != "answered") Assert.Equal(JsonValueKind.Null, page);
            else if (page == JsonValueKind.Object) drawn++;
        }
        Assert.InRange(drawn, 2, 12);
        // The rows by themselves, and the page of one asked for as it stands.
        var answers = (await View(host)).GetProperty("answers");
        Assert.Equal(answers.GetRawText(), (await Ask(host, "/api/insights/answers")).Body.GetRawText());
        var type = Uri.EscapeDataString(answers.GetProperty("type").GetString()!);
        Assert.Equal(answers.GetRawText(), (await Ask(host, "/api/insights/answers?type=" + type)).Body.GetRawText());
        var (plain, whole) = ((await Ask(host, "/api/insights/answer/landing")).Body, (await Ask(host, $"/api/insights/answer/landing?type={type}&range=20&split=wind")).Body);
        Assert.Equal(["answer", "page"], plain.EnumerateObject().Select(p => p.Name));
        Assert.Equal((plain.GetProperty("answer").GetRawText(), plain.GetProperty("page").GetRawText()), (whole.GetProperty("answer").GetRawText(), whole.GetProperty("page").GetRawText()));
        Assert.Equal(("20", "wind", 3), whole.GetProperty("asked") is var asked ? (asked.GetProperty("range").GetString(), asked.GetProperty("split").GetProperty("by").GetString(), asked.GetProperty("split").GetProperty("groups").GetArrayLength()) : default);

        var (_, _, flight) = await Ask(host, "/api/insights/flight/f7");
        Assert.Equal(("f7", "f8", "f6"), (flight.GetProperty("flight").GetProperty("id").GetString(), flight.GetProperty("before").GetString(), flight.GetProperty("after").GetString()));
        foreach (var name in new[] { "usual", "account", "landing", "score", "gates", "place", "weather", "wind", "gaps", "real" })
            Assert.Equal((name, false), (name, flight.GetProperty(name).ValueKind is JsonValueKind.Null or JsonValueKind.Undefined));
        Assert.Equal(JsonValueKind.Null, (await Ask(host, "/api/insights/flight/f20")).Body.GetProperty("before").ValueKind);
        var (_, _, moments) = await Ask(host, "/api/insights/flight/f7/moments");
        Assert.Equal(("f7", 1, JsonValueKind.Null), (moments.GetProperty("id").GetString(), moments.GetProperty("every").GetInt32(), moments.GetProperty("reason").ValueKind));
        Assert.Contains(moments.GetProperty("rows").EnumerateArray(), r => r.GetProperty("height").ValueKind == JsonValueKind.Number);
    }

    [Fact]
    public async Task Risk_2_an_id_a_type_or_a_count_from_outside_is_refused_and_writes_no_row()
    {
        Flights(20, workedOut: true);
        // A flight of the file that is not in this book: another source's, and one that was not completed.
        using (var store = QuickStore.Open(_folder.Db))
        {
            DebriefSessionTests.Store(store, "elsewhere", 30);
            DebriefSessionTests.Store(store, "incomplete", 31, source: "replay", status: FlightStatus.Incomplete);
        }
        await using var host = await Start(20);
        await View(host);
        using var file = FlightStore.Open(_folder.Db);
        var before = file.LoadCoaching();
        var longId = new string('a', 2000);
        foreach (var id in new[] { "flaps", "Landing", "landing%7CXTWN", longId, "a/b", "a%2Fb", "..%2Flanding", "f1", "' OR 1=1" })
        {
            Assert.Equal((id, HttpStatusCode.NotFound), (id, (await Ask(host, "/api/insights/answer/" + id)).Status));
            Assert.Equal((id, HttpStatusCode.NotFound), (id, (await Ask(host, $"/api/insights/answer/{id}/seen", HttpMethod.Post)).Status));
        }
        foreach (var id in new[] { "nothing", "F1", "elsewhere", "incomplete", longId, "a/b", "f1%2Fx", "..%2Ff1", "' OR 1=1" })
        {
            Assert.Equal((id, HttpStatusCode.NotFound), (id, (await Ask(host, "/api/insights/flight/" + id)).Status));
            Assert.Equal((id, HttpStatusCode.NotFound), (id, (await Ask(host, $"/api/insights/flight/{id}/moments")).Status));
        }
        // Two dots are the address above, before any route is asked: no page of an answer or a flight comes, and nothing is opened.
        foreach (var path in new[] { "answer/..", "answer/%2E%2E", "flight/.." })
        {
            var above = (await Ask(host, "/api/insights/" + path)).Body;
            Assert.False(above.ValueKind == JsonValueKind.Object && (above.TryGetProperty("page", out _) || above.TryGetProperty("gaps", out _)), path);
        }
        Assert.Equal(HttpStatusCode.OK, (await Ask(host, "/api/insights/answer/../answer/landing")).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await Ask(host, "/api/insights/answer/../seen", HttpMethod.Post)).Status);
        // The server itself takes no address with a zero in it.
        foreach (var path in new[] { "answer/%00", "answer/landing%00", "flight/f1%00" })
            Assert.Equal((path, HttpStatusCode.BadRequest), (path, (await Ask(host, "/api/insights/" + path)).Status));
        foreach (var query in new[] { "type=XNOT", "type=", "type=" + longId, "type=XTWN&type=XNOT" })
            Assert.Equal((query, HttpStatusCode.BadRequest, "unknown-type"), await Told(query));
        foreach (var query in new[] { "range=50", "type=XTWN&range=20", "type=XTWN&range=", "type=XTWN&range=1000", "type=XTWN&range=50&range=all" })
            Assert.Equal((query, HttpStatusCode.BadRequest, "unknown-choice"), await Told(query));
        foreach (var query in new[] { "count=0", "count=11", "count=-10", "count=010", "count=1e1", "count=99999999999", "count=", "count=ten", "count=10&count=20" })
            Assert.Equal((query, HttpStatusCode.BadRequest, "unknown-count"), await Told(query));
        // What a question does not have is refused as what nobody knows, and an unknown question stays one.
        foreach (var query in new[] { "landing?range=", "landing?range=10", "landing?range=020", "landing?range=20&range=50", "landing?split=", "landing?split=flaps", "landing?split=" + longId, "stable?split=app",
            "descent?split=down", "plan?split=wind", "wind?range=50", "night?split=to", "told?type=XTWN", "atc?range=20", "landing?type=XTWN&range=all&split=x" })
            Assert.Equal((query, HttpStatusCode.BadRequest, "unknown-choice"), await Ask(host, "/api/insights/answer/" + query) is var a ? (query, a.Status, a.Code) : default);
        foreach (var query in new[] { "answer/landing?type=XNOT", "answer/landing?type=", "answer/plan?type=" + longId, "answers?type=XNOT", "answers?type=" })
            Assert.Equal((query, HttpStatusCode.BadRequest, "unknown-type"), await Ask(host, "/api/insights/" + query) is var a ? (query, a.Status, a.Code) : default);
        foreach (var (query, code) in new[] { ("landing/seen?type=XNOT", "unknown-type"), ("landing/seen?type=", "unknown-type"), ("plan/seen?type=" + longId, "unknown-type"), ("landing/seen?type=XTWN&type=XNOT", "unknown-type"),
            ("told/seen?type=XTWN", "unknown-choice") })
            Assert.Equal((query, HttpStatusCode.BadRequest, code), await Ask(host, "/api/insights/answer/" + query, HttpMethod.Post) is var a ? (query, a.Status, a.Code) : default);
        Assert.Equal(HttpStatusCode.NotFound, (await Ask(host, "/api/insights/answer/flaps?range=20")).Status);
        // A set: the whole of it is written once more for the address. A type of none of the flights is refused as well as a part that is not known.
        foreach (var set in new[] { null, "", "type=XNOT", "reg=XNOT", "flaps=1", "last=20;last=20", "last=20;wind=9", "from=XEXA' OR 1=1", "type=" + longId, "last=20&wind=2" })
            Assert.Equal((set, HttpStatusCode.BadRequest, "unknown-set"), await Ask(host, "/api/insights/set" + (set is null ? "" : "?q=" + Uri.EscapeDataString(set))) is var a ? (set, a.Status, a.Code) : default);
        Assert.Equal((HttpStatusCode.BadRequest, "unknown-set"), await Ask(host, "/api/insights/set?q=last%3D20&q=wind%3D2") is var two ? (two.Status, two.Code) : default);
        var type = (await View(host)).GetProperty("types")[0];
        var known = type.GetProperty("sets").GetProperty("flights").GetString()!;
        var (status, _, flights) = await Ask(host, "/api/insights/set?q=" + Uri.EscapeDataString(known));
        Assert.Equal((HttpStatusCode.OK, type.GetProperty("flights").GetInt32(), "f1"), (status, flights.GetProperty("count").GetInt32(), flights.GetProperty("ids")[0].GetString()));
        Assert.Equal(before, file.LoadCoaching());

        async Task<(string, HttpStatusCode, string?)> Told(string query) => await Ask(host, "/api/insights/approaches?" + query) is var a ? (query, a.Status, a.Code) : default;
    }

    [Fact]
    public async Task Risk_3_a_page_from_elsewhere_marks_no_answer_as_opened_on_either_listener()
    {
        var (host, pc, phone, device) = await PhoneHostTests.Open();
        await using var _h = host;
        foreach (var (client, token) in new[] { (host.Http, pc), (phone, device) })
        {
            async Task<(HttpStatusCode, string?)> Seen(string? origin)
            {
                using var ask = new HttpRequestMessage(HttpMethod.Post, "/api/insights/answer/landing/seen");
                ask.Headers.Add("X-WayPoint-Token", token);
                ask.Headers.Add("Origin", origin ?? client.BaseAddress!.GetLeftPart(UriPartial.Authority));
                using var response = await client.SendAsync(ask);
                return (response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetString());
            }
            Assert.Equal((HttpStatusCode.Forbidden, "origin-refused"), await Seen("http://evil.example"));
            // From its own page it comes through: this book has no answer yet.
            Assert.Equal((HttpStatusCode.Conflict, "answer-not-yet"), await Seen(null));
        }
    }

    private sealed class Presses(IFlightStore inner) : Wrapped(inner)
    {
        public int Written;
        public override void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) { Written++; base.SaveCoaching(kind, rows); }
    }

    [Fact]
    public async Task Risk_4_a_thousand_presses_leave_one_row_for_each_question_and_type()
    {
        Presses presses = null!;
        CoachingRow goal = new("goal", "pushback", At(0), null, null, null);
        Flights(20, workedOut: true);
        using (var store = QuickStore.Open(_folder.Db)) store.SaveCoaching("goal", [goal]);
        await using var host = await Start(20, inner => presses = new(inner));
        var rows = (await View(host)).GetProperty("answers").GetProperty("answers").EnumerateArray().ToList();
        var answered = rows.Where(r => r.GetProperty("state").GetString() == "answered").Select(r => r.GetProperty("id").GetString()!).ToList();
        Assert.Contains("landing", answered);
        var own = rows.Single(r => r.GetProperty("id").GetString() == "landing").GetProperty("type").GetString()!;
        for (var i = 0; i < 1000; i++)
        {
            var row = rows[i % rows.Count];
            var id = row.GetProperty("id").GetString()!;
            // Without a type, with the answer's own, and with one that is not in the book. What else a page sends along is not read.
            var typed = row.GetProperty("type").ValueKind == JsonValueKind.String;
            var type = (i / rows.Count % 3) switch { 1 when typed => "?type=" + Uri.EscapeDataString(own), 2 => "?type=X" + i, _ => "" };
            using var response = await host.Http.PostAsync($"/api/insights/answer/{id}/seen{type}", new StringContent("{ nonsense " + i, Encoding.UTF8, "application/json"));
            Assert.Equal((id, type, type.EndsWith("X" + i) ? HttpStatusCode.BadRequest : answered.Contains(id) ? HttpStatusCode.OK : HttpStatusCode.Conflict), (id, type, response.StatusCode));
        }
        // And the disk is not written a thousand times.
        Assert.InRange(presses.Written, answered.Count, 100);
        using var file = FlightStore.Open(_folder.Db);
        var kept = file.LoadCoaching();
        Assert.Equal(answered.Order(StringComparer.Ordinal), kept.Where(r => r.Kind == "seen").Select(r => r.Topic.Split('|')[0]).Order(StringComparer.Ordinal));
        Assert.Contains(goal, kept);
    }

    /// <summary>Notes what is read of the long flight's track, and how much of it at once.</summary>
    private sealed class Parts(IFlightStore inner, string flight) : Wrapped(inner), IFlightStore
    {
        public int Read, Largest;
        public override IReadOnlyList<TrackRow> LoadTrack(string id) => Note(id, base.LoadTrack(id));
        IReadOnlyList<TrackRow> IFlightStore.LoadTrack(string id, long after, int count) => Note(id, inner.LoadTrack(id, after, count));
        private IReadOnlyList<TrackRow> Note(string id, IReadOnlyList<TrackRow> rows)
        {
            if (id != flight) return rows;
            Largest = Math.Max(Largest, rows.Count);
            Interlocked.Increment(ref Read);
            // As on a slow disk.
            Thread.Sleep(5);
            return rows;
        }
    }

    [Fact]
    public async Task Risk_5_ten_looks_at_a_flight_of_16_hours_and_ten_at_its_minutes_hold_back_no_sample_of_the_recording()
    {
        const int hours = 16;
        using (var store = QuickStore.Open(_folder.Db))
        {
            DebriefSessionTests.Store(store, "f1", 1, source: "replay");
            var (flight, rows) = (store.Load("f1")!, store.LoadTrack("f1"));
            // One hour of it is flown sixteen times: its samples in the middle are drawn out.
            var cut = rows[rows.Count / 2];
            var more = TimeSpan.FromHours(hours);
            DateTimeOffset Later(DateTimeOffset at) => at > cut.At ? at + more : at;
            var drawn = rows.Where(r => r.At <= cut.At).Concat(Enumerable.Range(1, hours * 3600).Select(s => cut with { At = cut.At.AddSeconds(s) }))
                .Concat(rows.Where(r => r.At > cut.At).Select(r => r with { At = r.At + more })).Select((r, i) => r with { Seq = i }).ToList();
            store.Save(new(flight with { Id = "long", StartedAt = flight.StartedAt.AddDays(-3), EndedAt = Later(flight.EndedAt!.Value).AddDays(-3) },
                drawn.Select(r => r with { At = r.At.AddDays(-3) }).ToList(),
                flight.Stages.Select(s => s with { At = s.At is { } at ? Later(at).AddDays(-3) : null, NoticedAt = Later(s.NoticedAt).AddDays(-3) }).ToList(), []));
            new FlightSession(new FlightRecorder(store), new StageRules(), new SessionRules(), SimSourceKind.Replay, plugins: SimBriefPlugged.Quiet).WorkOutBook();
        }
        Parts parts = null!;
        var source = new PumpedSource();
        List<DateTimeOffset> sent = [];
        string id;
        {
            await using var host = await Host.Start(source, "none", store: _ => parts = new(FlightStore.Open(_folder.Db), "long"));
            var sink = await source.Sink;
            async Task Sample()
            {
                source.Hand.Advance(TimeSpan.FromSeconds(1));
                var at = source.Hand.GetUtcNow();
                sent.Add(at);
                sink.TryWrite(new SimSampled(at, Air(5000 + sent.Count, sent.Count)));
                await host.SampleIn(at);
            }
            sink.TryWrite(new SimConnected(source.Hand.GetUtcNow(), "Example sim"));
            for (var i = 0; i < 10; i++) await Sample();
            id = (await host.State()).GetProperty("flight").GetProperty("id").GetString()!;

            var looks = Task.WhenAll(Enumerable.Range(0, 20).Select(async i =>
            {
                using var client = new HttpClient { BaseAddress = host.Address, Timeout = TimeSpan.FromMinutes(2) };
                return await client.GetFromJsonAsync<JsonElement>("/api/insights/flight/long" + (i % 2 == 0 ? "" : "/moments"));
            }));
            HashSet<int> between = [];
            while (!looks.IsCompleted) { await Sample(); between.Add(parts.Read); }
            var pages = await looks;
            Assert.All(pages.Where((_, i) => i % 2 == 0), page => Assert.Equal(("long", JsonValueKind.Object), (page.GetProperty("flight").GetProperty("id").GetString(), page.GetProperty("gaps").ValueKind)));
            Assert.Equal(120, pages[0].GetProperty("height").GetProperty("points").GetArrayLength());
            Assert.All(pages.Where((_, i) => i % 2 == 1), page => Assert.Equal(("long", JsonValueKind.Null), (page.GetProperty("id").GetString(), page.GetProperty("reason").ValueKind)));
            // Never the whole track in one turn, and the samples went in between the parts.
            Assert.InRange(parts.Largest, 1000, 4000);
            Assert.InRange(parts.Read, 280, 400);
            Assert.InRange(between.Count, 40, 400);
        }
        using var file = FlightStore.Open(_folder.Db);
        Assert.Equal(sent, file.LoadTrack(id).Select(r => r.At));
    }

    private sealed class NoLogbook(IFlightStore inner, bool read) : Wrapped(inner)
    {
        public override IReadOnlyList<EarlierFlight> LoadCompleted(string source) =>
            read ? throw new StoreException("store-unreadable", "no") : base.LoadCompleted(source);
        public override void SaveCoaching(string kind, IReadOnlyList<CoachingRow> rows) => throw new StoreException("store-unavailable", "no");
    }

    [Theory]
    [InlineData(true, "Your flights file was not read.")]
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
