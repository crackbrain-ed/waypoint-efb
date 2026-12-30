using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>The sim's answers for one invented airport at 1, 1.</summary>
internal static class ExampleAirport
{
    public static IEnumerable<LinkAirport> Answer(AirportAsk ask, int points = 3) => ask.Ident is null
        ? [new LinkAirports(ask.Request, [new("XEXA", 1, 1)], true)]
        : Answer(ask, new AirportHead(1, 1, 1, 2, points, 2, 2));

    public static IEnumerable<LinkAirport> Answer(AirportAsk ask, AirportHead head)
    {
        // The airport's own row comes with every part, and its index is no index.
        yield return new LinkAirportRow(ask.Request, uint.MaxValue, head);
        int[] counts = [0, head.Runways, head.Stands, head.Points, head.Paths, head.Names];
        // Backwards: the sim's index counts, not the order they come in.
        for (var i = counts[(int)ask.Part] - 1; i >= 0; i--) yield return new LinkAirportRow(ask.Request, (uint)i, Row(ask.Part, i, head));
        yield return new LinkAirportEnd(ask.Request);
    }

    private static object Row(AirportPart part, int i, AirportHead head) => part switch
    {
        AirportPart.Runways => new AirportRunway(head.Latitude, head.Longitude, 90, 2000, 45, new(9, 0), new(27, 0)),
        AirportPart.Stands => new AirportStand(9, 10, 0, i, 0, 20, i, 0),
        AirportPart.Points => new TaxiPoint(i, 0),
        AirportPart.Paths => new TaxiPath(1, 20, i, i + 1, 0),
        _ => i == 0 ? "" : $"T{i}",
    };
}

public sealed class AirportReaderTests
{
    private static readonly AirportHead Whole = new(1, 1, 1, 2, 3, 2, 2);
    private static readonly SimSample Standing = Support.Ground(lat: 1, lon: 1);

    /// <summary>One second is one sample and then the sim's answers, until nothing is asked any more.</summary>
    private sealed class Evening
    {
        public Evening() => Reader = new(Log.Add);
        public AirportReader Reader { get; }
        public readonly List<string> Log = [];
        public List<AirportAsk> Asked { get; } = [];
        public Dictionary<string, AirportHead> Near { get; set; } = new() { ["XEXA"] = Whole };
        /// <summary>Changes what comes back; an empty one is a sim that says nothing.</summary>
        public Func<AirportAsk, IEnumerable<LinkAirport>, IEnumerable<LinkAirport>> Sim { get; set; } = (_, all) => all;
        private int T;
        public Evening Play(int seconds, SimSample? sample = null)
        {
            for (var end = T + seconds; T < end; T++)
            {
                Reader.Sampled(sample ?? Standing);
                while (Reader.Next(Support.At(T)) is { } ask)
                {
                    Assert.Null(Reader.Next(Support.At(T))); // never two at once
                    Asked.Add(ask);
                    foreach (var answer in Sim(ask, Answer(ask)).ToList()) Reader.Take(answer);
                }
            }
            return this;
        }

        public IEnumerable<LinkAirport> Answer(AirportAsk ask) => ask.Ident is { } ident ? ExampleAirport.Answer(ask, Near[ident])
            : Near.Select((n, i) => new LinkAirports(ask.Request, [new(n.Key, n.Value.Latitude, n.Value.Longitude)], i == Near.Count - 1));

        public IEnumerable<string?> Airports => Asked.Where(a => a.Part == AirportPart.Head).Select(a => a.Ident);
    }

    [Fact]
    public void The_airport_is_read_once_whole_and_in_the_sims_own_order()
    {
        var e = new Evening().Play(600);
        var map = Assert.Single(e.Reader.Airports);
        Assert.Equal(("XEXA", 1, 2, 3, 2, 2), (map.Ident, map.Runways.Count, map.Stands.Count, map.Points.Count, map.Paths.Count, map.Names.Count));
        Assert.Equal([0d, 1, 2], map.Points.Select(p => p.EastM));
        Assert.Equal(["", "T1"], map.Names);
        Assert.Equal([null, "XEXA"], e.Airports);
        Assert.Equal(Enum.GetValues<AirportPart>(), e.Asked.Skip(1).Select(a => a.Part));
        Assert.Single(e.Log);
    }

