using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Insights;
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

    /// <summary>What a later read has no more was told all the same, also when wayPoint was started again in between.</summary>
    [Theory]
    [InlineData(true, null, false)]
    [InlineData(true, 300, false)]
    [InlineData(true, 1450, false)]
    [InlineData(false, null, true)]
    [InlineData(false, 1450, true)]
    public void A_warning_without_a_level_in_any_read_leaves_the_mark_out(bool first, int? restart, bool expected)
    {
        var next = first ? Read(Taf(), true, Rough(null, null)) : Read(Taf());
        using var drive = new Drive(() => Plans.Setup) { Weather = new Given(() => next) }.StartOffline().Read("matching.json");
        next = Read(Taf());
        if (restart is { } at)
        {
            drive.Play(at).Restart().Connect().On(at + 5);
            // Only a flight that had begun asks whether it goes on.
            if (drive.Snapshot.Flight!.Status == FlightStatus.Interrupted) drive.Resume();
            drive.On(2300);
        }
        else drive.Play(2300);
        drive.Real();
        var told = Landed(drive);
        Assert.Equal((true, expected), (told.ForecastRead, told.WarningsRead));
    }

    /// <summary>A read of only some warnings doesn't take the place of the whole one before it, but it told of what it had.</summary>
    [Fact]
    public void A_warning_without_a_level_in_a_read_of_only_some_counts_too()
    {
        var next = Read(Taf());
        using var drive = new Drive(() => Plans.Setup) { Weather = new Given(() => next) }.StartOffline().Read("matching.json").Play(2300);
        next = Read(Taf(), false, Rough(null, null));
        Assert.False(Landed(drive.Real()).WarningsRead);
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
            .SelectMany(r => r.Contains("/answer/", StringComparison.Ordinal) ? Answers.Questions.Select(q => r[4..].Replace("{id}", q.Id, StringComparison.Ordinal)) : [r[4..].Replace("{id}", "f1", StringComparison.Ordinal)])
            // A set has to be named.
            .Select(p => p.EndsWith("/set", StringComparison.Ordinal) ? p + "?q=last%3D20" : p).ToList();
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
        drive.Atis("XEXB INFORMATION K. 0950Z. LANDING RUNWAY 34. EXPECT ILS RWY 34. 22012G22KT 9999 -SHRA SCT018CB BKN030 07/04 ZZQTOKEN/. ALTIMETER ZZQNAME ZZQSURNAME. TEMPO 4000 TSRA ZZQTREND/. "
            + "YOUR CONTROLLER IS ZZQNAME ZZQSURNAME, INITIALS ZQX. ACKNOWLEDGE K.");
        var told = Landed(drive);
        Assert.Null(told.Report);
        var atis = told.Atis!;
        Assert.Equal((220, 12, 22, null, true), (atis.Weather.WindFromDeg, atis.Weather.WindKt, atis.Weather.GustKt, atis.Weather.QnhHpa, atis.WeatherTold));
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
    [InlineData("XEXA", "100950Z", false)]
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

    /// <summary>B8, risk 3: a plan with another destination, corrected on the way down.</summary>
    [Fact]
    public void After_a_corrected_plan_nothing_of_the_other_destination_is_kept()
    {
        using var drive = new Drive(() => Plans.Setup) { Weather = new Given(() => Read(Taf("XEXC"))) }.StartOffline().ReadChanged(plan =>
        {
            plan["destination"]!["icao_code"] = "XEXC";
            plan["params"]!["request_id"] = "900000001";
        }).Real().Play(2300);
        Assert.Equal("XEXC", drive.Snapshot.Flight!.Plan!.To);
        drive.Sky("XEXC", "XEXC 100950Z 22012KT 9999 -SHRA SCT018 07/04 Q1012").On(2310).ReadChanged(_ => { });
        Assert.Equal("XEXB", drive.Snapshot.Flight!.Plan!.To);
        Assert.Equal("light", drive.Briefing!.Report!.Rain);
        var told = Landed(drive);
        Assert.Equal((false, false, null, null), (told.ForecastRead, told.WarningsRead, told.Forecast, told.Report));
    }

    /// <summary>The flight itself leaves at 10:08 and is at the area from 10:24 on. The plan is the given minutes before it: a late flight.</summary>
    private static Drive Late(int minutes, params AreaWarning[] warnings) => new Drive(() => Plans.Setup) { Weather = new Given(() => Read(Taf(), true, warnings)) }.StartOffline().ReadChanged(plan =>
    {
        foreach (var time in new[] { "est_out", "est_off", "est_on", "est_in" })
            plan["times"]![time] = DateTimeOffset.Parse((string)plan["times"]![time]!).AddMinutes(-minutes).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
    }).Real();
    private static AreaWarning Between(double fromMinute, double toMinute) => Rough(20000, 30000) with { From = At(fromMinute * 60), To = At(toMinute * 60) };

    /// <summary>Flown on to the second given; what cruise says on the way, each once.</summary>
    private static List<string> Ahead(Drive drive, int from, int to)
    {
        List<string> said = [];
        for (var second = from; second <= to; second += 30)
            if (drive.On(second).Snapshot.Flight!.Warning?.Text is { } text && said.LastOrDefault() != text) said.Add(text);
        return said;
    }

    /// <summary>613 minutes: the plan is of the evening before.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(40)]
    [InlineData(90)]
    [InlineData(613)]
    [InlineData(-30)]
    [InlineData(40, 900)]
    [InlineData(613, 900)]
    public void In_the_air_a_warning_that_only_the_real_times_meet_is_told_and_kept(int late, int? restart = null)
    {
        using var drive = Late(late, Between(23.5, 27));
        if (restart is { } at)
        {
            drive.On(at).Restart().Connect().On(at + 5);
            if (drive.Snapshot.Flight!.Status == FlightStatus.Interrupted) drive.Resume();
            drive.Real();
        }
        Assert.Equal(["Severe turbulence warned around XAAAC"], Ahead(drive, 960, 1590));
        Assert.Equal(("XAAAC", drive.Briefing!.RoughToldOn), (drive.Briefing.Rough?.Near, drive.Briefing.Rough?.On));
    }

    /// <summary>It is over, or has not begun, when the aircraft is there. Left early, the gate told of it by the plan.</summary>
    [Theory]
    [InlineData(5)]
    [InlineData(40)]
    [InlineData(90)]
    [InlineData(613)]
    [InlineData(-30)]
    public void One_that_only_the_planned_times_meet_is_not_told_in_the_air(int late)
    {
        using var drive = Late(late, Between(24 - late, 25.5 - late));
        Assert.Empty(Ahead(drive, 30, 1590));
        Assert.Equal((late < 0, null), (drive.Briefing?.RoughToldOn is not null, drive.Briefing?.Rough));
    }

    [Fact]
    public void Late_it_is_told_at_the_gate_and_in_cruise_as_often_as_on_time()
    {
        (int, string) Told(int late)
        {
            using var drive = Late(late, Between(0, 240));
            var gate = drive.On(150).Snapshot.Flight!.Brief!.Lines.Count(l => l.Id == "warnings" && l.More is null && l.Text.StartsWith(" near XAAAC, about 10:2", StringComparison.Ordinal));
            var told = drive.Briefing!.RoughToldOn;
            var said = (gate, string.Join('|', Ahead(drive, 180, 1590)));
            Assert.Equal(told, drive.Briefing!.RoughToldOn);
            Assert.DoesNotContain(drive.Snapshot.Flight!.Alerts ?? [], a => a.Body.Contains("turbulence", StringComparison.OrdinalIgnoreCase));
            return said;
        }
        Assert.All(new[] { 0, 5, 40, 90 }, late => Assert.Equal((1, "Severe turbulence warned around XAAAC"), Told(late)));
    }

    /// <summary>What the stand comes to tell while the clock goes on, a read of the time before did not.</summary>
    [Fact]
    public void What_the_brief_comes_to_tell_at_the_stand_is_kept_with_it()
    {
        using var drive = Late(40, Between(60, 240));
        Assert.Null(drive.On(60).Briefing?.RoughToldOn);
        drive.Session.Tick(At(45 * 60));
        Assert.Contains("near XAAAC", drive.Session.Snapshot(At(45 * 60)).Flight!.Brief!.Lines.Single(l => l.Id == "warnings").Text, StringComparison.Ordinal);
        Assert.NotNull(drive.Briefing!.RoughToldOn);
    }

    [Fact]
    public void A_take_off_missed_in_a_restart_goes_by_the_off_blocks_seen()
    {
        using var drive = Late(40, Between(23.5, 27)).On(300).Restart().Connect().Play(605, from: 600);
        if (drive.Snapshot.Flight!.Status == FlightStatus.Interrupted) drive.Resume();
        drive.On(620).Real();
        var seen = FlightFigures.Times(drive.Store.Load(drive.Session.FlightId!)!.Stages);
        Assert.Equal((true, null), (seen.OffBlocks is not null, seen.TakeOff));
        Assert.Equal(["Severe turbulence warned around XAAAC"], Ahead(drive, 960, 1590));
        Assert.Equal("XAAAC", drive.Briefing!.Rough?.Near);
    }

    /// <summary>Joined in the air: no take-off was seen, and the plan's stands.</summary>
    [Fact]
    public void Without_a_take_off_seen_the_warnings_go_by_the_plan_s()
    {
        using var drive = Late(40, Between(23.5, 27)).Play(960, from: 900);
        Assert.Null(FlightFigures.Times(drive.Store.Load(drive.Session.FlightId!)!.Stages).TakeOff);
        Assert.Empty(Ahead(drive, 990, 1590));
    }

    /// <summary>C6: the four values of a flight are worked out once, as it completes, with what was kept at its landing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_was_told_and_what_came_are_kept_with_the_flights_values(bool ticks)
    {
        using var drive = Down(Read(Taf(), true, Rough(20000, 30000)));
        drive.Sky("XEXB", Metar).On(2310);
        // The flight can be over before the next look at the briefing.
        if (ticks) drive.On(3000);
        else foreach (var signal in Example().Signals(TimeSpan.FromSeconds(2311))) drive.Session.Handle(signal);
        Assert.Equal(FlightStatus.Completed, drive.Snapshot.Flight!.Status);
        var rough = drive.Briefing!.Rough!;
        Assert.Equal((drive.Briefing.RoughToldOn, true), (rough.On, rough.ToNm > rough.FromNm));
        var metrics = drive.Session.Debrief(drive.Session.FlightId!, At(3000)).Debrief!.Metrics;
        Assert.Equal((0d, 0d, 1d), (metrics["told.storm"].Value, metrics["met.storm"].Value, metrics["told.rough"].Value));
        // The recording of this flight has no G on the way.
        Assert.Equal((null, "notRecorded"), (metrics["met.rough"].Value, metrics["met.rough"].Reason));
    }

    /// <summary>C6: a warning with its level and place is kept as told at once, also when the aircraft is never seen in it.</summary>
    [Theory]
    [InlineData(20000, true)]
    [InlineData(null, false)]
    public void A_warning_on_the_route_is_kept_as_told_before_the_aircraft_is_there(int? from, bool placed)
    {
        var next = Read(Taf(), true, Rough(from, from + 10000));
        using var drive = new Drive(() => Plans.Setup) { Weather = new Given(() => next) }.StartOffline().Read("matching.json").Play(200);
        drive.Real();
        Assert.Null(drive.Briefing!.Rough);
        Assert.Equal(placed, drive.Briefing.RoughToldOn is not null);
        Assert.Equal(placed, drive.Briefing.RoughUnplacedOn is null);
        // A later read without it doesn't take it back.
        next = Read(Taf());
        drive.On(2300).Real();
        Assert.Equal(placed, drive.Briefing!.RoughToldOn is not null);
    }

    /// <summary>B8, risk 4.</summary>
    [Fact]
    public void A_long_text_is_cut()
    {
        var text = "TAF XEXB " + new string('A', 1024 * 1024);
        var half = new string('A', 1999);
        string? Fetched(string words) => Assert.Single(StandIns.Forecasts(new JsonArray(new JsonObject
        {
            ["icaoId"] = "XEXB", ["issueTime"] = "2026-01-10T05:00:00Z", ["rawTAF"] = words,
            ["fcsts"] = new JsonArray(new JsonObject { ["timeFrom"] = At(0).ToUnixTimeSeconds(), ["timeTo"] = At(0).AddHours(12).ToUnixTimeSeconds() }),
        }).ToJsonString(), "XEXB", At(0))!).Text;
        Assert.Equal(text[..2000], Fetched(text));
        // Never in the middle of a character.
        Assert.Equal(half, Fetched(half + "\U0001F600 more"));

        var spell = new ForecastSpell(ForecastKind.Main, At(0), At(0).AddHours(12), [], null);
        string? Taken(string? words) => Assert.Single(RealWeatherRead.Of(Answer.Of(new WeatherToCome([new("XEXB", At(0), [spell]) { Text = words }], [], true)), ["XEXB"], At(0), At(0)).Forecasts!).Text;
        Assert.Equal(text[..2000], Taken(text));
        Assert.Equal(half, Taken(half + "\U0001F600"));
        Assert.Null(Taken(null));

        using var drive = Down(Read(Taf(text: Taken(text))));
        drive.Sky("XEXB", Metar + " RMK " + text);
        var told = Landed(drive);
        Assert.Equal(2000, told.Forecast!.Text.Length);
        Assert.InRange(told.Report!.Text.Length, 1900, 2000);
    }
}
