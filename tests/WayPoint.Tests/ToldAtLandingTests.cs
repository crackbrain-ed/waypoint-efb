using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Weather;
using static WayPoint.Tests.StageSnapshotTests;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What was told for the landing, kept with the flight. All of it is invented.</summary>
public sealed class ToldAtLandingTests
{
    private const string Markup = "<script>alert('XTOLD')</script>";
    private const string Metar = "XEXB 100950Z 22012KT 9999 -SHRA SCT018 07/04 Q1012";

    private sealed class Given(Func<RealWeatherRead> read) : IRealWeatherSource
    {
        public Task<RealWeatherRead> ReadAsync(IReadOnlyList<string> airports, CancellationToken ct) => Task.FromResult(read());
    }

    private static Forecast Taf(string icao = "XEXB", string? text = "TAF XEXB", int hours = 12) =>
        new(icao, At(0), [new("main", At(0), At(0).AddHours(hours), [], null)]) { Text = text };
    private static AreaWarning Rough(double? from, double? to) =>
        new("turbulence", from, to, At(0), At(0).AddHours(4), [(-36, -23.2), (-36, -22.8), (-34, -22.8), (-34, -23.2)]);
    private static RealWeatherRead Read(Forecast? forecast, bool all = true, params AreaWarning[] warnings) => new(forecast is null ? null : [forecast], warnings, all, At(0));

    /// <summary>On the way down, before the landing.</summary>
    private static Drive Down(RealWeatherRead read) => new Drive(() => Plans.Setup) { Weather = new Given(() => read) }.StartOffline().Read("matching.json").Play(2300);
    private static ToldAtLanding Landed(Drive drive)
    {
        Assert.Null(drive.Briefing?.AtLanding);
        drive.On(2750);
        return Assert.IsType<ToldAtLanding>(drive.Briefing!.AtLanding);
    }

    [Fact]
    public void The_forecast_and_the_last_report_are_kept_once_at_the_landing()
    {
        using var drive = Down(Read(Taf(text: "TAF XEXB 100500Z\n  TEMPO TSRA " + Markup)));
        drive.Sky("XEXB", Metar + " RMK " + Markup);
        var told = Landed(drive);
        Assert.Equal((true, true), (told.ForecastRead, told.WarningsRead));
        Assert.Equal(new(At(0), At(0), "TAF XEXB 100500Z\n  TEMPO TSRA " + Markup), told.Forecast);
        Assert.Equal(Metar + " RMK " + Markup, told.Report!.Text);
        Assert.Null(told.Atis);
        // The summary's own values stay as they are.
        Assert.Equal((false, "light"), (drive.Briefing!.Report!.Storms, drive.Briefing.Report.Rain));

        // What comes later changes nothing.
        drive.Sky("XEXB", "XEXB 100950Z 22012KT 9999 +TSRA SCT018CB 07/04 Q1012").On(2860);
        Assert.Equal(JsonSerializer.Serialize(told), JsonSerializer.Serialize(drive.Briefing!.AtLanding));
    }

    [Theory]
    [InlineData("nothing", false, false)]
    [InlineData("noForecast", false, true)]
    [InlineData("elsewhere", false, true)]
    [InlineData("tooShort", false, true)]
    [InlineData("someWarnings", true, false)]
    [InlineData("noLevel", true, false)]
    [InlineData("level", true, true)]
    [InlineData("all", true, true)]
    public void Each_mark_is_set_only_when_that_side_was_read_whole(string how, bool forecast, bool warnings)
    {
        using var drive = Down(how switch
        {
            "nothing" => new(null, null, false, At(0)),
            "noForecast" => Read(null),
            "elsewhere" => Read(Taf("XEXC")),
            "tooShort" => Read(Taf(hours: 0) with { Parts = [new("main", At(0), At(600), [], null)] }),
            "someWarnings" => Read(Taf(), all: false),
            "noLevel" => Read(Taf(), true, Rough(null, null)),
            "level" => Read(Taf(), true, Rough(20000, 30000)),
            _ => Read(Taf()),
        });
        var told = Landed(drive);
        Assert.Equal((forecast, warnings), (told.ForecastRead, told.WarningsRead));
        if (how is "nothing" or "noForecast" or "elsewhere") Assert.Null(told.Forecast);
    }

    [Fact]
    public void A_wayPoint_that_was_off_at_the_landing_can_t_tell()
    {
        using var drive = Down(Read(Taf()));
        drive.Restart().Wait(500).On(2860);
        Assert.True(drive.Briefing?.AtLanding is null or { ForecastRead: false, WarningsRead: false, Forecast: null, Report: null, Atis: null });
    }

    [Fact]
    public void A_flight_from_before_it_was_kept_has_none()
    {
        Assert.Null(JsonSerializer.Deserialize<BriefingRecord>("""{"Storms":null,"Rough":null,"Report":null}""")!.AtLanding);
    }

