using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Airports;
using WayPoint.Core.Session;
using WayPoint.Plugins.SimBrief;
using Xunit.Abstractions;

namespace WayPoint.Tests;

/// <summary>Risk 1: a local time is told only where it is certain. The airports and countries are invented; the measure at the end reads Windows' own zones.</summary>
public sealed class LocalTimesTests(ITestOutputHelper output)
{
    private static readonly DateTimeOffset Winter = new(2026, 1, 10, 12, 0, 0, TimeSpan.Zero), Summer = new(2026, 7, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>With summer time: an hour more from the last Sunday of March to that of October, at 01:00 UTC for a zone an hour ahead.</summary>
    private static TimeZoneInfo Zone(string id, double hours, bool summer = false)
    {
        var night = new DateTime(1, 1, 1, 2, 0, 0);
        return TimeZoneInfo.CreateCustomTimeZone(id, TimeSpan.FromHours(hours), id, id, id + " summer", summer
            ? [TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(night, 3, 5, DayOfWeek.Sunday), TimeZoneInfo.TransitionTime.CreateFloatingDateRule(night.AddHours(1), 10, 5, DayOfWeek.Sunday))]
            : null);
    }

    private sealed class Given(Dictionary<string, TimeZoneInfo[]> zones) : ICountryZones
    {
        public List<string> Asked { get; } = [];
        public IReadOnlyList<TimeZoneInfo> Of(string country) { Asked.Add(country); return zones.GetValueOrDefault(country) ?? []; }
    }

    private static AirportDirectory Airports(params string[] countries) => AirportDirectoryTests.Read(
        $"# invented\n# countries\n# airports\n{string.Concat(countries.Select((c, i) => $"XEX{(char)('A' + i)}\t\tExample\tExample\t{c}\t1\t2\tL\n"))}");

    private static LocalTimes Of(params TimeZoneInfo[] zones) => new(Airports("XA"), new Given(new() { ["XA"] = zones }));

    /// <summary>For the example flights: XEXA's country has one zone, XEXB's two, and the plan tells which.</summary>
    internal static LocalTimes Invented() => new(Airports("XA", "XB"), new Given(new()
    {
        ["XA"] = [Zone("Example/One", -2)], ["XB"] = [Zone("Example/West", -2), Zone("Example/East", -1)],
    }));

    private static PlannedZone Plan(int minutes, DateTimeOffset? at = null, bool sure = false) => new(minutes, at, sure);

