using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Insights;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Books;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The G of a landing, its word and the limit of its type.</summary>
public sealed class TouchdownTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    public static TheoryData<string, double, string> Rows { get; } = Table();

    private static TheoryData<string, double, string> Table()
    {
        var rows = new TheoryData<string, double, string>();
        foreach (var (codes, limit, quality) in new[]
        {
            ("B736 B737 B738 B739", 2.2, "good"), ("B741 B742 B743 B744 B748", 1.8, "good"), ("B762 B763 B764", 1.9, "weak"),
            ("B772 B773 B77L B77W", 1.9, "weak"), ("A318 A319 A320 A321 A20N A21N", 2.6, "medium"), ("A343", 1.75, "good"),
            ("DH8C", 2.2, "official"),
        })
            foreach (var code in codes.Split(' ')) rows.Add(code, limit, quality);
        return rows;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void Risk_1_just_under_the_types_limit_is_firm_and_the_limit_is_hard(string type, double limit, string quality)
    {
        var told = Touchdown.LimitOf(type);
        Assert.Equal((limit, quality, false), (told.G, told.Quality, told.General));
        Assert.NotEmpty(told.Source);
        Assert.Equal("firm", Touchdown.Judge(limit - 0.01, type).Word);
        Assert.Equal("hard", Touchdown.Judge(limit, type).Word);
        Assert.Equal(told, Touchdown.LimitOf(type.ToLowerInvariant()));
    }

    [Theory]
    [InlineData("XTWN")]
    [InlineData("Example Twinjet")]
    [InlineData("")]
    [InlineData(null)]
    // Near a row and not in it: no figure is taken over from a relative.
    [InlineData("B38M")]
    [InlineData("A346")]
    [InlineData("DH8D")]
    public void Risk_1_a_type_without_a_figure_has_the_general_limit_and_says_so(string? type)
    {
        var limit = Touchdown.LimitOf(type);
        Assert.Equal((1.75, "general", true), (limit.G, limit.Quality, limit.General));
        Assert.Equal(("firm", "hard"), (Touchdown.Judge(1.74, type).Word, Touchdown.Judge(1.75, type).Word));
    }

    [Theory]
    [InlineData(1.19, 1.19, "soft")]
    [InlineData(1.194, 1.19, "soft")]
    [InlineData(1.196, 1.2, "good")]
    [InlineData(1.2, 1.2, "good")]
    [InlineData(1.5, 1.5, "good")]
    [InlineData(1.504, 1.5, "good")]
    [InlineData(1.51, 1.51, "firm")]
    [InlineData(1.744, 1.74, "firm")]
    [InlineData(1.746, 1.75, "hard")]
    public void The_word_goes_by_the_figure_as_it_is_shown(double reading, double shown, string word) =>
        Assert.Equal(new TouchdownG(shown, word, null), Touchdown.Judge(reading, "XTWN"));

    [Theory]
    [InlineData(null, 2.2, "firm")]
    [InlineData(42000d, 2.2, "firm")]
    [InlineData(42001d, 1.4, "hard")]
    public void Risk_2_the_lower_limit_needs_a_recorded_weight(double? weight, double limit, string word)
    {
        Assert.Equal(limit, Touchdown.LimitOf("DH8C", weight).G);
        Assert.Equal(word, Touchdown.Judge(1.6, "DH8C", weight).Word);
        // The weight is the Dash 8's alone.
        Assert.Equal(2.2, Touchdown.LimitOf("B738", weight).G);
    }

    [Fact]
    public void Risk_2_above_the_weight_1_45_is_hard_already() => Assert.Equal("hard", Touchdown.Judge(1.45, "DH8C", 43000).Word);

    [Theory]
    [InlineData(0d)]
    [InlineData(0.49)]
    [InlineData(6.01)]
    [InlineData(15d)]
    [InlineData(-1d)]
    [InlineData(double.NaN)]
    public void Risk_3_a_reading_out_of_any_sense_is_not_recorded(double reading)
    {
        Assert.Equal(new TouchdownG(null, null, Reasons.NotRecorded), Touchdown.Judge(reading, "B738"));
        if (double.IsNaN(reading)) return;
        var row = View([Landing(0, reading)]).Logbook[0];
        Assert.Equal((null, null, Reasons.NotRecorded, 150d), (row.G, row.Word, row.GReason, row.Rate));
    }

    [Theory]
    [InlineData(0.5, "soft")]
    [InlineData(6d, "hard")]
    public void Risk_3_the_ends_of_what_can_be_are_landings(double reading, string word) => Assert.Equal(word, Touchdown.Judge(reading, "B738").Word);

    private static BookRow Landing(int day, double? g, double? rate = 150, string? type = "XTWN", string to = "XEXB")
    {
        var row = Row(day, rate: rate, type: type, to: to);
        return row with { Flight = row.Flight with { Metrics = [.. row.Flight.Metrics, Told("landing.g", g)] } };
    }

    [Fact]
    public void Risk_4_no_reading_gives_no_word_in_any_view_of_the_logbook_and_the_rate_stays()
    {
        // With the reading missing, and with no value for it at all.
        foreach (var rows in new[] { new[] { Landing(0, null, 700) }, [Row(0, rate: 700)] })
        {
            var view = View(rows);
            var (row, point, type, airport, latest) =
                (view.Logbook[0], view.You.Trend.Points[0], view.Types[0], view.Airports.Airports.Single(a => a.Code == "XEXB"), view.Home.Week.Latest);
            Assert.Equal((null, null, Reasons.NotRecorded, 700d), (row.G, row.Word, row.GReason, row.Rate));
            Assert.Equal((null, null, 700d), (point.G, point.Word, point.Rate));
            Assert.Empty(type.Landings);
            Assert.Equal((new Figure(null, 0, 1), 700d), (type.G, type.Rate.Value));
            Assert.Equal((null, null), (type.Trend.Points[0].G, type.Trend.Points[0].Word));
            Assert.Equal((new Figure(null, 0, 1), 700d), (airport.G, airport.Rate.Value));
            Assert.NotNull(view.Home.Week.Latest);
            Assert.Equal((null, null, 700d), (latest!.G, latest.Word, latest.Rate));
        }
    }

    [Fact]
    public void Each_view_of_the_logbook_has_the_g_and_the_word_by_the_type()
    {
        // The third has a G and no rate: no point of the rate's line, and a landing of its type all the same.
        var view = View([Landing(0, 1.1), Landing(1, 1.8, type: "B738"), Landing(2, 1.6, rate: null), Landing(3, 1.8)]);
        Assert.Equal([(1.8, "hard"), (1.6, "firm"), (1.8, "firm"), (1.1, "soft")], view.Logbook.Select(r => (r.G!.Value, r.Word!)));
        Assert.All(view.Logbook, r => Assert.Null(r.GReason));
        Assert.Equal([(1.1, "soft"), (1.8, "firm"), (1.8, "hard")], view.You.Trend.Points.Select(p => (p.G!.Value, p.Word!)));
        var (twin, other) = (view.Types.Single(t => t.Key == "XTWN"), view.Types.Single(t => t.Key == "B738"));
        Assert.Equal([new(1.1, "soft"), new(1.6, "firm"), new(1.8, "hard")], twin.Landings);
        Assert.Equal(new Figure(1.6, 3, 3), twin.G);
        Assert.Equal((1.75, true), (twin.Limit.G, twin.Limit.General));
        Assert.Equal((2.2, false), (other.Limit.G, other.Limit.General));
        Assert.Equal(1.7, view.Airports.Airports.Single(a => a.Code == "XEXB").G.Value!.Value, 6);
        Assert.Equal((1.8, "hard"), (view.Home.Week.Latest!.G, view.Home.Week.Latest.Word));
    }

    private static FlightSession Session(IFlightStore store) =>
        new(new FlightRecorder(store), new StageRules(), new SessionRules(), plugins: SimBriefPlugged.Quiet);

    private static TouchdownView Debriefed(FlightSession session, string id) => session.Debrief(id, At(3000)).Debrief!.Figures.Touchdown!;

    private static Func<SimSample, SimSample> Peak(double? g) => s => s with { PeakG = g };

    [Fact]
    public void The_debrief_has_the_g_the_word_and_the_limit_and_keeps_the_rate()
    {
        using var store = QuickStore.Open(_folder.Db);
        DebriefSessionTests.Store(store, "own", 3, type: "B738", change: Peak(1.9));
        DebriefSessionTests.Store(store, "general", 2, type: "XTWN", change: Peak(1.9));
        DebriefSessionTests.Store(store, "none", 1, type: "B738", change: Peak(null));
        DebriefSessionTests.Store(store, "glitch", 0, type: "B738", change: Peak(15));
        var session = Session(store);
        var own = Debriefed(session, "own");
        Assert.Equal((1.9, "firm", null, 2.2, 150), (own.G, own.Word, own.GReason, own.Limit!.G, Math.Round(own.RateFpm!.Value)));
        var general = Debriefed(session, "general");
        Assert.Equal((1.9, "hard", true), (general.G, general.Word, general.Limit!.General));
        foreach (var id in new[] { "none", "glitch" })
        {
            var without = Debriefed(session, id);
            Assert.Equal((null, null, Reasons.NotRecorded, null, 150),
                (without.G, without.Word, without.GReason, without.Limit, Math.Round(without.RateFpm!.Value)));
        }
    }

    [Fact]
    public void A_landing_that_cant_be_judged_has_no_word_and_the_metrics_own_reason()
    {
        using var store = QuickStore.Open(_folder.Db);
        DebriefSessionTests.Store(store, "fast", 0, change: s => s with { PeakG = 1.3, SimRate = 4 });
        var touchdown = Debriefed(Session(store), "fast");
        Assert.Equal((1.3, null, null, Reasons.SimRate), (touchdown.PeakG, touchdown.G, touchdown.Word, touchdown.GReason));
    }

    [Fact]
    public void A_flight_with_a_title_alone_has_the_same_word_in_the_debrief_and_in_the_logbook()
    {
        using var store = QuickStore.Open(_folder.Db);
        DebriefSessionTests.Store(store, "titled", 1, title: "Example Twinjet", change: Peak(1.9));
        DebriefSessionTests.Store(store, "coded", 0, title: "Example Twinjet", type: "B738", change: Peak(1.9));
        var session = Session(store);
        while (session.FillBook(10).More) { }
        var row = session.Insights(At(3000), TimeZoneInfo.Utc).View!.Logbook.Single(r => r.Id == "titled");
        Assert.Equal(("B738", "firm"), (row.Aircraft, row.Word));
        Assert.Equal("firm", Debriefed(session, "titled").Word);
    }

    /// <summary>The example flown to its end, with this G; what the snapshot says of the touchdown then.</summary>
    private static TouchdownView Live(Rig rig, double? g, bool typeTold = true, Func<SimSampled, SimSampled?>? change = null)
    {
        foreach (var signal in Flown.Fixture("example-flight-approach.jsonl").Signals())
        {
            var sent = signal is not SimSampled s ? signal : s with
            {
                Sample = s.Sample with { PeakG = g, AtcModel = typeTold ? s.Sample.AtcModel : "", AtcType = typeTold ? s.Sample.AtcType : "" },
            };
            if (sent is SimSampled sample && change is not null) sent = change(sample);
            if (sent is not null) rig.Session.Handle(sent);
            var flight = rig.Session.Snapshot(signal.At).Flight;
            if (flight is { Status: FlightStatus.Completed }) return flight.Figures.Touchdown!;
        }
        throw new InvalidOperationException("The example did not end.");
    }

    [Fact]
    public void The_live_figures_have_the_word_after_landing()
    {
        using var rig = new Rig(_folder, quick: true);
        var touchdown = Live(rig, 1.9);
        Assert.Equal((1.9, "hard", null, true), (touchdown.G, touchdown.Word, touchdown.GReason, touchdown.Limit!.General));
        var debrief = Debriefed(rig.Session, rig.Session.Snapshot(At(3000)).Flight!.Id);
        Assert.Equal((touchdown.G, touchdown.Word, touchdown.Limit), (debrief.G, debrief.Word, debrief.Limit));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(15d)]
    public void Risk_3_and_4_the_live_figures_have_no_word_without_a_reading_that_can_be_one(double? g)
    {
        using var rig = new Rig(_folder, quick: true);
        var touchdown = Live(rig, g);
        Assert.Equal((null, null, Reasons.NotRecorded, null), (touchdown.G, touchdown.Word, touchdown.GReason, touchdown.Limit));
        Assert.NotNull(touchdown.RateFpm);
    }

    /// <summary>The wheels touch at 2600 s.</summary>
    [Theory]
    [InlineData(Reasons.SimRate, 2560, 2580)]
    [InlineData(Reasons.Slew, 2560, 2580)]
    [InlineData(Reasons.Gap, 2570, 2585)]
    // Only after the contact, inside its 2 s.
    [InlineData(Reasons.Slew, 2601, 2601)]
    public void A_landing_that_cant_be_judged_has_no_word_live_either_and_none_in_the_debrief_and_the_logbook(string reason, int from, int to)
    {
        using var rig = new Rig(_folder, quick: true);
        var live = Live(rig, 1.9, change: s => s.At < At(from) || s.At > At(to) ? s : reason switch
        {
            Reasons.SimRate => s with { Sample = s.Sample with { SimRate = 4 } },
            Reasons.Slew => s with { Sample = s.Sample with { Slew = true } },
            _ => null,
        });
        Assert.Equal((null, null, reason, null, 1.9), (live.G, live.Word, live.GReason, live.Limit, live.PeakG));
        Assert.NotNull(live.RateFpm);
        var debrief = Debriefed(rig.Session, rig.Session.Snapshot(At(3000)).Flight!.Id);
        Assert.Equal((live.G, live.Word, live.GReason, live.RateFpm), (debrief.G, debrief.Word, debrief.GReason, debrief.RateFpm));
        var row = rig.Session.Insights(At(3000), TimeZoneInfo.Utc).View!.Logbook.Single();
        Assert.Equal((live.G, live.Word, live.GReason), (row.G, row.Word, row.GReason));
    }

    [Fact]
    public void The_live_figures_find_the_type_by_the_title_as_the_logbook_does()
    {
        using var rig = new Rig(_folder, quick: true);
        var title = Flown.From("example-flight-approach.jsonl").Flight.AircraftTitle;
        DebriefSessionTests.Store(rig.Store, "coded", 30, title: title, type: "B738");
        Assert.Equal(("firm", 2.2), (Live(rig, 1.9, typeTold: false) is var t ? t.Word : null, t.Limit!.G));
    }
}
