using WayPoint.Core.Sim;
using WayPoint.Core.Weather;

namespace WayPoint.Tests;

/// <summary>One reader for METAR and ATIS. The forms are those of real reports; airports and values are invented.</summary>
public sealed class WeatherReaderTests
{
    private static string Say(string text, bool metar = false)
    {
        var r = WeatherReader.Read(text, metar);
        return string.Join(' ', new[]
        {
            r.WindKt is null ? "-" : $"{(r.WindVariable ? "VRB" : r.WindFromDeg?.ToString() ?? "calm")}/{r.WindKt}{(r.GustKt is { } g ? $"G{g}" : "")}",
            r.VisibilityM is null ? "-" : $"{r.VisibilityM}{(r.VisibilityOrMore ? "+" : "")}",
            r.Weather.Count == 0 ? "-" : string.Join(',', r.Weather),
            r.NoClouds ? "none" : r.Clouds.Count == 0 ? "-" : string.Join(',', r.Clouds.Select(c => $"{c.Cover}{c.BaseFt}{c.Kind}")),
            $"{r.TemperatureC?.ToString() ?? "-"}/{r.DewPointC?.ToString() ?? "-"}", r.QnhHpa?.ToString() ?? "-",
            r.TransitionLevel?.ToString() ?? "-", r.Approaches.Count == 0 ? "-" : string.Join(',', r.Approaches),
        });
    }

    [Theory]
    [InlineData("XEXA 201620Z AUTO 22012G22KT 180V250 9999 -SHRA FEW012 BKN025CB 08/M01 Q1009 NOSIG", "220/12G22 10000+ -SHRA FEW1200,BKN2500CB 8/-1 1009 - -")]
    [InlineData("XEXA 201553Z 23015KT 1 1/2SM +TSRA BR VV002 03/03 A2944 RMK AO2 PK WND 24030/1530", "230/15 2414 +TSRA,BR VV200 3/3 997 - -")]
    [InlineData("XEXA 201630Z 14004MPS CAVOK M20/M23 Q1034", "140/8 10000+ - none -20/-23 1034 - -")]
    [InlineData("XEXA 201630Z 00000KT 0350 R09/0600U FG VV/// 05/05 Q0999 TEMPO 33020KT 9999", "calm/0 350 FG - 5/5 999 - -")]
    [InlineData("XEXA 201630Z 36005KT 10SM CLR 18/12 A3001", "360/5 10000+ - none 18/12 1016 - -")]
    public void A_metar_is_read(string text, string said)
    {
        Assert.Equal(said, Say(text, metar: true));
        Assert.Empty(WeatherReader.Read(text, metar: true).Unread);
    }

    [Theory]
    [InlineData("XEXA INFORMATION F MET REPORT TIME 1620 EXPECT ILS APPROACH RUNWAY 28 TRL 70 WIND 130 DEGREES 2 KNOTS CLOUDS AND VISIBILITY OK TEMPERATURE 6 DEW POINT 4 QNH 998 INFORMATION F OUT",
        "130/2 10000+ - none 6/4 998 70 ILS")]
    [InlineData("XEXA ATIS DEPARTURE INFORMATION V. 1630Z. WEATHER. WIND 140 DEGREES. 4 METRES PER SECOND. VISIBILITY 1800 METRES. MIST. OVERCAST 180 METRES. TEMPERATURE MINUS 2. DEW POINT MINUS 3. QNH 1018. TEMPO. VISIBILITY 700 METRES. FOG.",
        "140/8 1800 BR OVC600 -2/-3 1018 - -")]
    [InlineData("XEXA ATIS INFO O 1636Z. 23006KT 10SM -RA SCT008 03/03 A2944 (TWO NINER FOUR FOUR). ILS RWYS 10R AND 10L, VA RWY 12 IN USE.", "230/6 10000+ -RA SCT800 3/3 997 - ILS")]
    [InlineData("XEXA ATIS D 1600Z EXPECT RNP X RWY 33 TRL F85 WIND 330/12KT VRB BTN 280 AND 360 VIS 10KM CLD SCT043 T 31 / DP 21 QNH 1017HPA", "330/12 10000+ - SCT4300 31/21 1017 85 RNP")]
    [InlineData("XEXA ATIS C. 1620Z. WIND TDZ 180 DEG 06 KT. VIS 5000M. FBL SN. CLD OVC 100 FT. T M02 DP M03 QNH 1004.", "180/6 5000 -SN OVC100 -2/-3 1004 - -")]
    [InlineData("XEXA INFORMATION D 1620 WIND CALM VISIBILITY 10 KILOMETERS OR MORE CLOUDS SCATTERED 013 BROKEN AT 2900 FEET TEMPERATURE 7 DEW POINT 5 QNH 995", "calm/0 10000+ - SCT1300,BKN2900 7/5 995 - -")]
    [InlineData("XEXA ARR INFO A. ARR RWY 09/27. 31009KT 9999M NO CLOUDS DETECTED 08/05 Q999", "310/9 10000+ - none 8/5 999 - -")]
    [InlineData("XEXA INFO C. WIND 22012KT 9999. RWYS 16/34 IN USE. TEMPERATURE 8. QNH 1012", "220/12 10000+ - - 8/- 1012 - -")]
    [InlineData("XEXA INFO C. ARR RWY 09/27. WIND VARIABLE BETWEEN 200 AND 260 DEGREES 4 KNOTS. T 5 DP 4 QNH 1012", "- - - - 5/4 1012 - -")]
    [InlineData("XEXA INFO C. ARR RWY 27/09. T 5 DP 4 QNH 1012", "- - - - 5/4 1012 - -")]
    [InlineData("XEXA INFO C. 22012KT 10SM CLR 18/12 A3001. VISUAL APPROACH RWY 28L IN USE. VOR RWY 10 U/S. NOTAMS. ILS RWY 28L OUT OF SERVICE.", "220/12 10000+ - none 18/12 1016 - VISUAL")]
    [InlineData("XEXA INFO C. 22012KT 9999 FEW 1200 FEET BROKEN CLOUDS AT 2500 FEET OVERCAST AT 4,000 FEET 18/12 ALTIMETER 29.92 TEMPORARY VISIBILITY 700 METERS CLOUDS BROKEN 300 FEET", "220/12 10000+ - FEW1200,BKN2500,OVC4000 18/12 1013 - -")]
    [InlineData("XEXA INFO C. 22012KT VISIBILITY 1500 FEET. QNH 1012", "220/12 - - - -/- 1012 - -")]
    public void An_atis_is_read_in_code_and_in_sentences(string text, string said) => Assert.Equal(said, Say(text));