    [Fact]
    public void Nothing_is_asked_in_the_air_or_fast_or_when_that_is_not_read()
    {
        static bool Asks(SimSample sample) => new Evening().Play(130, sample).Asked.Count > 0;
        Assert.True(Asks(Standing with { GroundSpeedKt = 39.9 }));
        Assert.All([Standing with { GroundSpeedKt = 40 }, Standing with { GroundSpeedKt = null }, Standing with { OnGround = false },
            Standing with { OnGround = null }, Standing with { Latitude = null }], s => Assert.False(Asks(s)));
    }

    [Fact]
    public void A_roll_ends_the_read_that_was_going_on()
    {
        var e = new Evening { Sim = (ask, all) => ask.Part == AirportPart.Stands ? [] : all }.Play(1);
        var stands = e.Asked[^1];
        e.Play(5, Standing with { GroundSpeedKt = 40 });
        foreach (var late in e.Answer(stands)) e.Reader.Take(late);
        Assert.Same(stands, e.Play(5).Asked[^1]);
    }

    [Fact]
    public void An_airport_over_a_limit_is_not_read_and_its_rows_are_never_asked_for() => Assert.All(
        [Whole with { Runways = 41 }, Whole with { Stands = 3_001 }, Whole with { Points = 20_001 }, Whole with { Paths = 30_001 }, Whole with { Names = 3_001 }, Whole with { Points = -1 }], head =>
        {
            var e = new Evening { Near = new() { ["XEXA"] = head } }.Play(300);
            Assert.Empty(e.Reader.Airports);
            Assert.Equal("XEXA", Assert.Single(e.Asked, a => a.Ident is not null).Ident);
            Assert.Single(e.Log);
        });

    [Theory]
    [InlineData("refused")]
    [InlineData("a row missing")]
    [InlineData("a row too many")]
    public void Never_half_a_map(string how)
    {
        foreach (var part in Enum.GetValues<AirportPart>().Skip(1))
        {
            var e = new Evening { Sim = (ask, all) => ask.Part != part ? all : how switch
            {
                "refused" => [new LinkAirportRefused(ask.Request)],
                "a row missing" => all.Where(a => a is not LinkAirportRow { Index: 0 }),
                _ => all.SelectMany(a => a is LinkAirportRow { Index: 0 } row ? [row, row with { Index = 99 }] : new[] { a }),
            } }.Play(300);
            Assert.Empty(e.Reader.Airports);
            Assert.Equal(("XEXA", part), (Assert.Single(e.Airports, a => a is not null), e.Asked.Max(a => a.Part)));
        }
    }

    [Fact]
    public void One_without_an_end_is_left_after_20_s_the_others_go_first_and_it_is_asked_three_times()
    {
        var e = new Evening { Near = new() { ["XEXA"] = Whole, ["XEXB"] = Whole with { Latitude = 1.03 } } };
        e.Sim = (ask, all) => ask.Ident == "XEXA" && ask.Part == AirportPart.Points ? all.SkipLast(1) : all;
        e.Play(60);
        Assert.Equal([null, "XEXA"], e.Airports);
        Assert.Equal("XEXB", Assert.Single(e.Play(5).Reader.Airports).Ident);
        e.Play(600);
        Assert.Equal(3, e.Airports.Count(a => a == "XEXA"));
        Assert.Equal(2, e.Log.Count);
    }

    [Fact]
    public void A_flight_load_in_the_middle_of_a_read_leaves_none_of_its_rows()
    {
        var e = new Evening { Sim = (ask, all) => ask.Part == AirportPart.Points ? [] : all }.Play(1);
        var (old, asked) = (e.Answer(e.Asked[^1]).ToList(), e.Asked.Count);
        e.Reader.Take(old[1]);
        e.Reader.Forget();
        // The rows of before keep coming while the same airport, now with fewer points, is read.
        e.Near["XEXA"] = Whole with { Points = 2 };
        e.Sim = (_, all) => [.. old, .. all, .. old];
        Assert.Equal(asked, e.Play(50).Asked.Count);
        Assert.Equal(2, Assert.Single(e.Play(20).Reader.Airports).Points.Count);
        e.Reader.Forget();
        Assert.Empty(e.Reader.Airports);
        Assert.Single(e.Play(1).Reader.Airports);
    }

