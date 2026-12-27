using WayPoint.Core;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;
using K = WayPoint.Core.Recording.AtcKind;

namespace WayPoint.Tests;

/// <summary>B5: the rows of the ATC along the way, and their table. Those of a whole flight are in <see cref="PlanSessionTests"/>.</summary>
public sealed class AtcAlongTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private static AtcSpanRow Row(K kind, int from, int? to, string? callsign = null) =>
        new(kind, callsign, null, kind == K.Tower, At(from), to is { } t ? At(t) : null);

    /// <summary>One look every 15 seconds: "n" none seen, "?" not known, "a" and "b" two centres, "c" both of them.</summary>
    private static IReadOnlyList<AtcSpanRow> Looks(string said, IReadOnlyList<AtcSpanRow>? rows = null, int from = 0, int? last = null)
    {
        rows ??= [];
        for (var i = 0; i < said.Length; i++, last = from, from += 15)
        {
            AtcSpanRow A = Row(K.Centre, from, null, "XEXX_CTR"), B = Row(K.Centre, from, null, "XEYY_CTR");
            rows = AtcAlong.Look(rows, said[i] switch { 'n' => [Row(K.NoneSeen, from, null)], '?' => [Row(K.Unknown, from, null)], 'a' => [A], 'b' => [B], _ => [A, B] },
                At(from), last is { } l ? At(l) : null);
        }
        return rows;
    }

    [Fact]
    public void A_change_ends_a_row_and_begins_the_next_and_two_at_once_have_one_each()
    {
        Assert.Equal([Row(K.NoneSeen, 0, 30), Row(K.Centre, 30, 60, "XEXX_CTR"), Row(K.Centre, 45, 90, "XEYY_CTR"), Row(K.Unknown, 90, null)], Looks("nnacbb?"));
        // Without a change the list stays the same one, so nothing is written.
        var rows = Looks("na");
        Assert.Same(rows, Looks("aaa", rows, 30, 15));
    }

    [Fact]
    public void A_time_without_a_look_is_not_known_and_no_row_spans_it()
    {
        // The PC slept.
        Assert.Equal([Row(K.Centre, 0, 15, "XEXX_CTR"), Row(K.Unknown, 15, 900), Row(K.Centre, 900, null, "XEXX_CTR")], Looks("a", Looks("aa"), 900, 15));
        // wayPoint was started again: what was open ended with the last sample.
        var before = AtcAlong.Cut(Looks("na"), At(20));
        Assert.Equal([Row(K.NoneSeen, 0, 15), Row(K.Centre, 15, 20, "XEXX_CTR")], before);
        Assert.Equal([.. before, Row(K.Unknown, 20, 60), Row(K.Centre, 60, null, "XEXX_CTR")], Looks("a", before, 60));
        // Not known before and after it: one row.
        Assert.Equal([Row(K.Unknown, 0, null)], Looks("?", AtcAlong.Cut(Looks("??"), At(20)), 900));
    }

    [Fact]
    public void The_end_closes_what_is_open_and_says_not_known_where_nobody_looked()
    {
        Assert.Equal([Row(K.NoneSeen, 0, 20)], AtcAlong.End(Looks("nn"), At(20), At(15)));
        Assert.Equal([Row(K.NoneSeen, 0, 15), Row(K.Unknown, 15, 500)], AtcAlong.End(Looks("nn"), At(500), At(15)));
        Assert.Equal([Row(K.NoneSeen, 0, 20), Row(K.Unknown, 20, 25)], AtcAlong.End(AtcAlong.Cut(Looks("nn"), At(20)), At(25), null));
        // The stand is told a while after it was reached: nothing begins after the end.
        Assert.Equal([Row(K.NoneSeen, 0, 10)], AtcAlong.End(Looks("na"), At(10), At(15)));
        Assert.Empty(AtcAlong.End([], At(20), null));
    }

    [Fact]
    public void Risk2_the_share_is_taken_over_the_time_that_is_known()
    {
        Assert.Equal(0.25, AtcAlong.Share([Row(K.Centre, 0, 100, "XEXX_CTR"), Row(K.Unknown, 100, 1300), Row(K.NoneSeen, 1300, 1600)]));
        // Two at once count once, one inside another too.
        Assert.Equal(0.5, AtcAlong.Share([Row(K.Centre, 0, 100, "XEXX_CTR"), Row(K.Tower, 20, 40, "XEXA_TWR"), Row(K.Centre, 50, 150, "XEYY_CTR"), Row(K.NoneSeen, 150, 300)]));
        Assert.Equal(0, AtcAlong.Share([Row(K.NoneSeen, 0, 10)]));
        Assert.Null(AtcAlong.Share([]));
        Assert.Null(AtcAlong.Share([Row(K.Unknown, 0, 1000)]));
    }

    // Risks 1 and 4: what the feed says.

    /// <summary>A controller chooses the middle part freely: it is never kept, whatever it is.</summary>
    [Theory]
    [InlineData("XEXA_TWR", "XEXA_TWR")]
    [InlineData("XE-U_CTR", "XE-U_CTR")]
    [InlineData("XEXX_N_CTR", "XEXX_CTR")]
    [InlineData("XEXX__CTR", "XEXX_CTR")]
    [InlineData("XEXX_JS_CTR", "XEXX_CTR")]
    [InlineData("XEXX_JOHN SMITH_CTR", "XEXX_CTR")]
    [InlineData("XEXX_JOHN_SMITH_CTR", "XEXX_CTR")]
    [InlineData("XEXX_<b>_CTR", "XEXX_CTR")]
    [InlineData("XEXX_CTR_JOHN", null)]
    [InlineData("XEXX_JOHN", null)]
    [InlineData("XEXX JOHN_CTR", null)]
    [InlineData("xexx_CTR", null)]
    [InlineData("XEXX_ctr", null)]
    [InlineData("XEXX_CTR ", null)]
    [InlineData("X\u0415XX_CTR", null)]
    [InlineData("XE\u200bXX_CTR", null)]
    [InlineData("<b>_CTR", null)]
    [InlineData("LONGSMITH_CTR", null)]
    [InlineData("XEXX", null)]
    [InlineData("_CTR", null)]
    [InlineData("", null)]
    public void Risk1_a_callsign_is_kept_as_its_code_and_its_ending_and_nothing_of_a_free_middle_part(string callsign, string? kept) =>
        Assert.Equal(kept, AtcAlong.CallsignOf(Position(callsign, StationKind.Centre)));

    [Fact]
    public void Risk1_a_callsign_that_does_not_begin_with_the_station_s_code_is_refused()
    {
        Assert.Null(AtcAlong.CallsignOf(Position("JOHN_CTR", StationKind.Centre) with { Prefix = "XEXX" }));
        Assert.Null(AtcAlong.CallsignOf(Position("JOHN_CTR", StationKind.Centre) with { Prefix = null }));
    }

    [Theory]
    [InlineData("Example Control 2", true)]
    [InlineData("Example-North_1", true)]
    [InlineData("<b>Example</b>", false)]
    [InlineData("Example & Control", false)]
    [InlineData("\"Example\"", false)]
    [InlineData("Example\nControl", false)]
    // Turned round, invisible, and a letter that only looks like an "a".
    [InlineData("Example\u202eControl", false)]
    [InlineData("Example\u200bControl", false)]
    [InlineData("Ex\u0430mple", false)]
    [InlineData(" ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Risk4_a_name_with_anything_but_plain_letters_figures_space_and_two_signs_is_refused(string? text, bool kept) =>
        Assert.Equal(kept ? text : null, NameOf(text));

    [Fact]
    public void Risk4_a_name_of_more_than_40_characters_is_refused()
    {
        Assert.NotNull(NameOf(new('X', 40)));
        Assert.Null(NameOf(new('X', 41)));
        Assert.Null(NameOf(new('X', 200)));
    }

    private static string? NameOf(string? name) => AtcAlong.NameOf(Position("XEXX_CTR", StationKind.Centre, name));

    private static readonly Outline Everywhere = new("X", [[[-10, -10, 10, -10, 10, 10, -10, 10]]]);

    private static IReadOnlyList<AtcSpanRow> Seen(params Station[] online) => AtcAlong.Seen(online, [Everywhere], (0.5, 0.5), false, ["XEXA"], [], null, At(0));

    [Theory]
    // Near, and its place known; a little farther; far off; no place for its airport; no airport at all.
    [InlineData("XEXN", true, true)]
    [InlineData("XEXN", false, false)]
    [InlineData("XEXF", true, false)]
    [InlineData("XEXQ", true, true)]
    [InlineData("XEXQ", false, false)]
    // No place, and a code of another part of the world.
    [InlineData("XQXQ", true, false)]
    [InlineData(null, true, true)]
    public void Risk3_a_tower_of_another_airport_that_may_be_here_is_not_known_while_the_aircraft_is_low(string? airport, bool low, bool unknown)
    {
        static (double, double)? Where(string icao) => icao switch { "XEXN" => (0.5, 0.6), "XEXF" => (0.5, 1), _ => null };
        Assert.Equal([Row(unknown ? K.Unknown : K.NoneSeen, 0, null)],
            AtcAlong.Seen([Position("XEXN_TWR", StationKind.Tower, airport: airport)], [Everywhere], (0.5, 0.5), low, [], ["XEXA"], Where, At(0)));
    }

    [Theory]
    // Two letters in most of the world, one in the United States, Canada and Australia.
    [InlineData("XEQQ", "XEXA", true)]
    [InlineData("XQQQ", "XEXA", false)]
    [InlineData("CSQQ", "CYXX", true)]
    [InlineData("KQQQ", "KBAK", true)]
    [InlineData("YQQQ", "YBXX", true)]
    [InlineData("KQQQ", "CYXX", false)]
    // Three letters: only where towers are named so.
    [InlineData("QQQ", "KBAK", true)]
    [InlineData("QQQ", "PHXX", true)]
    [InlineData("QQQ", "CYXX", true)]
    [InlineData("QQQ", "TJXX", true)]
    [InlineData("QQQ", "TIXX", true)]
    [InlineData("QQQ", "TNXX", false)]
    [InlineData("QQQ", "XEXA", false)]
    [InlineData("XEQ", "XEXA", false)]
    [InlineData("Q", "XEXA", true)]
    public void Risk3_the_letters_of_a_code_say_whether_its_airport_may_be_around(string code, string around, bool same) =>
        Assert.Equal(same, AtcAlong.SamePart(code, around));

    /// <summary>The shipped list: these towers have an IATA code that is not the end of their ICAO code.</summary>
    [Theory]
    [InlineData("CLU", "KBAK")]
    [InlineData("BFP", "KBVI")]
    [InlineData("AKC", "KAKR")]
    [InlineData("AKR", "KAKR")]
    [InlineData("SJU", "TJSJ")]
    [InlineData("STT", "TIST")]
    public void Risk3_a_tower_named_by_three_letters_is_found_in_the_shipped_list(string code, string icao)
    {
        var airports = WayPoint.Core.Airports.AirportDirectory.Shipped();
        var at = airports.Find(icao)!;
        Assert.Equal(icao, airports.ByThreeLetters(code, [.. airports.Near(at.Lat!.Value, at.Lon!.Value, AtcAlong.RegionNm)]));
    }

    [Fact]
    public void Risk3_three_letters_that_fit_two_airports_around_name_none()
    {
        var airports = AirportDirectoryTests.Read("# example\n# countries\nXA\tExampleland\n# airports\nKQQA\tQQB\tExample Field\tExampleton\tXA\t40\t-85\tS\nKQQB\t\tOther Field\tExampleton\tXA\t40\t-85.1\tS\nXEQA\tQQE\tFar Field\tExampleton\tXA\t0\t0\tS\n");
        Assert.Null(airports.ByThreeLetters("QQB", ["KQQA", "KQQB"]));
        Assert.Equal("KQQB", airports.ByThreeLetters("QQB", ["KQQB"]));
        Assert.NotNull(airports.ByThreeLetters("QQB", []));
        // Elsewhere in the world no tower is named so.
        Assert.Null(airports.ByThreeLetters("QQE", ["XEQA"]));
        Assert.Null(airports.ByThreeLetters("QQC", ["KQQA", "KQQB"]));
    }

    /// <summary>The three letters are the IATA code of the field the aircraft is at, but the tower is an American one.</summary>
    [Theory]
    [InlineData("MAN", "EGCC", "KMAN")]
    [InlineData("LUX", "ELLX", "KLUX")]
    [InlineData("ORK", "EICK", "KORK")]
    [InlineData("AGA", "GMAD", "PAGA")]
    public void Risk3_a_tower_named_by_three_letters_is_never_that_of_a_field_elsewhere_with_this_IATA_code(string code, string at, string tower)
    {
        var airports = WayPoint.Core.Airports.AirportDirectory.Shipped();
        var place = airports.Find(at)!;
        Assert.Equal(code, place.Iata);
        Assert.Equal(tower, airports.ByThreeLetters(code, [.. airports.Near(place.Lat!.Value, place.Lon!.Value, AtcAlong.RegionNm)]));
    }

    [Fact]
    public void Risk3_in_the_whole_shipped_list_three_letters_give_only_fields_where_towers_are_named_so()
    {
        var airports = WayPoint.Core.Airports.AirportDirectory.Shipped();
        var all = airports.Near(0, 0, 11000).ToList();
        Assert.Equal(airports.Count, all.Count);
        var wrong = all.Where(icao => new[] { airports.Find(icao)!.Iata, icao[1..] }.OfType<string>()
            .Any(code => airports.ByThreeLetters(code, [icao]) is { } found && !(found[0] is 'K' or 'P' or 'C' || found[..2] is "TJ" or "TI")));
        Assert.Empty(wrong);
    }

    [Fact]
    public void Two_parts_of_one_position_are_one_row()
    {
        Assert.Equal([Row(K.Centre, 0, null, "XEXX_CTR")], Seen(Position("XEXX_N_CTR", StationKind.Centre), Position("XEXX_S_CTR", StationKind.Centre)));
    }

    /// <summary>What is kept agrees with what the page says of the same place, also with a station that can't be placed.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("XEXX_CTR,XEYY_CTR")]
    [InlineData("XEQQ_CTR")]
    [InlineData("XEQQ_APP,XEZZ_CTR")]
    [InlineData("XEXB_APP")]
    public void The_rows_say_what_the_spans_of_the_route_say_where_the_aircraft_is(string online)
    {
        Station[] stations = [.. online.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(c => SectorsTests.On(c))];
        var areas = SectorsTests.Made().Areas;
        var plan = Plans.Read("matching.json").Plan with
        {
            Origin = new("XEXA", 0.5, 0.1), Destination = new("XEXC", 0.5, 7),
            Fixes = [new("XAAAB", 0.5, 0.2, null, null, null), new("XAAAC", 0.5, 6.9, null, null, null)],
        };
        foreach (var lon in new[] { 0.5, 1.5, 2.5, 3.6, 4.5, 6 })
        {
            var spans = new AtcAhead(stations, plan, 0.5, lon, 300, false, areas).View.Spans.Where(s => s.Here).Select(s => s.Callsign ?? s.Kind).Order();
            var seen = AtcAlong.Seen(stations, areas, (0.5, lon), false, [], [], null, At(0)).Select(r => r.Callsign ?? OldNames.Of(r.Kind)).Order();
            Assert.Equal(spans, seen);
        }
    }

    [Fact]
    public void Risk2_what_can_t_be_read_is_not_known()
    {
        Assert.Equal([Row(K.NoneSeen, 0, null)], Seen());
        Assert.Equal([Row(K.Unknown, 0, null)], AtcAlong.Seen(null, [Everywhere], (0.5, 0.5), false, [], [], null, At(0)));
        Assert.Equal([Row(K.Unknown, 0, null)], AtcAlong.Seen([], [Everywhere], null, false, [], [], null, At(0)));
        Assert.Equal([Row(K.Unknown, 0, null)], AtcAlong.Seen([], [], (0.5, 0.5), false, [], [], null, At(0)));
    }

    private static Station Position(string callsign, StationKind kind, string? name = null, string? airport = null) =>
        new(callsign, "134.350", kind, name, airport, kind == StationKind.Tower ? [] : [Everywhere], callsign.Split('_')[0], []);

    [Fact]
    public void Risk4_a_position_whose_callsign_is_refused_is_not_known_and_never_none()
    {
        Assert.Equal([Row(K.Unknown, 0, null)], Seen(Position("<b>", StationKind.Centre)));
        Assert.Equal([Row(K.Unknown, 0, null)], Seen(Position(new('X', 200), StationKind.Tower, airport: "XEXA")));
        // Beside one that can be kept it is left out, and a name that is refused costs only the name.
        Assert.Equal([Row(K.Centre, 0, null, "XEXX_CTR"), Row(K.Tower, 0, null, "XEXA_TWR")],
            Seen(Position("XEXA_TWR", StationKind.Tower, "<i>Example</i>", "XEXA"), Position("<b>", StationKind.Centre), Position("XEXX_CTR", StationKind.Centre, new('n', 200))));
        Assert.Equal("Example Control", Assert.Single(Seen(Position("XEXX_CTR", StationKind.Centre, "Example Control"))).Name);
    }

    [Fact]
    public void Risk4_a_flight_has_at_most_200_rows_and_the_last_is_not_known_to_its_end()
    {
        var rows = Looks(string.Concat(Enumerable.Repeat("anc", 400)));
        Assert.Equal(AtcAlong.Most, rows.Count);
        Assert.Equal((K.Unknown, (DateTimeOffset?)null), (rows[^1].Kind, rows[^1].To));
        Assert.All(rows.SkipLast(1), r => Assert.NotNull(r.To));
        // Also after a restart, and at the end.
        var end = 1200 * 15;
        rows = AtcAlong.End(Looks("anc", AtcAlong.Cut(rows, At(end)), end + 600), At(end + 640), At(end + 630));
        Assert.Equal((AtcAlong.Most, K.Unknown, At(end + 640)), (rows.Count, rows[^1].Kind, rows[^1].To));
    }

    // Risk 5: the file.

    private static StoredFlight Flight(params AtcSpanRow[] atc) => new()
    {
        Id = "a", Source = "real", StartedAt = At(0), EndedAt = At(1000), Status = FlightStatus.Completed, Atc = atc,
    };

    private static void Save(FlightStore store, StoredFlight flight) => store.Save(new(flight, [], [], []) { Atc = flight.Atc });

    [Fact]
    public void A_list_of_flights_gives_each_its_own_rows_in_their_order_and_rows_that_are_not_named_stay()
    {
        using var store = FlightStore.Open(_folder.Db);
        AtcSpanRow[] one = [Row(K.Tower, 60, 90, "XEXA_TWR"), Row(K.Centre, 10, 50, "XEXX_CTR") with { Name = "Example Control" }], other = [Row(K.Unknown, 20, null)];
        Save(store, Flight(one));
        Save(store, Flight() with { Id = "none" });
        Save(store, Flight(other) with { Id = "b" });
        store.Save(new(Flight(), [], [], []));
        var read = store.LoadNewest("real", 10).ToDictionary(f => f.Id, f => f.Atc);
        Assert.Equal(one, read["a"]);
        Assert.Empty(read["none"]);
        Assert.Equal(other, read["b"]);
    }

    [Fact]
    public void A_damaged_row_costs_only_itself()
    {
        using var store = FlightStore.Open(_folder.Db);
        var flight = Flight(Row(K.Centre, 0, 10, "XEXX_CTR"), Row(K.NoneSeen, 10, 20), Row(K.Centre, 20, 30, "XEYY_CTR"));
        Save(store, flight);
        using (var rig = new Rig(_folder)) rig.Query("UPDATE atc_spans SET kind = '<b>' WHERE seq = 0; UPDATE atc_spans SET callsign = NULL WHERE seq = 2");
        Assert.Equal([flight.Atc[1]], store.Load("a")!.Atc);
    }

    public static TheoryData<int> Older => [.. Enumerable.Range(1, FlightStore.NewestVersion - 1)];

    /// <summary>The row counts of every table of an older book are held by <see cref="GapsTests"/>, up to the newest version.</summary>
    [Theory]
    [MemberData(nameof(Older))]
    public void Risk5_a_book_of_each_older_version_opens_twice_and_keeps_the_ATC_from_then_on(int version)
    {
        using (var store = FlightStore.Open(_folder.Db)) Save(store, Flight());
        using (var rig = new Rig(_folder)) rig.Query(OldBooks.Back(version));
        var flight = Flight(Row(K.Centre, 0, 10, "XEXX_CTR"));
        using (var store = FlightStore.Open(_folder.Db))
        {
            Assert.Empty(store.Load("a")!.Atc);
            Save(store, flight);
        }
        using var again = FlightStore.Open(_folder.Db);
        Assert.Equal(flight.Atc, again.Load("a")!.Atc);
    }
}
