using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;

namespace WayPoint.Tests;

/// <summary>What the airports' foot needs: the forecast at the landing and the wind across the runway. All of it is invented. The local time: <see cref="LocalTimesTests"/>.</summary>
public sealed class LandingWeatherTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);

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
        LandingForecast.Of(forecast, Now, Now.AddHours(hour)) is { } at ? $"{at.Storms} {at.Rain ?? "-"} {at.CloudCover ?? "-"} {at.CloudBaseFt?.ToString() ?? "-"}" : "nothing";

    [Fact]
    public void The_part_that_covers_the_landing_gives_its_weather_and_its_cloud()
    {
        var forecast = Read(
            Part(0, 4, new[] { Layer("SCT", 900), Layer("OVC", 6000), Layer("BKN", 2500) }),
            Part(4, 8, new[] { Layer("BKN", 1400) }, "FM", "RA"),
            Part(8, 12, new[] { Layer("FEW", 800), Layer("SCT", 3000) }, "FM"));
        Assert.Equal(["nothing", "none - BKN 2500", "none - BKN 2500", "none moderate BKN 1400", "none - SCT -", "nothing"],
            new[] { -1, 0, 3.9, 4, 8, 12 }.Select(h => Told(forecast, h)));
        Assert.Equal(Now.AddHours(5), LandingForecast.Of(forecast, Now, Now.AddHours(5))!.For);
        // The very answer of the forecast for that moment, no other.
        foreach (var hour in new[] { 1, 5, 9 })
        {
            var (at, said) = (ForecastDocument.At(forecast, Now.AddHours(hour))!, LandingForecast.Of(forecast, Now, Now.AddHours(hour))!);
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

    /// <summary>It ends where its part does: until then what was before may last, and the new cloud is not there yet.</summary>
    [Fact]
    public void A_change_that_is_complete_only_when_its_part_ends_is_not_there_from_its_start()
    {
        var forecast = Read(Part(0, 2, new[] { Layer("BKN", 3000) }, wx: "TS"), Part(2, 4, new[] { Layer("OVC", 700) }, "BECMG", settled: 4), Part(4, 9, Array.Empty<object>(), "BECMG", settled: 5));
        Assert.Equal(Now.AddHours(4), forecast.Parts[1].Settled);
        Assert.Equal(["expected - BKN 3000", "expected - BKN 3000", "none - OVC 700"], new[] { 2, 3.9, 6 }.Select(h => Told(forecast, h)));
        // Held so by the core, whichever plugin tells it; one that ends after its part is no time of it.
        Forecast Of(double settled) => RealWeatherRead.Of(Answer.Of(new WeatherToCome([new("XEXB", null,
            [new(ForecastKind.Main, Now, Now.AddHours(4), [], null) { Settled = Now.AddHours(settled) }])], null, false)), ["XEXB"], Now, Now).Forecasts!.Single();
        Assert.Equal((Now.AddHours(4), null), (Of(4).Parts.Single().Settled, Of(4.1).Parts.Single().Settled));
    }

    [Fact]
    public void Rain_and_gusts_say_how_sure_they_are()
    {
        string Said(params JsonObject[] parts) => LandingForecast.Of(Read(parts), Now, Now.AddHours(1)) is { } at ? $"{at.Rain ?? "-"} {at.RainHow ?? "-"} {at.GustKt?.ToString() ?? "-"} {at.GustHow ?? "-"}" : "nothing";
        JsonObject Gusting(JsonObject part, int? gust) { part["wgst"] = gust; return part; }
        JsonObject Main(string? wx = null, int? gust = null) => Gusting(Part(0, 4, null, wx: wx), gust);
        JsonObject Maybe(string? wx, int? gust, string change) { var part = Gusting(Part(0, 2, null, change, wx), gust); if (change == "PROB") part["probability"] = 30; return part; }
        Assert.Equal("- - - -", Said(Main()));
        Assert.Equal("light expected 20 expected", Said(Main("-RA", 20)));
        // PROB30 +RA is no certain rain, also over a light one that is.
        Assert.Equal("heavy possible - -", Said(Main(), Maybe("+RA", null, "PROB")));
        Assert.Equal("heavy possible 35 possible", Said(Main("-RA", 20), Maybe("+RA", 35, "PROB")));
        Assert.Equal("moderate atTimes 35 possible", Said(Main("-RA", 20), Maybe("RA", null, "TEMPO"), Maybe(null, 35, "PROB")));
        // The same from two parts: the surer one.
        Assert.Equal("moderate atTimes 30 expected", Said(Main(null, 30), Maybe("RA", 30, "TEMPO"), Maybe("RA", 30, "PROB")));
        // With storms, their own.
        Assert.Equal("heavy possible 40 possible", Said(Main("RA", 20), Maybe("+TSRA", 40, "PROB")));
    }

    [Fact]
    public void The_time_asked_for_is_a_whole_minute_and_stands_while_the_estimate_goes_back_and_forth()
    {
        var edge = Now.AddMinutes(60);
        // Around the edge of two parts, seconds and minutes to and fro: one time, and one answer.
        var forecast = Read(Part(0, 1, new[] { Layer("BKN", 3000) }), Part(1, 4, new[] { Layer("OVC", 700) }, "FM"));
        DateTimeOffset? held = null;
        HashSet<(DateTimeOffset, int?)> said = [];
        foreach (var seconds in new[] { -20, 15, -70, 100, -200, 230, -1, 0, 1, -270 })
        {
            held = LandingForecast.Asked(held, edge.AddSeconds(seconds));
            said.Add((held.Value, LandingForecast.Of(forecast, Now, held.Value)!.CloudBaseFt));
        }
        Assert.Equal([(edge, 700)], said);
        // Five minutes from it is another landing, and going back takes five again.
        Assert.Equal(edge.AddMinutes(-5), held = LandingForecast.Asked(held, edge.AddSeconds(-300)));
        Assert.Equal(edge.AddMinutes(-5), LandingForecast.Asked(held, edge.AddSeconds(-10)));
        Assert.Equal(edge.AddMinutes(7), LandingForecast.Asked(held, edge.AddSeconds(431)));
    }

    /// <summary>On the whole flight: the time changes seldom, by five minutes at least, and the brief is asked for the same.</summary>
    [Fact]
    public void On_the_way_the_forecast_is_not_asked_anew_with_every_look()
    {
        using var drive = StageSnapshotTests.Airborne(900);
        List<DateTimeOffset> asked = [];
        for (var second = 910; second <= 2560; second += 10)
            if (drive.On(second).Snapshot.Flight!.Weather!.Arrival!.AtLanding is { } at && (asked.Count == 0 || asked[^1] != at.For)) asked.Add(at.For);
        Assert.InRange(asked.Count, 1, 6);
        Assert.All(asked, a => Assert.Equal(0, a.Ticks % TimeSpan.TicksPerMinute));
        Assert.All(asked.Zip(asked.Skip(1)), p => Assert.True((p.Second - p.First).Duration() >= TimeSpan.FromMinutes(4.5)));
    }

    /// <summary>A later read that brings warnings only leaves the forecast as old as it is.</summary>
    [Fact]
    public void The_forecast_says_when_it_was_read()
    {
        using var drive = StageSnapshotTests.Airborne(1900);
        var before = drive.Snapshot.Flight!.Weather!.Arrival!.AtLanding!;
        var at = Support.At(1900);
        drive.Session.ApplyRealWeather(drive.Session.RealWeatherRequest(at)!, new RealWeatherRead(null, [], true, at), at);
        Assert.Equal(before, drive.Snapshot.Flight!.Weather!.Arrival!.AtLanding);
        Assert.True(before.ReadAt < at);
    }

    /// <summary>Off blocks 10:03, take-off 10:08 and landing 10:43 by the plan. A stage is its first letter and its time, "T?" without one; "-" is not known.</summary>
    [Theory]
    [InlineData("on time", "", "10:00", "10:08 10:43 plan")]
    [InlineData("at the planned minute", "P10:00", "10:03", "10:08 10:43 plan")]
    [InlineData("5 late", "P10:00", "10:08", "10:13 10:48 about")]
    [InlineData("40 late", "P10:00", "10:43", "10:48 11:23 about")]
    [InlineData("90 late", "", "11:33", "11:38 12:13 about")]
    [InlineData("over midnight", "P10:00", "23:50", "23:55 00:30 about")]
    [InlineData("left early", "P09:40 T09:50", "09:52", "09:55 10:30 about")]
    [InlineData("left late", "P10:00 T10:43", "10:45", "10:48 11:23 about")]
    [InlineData("a long taxi", "P10:00 T10:03", "10:20", "10:20 10:55 about")]
    [InlineData("a restart in the taxi", "P10:00 T10:43 -", "10:45", "10:48 11:23 about")]
    [InlineData("left unseen", "T?", "10:05", "10:08 10:43 plan")]
    [InlineData("left unseen, late", "T?", "10:20", "10:20 10:55 about")]
    [InlineData("back at the stand", "P10:00 T10:05 P10:12", "10:30", "10:35 11:10 about")]
    [InlineData("back before the planned time", "P09:40 T09:50 P09:55", "09:58", "10:08 10:43 plan")]
    [InlineData("in the air", "P10:00 T10:43 C10:50", "10:55", "none")]
    [InlineData("landed elsewhere", "T10:03 C10:08 I10:30", "11:30", "none")]
    public void Before_the_take_off_the_times_go_with_the_real_off_blocks_or_the_clock(string evening, string stages, string at, string told)
    {
        static DateTimeOffset Z(string clock) => Now.Date.Add(TimeSpan.Parse(clock, System.Globalization.CultureInfo.InvariantCulture)) is var day ? new(day, TimeSpan.Zero) : default;
        var rows = stages.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((s, i) => new StageRow(i,
            s[0] switch { 'P' => FlightStage.Prepare, 'T' => FlightStage.TaxiOut, 'C' => FlightStage.Climb, 'I' => FlightStage.TaxiIn, _ => null },
            s.Length > 2 ? Z(s[1..]) : null, StageBasis.Observed, Z("10:00"), 0)).ToList();
        var plan = Plans.Read("matching.json").Plan;
        var times = PlanTimes.OnGround(plan, rows, Z(at));
        Assert.Equal((evening, told), (evening, times is null ? "none" : $"{times.TakeOff:HH:mm} {times.Landing:HH:mm} {(times.About ? "about" : "plan")}"));
        Assert.False(times?.TakeOff < Z(at));
        // The plan's time from off blocks to the landing is 40 minutes.
        if (rows.LastOrDefault()?.Stage is null or FlightStage.Prepare && rows.All(r => r.Stage is not null) && Z(at) > plan.Times.EstOut) Assert.True(times!.Landing >= Z(at).AddMinutes(40));
        // Without times there is nothing to move.
        if (times is not null) Assert.Equal(new(null, null, false), PlanTimes.OnGround(plan with { Times = new(null, null, null, null, null, null) }, rows, Z(at)));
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
        var at = LandingForecast.Of(Read(part), Now, Now.AddHours(1))!;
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
        Assert.Equal(["for", "issuedAt", "readAt", "storms", "rain", "rainHow", "gustKt", "gustHow", "cloudCover", "cloudBaseFt"], told.Select(p => p.Key));
        Assert.True(DateTimeOffset.TryParse((string?)told["for"], out _));
        Assert.Contains((string?)told["storms"], new[] { "expected", "atTimes", "possible", "none" });
        Assert.Contains((string?)told["rain"], new[] { "light", "moderate", "heavy", null });
        foreach (var how in new[] { "rainHow", "gustHow" }) Assert.Contains((string?)told[how], new[] { "expected", "atTimes", "possible", null });
        Assert.Equal(DateTimeOffset.Parse("2026-01-10T05:00:00Z"), DateTimeOffset.Parse((string)told["issuedAt"]!));
        Assert.True(DateTimeOffset.TryParse((string?)told["readAt"], out _));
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