    /// <summary>B8, risk 1: no route that reads the flights holds the texts.</summary>
    [Fact]
    public async Task No_answer_about_the_flights_holds_what_was_told()
    {
        using var folder = new TempFolder();
        using (var store = QuickStore.Open(folder.Db))
        {
            DebriefSessionTests.Store(store, "f1", 1, source: "replay");
            store.SaveBriefing("f1", new()
            {
                Storms = new(At(0), At(60)), Report = new("activeSky", At(0), "light", false, null),
                AtLanding = new(At(0), true, true) { Forecast = new(At(0), At(0), Markup), Report = new(At(0), At(0), Markup) },
            });
            Assert.Equal((Markup, Markup), (store.LoadBriefing("f1")!.AtLanding!.Forecast!.Text, store.LoadBriefing("f1")!.AtLanding!.Report!.Text));
        }
        await using var host = await Host.Start(new QuietSource(), "none", store: _ => FlightStore.Open(folder.Db));
        var paths = JsonNode.Parse(File.ReadAllText(Path.Combine(PinnedFile.Folder, "routes.json")))!.AsArray().Select(r => r!.GetValue<string>())
            .Where(r => r.StartsWith("GET /api/insights", StringComparison.Ordinal) || r is "GET /api/flights/{id}/debrief" or "GET /api/history" or "GET /api/state")
            .Select(r => r[4..].Replace("{id}", "f1", StringComparison.Ordinal)).ToList();
        Assert.True(paths.Count >= 5, string.Join(' ', paths));
        foreach (var path in paths)
        {
            var answer = await host.Http.GetStringAsync(path);
            Assert.DoesNotContain("XTOLD", answer, StringComparison.Ordinal);
            Assert.DoesNotContain("AtLanding\":{\"At", answer, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains("f1", await host.Http.GetStringAsync("/api/insights"), StringComparison.Ordinal);
    }

    /// <summary>B8, risk 2.</summary>
    [Fact]
    public void Of_an_ATIS_only_the_weather_and_the_runways_are_in_the_file()
    {
        using var drive = Airborne(2300);
        drive.Atis("XEXB INFORMATION K. 0950Z. LANDING RUNWAY 34. EXPECT ILS RWY 34. 22012G22KT 9999 -SHRA SCT018CB BKN030 07/04 Q1012 ZZQTOKEN/ TEMPO 4000 TSRA ZZQTREND/. "
            + "YOUR CONTROLLER IS ZZQNAME ZZQSURNAME, INITIALS ZQX. ACKNOWLEDGE K.");
        var told = Landed(drive);
        Assert.Null(told.Report);
        var atis = told.Atis!;
        Assert.Equal((220, 12, 22, 1012, true), (atis.Weather.WindFromDeg, atis.Weather.WindKt, atis.Weather.GustKt, atis.Weather.QnhHpa, atis.WeatherTold));
        Assert.Equal(["-SHRA"], atis.Weather.Weather);
        Assert.Equal(["34"], atis.Landing);
        Assert.Equal(["TSRA"], Assert.Single(atis.Weather.Trend).Report.Weather);
        var file = drive.Written();
        Assert.Contains("ForecastRead", file, StringComparison.Ordinal);
        foreach (var word in new[] { "ZZQ", "ZQX", "INITIALS", "ACKNOWLEDGE", "CONTROLLER IS" }) Assert.DoesNotContain(word, file, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A report's own words leave it, those of its trend too.</summary>
    [Fact]
    public void The_values_of_a_report_hold_none_of_its_words()
    {
        var report = new WeatherReport { WindKt = 5, Unread = ["ZZQ"], NotGiven = ["ZZQ"], Approaches = ["ILS"], TransitionLevel = 70, Trend = [new("tempo", null, null, null, null, new() { Unread = ["ZZQ"], WindKt = 9 })] };
        var values = report.ValuesOnly();
        Assert.DoesNotContain("ZZQ", JsonSerializer.Serialize(values), StringComparison.Ordinal);
        Assert.Equal((5, 9, null, 0), (values.WindKt, values.Trend[0].Report.WindKt, values.TransitionLevel, values.Approaches.Count));
    }

    /// <summary>B8, risk 3: made at that time of the flight's day, which lands before 11:00Z.</summary>
    [Theory]
    [InlineData("XEXB", "100950Z", true)]
    [InlineData("XEXC", "100950Z", false)]
    [InlineData("XEXB", "100750Z", false)]
    [InlineData("XEXB", "090950Z", false)]
    [InlineData("XEXB", "020950Z", false)]
    public void Only_a_report_of_the_destination_and_of_the_last_two_hours_is_kept(string airport, string made, bool kept)
    {
        using var drive = Down(Read(Taf()));
        drive.Sky(airport, $"{airport} {made} 22012KT 9999 -SHRA SCT018 07/04 Q1012");
        Assert.Equal(kept, Landed(drive).Report is not null);
    }

    /// <summary>B8, risk 4.</summary>
    [Fact]
    public void A_long_text_is_cut()
    {
        var text = "TAF XEXB " + new string('A', 1024 * 1024);
        var json = new JsonArray(new JsonObject
        {
            ["icaoId"] = "XEXB", ["issueTime"] = "2026-01-10T05:00:00Z", ["rawTAF"] = text,
            ["fcsts"] = new JsonArray(new JsonObject { ["timeFrom"] = At(0).ToUnixTimeSeconds(), ["timeTo"] = At(0).AddHours(12).ToUnixTimeSeconds() }),
        }).ToJsonString();
        Assert.Equal(text[..2000], Assert.Single(StandIns.Forecasts(json, "XEXB", At(0))!).Text);

        // A plugin that doesn't cut, and a text cut in the middle of a character.
        var spell = new ForecastSpell(ForecastKind.Main, At(0), At(0).AddHours(12), [], null);
        string? Taken(string? words) => Assert.Single(RealWeatherRead.Of(Answer.Of(new WeatherToCome([new("XEXB", At(0), [spell]) { Text = words }], [], true)), ["XEXB"], At(0), At(0)).Forecasts!).Text;
        Assert.Equal(text[..2000], Taken(text));
        Assert.Equal(1999, Taken(new string('A', 1999) + "\U0001F600")!.Length);
        Assert.Null(Taken(null));

        using var drive = Down(Read(Taf(text: Taken(text))));
        drive.Sky("XEXB", Metar + " RMK " + text);
        var told = Landed(drive);
        Assert.Equal(2000, told.Forecast!.Text.Length);
        Assert.InRange(told.Report!.Text.Length, 1900, 2000);
    }
}