    [Fact]
    public void What_cannot_be_read_keeps_its_own_words()
    {
        Assert.Equal(["WIND 310 DEG SOMETHING ELSE", "CLOUDS BASE 60 METRES"],
            WeatherReader.Read("XEXA INFO B. WIND 310 DEG SOMETHING ELSE. VIS 9000M. CLOUDS BASE 60 METRES. T 5 DP 4 QNH 1000.").Unread);
        Assert.Equal(["OVERCAST LAYER ABOVE"], WeatherReader.Read("XEXA INFO B. 31009KT 9999 FEW 1200 FEET OVERCAST LAYER ABOVE. T 5 DP 4 QNH 1000.").Unread);
        Assert.Equal(["M1/4SM"], WeatherReader.Read("XEXA 201620Z 22005KT M1/4SM FG 05/04 Q1000", metar: true).Unread);
        Assert.Equal(["E22005KT", "BLN020"], WeatherReader.Read("XEXA 201620Z E22005KT 9999 BLN020 05/04 Q1000", metar: true).Unread);
    }

    [Fact]
    public void Numbers_out_of_range_are_no_values()
    {
        var r = WeatherReader.Read("XEXA 209920Z 99999KT 9999 OVC999 99/99 Q9999", metar: true);
        Assert.Equal((null, null, null, null, false), (r.WindKt, r.TemperatureC, r.QnhHpa, r.Time, r.Clouds.Any(c => c.BaseFt > 60000)));
    }

    [Fact]
    public void A_text_from_outside_is_cut_and_made_one_line()
    {
        var text = WeatherReader.Clean("XEXA\r\n<b>\u0000WIND</b>\t" + new string('A', 10_000));
        Assert.StartsWith("XEXA <b> WIND</b> AAA", text);
        Assert.Equal(WeatherReader.Longest, text.Length);
        // Long and broken text costs no time.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        WeatherReader.Read(string.Concat(Enumerable.Repeat("WIND 310 DEG ILS OR VIS ", 5000)));
        WeatherReader.Read(new string('9', 100_000), metar: true);
        Assert.True(watch.ElapsedMilliseconds < 2000, $"{watch.ElapsedMilliseconds} ms");
    }

    private static readonly DateTimeOffset Now = new(2026, 1, 10, 10, 5, 0, TimeSpan.Zero);
    private static AtisFound Atis(string? text, string? letter = "K") => new(true, letter, null, text, Now);
    private static ActiveSkyWeather Sky(string metar, int minutesOld = 2) => new(Now.AddMinutes(-minutesOld), new Dictionary<string, string> { ["XEXB"] = metar });
    private const string Report = "XEXB 100950Z 23014KT 9999 06/04 Q1009";

