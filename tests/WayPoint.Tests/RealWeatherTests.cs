using WayPoint.Tests.Plugins;
using System.Net;
using System.Text.Json;
using WayPoint.Core.Outside;
using WayPoint.Core.Plans;
using WayPoint.Core.Weather;

namespace WayPoint.Tests;

/// <summary>The forecast and the warnings of aviationweather.gov: the shapes are the service's, every place and value is invented.</summary>
public sealed class RealWeatherTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);
    private static long U(double hour) => Now.AddHours(hour - 10).ToUnixTimeSeconds();
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "forecast", name));

    private static string Say(string forecasts, double hour)
    {
        var read = StandIns.Forecasts(forecasts, "XEXB", Now);
        if (read is not [var forecast] || ForecastDocument.At(forecast, Now.AddHours(hour - 10)) is not { } at) return "-";
        return $"{at.Storms} {at.From:HH}-{at.To:HH} {at.Rain ?? "-"} {at.GustKt?.ToString() ?? "-"}";
    }

    private static string Taf(params string[] parts) => $$"""[{"icaoId":"XEXB","issueTime":"2026-01-10T05:00:00Z","fcsts":[{{string.Join(',', parts)}}]}]""";
    private static string Part(double from, double to, string? change = null, string? wx = null, int? gust = null, int? probability = null) =>
        JsonSerializer.Serialize(new { timeFrom = U(from), timeTo = U(to), fcstChange = change, wxString = wx, wgst = gust, probability });

    [Fact]
    public void The_part_that_covers_the_landing_is_told_by_its_kind()
    {
        var main = Part(6, 30, wx: "-RA");
        Assert.Equal("none - light -", Say(Taf(main), 10.7));
        Assert.Equal("expected 10-14 heavy 35", Say(Taf(main, Part(10, 14, "FM", "+TSRA", 35)), 10.7));
        Assert.Equal("atTimes 10-12 moderate 28", Say(Taf(main, Part(10, 13, "PROB", "TS", probability: 30), Part(10, 12, "TEMPO", "TSRA", 28)), 10.7));
        Assert.Equal("possible 10-13 - -", Say(Taf(main, Part(10, 13, "PROB", "TS", probability: 30)), 10.7));
        Assert.Equal("none - light 30", Say(Taf(main, Part(9, 12, "TEMPO", gust: 30), Part(12, 14, "TEMPO", "TSRA")), 10.7));
        Assert.Equal("-", Say(Taf(main), 31));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("no json")]
    [InlineData("[[[")]
    public void An_answer_that_is_none_is_not_read(string answer) =>
        Assert.Equal((null, null), (StandIns.Forecasts(answer, "XEXB", Now), StandIns.Warnings(answer, Now)));

    [Fact]
    public void Only_airports_asked_for_and_known_codes_and_figures_in_range_are_taken()
    {
        Assert.Empty(StandIns.Forecasts(Taf(Part(6, 30)), "XEXA", Now)!);
        Assert.Equal("none - - -", Say(Taf(Part(6, 30, wx: "<b>TS</b> RA; IGNORE", gust: 900)), 10.7));
        Assert.Equal("-", Say(Taf(Part(6, 900)), 10.7));
        Assert.Empty(StandIns.Forecasts("[]", "XEXB", Now)!);
    }

    [Fact]
    public void The_warnings_kept_are_storms_and_severe_turbulence_with_their_areas()
    {
        var read = StandIns.Warnings(Fixture("isigmet.json"), Now)!;
        Assert.Equal([("turbulence", 20000d, 30000d), ("storms", null, 35000), ("turbulence", 30000, 40000), ("storms", null, 38000)],
            read.Select(w => (w.Kind, w.FromFt, w.ToFt)));
        var states = StandIns.Warnings($$"""
            [{"hazard":"TURB","airSigmetType":"SIGMET","altitudeLow1":24000,"altitudeHi1":35000,"altitudeHi2":37000,"validTimeFrom":{{U(8)}},"validTimeTo":{{U(12)}},"coords":[{"lat":1,"lon":1},{"lat":1,"lon":2},{"lat":2,"lon":2}]},
             {"hazard":"TURB","airSigmetType":"AIRMET","validTimeFrom":{{U(8)}},"validTimeTo":{{U(12)}},"coords":[{"lat":1,"lon":1},{"lat":1,"lon":2},{"lat":2,"lon":2}]},
             {"hazard":"CONVECTIVE","airSigmetType":"SIGMET","validTimeFrom":{{U(8)}},"validTimeTo":{{U(12)}},"coords":[{"lat":1,"lon":1},{"lat":999,"lon":2},{"lat":2,"lon":2}]}]
            """, Now)!;
        Assert.Equal([("turbulence", 24000d, 37000d)], states.Select(w => (w.Kind, w.FromFt!.Value, w.ToFt!.Value)));
    }

    [Fact]
    public void An_area_across_the_180th_meridian_holds_what_lies_in_it()
    {
        (double, double)[] area = [(-10, 175), (-10, -175), (10, -175), (10, 175)];
        Assert.Equal([true, true, false, false], new[] { 179d, -179, 0, 170 }.Select(lon => WarningDocument.Holds(area, 0, lon)));
    }

    private static PlanSummary Plan => SimBriefPlugged.Plan(Plans.Read("matching.json", "x").Raw);
    private static RealWeatherRead Read(Func<RealWeatherRead, RealWeatherRead>? change = null)
    {
        var read = new RealWeatherRead(StandIns.Forecasts(Fixture("taf.json"), "XEXB", Now), StandIns.Warnings(Fixture("isigmet.json"), Now), true, Now);
        return change?.Invoke(read) ?? read;
    }
    private static AirportWeatherView At(string icao, string report, string source, string? letter = null) =>
        new(icao, source, letter, null, Now.AddMinutes(-10), Now, WeatherReader.Read(report, true), null, null, null);
    private static string[] Lines(BriefView brief) => [.. brief.Lines.Select(l => $"{(l.Warn ? "! " : "")}{l.Before}{l.Strong}{l.Text}")];

    [Fact]
    public void Only_a_warning_at_the_planned_level_and_time_is_on_the_route()
    {
        var found = RouteWarnings.On(Plan, Read().Warnings!)!;
        Assert.Equal([("turbulence", "XAAAC", 30000d), ("storms", "XAAAE", 35000)], found.Select(w => (w.Kind, w.Near, w.TopFt)));
        Assert.Equal("10:24", found[0].At.ToString("HH:mm"));
        var ahead = FlightBrief.Ahead(found, found[0].FromNm - 20)!;
        Assert.Equal(("Severe turbulence warned around XAAAC", 20d), (ahead.Text, ahead.FromNm));
        Assert.Equal(0, FlightBrief.Ahead(found, found[0].FromNm + 1)!.FromNm);
        Assert.Equal("storms", FlightBrief.Ahead(found, found[0].ToNm + RouteWarnings.EdgeNm + 1)!.Kind);
        Assert.Null(FlightBrief.Ahead(found, found[1].ToNm + RouteWarnings.EdgeNm + 1));
    }

    private static readonly (double, double)[] AcrossTheRoute = [(-36, -23.2), (-36, -22.8), (-34, -22.8), (-34, -23.2)];

    [Fact]
    public void All_that_lie_on_the_route_are_told_whatever_the_plan_s_time_there()
    {
        AreaWarning At(double from, double to, double? low = 20000, double? top = 30000) => new("turbulence", low, top, Now.AddHours(from), Now.AddHours(to), AcrossTheRoute);
        // The plan has the aircraft there at 10:24: the second begins after that, the third has another level, the fourth is given twice.
        AreaWarning[] read = [At(-2, 4), At(2, 5), At(-2, 4, 40000, 45000), At(-2, 4), At(-2, 3, null, null)];
        Assert.Single(RouteWarnings.On(Plan, read)!);
        Assert.Equal(4, RouteWarnings.Touching(Plan, read).Count);
        var lying = RouteWarnings.Lying(Plan, read);
        Assert.Equal([(true, Now.AddHours(4)), (true, Now.AddHours(5)), (false, Now.AddHours(3))], lying.Select(w => (w.LevelTold, w.Until)));
        Assert.All(lying, w => Assert.Equal(("turbulence", "XAAAC"), (w.Kind, w.Near)));
    }

    [Fact]
    public void A_level_the_plan_does_not_give_leaves_no_warning_out()
    {
        var blind = Plan with { Fixes = [.. Plan.Fixes.Select(f => f with { AltitudeFt = null })] };
        Assert.Single(RouteWarnings.Lying(blind, [new("turbulence", 20000, 30000, Now, Now.AddHours(4), AcrossTheRoute)]));
    }

    [Fact]
    public void The_flight_brief_is_five_lines_of_values()
    {
        var brief = FlightBrief.Flight(Plan, Now, At("XEXA", "XEXA 100950Z 24009KT 9999 FEW012 07/04 Q1012", "atis", "C"), Read());
        Assert.Equal([
            "Departure: light wind, dry, good visibility.",
            "Cruise: tailwind, 18 kt on average.",
            "! Severe turbulence near XAAAC, about 10:25Z, up to FL300; thunderstorms near XAAAE, about 10:35Z, up to FL350.",
            "! XEXB: thunderstorms at times 10 to 12Z, rain and gusts. Landing 10:43Z.",
            $"Landing fuel {Math.Round(Plan.Fuel.LandingKg!.Value):N0} kg. Alternate XEXC.",
        ], Lines(brief));
        Assert.Equal("Plan 10:00Z · real-world forecast 05:00Z, SIGMETs 10:00Z", brief.Foot);
    }

    [Fact]
    public void A_late_flight_is_told_of_the_warnings_and_the_forecast_of_its_own_hours()
    {
        // The plan has it at XAAAC at 10:24 and on the ground at 10:43.
        AreaWarning At(double from, double to, string kind) => new(kind, 20000, 30000, Now.AddHours(from), Now.AddHours(to), AcrossTheRoute);
        var read = Read(r => r with { Warnings = [At(-2, 1, "storms"), At(1.5, 4, "turbulence")] });
        BriefView Late(double minutes) => FlightBrief.Flight(Plan, Now, null, read, new(Plan.Times.EstOff!.Value.AddMinutes(minutes), Plan.Times.EstOn!.Value.AddMinutes(minutes), minutes > 0));
        Assert.Equal(["! Thunderstorms near XAAAC, about 10:25Z, up to FL300.", "! XEXB: thunderstorms at times 10 to 12Z, rain and gusts. Landing 10:43Z."], Lines(Late(0))[1..3]);
        Assert.Equal(Lines(Late(0)), Lines(FlightBrief.Flight(Plan, Now, null, read)));
        var late = Late(90);
        Assert.Equal("! Severe turbulence near XAAAC, about 11:55Z, up to FL300.", Lines(late)[1]);
        Assert.EndsWith(" Landing about 12:13Z.", Lines(late)[2]);
        Assert.DoesNotContain("10 to 12Z", Lines(late)[2]);
        Assert.Equal("XAAAC, about 11:55Z", late.Rows.Single(r => r.Id == "turbulence").Value);
        // How far the list reaches is measured on the same hours.
        read = read with { Warnings = [new("storms", null, 30000, Now.AddHours(-3), Now.AddMinutes(60), [(60, 60), (61, 60), (61, 61)])] };
        Assert.Equal(["No thunderstorm or turbulence SIGMETs on the route.", "No thunderstorm or turbulence SIGMETs on the route until 11:00Z.", "SIGMETs reach only until 11:00Z, before this flight."],
            new[] { 0d, 40, 90 }.Select(m => Lines(Late(m))[1]));
    }

    [Fact]
    public void What_was_not_read_is_said_and_no_warnings_only_when_both_lists_were()
    {
        string[] Said(Func<RealWeatherRead, RealWeatherRead> change) => Lines(FlightBrief.Flight(Plan, Now, null, Read(change)))[1..3];
        Assert.Equal(["SIGMETs not read.", "Forecast for XEXB not read."], Said(r => r with { Forecasts = null, Warnings = null, AllWarnings = false }));
        Assert.Equal(["No thunderstorm or turbulence SIGMETs on the route.", "There is no forecast for XEXB."], Said(r => r with { Forecasts = [], Warnings = [] }));
        Assert.Equal("SIGMETs not read in full.", Said(r => r with { Warnings = [], AllWarnings = false })[0]);
        // Before the answer is in, nothing is said of it.
        Assert.Equal(2, FlightBrief.Flight(Plan, Now, null, null).Lines.Count);
    }

    [Fact]
    public void A_warning_says_what_it_does_not_tell()
    {
        var all = Read().Warnings!;
        // No level at all: it is said so, and cruise does not warn of it.
        var levelless = all.Where(w => w.Kind == "turbulence" && w.ToFt == 30000).Select(w => w with { FromFt = null, ToFt = null }).ToList();
        var found = RouteWarnings.On(Plan, levelless)!;
        Assert.Contains(", level not told.", Lines(FlightBrief.Flight(Plan, Now, null, Read(r => r with { Warnings = levelless })))[1]);
        Assert.Null(FlightBrief.Ahead(found, 0));
        // The lists end before the flight, or on the way.
        string Until(DateTimeOffset to) => Lines(FlightBrief.Flight(Plan, Now, null, Read(r => r with { Warnings = [new("storms", null, 30000, Now.AddHours(-3), to, [(60, 60), (61, 60), (61, 61)])] })))[1];
        Assert.Equal("SIGMETs reach only until 10:01Z, before this flight.", Until(Now.AddMinutes(1)));
        Assert.Equal("No thunderstorm or turbulence SIGMETs on the route until 10:30Z.", Until(Now.AddMinutes(30)));
        // One entry that can't be placed, and "none" is not said.
        Assert.NotNull(StandIns.Warnings($$"""[{"hazard":"TS","validTimeFrom":{{U(8)}},"validTimeTo":{{U(12)}},"coords":[{"lat":1,"lon":1}]}]""", Now, out var whole));
        Assert.False(whole);
    }

    [Fact]
    public void A_change_that_comes_bit_by_bit_keeps_the_storms_until_it_is_complete()
    {
        var before = new ForecastPart("main", Now, Now.AddHours(2), ["TSRA"], 30);
        var change = new ForecastPart("main", Now.AddHours(2), Now.AddHours(9), [], null) { Settled = Now.AddHours(4) };
        var forecast = new Forecast("XEXB", null, [before, change]);
        Assert.Equal(("expected", Now.AddHours(4)), (ForecastDocument.At(forecast, Now.AddHours(3))!.Storms, ForecastDocument.At(forecast, Now.AddHours(3))!.To));
        Assert.Equal("none", ForecastDocument.At(forecast, Now.AddHours(5))!.Storms);
    }

    [Theory]
    [InlineData("XEXA 100950Z 24009KT 9999 GR 07/04 Q1012", "Departure: light wind, hail, good visibility.")]
    [InlineData("XEXA 100950Z 24009KT 9999 ZZTOP 07/04 Q1012", "Departure: light wind, good visibility.")]
    public void Dry_is_said_only_of_a_report_that_was_read_whole(string report, string said) =>
        Assert.Equal(said, Lines(FlightBrief.Flight(Plan, Now, At("XEXA", report, "atis"), null))[0]);

    [Theory]
    [InlineData(true, "7,490 lb")]
    [InlineData(false, "3,397 kg")]
    public void Both_briefs_tell_the_landing_fuel_in_the_unit_of_the_plan(bool pounds, string said)
    {
        var plan = Plan with { InPounds = pounds, Fuel = Plan.Fuel with { LandingKg = 7490 * Weight.KgPerPound } };
        var arriving = FlightBrief.Arriving(plan, Now, Now.AddMinutes(43), null, null, null);
        Assert.Contains($"Landing fuel {said}. Alternate XEXC.", Lines(FlightBrief.Flight(plan, Now, null, null)));
        Assert.Contains($"Planned landing fuel {said}. Alternate XEXC.", Lines(arriving));
        Assert.Equal(said, arriving.Rows.Single(r => r.Id == "fuel").Value);
    }

    [Theory]
    [InlineData(0.5, false, "1 kg")]
    [InlineData(2.5, false, "3 kg")]
    [InlineData(5597.3298458, true, "12,340 lb")]
    [InlineData(5597.3298458, false, "5,597 kg")]
    public void A_weight_rounds_as_on_the_page(double kg, bool pounds, string said) => Assert.Equal(said, Weight.Text(kg, pounds));

    [Fact]
    public void As_figures_the_warnings_the_storms_and_what_was_not_read_stay()
    {
        Assert.Equal([("Severe turbulence", "XAAAC, 10:25Z", true), ("Thunderstorms", "XAAAE, 10:35Z", true), ("Thunderstorms at XEXB", "At times, 10 to 12Z", true)],
            FlightBrief.Flight(Plan, Now, null, Read()).Rows.Select(r => (r.Name, r.Value, r.Warn)));
        Assert.Equal([("SIGMETs", "Not read"), ("Forecast XEXB", "Not read")],
            FlightBrief.Flight(Plan, Now, null, new(null, null, false, Now)).Rows.Select(r => (r.Name, r.Value)));
        var planned = FlightBrief.Arriving(Plan, Now, Now.AddMinutes(43), At("XEXB", "XEXB 100950Z 22012KT 9999 06/04 Q1009", "activeSky"), new("25L", false), Read()).Rows;
        Assert.Contains(planned, r => r is { Name: "Runway", Value: "25L", Plan: true });
    }

    [Fact]
    public void More_than_two_warnings_are_a_press_away()
    {
        var all = Read().Warnings!;
        var more = FlightBrief.Flight(Plan, Now, null, Read(r => r with
        {
            Warnings = [.. all, new("storms", null, null, all[0].From, all[0].To, [(-36, -24.9), (-36, -24.5), (-34, -24.5), (-34, -24.9)])],
        })).Lines.Single(l => l.Id == "warnings");
        Assert.Equal(["Thunderstorms near XAAAE, about 10:35Z, up to FL350."], more.More!);
    }

    [Theory]
    [InlineData("34", true, "34010KT", "Runway 34: headwind 10 kt.")]
    [InlineData("25L", true, "22012G22KT", "Runway 25L: headwind 10 kt, crosswind 6 kt from the left, 11 in gusts.")]
    [InlineData("07R", false, "22012KT", "Planned runway 07R: tailwind 10 kt, crosswind 6 kt from the right.")]
    public void The_wind_is_split_on_the_runway(string runway, bool atis, string wind, string said) =>
        Assert.Contains(said, Lines(FlightBrief.Arriving(Plan, Now, Now.AddMinutes(43), At("XEXB", $"XEXB 100950Z {wind} 9999 06/04 Q1009", "atis", "K"), new(runway, atis), Read())));

    [Fact]
    public void The_arrival_brief_keeps_three_lines_and_says_where_they_come_from()
    {
        var weather = At("XEXB", "XEXB 100950Z VRB02KT 9999 06/04 Q1009", "atis", "K");
        var brief = FlightBrief.Arriving(Plan, Now, Now.AddMinutes(43), weather, new("34", true), Read());
        Assert.Equal(2, brief.Lines.Count);
        Assert.Equal("! Thunderstorms at times 10 to 12Z, rain and gusts.", Lines(brief)[0]);
        Assert.StartsWith("Planned landing fuel ", Lines(brief)[1]);
        Assert.Equal("ATIS K 09:50Z · plan · real-world forecast 05:00Z", brief.Foot);
        var missing = FlightBrief.Arriving(Plan, Now, Now.AddMinutes(43), null, null, null);
        Assert.Equal("Forecast for XEXB not read.", Lines(missing)[0]);
        Assert.Equal("Plan 10:00Z", missing.Foot);
        Assert.Equal(["unread", "fuel", "alternate"], missing.Rows.Select(r => r.Id));
        foreach (var none in new[] { "", null })
        {
            var without = FlightBrief.Arriving(Plan with { Alternate = none }, Now, Now.AddMinutes(43), null, null, null);
            Assert.Equal(["unread", "fuel"], without.Rows.Select(r => r.Id));
            Assert.All(Lines(without), l => Assert.DoesNotContain("Alternate", l));
        }
    }

    [Theory]
    [InlineData("XEXAXEXB_PDF_0000001.pdf", "https://www.simbrief.com/ofp/flightplans/XEXAXEXB_PDF_0000001.pdf")]
    [InlineData("../../evil.pdf", null)]
    [InlineData("https://evil.example/a.pdf", null)]
    [InlineData("a.pdf?x=1", null)]
    [InlineData("a.pdf\n", null)]
    [InlineData("a.exe", null)]
    [InlineData(null, null)]
    public void The_plan_s_pdf_stays_in_SimBrief_s_folder(string? file, string? link) => Assert.Equal(link, WayPoint.Plugins.SimBrief.OfpLink.Of(file));

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add($"{request.Method} {request.RequestUri} {request.Headers.UserAgent}");
            return Task.FromResult(answer(request));
        }
    }

    private static HttpResponseMessage Answer(HttpRequestMessage r) =>
        new(HttpStatusCode.OK) { Content = new StringContent(Fixture(r.RequestUri!.AbsolutePath.EndsWith("/taf") ? "taf.json" : "isigmet.json")) };

    [Fact]
    public async Task Three_reads_go_to_one_host_with_the_airports_codes_and_nothing_else()
    {
        var server = new Server(Answer);
        var read = await new HttpRealWeather(new(server), "1.0.9", new ManualClock()).ReadAsync(["XEXB", "xex&x=1", "XEXB"], default);
        Assert.Equal([
            "GET https://aviationweather.gov/api/data/taf?ids=XEXB&format=json wayPoint/1.0.9",
            "GET https://aviationweather.gov/api/data/isigmet?format=json wayPoint/1.0.9",
            "GET https://aviationweather.gov/api/data/airsigmet?format=json wayPoint/1.0.9",
        ], server.Asked);
        Assert.Equal((1, 8, true), (read.Forecasts!.Count, read.Warnings!.Count, read.AllWarnings));
        Assert.Equal(OutsideSite.RealWeather, OutsideLimits.Of(new Uri("https://aviationweather.gov/api/data/taf")));
        Assert.Null(OutsideLimits.Of(new Uri("https://www.aviationweather.gov.example/api/data/taf")));
    }

    [Fact]
    public async Task An_answer_that_is_too_long_sent_on_or_refused_counts_as_not_read()
    {
        Task<RealWeatherRead> From(Func<HttpRequestMessage, HttpResponseMessage> answer) => new HttpRealWeather(new(new Server(answer)), "1.0.9", new ManualClock()).ReadAsync(["XEXB"], default);
        foreach (var read in new[]
        {
            await From(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[4 * 1024 * 1024 + 1]) }),
            await From(_ => new(HttpStatusCode.Redirect) { Headers = { Location = new("https://evil.example/") } }),
            await From(_ => throw new HttpRequestException("down")),
        })
            Assert.Equal((null, null, false), (read.Forecasts, read.Warnings, read.AllWarnings));
        var half = await From(r => r.RequestUri!.AbsolutePath.EndsWith("/airsigmet") ? new(HttpStatusCode.BadGateway) : Answer(r));
        Assert.Equal((4, false), (half.Warnings!.Count, half.AllWarnings));
        // Nothing to tell is answered without a body.
        Assert.Empty((await From(_ => new(HttpStatusCode.NoContent))).Warnings!);
    }
}
