using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Airports;
using WayPoint.Core.Insights;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What the answer of the logbook carries for its first page and the lists.</summary>
public sealed class FirstPageValuesTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static FlightSession Session(IFlightStore store) => new(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);

    private static InsightsView View(FlightSession session, bool worked = true)
    {
        if (worked) session.WorkOutBook();
        var (result, view) = session.Insights(At(3000), TimeZoneInfo.Utc);
        Assert.Equal(CommandResult.Ok, result);
        return view!;
    }

    private void Sql(string sql)
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>From here on every flight of the file is one of 1.0.16, with a Start pressed on the way to XEXB.</summary>
    private void As1016() => Sql("UPDATE coaching SET at = 0 WHERE kind = 'since'; UPDATE flights SET scenario = 'justFly', from_icao = 'XEXA', to_icao = 'XEXB', start_pressed_at = started_at");

    [Theory]
    [InlineData(5, 150, true)]
    [InlineData(5, 150, true, 20)]
    [InlineData(4, 150, false)]
    [InlineData(5, 20, false)]
    public void Beside_the_scenery_the_centreline_is_out_of_the_score_in_the_debrief_and_the_logbook(int flights, double newest, bool beside, int between = 0)
    {
        using var store = QuickStore.Open(_folder.Db);
        for (var i = 0; i < flights; i++) DebriefSessionTests.Store(store, "f" + i, i == 0 ? 0 : between + i);
        // As many as a look reads by itself, none of them on that runway.
        for (var i = 1; i <= between; i++) DebriefSessionTests.Store(store, "between" + i, i);
        As1016();
        Session(store).WorkOutBook();
        for (var i = 0; i < flights; i++)
            store.SaveMetrics("f" + i, store.LoadMetrics("f" + i).Select(m => m.Key switch
            {
                MetricKeys.LandingRunway => m with { Value = RunwayMatch.Code("24L"), Reason = null, Confidence = Confidence.Measured },
                MetricKeys.LandingCentreline => m with { Value = i == 0 ? newest : 150, Reason = null, Confidence = Confidence.Measured },
                MetricKeys.LandingPoint => m with { Value = 1500, Reason = null, Confidence = Confidence.Measured },
                _ => m,
            }).ToList());

        // Each as the first thing that is looked at after a start.
        var debriefs = Enumerable.Range(0, flights).ToDictionary(i => "f" + i, i => Session(store).Debrief("f" + i, At(3000)).Debrief!);
        // The Logbook too: it reads the newest twenty, and the row of the last flight says its score at once.
        var first = View(Session(store), worked: false).Logbook[0];
        Assert.Equal(("f0", debriefs["f0"].Landing!.Number, beside), (first.Id, first.Landing.Number, first.Side is null));
        var session = Session(store);
        var view = View(session);
        Assert.Equal(flights + between, view.Logbook.Count);

        foreach (var row in view.Logbook.Where(r => debriefs.ContainsKey(r.Id)))
        {
            var landing = debriefs[row.Id].Landing!;
            Assert.Equal((landing.State, landing.Number), (row.Landing.State, row.Landing.Number));
            Assert.Equal(beside ? Reasons.SceneryBeside : null, landing.Parts.Single(p => p.Id == "centreline").Reason);
            Assert.NotNull(landing.Parts.Single(p => p.Id == "aiming").Points);
            Assert.Equal(("24L", beside), (row.Runway, row.Side is null));
            // And the page of the flight, also as the first thing after a start.
            var page = Session(store).OpenFlightPage(row.Id, TimeZoneInfo.Utc).Page!.WorkOut();
            Assert.Equal((landing.Number, row.Side, beside ? Reasons.SceneryBeside : null), (page.Landing.Number, page.Place.Side, page.Place.SideReason));
        }
        var there = view.Airports.Airports.Single(a => a.Code == "XEXB").Runways!;
        Assert.Equal(new RunwayCount("24L", flights) { SceneryBeside = beside }, Assert.Single(there.Runways) with { Sets = null });
        Assert.Equal(between, there.Of - there.Counted);

        // While one more landing may still come on that end, what stood out is not said, and neither is a usual.
        if (flights != 5 || !beside || between > 0) return;
        // Nobody knows where it landed, so it may have been there.
        DebriefSessionTests.Store(store, "lost", 9);
        store.SaveMetrics("lost", store.LoadMetrics("f4").Select(m => m with { Method = "metrics 1" }).ToList());
        var waiting = View(Session(store), worked: false);
        Assert.True(waiting.Last!.Usual.Waits);
        Assert.Equal(new RunwayCount("24L", 5) { SceneryBeside = null }, Assert.Single(waiting.Airports.Airports.Single(a => a.Code == "XEXB").Runways!.Runways) with { Sets = null });
        store.Discard("lost");
        store.SaveMetrics("f4", store.LoadMetrics("f4").Select(m => m with { Method = "metrics 1" }).ToList());
        Assert.True(View(Session(store), worked: false).Last!.Usual.Waits);
        // Four of them left it open, and the fifth is known to fit: nothing is waited for.
        store.SaveMetrics("f0", store.LoadMetrics("f0").Select(m => m.Key == MetricKeys.LandingCentreline ? m with { Value = 20 } : m).ToList());
        Assert.Equal(20, View(Session(store), worked: false).Logbook[0].Side);
    }

    [Theory]
    [InlineData(-10, null)]
    [InlineData(20, EveningAccount.PlanReadLate)]
    public void The_account_goes_by_when_the_plan_was_read_and_since_when_the_services_were_kept(double readAfterDispatch, string? reason)
    {
        using var store = QuickStore.Open(_folder.Db);
        DebriefSessionTests.Store(store, "tonight", 0);
        var read = store.Load("tonight")!.StartedAt.AddMinutes(readAfterDispatch);
        store.SavePlan("tonight", new("1", null, read, read, Plans.Text("matching.json")));
        As1016();

        var view = View(Session(store));
        var last = view.Last!;
        // With too few flights before it, its row in the list has what leads its page.
        Assert.Equal(("tooFew", last.Account.AtStand), (view.Logbook[0].StoodOut, view.Logbook[0].AtStand));
        Assert.Equal(("tonight", reason), (last.Id, last.Account.Parts.Single(p => p.Id == EveningAccount.TaxiOut).Reason));
        string? Services(InsightsView view) => view.Last!.Account.Steps.Single(s => s.Id == EveningAccount.Services).Reason;
        Assert.Equal(Reasons.NotRecorded, Services(View(Session(store))));
        Sql($"UPDATE coaching SET at = {store.Load("tonight")!.StartedAt.ToUnixTimeMilliseconds() + 1} WHERE kind = 'since'");
        Assert.Equal(EveningAccount.NotKept, Services(View(Session(store))));
    }

    [Fact]
    public void A_flight_that_moved_and_was_cut_off_is_known_by_when_it_began()
    {
        using var store = QuickStore.Open(_folder.Db);
        foreach (var (id, day, status) in new[] { ("whole", 1, FlightStatus.Completed), ("cut", 2, FlightStatus.Incomplete), ("lost", 3, FlightStatus.Incomplete),
            ("still", 4, FlightStatus.Incomplete), ("other", 5, FlightStatus.Incomplete) })
            DebriefSessionTests.Store(store, id, day, id == "other" ? "replay" : "real", status);
        Sql("DELETE FROM stage_changes WHERE flight_id IN ('lost', 'still')");
        Sql("INSERT INTO stage_changes VALUES ('still', 1, 'prepare', 0, 'observed', 0, 0)");
        // Its stages were never written, and the detector that was thrown away had seen it fly.
        Sql("UPDATE flights SET detector_state = json_set(detector_state, '$.Flown', json('[{\"Segment\":0}]')) WHERE id = 'lost'");
        DateTimeOffset Began(string id) => store.LoadNewest("real", 9).Single(f => f.Id == id).StartedAt;

        Assert.Equal([Began("lost"), Began("cut")], store.LoadCutOff("real"));
        Sql($"UPDATE flights SET scenario = 'justFly', from_icao = 'XEXA', start_pressed_at = {Began("cut").AddMinutes(-30).ToUnixTimeMilliseconds()} WHERE id = 'cut'");
        Assert.Equal([Began("lost"), Began("cut").AddMinutes(-30)], store.LoadCutOff("real"));

        // Judged to have been stopped it is in the logbook; one that was never flown is not.
        Sql($"UPDATE flights SET detector_state = json_set(detector_state, '$.End', json('{{\"Kind\":{(int)EndKind.StoppedInFlight}}}')) WHERE id = 'cut'");
        Sql($"UPDATE flights SET detector_state = json_set(detector_state, '$.End', json('{{\"Kind\":{(int)EndKind.NotFlown}}}')) WHERE id = 'lost'");
        Assert.Equal([("cut", true), ("whole", false)], store.LoadCompleted("real").Select(f => (f.Id, f.Stopped)));
        // It counts for no later flight, and is still one that was not recorded to its end.
        Assert.Empty(store.LoadEarlier("whole"));
        Assert.Equal([Began("lost"), Began("cut").AddMinutes(-30)], store.LoadCutOff("real"));
    }

    /// <summary>One of the two, never both.</summary>
    [Fact]
    public void With_a_flight_ahead_the_page_looks_at_it_and_without_one_at_where_to_fly()
    {
        using var drive = new StageSnapshotTests.Drive(() => Plans.Setup).History(2);
        InsightsView View(double at = 3000)
        {
            drive.Session.WorkOutBook();
            return drive.Session.Insights(At(at), TimeZoneInfo.Utc).View!;
        }
        var free = View();
        Assert.Null(free.Before);
        Assert.False(free.FlyNext!.Stand.FromSim);
        Assert.NotEmpty(free.FlyNext.Stand.Words);

        drive.StartOffline().Read("matching.json").Play(30);
        var ahead = View();
        Assert.Null(ahead.FlyNext);
        Assert.Equal(("XEXB", 2), (ahead.Before!.To, ahead.Before.Been.Flights));
        Assert.Equal(BeforeYouGo.Say(ahead.Before), ahead.Before.Lines);
        Assert.Equal(4, ahead.Before.TaxiInPlan);

        // Flown: it is behind the pilot now, and the sim says where the aircraft stands.
        drive.Play(2860, from: 31);
        var after = View(2860);
        Assert.Equal((true, 3, true), (after.Before is null, after.Flights, after.FlyNext!.Stand.FromSim));
        // A minute without a sample: where it stands is not known any more.
        Assert.False(View(2960).FlyNext!.Stand.FromSim);
    }

    /// <summary>As a book of years: 1,000 flights of nine types to 150 airports, each value there, and 200 sessions brought in.</summary>
    private static (IReadOnlyList<BookRow> Rows, InsightsView View) Thousand()
    {
        static string Code(int i) => "X" + (char)('A' + i / 26 % 26) + (char)('A' + i % 26) + "X";
        BookRow Of(int i)
        {
            var row = Books.Row(0, from: Code(i * 7 % 150), to: Code(i * 11 % 150), rate: 100 + i * 37 % 300, type: "XT" + (char)('A' + i % 9) + "N",
                registration: "X-EX" + (char)('A' + i % 26) + (char)('A' + i % 7), score: i * 13 % 100, stable: i % 5 != 0);
            var at = Books.Day0.AddHours(i * 17);
            var (off, f) = (at.AddMinutes(31 + i * 7 % 40).AddSeconds(i % 60), i % 10 / 7d);
            DateTimeOffset After(double minutes) => off.AddMinutes(minutes);
            var flight = row.Flight with
            {
                Id = Guid.CreateVersion7(at).ToString("N"), At = at, FirstSampleAt = at, StartAt = at, Callsign = "XMP" + i, HasPlan = true, PlannedBlockMinutes = 95,
                OffBlocks = off, TakeOff = After(11 + f), Landed = After(90 + f), OnBlocks = After(97 + f * 2), PlanTimes = new(at, After(-6), After(4), After(80), After(86)),
                Metrics =
                [
                    Books.Told("landing.rate", 100 + i * 37 % 300 + f), Books.Told("landing.g", 1.1 + i * 13 % 50 / 100d), Books.Told("landing.point", 1000 + i * 71 % 900 + f),
                    Books.Told("landing.centreline", i * 7 % 60 - 30 + f), Books.Told("landing.runway", RunwayMatch.Code(i % 2 == 0 ? "24L" : "06R")), Books.Told("landing.exact", 0),
                    Books.Told("landing.crosswind", i % 25 + f), Books.Told("landing.headwind", 5 + f), Books.Told("landing.speed", 130 + f), Books.Told("gate1000.speed", 140 + i % 20 + f),
                    Books.Told("flight.topOfDescent", 100 + i % 12 + f), Books.Told("flight.topOfDescentPlan", 100), Books.Told("flight.airTime", 79 + i % 9 + f),
                    Books.Told("flight.airTimeExpected", 80), Books.Told("flight.airTimePlan", 76), Books.Told("approach.goArounds", 0),
                ],
            };
            return row with { Flight = flight, Local = at.DateTime, Score = new("flight", "scored", i * 29 % 100, 3, 3, []), NumberOnType = i / 9 + 1 };
        }
        var rows = Books.Rows(1000, Of);
        var now = rows[^1].Flight.At.AddHours(20);
        var coaching = FocusGoals.View(rows, rows.Count, [new("goal", "stable", Books.Day0.AddDays(300), null, null, null), new("goal", "centreline", Books.Day0.AddDays(300), null, null, null)],
            now, TimeZoneInfo.Utc, ScoreDraft.Current, BookRow.CentrelineTold);
        var sessions = Enumerable.Range(0, 200).Select(i => new ImportedSession(new("k" + i, "XMP1", Books.Day0.AddDays(-i - 1), Books.Day0.AddDays(-i - 1).AddHours(2), Code(i % 150), Code(i % 90)),
            "VATSIM", now)).ToList();
        return (rows, LogbookQueries.View(rows, rows.Count, 0, coaching, now, TimeZoneInfo.Utc, ScoreDraft.Current, sessions,
            beside: new(new(AirportDirectory.Empty, new()), null, [], null, new Dictionary<(string, string?), DateTimeOffset>())));
    }

    [Fact]
    public void Risk_1_a_thousand_flights_are_an_answer_under_600_kb_and_the_page_of_all_of_them_under_300()
    {
        var (rows, view) = Thousand();
        Assert.Equal((1000, 1000), (view.Flights, view.Logbook.Count));
        var json = JsonSerializer.SerializeToUtf8Bytes(view, Snapshot.Json);
        using var sent = new MemoryStream();
        // As the host sends it.
        using (var packed = new GZipStream(sent, CompressionLevel.Fastest, leaveOpen: true)) packed.Write(json);
        Assert.InRange(sent.Length, 1, 600_000);
        // A phone unpacks and reads all of it.
        Assert.InRange(json.Length, 1, 1_500_000);

        // All on one type, each gate with its checks.
        var one = rows.Select(r => r with { Aircraft = "XTWN", Flight = r.Flight with { Gates = FlightScores.Gates(r.Flight.Metrics, ScoreDraft.Current).Select(g => g with { Stable = r.Stable1000 }).ToList() } }).ToList();
        foreach (var id in new[] { "landing", "runway", "stable", "descent", "plan" })
        {
            var choice = new AnswerChoice("XTWN", Split.All, id == "plan" ? null : "reg");
            var page = AnswerPages.Of(Answers.One(id, one, 0, BookRow.CentrelineTold, new Dictionary<(string, string?), DateTimeOffset>(), choice)!, one, BookRow.CentrelineTold, choice);
            Assert.Equal((id, 1000), (id, page.Answer.Of));
            using var small = new MemoryStream();
            using (var packed = new GZipStream(small, CompressionLevel.Fastest, leaveOpen: true)) JsonSerializer.Serialize(packed, page, Snapshot.Json);
            Assert.InRange(small.Length, 1, 300_000);
        }
    }

    [Fact]
    public void An_answer_that_changed_is_no_longer_marked_once_it_was_opened()
    {
        using var store = QuickStore.Open(_folder.Db);
        for (var i = 0; i < 60; i++) DebriefSessionTests.Store(store, "f" + i, i);
        Session(store).WorkOutBook();
        for (var i = 0; i < 60; i++)
            store.SaveMetrics("f" + i, store.LoadMetrics("f" + i).Select(m => m.Key == "landing.g" ? m with { Value = i < 20 ? 1.6 : 1.2, Reason = null, Confidence = Confidence.Measured } : m).ToList());
        var type = View(Session(store)).Answers.Type!;
        // Flown last on another type: the answer of the one before is opened by its name.
        DebriefSessionTests.Store(store, "other", -1, title: "Example Other", type: "XQAD");
        var session = Session(store);
        AnswerView Landing(FlightSession of)
        {
            of.WorkOutBook();
            return of.AnswersFor(type, TimeZoneInfo.Utc).View!.Answers.Single(a => a.Id == "landing");
        }
        Assert.True(Landing(session).Changed);
        Assert.Equal((CommandResult.Ok, new SeenView("landing", "XQAD", At(3000))), session.SeeAnswer("landing", At(3000), TimeZoneInfo.Utc));
        Assert.True(Landing(session).Changed);
        Assert.Equal((CommandResult.Ok, new SeenView("landing", type, At(3000))), session.SeeAnswer("landing", At(3000), TimeZoneInfo.Utc, type));
        Assert.Equal((false, true), (Landing(session).Changed, Landing(session).ChangedOn is not null));
        // The time is in the flight file: a program started again knows it.
        Assert.False(Landing(Session(store)).Changed);

        // The page of an older flight, the first with the higher G, is as it was when its flight was the newest.
        var page = session.OpenFlightPage("f19", TimeZoneInfo.Utc).Page!.WorkOut();
        store.Discard("other");
        for (var i = 0; i < 19; i++) store.Discard("f" + i);
        var then = View(Session(store));
        Assert.Equal(("f19", Usual.Touchdown, Usual.Touchdown), (then.Last!.Id, page.Usual.StoodOut, page.Flight.StoodOut));
        Assert.Equal(JsonSerializer.Serialize((object)then.Last.Usual, Snapshot.Json), JsonSerializer.Serialize((object)page.Usual, Snapshot.Json));
        Assert.Equal(then.Logbook[0].StoodOut, page.Flight.StoodOut);
    }

    [Fact]
    public void Risk_3_nothing_of_the_person_is_in_the_answer()
    {
        const string id = "900000777", name = "Example Pilotname", account = "example-account";
        using var store = QuickStore.Open(_folder.Db);
        for (var i = 0; i < 12; i++) DebriefSessionTests.Store(store, "f" + i, i);
        As1016();
        var plan = (JsonObject)JsonNode.Parse(Plans.Text("matching.json"))!;
        plan["params"]!["user_id"] = account;
        plan["crew"] = new JsonObject { ["pilot_id"] = id, ["cpt"] = name };
        plan["general"] = new JsonObject { ["dx_rmk"] = $"{name} {id} {account}" };
        for (var i = 0; i < 12; i++) store.SavePlan("f" + i, new("1", account, At(-600), At(-600), plan.ToJsonString()));
        var detail = $$"""{"callsign":"XMP1","cid":"{{id}}","name":"{{name}}","account":"{{account}}"}""".Replace("'", "''");
        for (var i = 0; i < 12; i++)
            Sql($"""
                INSERT INTO external_records VALUES ('f{i}', 1, 'vatsimConnected', 5, '{account}', 5, 0, '{detail}');
                INSERT INTO checks VALUES ('f{i}', 'route', 'matches', '{name}', '{detail}', '{account}', {At(60).AddDays(-i).ToUnixTimeMilliseconds()});
                INSERT INTO asks VALUES ('f{i}', 'signIn', 'sure', {At(5).AddDays(-i).ToUnixTimeMilliseconds()}, {At(20).AddDays(-i).ToUnixTimeMilliseconds()}, '{account}', '{name} {id}');
                INSERT INTO atc_spans VALUES ('f{i}', 1, 'tower', 'XEXB_TWR', '{name}', 1, 5, 6);
                """);
        store.SaveImported("real", "VATSIM", [new(id + "-1", "XMP9", At(-900000), At(-890000), "XEXC", "XEXD")], At(0));

        var session = Session(store);
        var view = View(session);
        Assert.Equal((12, 1), (view.Flights, view.Imported!.Sessions));
        // The pages behind it are held to the same.
        List<object> answers = [view];
        foreach (var question in Answers.Questions)
            answers.Add(session.AnswerPage(question.Id, TimeZoneInfo.Utc).View!);
        answers.Add(session.FlightsOf(FlightSet.Read("last=20")!, TimeZoneInfo.Utc).View!);
        var (_, open) = session.OpenFlightPage("f0", TimeZoneInfo.Utc);
        while (session.ReadTrackOf(open!) is BookTurn.Again) { }
        var page = open!.WorkOut();
        Assert.Equal((null, "f1", true), (page.After, page.Before, page.Gaps is not null));
        answers.Add(page);
        Assert.NotEmpty(page.Height.Points);
        Assert.All(new[] { "\"lat", "\"lon\"", "\"longitude" }, place => Assert.DoesNotContain(place, JsonSerializer.Serialize(page, Snapshot.Json), StringComparison.OrdinalIgnoreCase));
        // Nor where the aircraft was: the minutes have no place in them.
        var (_, minutes) = session.OpenMoments("f0", TimeZoneInfo.Utc);
        while (session.ReadTrackOf(minutes!) is BookTurn.Again) { }
        answers.Add(minutes!.WorkOut());
        Assert.All(new[] { "\"lat", "\"lon" }, place => Assert.DoesNotContain(place, JsonSerializer.Serialize(answers[^1], Snapshot.Json), StringComparison.OrdinalIgnoreCase));
        foreach (var text in answers.Select(a => JsonSerializer.Serialize(a, Snapshot.Json)))
            Assert.All([id, name, account], secret => Assert.DoesNotContain(secret, text));
        Assert.DoesNotContain("XEXB_TWR", JsonSerializer.Serialize(view, Snapshot.Json));
        // Where the aircraft was is no finer than the globe draws it.
        Assert.All(view.Airports.Places, p => Assert.Equal((Math.Round(p.Lat, 2), Math.Round(p.Lon, 2)), (p.Lat, p.Lon)));
    }
}