    [Fact]
    public void The_atis_comes_first_then_active_sky_then_the_sim()
    {
        var atis = AirportWeather.At("XEXB", Atis("XEXB INFORMATION K. 0950Z. 23012KT 9999 07/04 Q1010."), Sky(Report), true, new() { WindSpeedKt = 3 }, Now);
        Assert.Equal(("atis", "K", Now.AddMinutes(-15), 12, null), (atis.Source, atis.Letter, atis.At, atis.Report!.WindKt, atis.Differs));
        var sky = AirportWeather.At("XEXB", Atis("XEXB INFORMATION K. LANDING RUNWAY 34."), Sky(Report), true, null, Now);
        Assert.Equal(("activeSky", 1009, Report), (sky.Source, sky.Report!.QnhHpa, sky.Text));
        var sim = AirportWeather.At("XEXB", null, null, false, new() { WindSpeedKt = 7.6, WindFromDeg = 0.2, VisibilityM = 20000, TemperatureC = -1.4, SeaLevelPressureHpa = 1012.6 }, Now);
        Assert.Equal(("sim", 8, 360, 10000, true, -1, 1013), (sim.Source, sim.Report!.WindKt, sim.Report.WindFromDeg, sim.Report.VisibilityM,
            sim.Report.VisibilityOrMore, sim.Report.TemperatureC, sim.Report.QnhHpa));
    }

    [Theory]
    [InlineData(true, 20, "No ATIS online. Active Sky's file can't be read or is old.")]
    [InlineData(false, 2, "No ATIS online. Active Sky isn't running.")]
    [InlineData(null, 2, "No ATIS online. wayPoint can't tell if Active Sky runs.")]
    public void Without_a_report_it_says_what_was_looked_for(bool? runs, int old, string why)
    {
        var none = AirportWeather.At("XEXB", Atis(null, null), Sky(Report, old), runs, null, Now);
        Assert.Equal((null, null, why), (none.Source, none.Report, none.Why));
    }

    [Theory]
    [InlineData("23014KT 9999 06/04 Q1010", null)]
    [InlineData("28014KT 9999 06/04 Q1009", "280/14/")]
    [InlineData("23024KT 9999 06/04 Q1005", "230/24/1005")]
    [InlineData("VRB03KT 9999 06/04 Q1009", "/3/")]
    public void Other_weather_in_active_sky_is_told(string flown, string? said)
    {
        var d = AirportWeather.At("XEXB", Atis("XEXB INFO K 0950Z 23012KT 9999 07/04 Q1010"), Sky("XEXB 100950Z " + flown), true, null, Now).Differs;
        Assert.Equal(said, d is null ? null : $"{d.WindFromDeg}/{d.WindKt}/{d.QnhHpa}");
    }

    [Fact]
    public void Active_sky_is_not_read_yet_until_it_was_and_an_old_report_keeps_no_time()
    {
        Assert.EndsWith("Active Sky's file is not read yet.", AirportWeather.At("XEXB", Atis(null, null), null, true, null, Now).Why);
        Assert.EndsWith("Active Sky's file is not read yet.", AirportWeather.At("XEXC", Atis(null, null), Sky(Report) with { Asked = ["XEXB"] }, true, null, Now).Why);
        Assert.EndsWith("Active Sky has no report for it.", AirportWeather.At("XEXC", Atis(null, null), Sky(Report) with { Asked = ["XEXC"] }, true, null, Now).Why);
        Assert.Null(AirportWeather.At("XEXB", null, Sky("XEXB 020950Z 23014KT 9999 06/04 Q1009"), true, null, Now).At);
    }

    [Fact]
    public void A_report_of_before_midnight_is_of_yesterday()
    {
        var at = AirportWeather.At("XEXB", Atis("XEXB INFO K 2350Z 23012KT 9999 07/04 Q1010"), null, false, null, new(2026, 1, 10, 0, 10, 0, TimeSpan.Zero)).At;
        Assert.Equal(new(2026, 1, 9, 23, 50, 0, TimeSpan.Zero), at);
    }

    [Fact]
    public void Active_skys_file_is_read_while_it_is_written_and_broken_lines_are_skipped()
    {
        using var folder = new TempFolder();
        var path = Path.Combine(Path.GetDirectoryName(folder.Db)!, "wx.txt");
        File.WriteAllText(path, "XEXB\r\n::::\r\nXEXB::nothing of its own\r\nXEXB::XEXB 100950Z 23014KT 9999 06/04 Q1009::*::1\r\nXEXA::XEXA 100950Z 00000KT::*\r\nXEXC::XEXC 100950Z 230");
        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        var read = new ActiveSkyFile(path).Read(["XEXA", "xexb", "XEXC"])!;
        Assert.Equal(("XEXA 100950Z 00000KT", "XEXB 100950Z 23014KT 9999 06/04 Q1009", 2), (read.Metars["XEXA"], read.Metars["XEXB"], read.Metars.Count));
        Assert.Null(new ActiveSkyFile(path + ".not").Read(["XEXA"]));
        Assert.EndsWith(@"\HiFi\AS_FS\Weather\current_wx_snapshot.txt", ActiveSkyFile.Address);
    }
}