    [Theory]
    [InlineData("+02:00:00", 120)]
    [InlineData("-05:30:00", -330)]
    [InlineData("+05:30:00", 330)]
    [InlineData("+00:00:00", 0)]
    [InlineData("-12:00:00", -720)]
    [InlineData("+14:00:00", 840)]
    [InlineData("+15:00:00", null)]
    [InlineData("-12:01:00", null)]
    [InlineData("+14:01:00", null)]
    [InlineData("+02:00:01", null)]
    [InlineData("+02:60:00", null)]
    [InlineData("02:00:00", null)]
    [InlineData("+02:00", null)]
    [InlineData("+02:00:00\n", null)]
    [InlineData("2", null)]
    [InlineData("7200", null)]
    [InlineData("local", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void The_plan_s_offset_is_read_in_its_own_form_or_not_at_all(string? written, int? minutes) => Assert.Equal(minutes, SimBriefDocument.Zone(written));

    [Theory]
    [InlineData(120, 120)]
    [InlineData(-330, -330)]
    [InlineData(0, 0)]
    [InlineData(-720, -720)]
    [InlineData(840, 840)]
    [InlineData(900, null)]
    [InlineData(-721, null)]
    [InlineData(null, null)]
    public void An_offset_beyond_the_limits_is_not_kept(int? told, int? held) => Assert.Equal(held, Plugins.PluginPlansTests.HeldZone(told));

    /// <summary>The one switch: SimBrief's offsets are kept, and marked as not proven to count summer time.</summary>
    [Fact]
    public void SimBrief_s_offsets_pick_among_the_zones_and_are_no_time_of_their_own()
    {
        var plan = Plans.Read("matching.json").Plan;
        Assert.Equal((-120, -120, false), (plan.OriginZone, plan.DestinationZone, plan.ZonesCountSummer));
        Assert.Null(Of().Ahead("XEXA", Winter, new(-120, Winter, plan.ZonesCountSummer)));
    }

    [Fact]
    public void One_zone_or_several_that_agree_need_no_plan()
    {
        Assert.Equal((60, 120), (Of(Zone("a", 1, true)).Ahead("XEXA", Winter, null), Of(Zone("a", 1, true)).Ahead("XEXA", Summer, null)));
        Assert.Equal(60, Of(Zone("a", 1), Zone("b", 1)).Ahead("XEXA", Winter, null));
        // They agree in winter only.
        var some = Of(Zone("a", 1, true), Zone("b", 1));
        Assert.Equal((60, null), (some.Ahead("XEXA", Winter, null), some.Ahead("XEXA", Summer, null)));
        Assert.Equal(-330, Of(Zone("a", -5.5)).Ahead("XEXA", Winter, null));
    }

    [Fact]
    public void Where_the_zones_differ_the_plan_s_offset_picks_whether_it_counts_summer_time_or_not()
    {
        var two = Of(Zone("a", 1, true), Zone("b", 5, true));
        Assert.Null(two.Ahead("XEXA", Summer, null));
        Assert.Equal((120, 120, 360), (two.Ahead("XEXA", Summer, Plan(120)), two.Ahead("XEXA", Summer, Plan(60)), two.Ahead("XEXA", Summer, Plan(300))));
        // An hour apart, +2 may be the first's summer or the second's winter: nothing is certain.
        var near = Of(Zone("a", 1, true), Zone("b", 2, true));
        Assert.Null(near.Ahead("XEXA", Summer, Plan(120)));
        Assert.Equal((120, 180), (near.Ahead("XEXA", Summer, Plan(60)), near.Ahead("XEXA", Summer, Plan(180))));
        // Once the plan is known to count it, there is one reading.
        Assert.Equal(120, near.Ahead("XEXA", Summer, Plan(120, sure: true)));
        Assert.Null(near.Ahead("XEXA", Summer, Plan(60, sure: true)));
    }

    [Fact]
    public void The_offset_is_the_one_of_the_moment_also_the_hour_before_and_after_the_clocks_change()
    {
        var zone = Of(Zone("a", 1, true), Zone("b", 5));
        var spring = new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero);
        var autumn = new DateTimeOffset(2026, 10, 25, 1, 0, 0, TimeSpan.Zero);
        foreach (var plan in new[] { 60, 120 })
        {
            // The plan's time is on the other side of the change.
            Assert.Equal((60, 120), (zone.Ahead("XEXA", spring.AddMinutes(-60), Plan(plan, spring.AddHours(1))), zone.Ahead("XEXA", spring.AddMinutes(60), Plan(plan, spring.AddHours(1)))));
            Assert.Equal((120, 60), (zone.Ahead("XEXA", autumn.AddMinutes(-60), Plan(plan, autumn.AddHours(-1))), zone.Ahead("XEXA", autumn.AddMinutes(60), Plan(plan, autumn.AddHours(-1)))));
        }
        Assert.Equal(60, zone.Ahead("XEXA", autumn.AddMinutes(60), Plan(120, autumn.AddHours(-1), sure: true)));
    }

    [Fact]
    public void A_plan_against_its_country_leaves_nothing_certain()
    {
        Assert.Null(Of(Zone("a", 1)).Ahead("XEXA", Winter, Plan(180)));
        Assert.Null(Of(Zone("a", 1), Zone("b", 5)).Ahead("XEXA", Winter, Plan(180)));
        Assert.Null(Of(Zone("a", 1), Zone("b", 5)).Ahead("XEXA", Winter, Plan(180, sure: true)));
    }

    [Fact]
    public void Without_the_country_s_zones_only_a_plan_that_is_sure_tells_it()
    {
        var none = Of();
        Assert.Equal((null, null, 120), (none.Ahead("XEXA", Winter, null), none.Ahead("XEXA", Winter, Plan(120)), none.Ahead("XEXA", Winter, Plan(120, sure: true))));
        Assert.Null(none.Ahead("XEXA", Winter, Plan(900, sure: true)));
        // An airport nobody knows, and one without a country.
        Assert.Null(Of(Zone("a", 1)).Ahead("XEXZ", Winter, null));
        Assert.Null(new LocalTimes(Airports(""), new Given([])).Ahead("XEXA", Winter, null));
    }

    [Fact]
    public void A_country_is_read_once()
    {
        var zones = new Given(new() { ["XA"] = [Zone("a", 1)] });
        var times = new LocalTimes(Airports("XA", "XB", "XA"), zones);
        for (var i = 0; i < 5; i++) foreach (var icao in new[] { "XEXA", "XEXB", "XEXC" }) _ = times.Ahead(icao, Winter, null);
        Assert.Equal(["XA", "XB"], zones.Asked);
    }

    [Fact]
    public void In_the_flight_each_airport_has_its_own_and_the_arrival_the_landing_s()
    {
        static JsonNode Weather(string name) => JsonSerializer.SerializeToNode(StageBriefTests.Seen(name).Flight!.Weather, Snapshot.Json)!;
        foreach (var name in new[] { "vatsim-ready", "vatsim-cruise", "vatsim-on-stand" })
            Assert.Equal((-120, -120), ((int?)Weather(name)["departure"]!["zone"], (int?)Weather(name)["arrival"]!["zone"]));
        // Without a plan the second country's zones differ: it is left out, not written as 0.
        var typed = Weather("taxi-out");
        Assert.Equal(-120, (int?)typed["departure"]!["zone"]);
        Assert.False(typed["arrival"]!.AsObject().ContainsKey("zone"));
    }

    /// <summary>The clocks change while it is on the way: now it is one offset, at the landing the other.</summary>
    [Fact]
    public void The_landing_s_offset_is_the_one_in_force_then()
    {
        var landing = Support.At(43 * 60);
        var changing = TimeZoneInfo.CreateCustomTimeZone("c", TimeSpan.FromHours(1), "c", "c", "c summer",
            [TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 11, 30, 0), 1, 10), TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 3, 0, 0), 6, 1))]);
        var times = Of(changing);
        Assert.Equal((60, 120), (times.Ahead("XEXA", Support.At(0), Plan(60, landing)), times.Ahead("XEXA", landing, Plan(60, landing))));
    }

    // ---- Windows' own list

    [Fact]
    public void Windows_tells_the_zones_of_a_country_and_nothing_for_what_is_none()
    {
        var windows = new WindowsCountryZones();
        Assert.Single(windows.Of("BG"));
        Assert.True(windows.Of("ES").Count > 1);
        // One of its zones has a name .NET doesn't know.
        Assert.Contains(windows.Of("MX"), z => z.GetUtcOffset(Summer) == TimeSpan.FromHours(-6) && z.GetUtcOffset(Winter) == TimeSpan.FromHours(-7));
        foreach (var none in new[] { "", "bg", "B", "BGR", "B\0", "ZZ", "XK", "é!" }) Assert.Empty(windows.Of(none));
    }

    private sealed class Missing : ICountryZones { public IReadOnlyList<TimeZoneInfo> Of(string country) => WindowsCountryZones.Safely(() => throw new DllNotFoundException(), null); }

    [Fact]
    public void Without_icu_dll_nothing_breaks_and_it_is_logged_once()
    {
        List<string> log = [];
        foreach (var e in new Exception[] { new DllNotFoundException(), new EntryPointNotFoundException(), new BadImageFormatException() })
            Assert.Empty(WindowsCountryZones.Safely(() => throw e, () => log.Add(e.GetType().Name)));
        Assert.Equal(3, log.Count);
        Assert.Null(new LocalTimes(Airports("XA"), new Missing()).Ahead("XEXA", Winter, Plan(120)));
    }

    /// <summary>With the shipped airports: how many large ones get a local time, and that no plan of any of their zones makes it wrong.</summary>
    [Fact]
    public void Most_large_airports_have_a_local_time_and_none_a_wrong_one()
    {
        var (airports, windows) = (AirportDirectory.Shipped(), new WindowsCountryZones());
        var times = new LocalTimes(airports, windows);
        var large = airports.Search("a", int.MaxValue).Concat("bcdefghijklmnopqrstuvwxyz".SelectMany(c => airports.Search(c.ToString(), int.MaxValue))).Where(a => a.Size == 0).DistinctBy(a => a.Icao).ToList();
        foreach (var at in new[] { new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero), Summer })
        {
            int alone = 0, planned = 0;
            List<string> unclear = [], none = [];
            foreach (var country in large.GroupBy(a => a.Country))
            {
                var (icao, count, zones) = (country.First().Icao, country.Count(), country.Key is { } c ? windows.Of(c) : []);
                if (zones.Count == 0) { none.Add($"{country.Key} {count}"); continue; }
                if (times.Ahead(icao, at, null) is not null) alone += count;
                var told = zones.SelectMany(z => new[] { z.GetUtcOffset(at), z.BaseUtcOffset }.Select(o => (Really: (int)z.GetUtcOffset(at).TotalMinutes, Told: times.Ahead(icao, at, new((int)o.TotalMinutes, at, false))))).ToList();
                Assert.All(told, t => Assert.True(t.Told is null || t.Told == t.Really));
                if (times.Ahead(icao, at, null) is not null) continue;
                if (told.All(t => t.Told is not null)) planned += count; else unclear.Add($"{country.Key} {count} ({told.Count(t => t.Told is not null)} of {told.Count} readings)");
            }
            output.WriteLine($"{at:yyyy-MM-dd}: {large.Count} large; by the country {alone}, with any plan {planned} more; not with every plan: {string.Join(", ", unclear)}; no zones: {string.Join(", ", none)}");
            Assert.InRange(alone, 700, large.Count);
        }
    }
}
