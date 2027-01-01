using WayPoint.Tests.Plugins;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;
using K = WayPoint.Core.Recording.AtcKind;

namespace WayPoint.Tests;

/// <summary>B5: the ATC along the way, kept with the flight. The plan goes along 35 south, from 25 west to 20.965 west.</summary>
public sealed partial class PlanSessionTests
{
    private double _lon = -25;

    private static Outline Strip(double west, double east) => new("X", [[[west, -36, east, -36, east, -34, west, -34]]]);
    private static readonly Outline[] Known = [Strip(-26, -20)];

    private static Station Centre(string callsign, double west, double east) => new(callsign, "134.350", StationKind.Centre, "Example Control", null, [Strip(west, east)], callsign.Split('_')[0], []);
    private static Station Tower(string icao) => new(icao + "_TWR", "118.100", StationKind.Tower, null, icao, [], icao, []);

    private void Hear(params Station[] online) => _session.ApplyNetwork(_session.NetworkRequest()!,
        new(new NetworkRead<NetworkFeed>.Got(new(At(_t), [Pilot()], [], []) { Atc = online, Areas = Known }, At(_t))), At(_t));

    /// <summary>Flies east at about 880 kt, with a feed every 15 seconds; without one when <paramref name="online"/> is null.</summary>
    private void FlyTo(double lon, Station[]? online, double altitude = 25000)
    {
        while (_lon < lon)
        {
            if (online is not null) Hear(online);
            Go(15, _ => Air(altitude, 0) with { Longitude = _lon += 0.005 });
        }
    }

    private void LowTo(double lon, Station[] online)
    {
        while (_lon < lon)
        {
            Hear(online);
            Go(15, _ => Air(1500, 0, 1000) with { Longitude = _lon += 0.001 });
        }
    }

    private void Departs(params Station[] online)
    {
        Go(10, _ => Ground(10, true, lon: _lon += 1e-5));
        Hear(online);
    }

    private void Arrives(params Station[] online)
    {
        Hear(online);
        Go(20, _ => Ground(30, true, lon: _lon += 1e-4));
        Go(10, _ => Ground(0, false, lon: _lon));
        Assert.Equal(FlightStatus.Completed, Flight(_t).Status);
    }

    private IReadOnlyList<AtcSpanRow> AtcOf(string id)
    {
        _session.Shutdown(At(_t));
        return _store.Load(id)!.Atc;
    }

    /// <summary>The rows without a position lie end to end with the others: no moment of the flight is without a row.</summary>
    private static void NoHole(IReadOnlyList<AtcSpanRow> rows)
    {
        var until = rows[0].From;
        foreach (var row in rows.OrderBy(r => r.From))
        {
            Assert.True(row.From <= until, $"Nothing is said from {until:T} to {row.From:T}.");
            if (row.To > until) until = row.To.Value;
        }
    }

    [Fact]
    public void B5_1_the_positions_online_where_the_aircraft_was_are_kept_from_off_blocks_to_the_stand()
    {
        var id = Online();
        Hear(Centre("XEXX_CTR", -26, -24));
        Assert.Empty(AtcOf(id));
        Station[] online = [Centre("XEXX_CTR", -26, -24), Centre("XEYY_CTR", -23, -20)];
        Departs(online);
        FlyTo(-20.965, online);
        // Written at the change, not only at the end.
        Assert.Equal(3, AtcOf(id).Count);
        Arrives(online);
        var rows = AtcOf(id);
        Assert.Equal([(K.Centre, "XEXX_CTR", "Example Control", false), (K.NoneSeen, null, null, false), (K.Centre, "XEYY_CTR", "Example Control", false)],
            rows.Select(r => (r.Kind, r.Callsign, r.Name, r.AtAirport)));
        Assert.All(rows, r => Assert.NotNull(r.To));
        Assert.Equal(_store.Load(id)!.EndedAt, rows[^1].To);
        NoHole(rows);
    }

    /// <summary>It took off at 300 kt, and slows down to that from the 420 it has now.</summary>
    [Fact]
    public void ATC_ahead_in_the_descent_has_the_minutes_of_the_time_to_go()
    {
        Online();
        Departs();
        FlyTo(-22, null);
        Hear(Centre("XEYY_CTR", -21.5, -20));
        Go(16, _ => Air(20000, 0) with { Longitude = -22, GroundSpeedKt = 420 });
        var next = Assert.Single(Flight(_t).Atc!.Next);
        var plan = Plans.Read("matching.json").Plan;
        Assert.Equal(PlanRoute.MinutesAhead(plan, -35, -22, next.DistanceNm!.Value, 420, null, 300)!.Value, next.Minutes!.Value, 6);
        Assert.True(next.Minutes > next.DistanceNm / 420 * 60 + 0.1);
    }

