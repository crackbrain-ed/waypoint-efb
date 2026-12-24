using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Weather;
using WayPoint.Plugins.SimBrief;

namespace WayPoint.Tests;

/// <summary>What the airports' foot needs: each airport's zone, the forecast at the landing and the wind across the runway. All of it is invented.</summary>
public sealed class LandingWeatherTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);

    // ---- The zones (risk 1)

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
    public void A_zone_is_read_in_the_plan_s_own_form_or_not_at_all(string? written, int? minutes) => Assert.Equal(minutes, SimBriefDocument.Zone(written));

    /// <summary>The form was seen in winter only: until summer time is proven no zone is told, whatever the plan holds.</summary>
    [Fact]
    public void SimBrief_s_zones_are_not_told_while_summer_time_is_not_proven()
    {
        var plan = Plans.Read("matching.json").Plan;
        Assert.Contains("\"orig_timezone\": \"-02:00:00\"", Plans.Read("matching.json").Raw);
        Assert.Equal((null, null), (plan.OriginZone, plan.DestinationZone));
    }

    [Theory]
    [InlineData(120, 120)]
    [InlineData(-330, -330)]
    [InlineData(0, 0)]
    [InlineData(-720, -720)]
    [InlineData(840, 840)]
    [InlineData(900, null)]
    [InlineData(-721, null)]
    [InlineData(null, null)]
    public void The_plan_s_view_holds_a_zone_within_the_limits_or_nothing(int? told, int? shown)
    {
        const string id = "0123456789abcdef0123";
        var read = Plans.Read("matching.json", SimBriefAddress.StaticId(id));
        var flow = new PlanFlow(id, new(Tools.SimBriefOffline, "XEXA", "XEXB", Support.At(0)), []);
        flow.Read(read with { Plan = read.Plan with { OriginZone = Plugins.PluginPlansTests.HeldZone(told), DestinationZone = Plugins.PluginPlansTests.HeldZone(told) } }, Support.At(40));
        var view = JsonSerializer.SerializeToNode(flow.Plan, Snapshot.Json)!.AsObject();
        Assert.Equal((shown, shown), ((int?)view["originZone"], (int?)view["destinationZone"]));
        // Nothing is left out, not written as a zone of 0.
        Assert.Equal(shown is not null, view.ContainsKey("originZone"));
    }

    // ---- The forecast at the landing (risks 2 and 3)

    private static object Layer(string cover, object? feet) => new { cover, @base = feet };
    private static JsonObject Part(double from, double to, object? clouds, string? change = null, string? wx = null, double? settled = null)
    {
        var part = JsonSerializer.SerializeToNode(new
        {
            timeFrom = Now.AddHours(from).ToUnixTimeSeconds(), timeTo = Now.AddHours(to).ToUnixTimeSeconds(), fcstChange = change, wxString = wx, wgst = 24,
            timeBec = settled is { } s ? Now.AddHours(s).ToUnixTimeSeconds() : (long?)null,
        })!.AsObject();
        if (clouds is not null) part["clouds"] = JsonSerializer.SerializeToNode(clouds);
        return part;
    }

    private static Forecast Read(params JsonObject[] parts) => Assert.Single(StandIns.Forecasts(
        new JsonArray(new JsonObject { ["icaoId"] = "XEXB", ["issueTime"] = "2026-01-10T05:00:00Z", ["fcsts"] = new JsonArray([.. parts.Select(p => p.DeepClone())]) }).ToJsonString(), "XEXB", Now)!);

    private static string Told(Forecast forecast, double hour) =>
        LandingForecast.Of(forecast, Now.AddHours(hour)) is { } at ? $"{at.Storms} {at.Rain ?? "-"} {at.CloudCover ?? "-"} {at.CloudBaseFt?.ToString() ?? "-"}" : "nothing";

    [Fact]
    public void The_part_that_covers_the_landing_gives_its_weather_and_its_cloud()
    {
        var forecast = Read(
            Part(0, 4, new[] { Layer("SCT", 900), Layer("OVC", 6000), Layer("BKN", 2500) }),
            Part(4, 8, new[] { Layer("BKN", 1400) }, "FM", "RA"),
            Part(8, 12, new[] { Layer("FEW", 800), Layer("SCT", 3000) }, "FM"));
        Assert.Equal(["nothing", "none - BKN 2500", "none - BKN 2500", "none moderate BKN 1400", "none - SCT -", "nothing"],
            new[] { -1, 0, 3.9, 4, 8, 12 }.Select(h => Told(forecast, h)));
        Assert.Equal(Now.AddHours(5), LandingForecast.Of(forecast, Now.AddHours(5))!.For);
        // The very answer of the forecast for that moment, no other.
        foreach (var hour in new[] { 1, 5, 9 })
        {
            var (at, said) = (ForecastDocument.At(forecast, Now.AddHours(hour))!, LandingForecast.Of(forecast, Now.AddHours(hour))!);
            Assert.Equal((at.Storms, at.Rain, at.GustKt, at.CloudCover, at.CloudBaseFt), (said.Storms, said.Rain, said.GustKt, said.CloudCover, said.CloudBaseFt));
        }
    }

    [Fact]
    public void Cloud_at_times_or_only_possible_is_not_the_landing_s()
    {
        var forecast = Read(Part(0, 9, new[] { Layer("BKN", 3000) }), Part(1, 3, new[] { Layer("OVC", 300) }, "TEMPO", "TSRA"), Part(4, 6, new[] { Layer("OVC", 200) }, "PROB", "TS"));
        Assert.Equal(["atTimes moderate BKN 3000", "possible - BKN 3000"], new[] { 2d, 5 }.Select(h => Told(forecast, h)));
    }

    [Fact]
    public void A_change_that_comes_bit_by_bit_brings_its_cloud_once_it_is_complete()
    {
        var before = Part(0, 2, new[] { Layer("BKN", 3000) });
        var forecast = Read(before, Part(2, 9, new[] { Layer("OVC", 700) }, "BECMG", settled: 4));
        Assert.Equal(["none - BKN 3000", "none - BKN 3000", "none - OVC 700"], new[] { 1, 3.9, 4 }.Select(h => Told(forecast, h)));
        // One that names no cloud leaves it as it was; one whose cloud can't be read leaves nothing to say.
        Assert.Equal("none - BKN 3000", Told(Read(before, Part(2, 9, Array.Empty<object>(), "BECMG", settled: 4)), 5));
        Assert.Equal("none - - -", Told(Read(before, Part(2, 9, new[] { Layer("OVC", null) }, "BECMG", settled: 4)), 5));
        // A new part starts afresh.
        Assert.Equal("none - - -", Told(Read(before, Part(2, 9, Array.Empty<object>(), "FM")), 5));
        // Between two parts the forecast says nothing: the older cloud does not reach over the gap.
        Assert.Equal("none - - -", Told(Read(Part(0, 1, new[] { Layer("BKN", 3000) }), Part(2, 9, Array.Empty<object>(), "BECMG", settled: 4)), 5));
    }

    public static TheoryData<string, string> Odd => new()
    {
        { """[{"cover":"BKN"}]""", "-" }, { """[{"cover":"BKN","base":null}]""", "-" }, { """[{"cover":"BKN","base":"1400"}]""", "-" }, { """[{"cover":"BKN","base":-5}]""", "-" },
        { """[{"cover":"BKN","base":9e9}]""", "-" }, { """[{"base":1400}]""", "-" }, { """[{"cover":"<b>BKN</b>","base":1400}]""", "-" }, { """[{"cover":"XXX","base":1400}]""", "-" },
        { """[{"cover":5,"base":1400}]""", "-" }, { "[null]", "-" }, { "[[]]", "-" }, { """["BKN014"]""", "-" }, { "null", "-" }, { "{}", "-" }, { "7", "-" }, { "\"BKN014\"", "-" }, { "[]", "-" },
        // The lowest could be the one that can't be read.
        { """[{"cover":"OVC","base":3000},{"cover":"BKN"}]""", "-" },
        { "[" + string.Join(',', Enumerable.Repeat("""{"cover":"BKN","base":1400}""", WeatherLimits.MostClouds + 1)) + "]", "-" },
        { """[{"cover":"CAVOK","base":null}]""", "none" }, { """[{"cover":"CLR"}]""", "none" }, { """[{"cover":"OVX","base":200}]""", "VV 200" }, { """[{"cover":"OVX","base":null}]""", "-" },
    };

    [Theory]
    [MemberData(nameof(Odd))]
    public void Cloud_that_cant_be_read_is_none_and_the_rest_of_the_part_stays(string clouds, string told)
    {
        var part = Part(0, 4, null, wx: "-RA");
        part["clouds"] = JsonNode.Parse(clouds);
        var at = LandingForecast.Of(Read(part), Now.AddHours(1))!;
        Assert.Equal(("none", "light", 24, told), (at.Storms, at.Rain, at.GustKt, at.CloudCover is null ? "-" : $"{at.CloudCover} {at.CloudBaseFt}".Trim()));
        // Without the groups at all, as before there were any.
        Assert.Equal("none light - -", Told(Read(Part(0, 4, null, wx: "-RA")), 1));
    }

    [Fact]
    public void How_far_one_sees_up_stands_beside_the_layers()
    {
        var part = Part(0, 4, new[] { Layer("OVX", null) });
        part["vertVis"] = 300;
        Assert.Equal("none - VV 300", Told(Read(part), 1));
    }

    /// <summary>What another forecast's plugin gives is held to the same.</summary>
    [Fact]
    public void The_core_takes_only_the_clouds_it_knows()
    {
        string? Cover(params ForecastCloud[] clouds) => RealWeatherRead.Of(Answer.Of(new WeatherToCome(
            [new("XEXB", null, [new(ForecastKind.Main, Now, Now.AddHours(4), [], null) { Clouds = [.. clouds] }])], null, false)), ["XEXB"], Now, Now)
            .Forecasts!.Single().Parts.Single().Clouds is { } held ? string.Join(' ', held.Select(c => c.Cover + c.BaseFt)) : null;
        Assert.Equal("BKN1400 none", Cover(new("BKN", 1400), new("NSC", null)));
        Assert.Equal("", Cover());
        foreach (var bad in new ForecastCloud?[] { null, new(null!, 1), new("bkn", 1), new("BKN", null), new("BKN", -1), new("BKN", int.MaxValue), new("<script>", 1) }) Assert.Null(Cover(new("BKN", 1400), bad!));
        Assert.Null(Cover([.. Enumerable.Repeat(new ForecastCloud("BKN", 1), WeatherLimits.MostClouds + 1)]));
    }

    [Fact]
    public void The_arrival_alone_has_the_forecast_and_only_until_the_landing()
    {
        LandingForecast? At(string name)
        {
            var weather = StageBriefTests.Seen(name).Flight!.Weather!;
            Assert.Null(weather.Departure.AtLanding);
            return weather.Arrival!.AtLanding;
        }
        // At the stand the plan's time, on the way the estimate, as in the briefs.
        var ready = StageBriefTests.Seen("vatsim-ready").Flight!;
        Assert.Equal(ready.Plan!.Times.Landing, At("vatsim-ready")!.For);
        Assert.Equal(("atTimes", "BKN", 1400), (At("vatsim-cruise")!.Storms, At("vatsim-cruise")!.CloudCover, At("vatsim-cruise")!.CloudBaseFt));
        Assert.NotNull(At("vatsim-approach"));
        Assert.Null(At("vatsim-taxi-in"));
        Assert.Null(At("vatsim-on-stand"));
    }

    /// <summary>Risk 4: numbers, words of a state and times, by their own names and no more.</summary>
    [Fact]
    public void The_new_fields_hold_values_only()
    {
        var weather = JsonSerializer.SerializeToNode(StageBriefTests.Seen("vatsim-approach").Flight!.Weather, Snapshot.Json)!;
        var told = weather["arrival"]!["atLanding"]!.AsObject();
        Assert.Equal(["for", "storms", "rain", "gustKt", "cloudCover", "cloudBaseFt"], told.Select(p => p.Key));
        Assert.True(DateTimeOffset.TryParse((string?)told["for"], out _));
        Assert.Contains((string?)told["storms"], new[] { "expected", "atTimes", "possible", "none" });
        Assert.Contains((string?)told["rain"], new[] { "light", "moderate", "heavy", null });
        Assert.Contains((string?)told["cloudCover"], new[] { "FEW", "SCT", "BKN", "OVC", "VV", "none", null });
        foreach (var end in new[] { "departure", "arrival" })
        {
            Assert.IsType<int>(weather[end]!["acrossKt"]!.GetValue<int>());
            Assert.Contains((string?)weather[end]!["acrossSide"], new[] { "left", "right" });
        }
    }

    // ---- The wind across the runway (risk 5)

    private static AirportWeatherView Report(string wind, string? source = "atis") =>
        new("XEXB", source, null, null, Now, Now, source is null ? null : WeatherReader.Read($"XEXB 100950Z {wind} 9999 06/04 Q1009", true), null, null, null);

    private static BriefView Arriving(AirportWeatherView weather, string runway) =>
        FlightBrief.Arriving(Plans.Read("matching.json").Plan, Now, Now.AddMinutes(43), weather, new(runway, true), null);

    public static TheoryData<string, string> Winds
    {
        get
        {
            var all = new TheoryData<string, string> { { "34", "34010KT" }, { "25L", "22012G22KT" }, { "07R", "22012KT" }, { "36", "36001KT" }, { "09", "01002G30KT" } };
            foreach (var runway in new[] { "01", "18C", "27", "36" })
                for (var from = 10; from <= 360; from += 10)
                    foreach (var speed in new[] { "03KT", "12G22KT", "25G26KT" }) all.Add(runway, $"{from:000}{speed}");
            return all;
        }
    }

    [Theory]
    [MemberData(nameof(Winds))]
    public void The_view_and_the_brief_give_the_same_part_across(string runway, string wind)
    {
        var view = Report(wind).On(runway);
        var row = Arriving(Report(wind), runway).Rows.SingleOrDefault(r => r.Id == "crosswind")?.Value;
        var ofView = view.AcrossSide is null ? null : $"{view.AcrossKt} kt {view.AcrossSide}{(view.AcrossGustKt > view.AcrossKt ? $", gusts {view.AcrossGustKt}" : "")}";
        Assert.NotNull(view.AcrossKt);
        Assert.Equal(row, ofView);
        Assert.Equal(wind.Contains('G'), view.AcrossGustKt is not null);
    }

    [Theory]
    [InlineData("22012KT", "sim", "25")]
    [InlineData("22012KT", null, "25")]
    [InlineData("22012KT", "atis", null)]
    [InlineData("22012KT", "atis", "")]
    [InlineData("22012KT", "atis", "37")]
    [InlineData("22012KT", "atis", "XX")]
    [InlineData("00000KT", "atis", "25")]
    [InlineData("VRB03KT", "atis", "25")]
    [InlineData("/////KT", "atis", "25")]
    public void Without_a_runway_a_wind_or_a_report_that_was_given_there_is_no_part_across(string wind, string? source, string? runway)
    {
        var view = Report(wind, source).On(runway);
        Assert.Equal((null, null, null), (view.AcrossKt, view.AcrossGustKt, view.AcrossSide));
    }

    [Fact]
    public void Both_airports_have_it_on_the_runway_the_ATIS_names_and_the_brief_s_own_at_the_arrival()
    {
        var flight = StageBriefTests.Seen("vatsim-approach").Flight!;
        AirportNetworkView from = flight.Network!.Departure, to = flight.Network.Arrival!;
        Assert.Equal(RunwayWind.Of(flight.Weather!.Departure.Report!, from.Atis.Departure[0])!.AcrossKt, flight.Weather.Departure.AcrossKt);
        Assert.Equal(RunwayWind.Of(flight.Weather.Arrival!.Report!, to.Atis.Landing[0])!.AcrossKt, flight.Weather.Arrival.AcrossKt);
        var row = flight.Brief!.Rows.Single(r => r.Id == "crosswind").Value;
        Assert.StartsWith($"{flight.Weather.Arrival.AcrossKt} kt {flight.Weather.Arrival.AcrossSide}", row);
    }
}