    [Fact]
    public void The_three_nearest_within_8_km_are_read_until_one_holds_the_aircraft_and_two_are_kept()
    {
        static AirportHead At(double lat) => Whole with { Latitude = lat };
        var e = new Evening { Near = new() { ["XEXE"] = At(1.073), ["XEXD"] = At(1.04), ["XEXC"] = At(1.03), ["XEXB"] = At(1.02), ["XEXA"] = new(1.001, 1, 0, 0, 5, 0, 0) } };
        Assert.Equal([null, "XEXA", "XEXB", "XEXC"], e.Play(60).Airports);
        // The next look finds the one not asked yet. The farthest is not kept, and the one beyond 8 km is never asked for.
        Assert.Equal([null, "XEXD", null], e.Play(120).Airports.Skip(4));
        Assert.Equal(["XEXB", "XEXC"], e.Reader.Airports.Select(a => a.Ident));

        var (there, asked) = (Standing with { Latitude = 1.02 }, e.Asked.Count);
        Assert.Equal(asked, e.Play(360, there).Asked.Count);
        Assert.Empty(e.Play(1, Standing with { Latitude = 1.2, OnGround = false }).Reader.Airports);
        Assert.Equal("XEXB", Assert.Single(e.Play(1, there).Reader.Airports).Ident);
    }

    [Fact]
    public void One_pushed_out_by_two_others_is_read_again_once_it_is_the_nearest_and_not_in_turn()
    {
        var e = new Evening { Near = new() { ["XEXA"] = Whole, ["XEXB"] = Whole with { Latitude = 1.02 }, ["XEXC"] = Whole with { Latitude = 1.04 } } };
        Assert.Equal(["XEXC", "XEXB"], e.Play(300, Standing with { Latitude = 1.055 }).Reader.Airports.Select(a => a.Ident));
        // Beside XEXA and on none of them, so that it goes on looking.
        Assert.Equal(["XEXA", "XEXB"], e.Play(600, Standing with { Latitude = 0.985 }).Reader.Airports.Select(a => a.Ident));
        Assert.Equal(["XEXC", "XEXB", "XEXA", "XEXA"], e.Airports.Where(a => a is not null));
    }

    [Fact]
    public void After_a_refused_field_nothing_more_is_ever_asked()
    {
        var e = new Evening { Sim = (ask, all) => ask.Ident is null ? all : [new LinkAirportRefused(null)] }.Play(600);
        e.Reader.Forget();
        Assert.Equal([null, "XEXA"], e.Play(600).Asked.Select(a => a.Ident));
        Assert.Single(e.Log);
    }

    [Fact]
    public void A_list_without_an_end_is_asked_for_again_each_minute() =>
        Assert.Equal([null, null, null, null], new Evening { Sim = (_, _) => [] }.Play(200).Asked.Select(a => a.Ident));

    [Fact]
    public void The_flight_is_the_same_with_the_airport_read()
    {
        string Fly(bool read)
        {
            using var rig = new Rig();
            for (rig.Connect(); rig.T < 60; rig.T++)
            {
                rig.Send(at => new SimSampled(at, Support.Ground(rig.T < 30 ? 0 : 12, engines: true)));
                if (read) rig.Send(at => new SimAirports(at, new Evening().Play(1).Reader.Airports));
            }
            return JsonSerializer.Serialize(rig.Now).Replace(rig.Id, "");
        }
        Assert.Equal(Fly(false), Fly(true));
    }

    /// <summary>The sim packs its fields without a gap: a wrong size would shift every value after it.</summary>
    [Fact]
    public void Every_row_of_the_link_is_as_long_as_its_fields()
    {
        var link = typeof(SimConnectLinkFactory).Assembly.GetType("WayPoint.App.SimConnectLink")!;
        T Of<T>(string name) => (T)link.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        int[] fields = [Of<string[]>("HeadFields").Length, .. Of<(string, string[] Fields)[]>("AirportFields").Skip(1).Select(p => p.Fields.Length)];
        var rows = new[] { "HeadRow", "RunwayRow", "StandRow", "PointRow", "PathRow", "NameRow" }.Select(n => link.GetNestedType(n, BindingFlags.NonPublic)!).ToList();
        Assert.Equal(fields, rows.Select(t => t.GetFields().Length));
        Assert.Equal([36, 44, 32, 8, 20, 32], rows.Select(Marshal.SizeOf));
    }
}