    [Fact]
    public void Risk1_nothing_of_a_controller_is_in_the_file()
    {
        OnTheProgramsFile();
        var id = Online();
        Go(10, _ => Ground(10, true, lon: _lon += 1e-5));
        var text = $$"""
            {"general":{"update_timestamp":"{{At(_t).UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}}"},"pilots":[],"prefiles":[],"controllers":[
             {"cid":90817263,"name":"Casey Exampleperson","callsign":"SUEO_CASEY EXAMPLEPERSON_FSS","frequency":"126.700","facility":1,"rating":97531,"server":"EXAMPLESERVER",
              "text_atis":["Casey says hello","call me on examplechat"],"logon_time":"2026-01-10T09:13:57Z"},
             {"cid":90817264,"name":"Robin Otherperson","callsign":"XEXA_TWR","frequency":"118.100","facility":4,"rating":97532,"text_atis":["Robin was here"]}]}
            """;
        _session.ApplyNetwork(_session.NetworkRequest()!, new(new NetworkRead<NetworkFeed>.Got(Plugins.VatsimPlugged.Feed(text), At(_t))), At(_t));
        var rows = AtcOf(id);
        Assert.Contains(rows, r => r is { Kind: K.Centre, Callsign: "SUEO_FSS" });
        Assert.Contains(rows, r => r is { Kind: K.Tower, Callsign: "XEXA_TWR", AtAirport: true });
        _store.Dispose();
        var file = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(_folder.Db));
        Assert.Contains("SUEO_FSS", file);
        foreach (var person in new[] { "90817263", "90817264", "Casey", "CASEY", "Robin", "person", "PERSON", "97531", "97532", "EXAMPLESERVER", "examplechat", "126.700" })
            Assert.DoesNotContain(person, file);
        using var rig = new Rig(_folder);
        Assert.Equal(["flight_id", "seq", "kind", "callsign", "name", "at_airport", "from_at", "to_at"],
            rig.Query("SELECT name FROM pragma_table_info('atc_spans') ORDER BY cid").Select(r => (string)r[0]!));
    }

    [Fact]
    public void Risk2_a_feed_that_fails_for_20_minutes_is_not_known_and_the_share_is_over_the_rest()
    {
        var id = Online();
        Station[] online = [Centre("XEXX_CTR", -26, -23)];
        Departs(online);
        FlyTo(-23.8, online);
        var dead = _t;
        Go(1200, t => Air(25000, 0) with { Longitude = _lon += 0.0005 });
        Assert.True(_lon < -23);
        var back = _t;
        FlyTo(-20.965, online);
        Arrives(online);
        var rows = AtcOf(id);
        Assert.Equal([K.Centre, K.Unknown, K.Centre, K.NoneSeen], rows.Select(r => r.Kind));
        // Not known once the last feed is old.
        var unknown = rows[1];
        Assert.InRange((unknown.To!.Value - unknown.From).TotalMinutes, 18, 20);
        Assert.InRange(unknown.From, At(dead), At(dead + 90));
        Assert.Equal(At(back), unknown.To);
        double Long(AtcSpanRow r) => (r.To!.Value - r.From).TotalSeconds;
        Assert.Equal((Long(rows[0]) + Long(rows[2])) / (Long(rows[0]) + Long(rows[2]) + Long(rows[3])), AtcAlong.Share(rows)!.Value, 9);
        NoHole(rows);
    }

    public enum PlanHeld { Route, NoRoute, NoPlan }

    [Theory]
    [InlineData(PlanHeld.Route)]
    [InlineData(PlanHeld.NoRoute)]
    [InlineData(PlanHeld.NoPlan)]
    public void Risk3_the_towers_of_both_airports_are_kept_only_near_them_and_a_third_one_never(PlanHeld plan)
    {
        _directory = AirportDirectoryTests.Read("# example\n# countries\nXA\tExampleland\n# airports\nXEXA\t\tExample Field\tExampleton\tXA\t-35\t-25\tS\nXEXB\t\tOther Field\tExampleton\tXA\t-35\t-20.965\tS\n");
        _session = New(_store);
        WithVatsim();
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(OnVatsim, At(0)));
        var id = _session.FlightId!;
        if (plan != PlanHeld.NoPlan)
        {
            var read = Plans.Read("matching.json", SimBriefAddress.StaticId(id));
            _session.PlanArrived(_session.PressedTicket(), plan == PlanHeld.Route ? read : read with { Plan = read.Plan with { Fixes = [] } }, At(1));
        }
        _t = 2;
        Go(5, _ => Ground());
        // XEXC lies beside the way, and the centre holds the middle of it.
        Station[] online = [Tower("XEXA"), Tower("XEXB"), Tower("XEXC"), Centre("XEXX_CTR", -24, -22)];
        Departs(online);
        FlyTo(-20.965, online);
        Arrives(online);
        var rows = AtcOf(id);
        NoHole(rows);
        Assert.Equal(["XEXA_TWR", "XEXX_CTR", "XEXB_TWR"], rows.Where(r => r.Callsign is not null).Select(r => r.Callsign));
        Assert.Equal([true, false, true], rows.Where(r => r.Callsign is not null).Select(r => r.AtAirport));
        // 10 NM are 0.2 degrees here, about 40 s at this speed: far less than the way to the centre.
        foreach (var tower in rows.Where(r => r.Kind == K.Tower)) Assert.InRange((tower.To!.Value - tower.From).TotalSeconds, 30, 90);
        Assert.Equal([K.Tower, K.NoneSeen, K.Centre, K.NoneSeen, K.Tower], rows.Select(r => r.Kind));
    }

    /// <summary>30 towers of a busy evening, none at an airport of this flight: 27 whose places are known, and 3 whose are not.</summary>
    [Theory]
    [InlineData("XQAA,KQAB,ZZQ", false)]
    [InlineData("XQAA,XQAB,XEQQ", true)]
    public void Risk3_a_tower_whose_place_is_not_known_counts_only_in_its_own_part_of_the_world(string unplaced, bool here)
    {
        var far = Enumerable.Range(0, 27).Select(i => $"XW{(char)('A' + i / 26)}{(char)('A' + i % 26)}").ToList();
        _directory = AirportDirectoryTests.Read("# example\n# countries\nXA\tExampleland\n# airports\nXEXA\t\tExample Field\tExampleton\tXA\t-35\t-25\tS\nXEXB\t\tOther Field\tExampleton\tXA\t-35\t-20.965\tS\n"
            + string.Concat(far.Select((c, i) => $"{c}\t\tFar Field\tExampleton\tXA\t40\t{i}\tS\n")));
        _session = New(_store);
        var id = Online();
        Station[] online = [.. far.Concat(unplaced.Split(',')).Select(Tower)];
        Assert.Equal(30, online.Length);
        Departs(online);
        LowTo(-24.9, online);
        var up = _t;
        FlyTo(-21.1, online);
        var down = _t;
        LowTo(-20.965, online);
        Arrives(online);
        var rows = AtcOf(id);
        NoHole(rows);
        Assert.Equal(here ? [K.Unknown, K.NoneSeen, K.Unknown] : [K.NoneSeen], rows.Select(r => r.Kind));
        if (!here) return;
        Assert.InRange(rows[1].From, At(up), At(up + 20));
        Assert.InRange(rows[1].To!.Value, At(down), At(down + 20));
    }

    private const string American = "# example\n# countries\nXA\tExampleland\n# airports\nKXAA\tXAA\tExample Field\tExampleton\tXA\t-35\t-25\tS\nKBAK\tCLU\tOther Field\tExampleton\tXA\t-35\t-20.965\tS\n";

    /// <summary>A flight from KXAA to KBAK, without a plan.</summary>
    private string OnlineInAmerica(string more = "") => OnlineFrom("KXAA", "KBAK", American + more);

    private string OnlineFrom(string from, string to, string airports)
    {
        _directory = AirportDirectoryTests.Read(airports);
        _session = New(_store);
        WithVatsim();
        Connect(0);
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.SimBriefVatsim, from: from, to: to), At(0)));
        _t = 2;
        Go(5, _ => Ground());
        return _session.FlightId!;
    }

    private static Station ThreeLetters(string code) => Tower(code) with { Airport = null };

    [Fact]
    public void Risk3_the_tower_of_the_destination_that_is_named_by_three_letters_is_kept()
    {
        var id = OnlineInAmerica();
        Station[] online = [ThreeLetters("CLU")];
        Departs(online);
        FlyTo(-20.965, online);
        Arrives(online);
        var rows = AtcOf(id);
        NoHole(rows);
        Assert.Equal([(K.NoneSeen, null), (K.Tower, "CLU_TWR")], rows.Select(r => (r.Kind, r.Callsign)));
    }

    /// <summary>MAN_TWR is the tower of KMAN, far away; the flight ends at EGCC, whose IATA code is MAN.</summary>
    [Fact]
    public void Risk3_an_American_tower_is_not_that_of_a_destination_elsewhere_with_the_same_three_letters()
    {
        var id = OnlineFrom("XEXA", "EGCC", American[..American.IndexOf("KXAA", StringComparison.Ordinal)]
            + "XEXA\tXAA\tExample Field\tExampleton\tXA\t-35\t-25\tS\nEGCC\tMAN\tOther Field\tExampleton\tXA\t-35\t-20.965\tS\nKMAN\t\tFar Field\tExampleton\tXA\t40\t0\tS\n");
        Station[] online = [ThreeLetters("MAN")];
        Departs(online);
        FlyTo(-20.965, online);
        Arrives(online);
        var rows = AtcOf(id);
        NoHole(rows);
        Assert.Equal([K.NoneSeen], rows.Select(r => r.Kind));
    }

    /// <summary>30 towers of an invented American evening, none at this flight's airports: 15 by four letters and 15 by three, all but the last known.</summary>
    [Theory]
    [InlineData("QAA", false)]
    [InlineData("ZZQ", true)]
    public void Risk3_in_America_one_tower_of_three_letters_that_nobody_knows_leaves_the_low_part_unknown(string last, bool here)
    {
        var far = Enumerable.Range(0, 28).Select(i => (Icao: $"KW{(char)('A' + i / 26)}{(char)('A' + i % 26)}", Iata: $"W{(char)('A' + i / 26)}{(char)('A' + i % 26)}")).ToList();
        var id = OnlineInAmerica(string.Concat(far.Append((Icao: "KRRR", Iata: "QAA")).Select((c, i) => $"{c.Icao}\t{c.Iata}\tFar Field\tExampleton\tXA\t40\t{i}\tS\n")));
        Station[] online = [.. far.Take(15).Select(c => Tower(c.Icao)), .. far.Skip(15).Select(c => ThreeLetters(c.Iata)), ThreeLetters(far[0].Iata), ThreeLetters(last)];
        Assert.Equal(30, online.Length);
        Departs(online);
        LowTo(-24.9, online);
        FlyTo(-21.1, online);
        LowTo(-20.965, online);
        Arrives(online);
        var rows = AtcOf(id);
        NoHole(rows);
        Assert.Equal(here ? [K.Unknown, K.NoneSeen, K.Unknown] : [K.NoneSeen], rows.Select(r => r.Kind));
    }

    /// <summary>Down at an airport of its own beside the way: XEXD, at 23 west.</summary>
    [Theory]
    [InlineData("XEXD\t\tThird Field\tExampleton\tXA\t-35\t-23\tS\n", true)]
    // Two are near, so it can't be told which one it is; and one whose place is not known.
    [InlineData("XEXD\t\tThird Field\tExampleton\tXA\t-35\t-23\tS\nXEXG\t\tFourth Field\tExampleton\tXA\t-35\t-23.05\tS\n", false)]
    [InlineData("", false)]
    public void Risk3_after_a_diversion_that_airport_s_tower_is_kept_where_it_is_known_to_be_the_place_and_else_nobody_is_said_to_be_missing(string airports, bool known)
    {
        _directory = AirportDirectoryTests.Read("# example\n# countries\nXA\tExampleland\n# airports\nXEXA\t\tExample Field\tExampleton\tXA\t-35\t-25\tS\n" + airports);
        _session = New(_store);
        var id = Online();
        Departs();
        FlyTo(-23.1, []);
        var low = _t;
        Hear(Tower("XEXD"));
        Go(15, _ => Air(1500, 0, 1000) with { Longitude = _lon += 0.005 });
        Hear(Tower("XEXD"));
        Go(20, _ => Ground(30, true, lon: _lon += 1e-4));
        Hear(Tower("XEXD"));
        Go(20, _ => Ground(20, true, lon: _lon += 1e-4));
        Hear(Tower("XEXD"));
        Go(10, _ => Ground(0, false, lon: _lon));
        // It waits there for the pilot's End this flight.
        Assert.Equal(FlightStatus.Open, Flight(_t).Status);
        var rows = AtcOf(id);
        NoHole(rows);
        Assert.Equal(known ? [K.NoneSeen, K.Unknown, K.Tower] : [K.NoneSeen, K.Unknown], rows.Select(r => r.Kind));
        Assert.InRange(rows[0].To!.Value, At(low - 15), At(low + 20));
        if (known) Assert.Equal(("XEXD_TWR", true), (rows[2].Callsign, rows[2].AtAirport));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_restart_in_cruise_keeps_the_earlier_rows_and_the_time_it_was_down_is_not_known(bool ended)
    {
        OnTheProgramsFile();
        var id = Online();
        Station[] online = [Centre("XEXX_CTR", -26, -20)];
        Departs();
        FlyTo(-24.5, []);
        FlyTo(-23, online);
        // Ended in order, or cut off a moment after a save.
        if (ended) _session.Shutdown(At(_t));
        var before = _store.Load(id)!;
        var last = before.State.Detector.LastAt!.Value;
        Assert.Equal([K.NoneSeen, K.Centre], before.Atc.Select(r => r.Kind));
        Assert.Null(before.Atc[1].To);

        _t += 900;
        Reopen();
        Connect(_t);
        Go(3, _ => Air(25000, 0) with { Longitude = _lon += 0.005 });
        // Under the question nothing is looked at.
        Assert.Equal([before.Atc[0], before.Atc[1] with { To = last }], _store.Load(id)!.Atc);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        Hear(online);
        var seen = At(_t);
        FlyTo(-20.965, online);
        Arrives(online);
        var rows = AtcOf(id);
        Assert.Equal([before.Atc[0], before.Atc[1] with { To = last }], rows.Take(2));
        Assert.Equal((K.Unknown, last), (rows[2].Kind, rows[2].From));
        Assert.InRange(rows[2].To!.Value, At(_t).AddHours(-1), seen);
        Assert.Equal(K.Centre, rows[^1].Kind);
        // Before the first feed since is not known either, so all of the time down lies in rows that say so.
        Assert.All(rows, r => Assert.True(r.Kind == K.Unknown || r.To <= last || r.From >= seen));
        NoHole(rows);
    }

    [Fact]
    public void A_sim_that_closed_ends_the_rows_there()
    {
        var id = Online();
        Station[] online = [Centre("XEXX_CTR", -26, -20)];
        Departs(online);
        FlyTo(-24, online);
        _session.Handle(new SimClosed(At(_t)));
        var closed = At(_t);
        Go(1, _ => Air(25000, 0));
        for (var i = 0; i < 60; i++) _session.Tick(At(_t += 15));
        var row = Assert.Single(AtcOf(id));
        Assert.Equal((K.Centre, closed), (row.Kind, row.To));
    }

    [Fact]
    public void B5_4_a_flight_that_is_not_on_the_network_keeps_nothing()
    {
        _change = Near;
        Connect(0);
        var id = Picked();
        _t = 2;
        Go(5, _ => Ground());
        Taxi();
        Climb();
        Land();
        Assert.Equal(FlightStatus.Completed, Flight(_t).Status);
        Assert.Empty(AtcOf(id));
        Assert.Null(AtcAlong.Share([]));
    }

    /// <summary>Every place that uses the table: the save, the read at a restart, the end and the discard.</summary>
    [Fact]
    public void Risk5_a_file_left_at_version_12_works_without_the_table()
    {
        _store.Dispose();
        using (FlightStore.Open(_folder.Db)) { }
        using (var made = new Rig(_folder)) made.Query(OldBooks.Back(12));
        // A folder in the copy's place: it can't be written, so the file stays as it is.
        Directory.CreateDirectory(FlightStore.CopyOf(_folder.Db, 12) + ".part");
        OnTheProgramsFile();
        var id = Online();
        Station[] online = [Centre("XEXX_CTR", -26, -20)];
        Departs(online);
        FlyTo(-24, online);
        Assert.Empty(AtcOf(id));
        Reopen();
        Connect(_t);
        Go(3, _ => Air(25000, 0) with { Longitude = _lon += 0.005 });
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t)));
        FlyTo(-20.965, online);
        Arrives(online);
        Assert.Empty(AtcOf(id));
        Assert.False(_session.Snapshot(At(_t)).Recorder.State == RecorderState.Failed);
        Assert.Equal(FlightStatus.Completed, _store.Load(id)!.Status);
        _store.Discard(id);
        Assert.Null(_store.Load(id));
        using (var rig = new Rig(_folder, quick: false)) Assert.Empty(rig.Query("SELECT name FROM sqlite_master WHERE name = 'atc_spans'"));
    }
}
