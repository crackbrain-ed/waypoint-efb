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

    private const string Start = "XEXA 201620Z ";

    /// <summary>The fields a METAR has beside the wind, the clouds and the numbers, in one line. Only what is there.</summary>
    private static string More(WeatherReport r) => string.Join("; ", new[]
    {
        r.SwingFromDeg is null ? null : $"swing {r.SwingFromDeg}-{r.SwingToDeg}",
        r.LowestM is null ? null : $"lowest {r.LowestM}{r.LowestSide}",
        r.VisibilitySide is null ? null : $"side {r.VisibilitySide}",
        List("rvr", r.RunwayVisibility.Select(v => $"{v.Runway} {v.Bound} {v.Metres}-{v.ToMetres} {v.Tendency}")),
        List("recent", r.Recent),
        r.WindShearAll ? "shear all" : null, List("shear", r.WindShear),
        r.Special ? "special" : null, r.Automatic ? "auto" : null, r.Corrected ? "corrected" : null,
        r.NoWeather ? "no weather" : null, r.NoChange ? "no change" : null,
        List("trend", r.Trend.Select(p => $"{p.Kind} {p.Chance} {p.From}/{p.Until}/{p.At} [{Say(p.Report)}{(More(p.Report) is { Length: > 0 } more ? " " + more : "")}]")),
        r.HasRemarks ? "remarks" : null, List("missing", r.Missing), List("not given", r.NotGiven), List("unread", r.Unread), r.MoreUnread ? "more" : null,
    }.OfType<string>());

    private static string? List(string name, IEnumerable<string> parts) => string.Join(',', parts) is { Length: > 0 } all ? $"{name} {all}" : null;

    private static string Say(WeatherReport r) => string.Join(' ', new[]
    {
        r.WindKt is null ? null : $"{r.WindFromDeg}/{r.WindKt}", r.VisibilityM?.ToString(), string.Join(',', r.Weather),
        string.Join(',', r.Clouds.Select(c => $"{c.Cover}{c.BaseFt}")), r.NoClouds ? "clear" : null,
    }.Where(s => !string.IsNullOrEmpty(s)));

    [Theory]
    [InlineData("22012G22KT 180V240 9999 12/09 Q1009", "swing 180-240")]
    [InlineData("22012KT 6000 4000NE 12/09 Q1009", "lowest 4000NE")]
    [InlineData("22012KT 6000 1500 12/09 Q1009", "lowest 1500")]
    [InlineData("22012KT 4000NE 12/09 Q1009", "side NE")]
    [InlineData("22012KT 4000NE 2000S 12/09 Q1009", "lowest 2000S; side NE")]
    [InlineData("22012KT 9999NDV BKN012/// 12/09 Q1009", "missing sides,cloudKind")]
    [InlineData("22012KT 9999 TEMPO BKN012///", "trend tempo  // [BKN1200 missing cloudKind]")]
    [InlineData("22012KT 0800 R27/0600U R09L/P2000N R33/M0050D R15/0400V0900 12/09 Q1009", "rvr 27  600- rising,09L more 2000- steady,33 less 50- falling,15  400-900 ")]
    [InlineData("22012KT 1/2SM R27/2600FT/U 12/09 A2980", "rvr 27  790- rising")]
    [InlineData("22012KT 9999 12/09 Q1009 RERA RETS", "recent RA,TS")]
    [InlineData("22012KT 9999 12/09 Q1009 WS R27", "shear 27")]
    [InlineData("22012KT 9999 12/09 Q1009 WS RWY27L WS R09", "shear 27L,09")]
    [InlineData("22012KT 9999 12/09 Q1009 WS ALL RWY", "shear all")]
    [InlineData("AUTO 22012KT 9999 12/09 Q1009", "auto")]
    [InlineData("COR 22012KT 9999 12/09 Q1009", "corrected")]
    [InlineData("22012KT 9999 12/09 Q1009 NOSIG=", "no change")]
    [InlineData("22012KT 9999 12/09 Q1009 TEMPO 3000 SHRA", "trend tempo  // [3000 SHRA]")]
    [InlineData("22012KT 9999 12/09 Q1009 BECMG FM1030 TL1130 25020KT CAVOK TEMPO AT1200 NSW", "trend becoming  10:30/11:30/ [250/20 10000 clear],tempo  //12:00 [ no weather]")]
    [InlineData("22012KT 9999 12/09 Q1009 PROB30 TEMPO 0800 FG VV001 PROB40 -SN", "trend tempo 30 // [800 FG VV100],chance 40 // [-SN]")]
    [InlineData("22012KT 9999 12/09 Q1009 TEMPO TL2460 3000 R99/0600 XYZ", "trend tempo  // [ unread TL2460,3000,R99/0600,XYZ]")]
    [InlineData("22012KT 9999 12/09 Q1009 RMK AO2 TEMPO 0800", "remarks")]
    [InlineData("22012KT 9999 // BKN///CB 12/// Q1009", "missing dewPoint; not given //,BKN///CB")]
    public void Each_part_of_a_metar_has_its_field(string rest, string said) => Assert.Equal(said, More(WeatherReader.Read(Start + rest, metar: true)));

    [Theory]
    [InlineData("12///", 12, null, "dewPoint")]
    [InlineData("M02//", -2, null, "dewPoint")]
    [InlineData("12/", 12, null, "dewPoint")]
    [InlineData("12/XX", 12, null, "dewPoint")]
    [InlineData("///09", null, 9, "temperature")]
    [InlineData("///M03", null, -3, "temperature")]
    [InlineData("12/09", 12, 9, "")]
    public void Of_temperature_and_dew_point_only_the_one_not_measured_is_missing(string part, int? temperature, int? dewPoint, string missing)
    {
        var r = WeatherReader.Read(Start + $"22012KT 9999 {part} Q1009", metar: true);
        Assert.Equal((temperature, dewPoint, missing, 0), (r.TemperatureC, r.DewPointC, string.Join(',', r.Missing), r.NotGiven.Count + r.Unread.Count));
    }

    [Fact]
    public void A_dew_point_that_can_not_be_one_is_not_called_unmeasured_and_a_metar_without_a_time_is_read()
    {
        Assert.Equal("unread 10/99", More(WeatherReader.Read(Start + "22012KT 9999 10/99 Q1009", metar: true)));
        Assert.Equal(10000, WeatherReader.Read("XEXA 10SM CLR 10/09", metar: true).VisibilityM);
    }

    [Fact]
    public void Inches_are_kept_beside_hectopascals_only_where_both_agree()
    {
        Assert.Equal((1009, 29.80), Pressure("Q1009 A2980"));
        Assert.Equal((1009, 29.80), Pressure("A2980"));
        Assert.Equal((1009, (double?)null), Pressure("Q1009 A3010"));
        Assert.Equal(["A3010"], WeatherReader.Read(Start + "22012KT 9999 12/09 Q1009 A3010", metar: true).Unread);
        (int?, double?) Pressure(string text) => WeatherReader.Read(Start + "22012KT 9999 12/09 " + text, metar: true) is var r ? (r.QnhHpa, r.QnhInHg) : default;
    }

    [Theory]
    [InlineData("WIND 220 DEGREES 12 KNOTS VARYING BETWEEN 180 AND 240 DEGREES. VISIBILITY 6 KILOMETERS LOWEST 4000 METERS TO THE NORTH-EAST. RVR RUNWAY 27 600 METERS. QNH 1009", "swing 180-240; lowest 4000NE; rvr 27  600- ")]
    [InlineData("22012KT 9999. RECENT HEAVY RAIN. WIND SHEAR REPORTED RUNWAY 27 AND 09. QNH 1009. NO SIGNIFICANT CHANGE", "recent +RA; shear 27,09; no change")]
    [InlineData("1620Z AUTO 22012KT 9999 12/09 Q1009 TEMPO 3000 SHRA TRANSITION LEVEL 70 RWY 27 IN USE", "auto; trend tempo  // [3000 SHRA]")]
    [InlineData("22012KT 9999. QNH 1009. TEMPO. VISIBILITY 700 METRES. FOG. T 5 DP 4. RUNWAY 27", "trend tempo  // [700 FG]")]
    [InlineData("22012KT 9999. QNH 1009. TEMPORARY OBSTACLE 2000 FEET NORTH OF RUNWAY 27", "")]
    [InlineData("22012KT 9999. QNH 1009. WINDSHEAR ON FINAL. NOTAMS. TEMPO 0800 FG", "unread WINDSHEAR ON FINAL")]
    [InlineData("22012KT 9999. QNH 1009. NO WINDSHEAR REPORTED", "")]
    public void An_atis_that_names_them_fills_the_same_fields(string rest, string said)
    {
        var r = WeatherReader.Read("XEXA INFORMATION C. " + rest);
        Assert.Equal(said, More(r));
        // What has passed is not told as weather of now.
        Assert.Empty(r.Weather);
    }

    [Fact]
    public void Every_layer_and_code_is_read_up_to_six_and_the_rest_keeps_its_own_words()
    {
        var r = WeatherReader.Read(Start + "22012KT 0800 -RA BR DZ SN HZ FU GR FEW001 SCT002 SCT003 BKN004 BKN005 OVC006 OVC007 12/09 Q1009", metar: true);
        Assert.Equal((6, 6), (r.Clouds.Count, r.Weather.Count));
        Assert.Equal(["GR", "OVC007"], r.Unread);
        var atis = WeatherReader.Read("XEXA INFO C 22012KT 0800 FEW001 SCT002 SCT003 BKN004 BKN005 OVC006 OVC007 12/09 Q1009");
        Assert.Contains("OVC007", string.Join(' ', atis.Unread));
    }

    /// <summary>N5.8. The fields written back as a METAR writes them: whatever is in the text and not here went missing.</summary>
    private static IEnumerable<string> Back(WeatherReport r)
    {
        static string Two(int c) => (c < 0 ? "M" : "") + Math.Abs(c).ToString("00");
        if (r.Special) yield return "SPECI";
        if (r.Automatic) yield return "AUTO";
        if (r.Corrected) yield return "COR";
        if (r.Time is var (day, hour, minute)) yield return $"{day:00}{hour:00}{minute:00}Z";
        if (r.WindKt is { } kt)
            yield return $"{(r.WindVariable ? "VRB" : kt == 0 ? "000" : $"{r.WindFromDeg:000}")}{kt:00}{(r.GustKt is { } g ? $"G{g:00}" : "")}KT";
        if (r.SwingFromDeg is not null) yield return $"{r.SwingFromDeg:000}V{r.SwingToDeg:000}";
        if (r.VisibilityM is { } m) { yield return (r.VisibilityOrMore && m == 10000 ? "9999" : $"{m:0000}") + r.VisibilitySide + (r.Missing.Contains("sides") ? "NDV" : ""); yield return "10SM"; }
        if (r is { NoClouds: true, VisibilityM: 10000 }) yield return "CAVOK";
        if (r.LowestM is not null) yield return $"{r.LowestM:0000}{r.LowestSide}";
        foreach (var v in r.RunwayVisibility)
            yield return $"R{v.Runway}/{v.Bound switch { "more" => "P", "less" => "M", _ => "" }}{v.Metres:0000}{(v.ToMetres is { } to ? $"V{to:0000}" : "")}{v.Tendency switch { "rising" => "U", "falling" => "D", "steady" => "N", _ => "" }}";
        foreach (var w in r.Weather) yield return w;
        if (r.NoWeather) yield return "NSW";
        foreach (var w in r.Recent) yield return "RE" + w;
        // Which of the layers has no type is not kept: the test looks at each part's slashes too.
        foreach (var c in r.Clouds)
        {
            yield return $"{c.Cover}{c.BaseFt / 100:000}{c.Kind}";
            if (r.Missing.Contains("cloudKind")) yield return $"{c.Cover}{c.BaseFt / 100:000}///";
        }
        if (r.NoClouds) foreach (var word in (string[])["NSC", "NCD", "SKC", "CLR"]) yield return word;
        if (r.TemperatureC is { } t && r.DewPointC is { } d) yield return $"{Two(t)}/{Two(d)}";
        if (r.TemperatureC is { } only && r.Missing.Contains("dewPoint")) yield return $"{Two(only)}///";
        if (r.DewPointC is { } dew && r.Missing.Contains("temperature")) yield return $"///{Two(dew)}";
        if (r.QnhHpa is not null) yield return $"Q{r.QnhHpa:0000}";
        if (r.QnhInHg is { } inches) yield return $"A{inches * 100:0000}";
        if (r.WindShearAll || r.WindShear.Count > 0) yield return "WS";
        if (r.WindShearAll) { yield return "ALL"; yield return "RWY"; }
        foreach (var runway in r.WindShear) yield return "R" + runway;
        if (r.NoChange) yield return "NOSIG";
        foreach (var p in r.Trend)
        {
            if (p.Chance is not null) yield return $"PROB{p.Chance}";
            if (p.Kind != "chance") yield return p.Kind == "tempo" ? "TEMPO" : "BECMG";
            foreach (var (code, time) in new[] { ("FM", p.From), ("TL", p.Until), ("AT", p.At) }) if (time is not null) yield return code + time.Replace(":", "");
            foreach (var part in Back(p.Report)) yield return part;
        }
        foreach (var part in r.NotGiven.Concat(r.Unread)) yield return part;
    }

    [Theory]
    [InlineData("METAR XEXA 201620Z 22012G22KT 180V240 6000 4000NE R27/0600U -RA BKN018 OVC040 12/09 Q1009 A2980 RERA WS R27 TEMPO 3000 SHRA")]
    [InlineData("SPECI XEXB 201635Z AUTO VRB03KT 0350 R09/M0050N R27/0400V0900D FG VV001 M02/M03 Q0998 BECMG FM1700 TL1800 2000 BR")]
    [InlineData("XEXA 201620Z COR 00000KT CAVOK 20/M05 Q1031 NOSIG")]
    [InlineData("XEXB 201620Z 36045G60KT 9999 VCTS FEW010CB SCT025TCU BKN040 OVC100 08/07 Q0975 RETS RESHRA WS ALL RWY")]
    [InlineData("XEXA 201620Z AUTO /////KT //// // ////// ///// Q////")]
    [InlineData("XEXA 201620Z AUTO 22012KT 9999NDV // BKN012/// ///CB 08/// Q1009")]
    [InlineData("XEXB 201620Z AUTO 22012KT 4000NE FEW020 BKN030/// ///09 Q1009 TEMPO BKN008///")]
    [InlineData("XEXB 201553Z 23015KT 10SM CLR 03/03 A2944")]
    [InlineData("XEXA 201620Z 22005KT 6000 R27/190055 R88/CLRD70 05/04 Q1000")]
    [InlineData("XEXA 201620Z E22005KT 9999 BLN020 05/04 Q1000 A3010")]
    [InlineData("XEXB 209920Z 99999KT 9999 OVC999 99/99 Q9999")]
    [InlineData("XEXA 201620Z 22012G10KT 9999 9000 R99/0600 NSC 10/12 Q1009")]
    [InlineData("XEXB 201620Z 22012KT 400V500 7000 7500N HZ NCD 30/12 Q1009")]
    [InlineData("XEXA 201620Z 22012KT 3000 UP PL SKC 01/01 Q1009 REUP NOSIG")]
    [InlineData("XEXB 201620Z 22012KT 3000 DRSN BLSN MIFG BCFG PRFG FZDZ FU 01/01 Q1009")]
    [InlineData("XEXA 201620Z 22012KT 9999 CAVOK FEW020 18/12 Q1009 TEMPO 27025G40KT 2000 +TSRA BKN012CB PROB30 0800 FG BECMG AT1800 NSW CAVOK PROB40 TEMPO 0400 FG")]
    [InlineData("XEXB 201620Z 22012KT 9999 FEW030 18/12 Q1009 TEMPO 2017/2019 3000 RA SOMETHING")]
    [InlineData("XEXA 201620Z 22012KT 9999 FEW030 18/12 Q1009 WS TKOF RWY27 W15/S4 NOSIG")]
    [InlineData("XEXB 201620Z 22012KT 5000 NSW SCT030 18/12 Q1009 TEMPO")]
    [InlineData("XEXA 201620Z 22012KT 1200 R27/1000 R27L/1100 R09/1200 R09R/1300 R18/1400 BR OVC002 09/09 Q1009")]
    [InlineData("XEXB 201620Z NIL")]
    public void No_part_of_a_metar_goes_missing(string text)
    {
        var r = WeatherReader.Read(text, metar: true);
        var told = Back(r).ToHashSet();
        // Its first words are the title of the box.
        var parts = text.Split(' ').SkipWhile(p => p == "METAR").Where(p => p is not ("XEXA" or "XEXB")).ToList();
        Assert.DoesNotContain(parts, p => !told.Contains(p));
        // And what is said to be missing is.
        var reports = r.Trend.Select(p => p.Report).Prepend(r).ToList();
        Assert.Equal(parts.Any(p => p.Length == 9 && p.EndsWith("///") && char.IsAsciiDigit(p[5])), reports.Any(x => x.Missing.Contains("cloudKind")));
        Assert.Equal(parts.Any(p => p.EndsWith("NDV")), reports.Any(x => x.Missing.Contains("sides")));
        Assert.False(r.MoreUnread);
        // And nothing is told that is not there.
        Assert.All(r.NotGiven.Concat(r.Unread), p => Assert.Contains(p, parts));
    }

    [Fact]
    public void Dry_is_not_said_where_the_weather_was_not_measured()
    {
        Assert.True(WeatherReader.Read(Start + "22012KT 9999 NCD 12/09 Q1009", metar: true).WeatherTold);
        Assert.False(WeatherReader.Read(Start + "AUTO 22012KT 9999 // NCD 12/09 Q1009", metar: true).WeatherTold);
        // A part that may be weather takes the word away; a runway's state, the mark for maintenance or the trend does not.
        Assert.False(WeatherReader.Read(Start + "22012KT 9999 XXRA NSC 12/09 Q1009", metar: true).WeatherTold);
        Assert.False(WeatherReader.Read(Start + "22012KT 9999 NSC 12/09 Q1009 -RA", metar: true).WeatherTold);
        foreach (var more in (string[])["R27/190055", "R88/CLRD70", "$", "WS", "BLN020", "RERA RESN RETS REGR", "TEMPO SHRA XYZ", "TEMPO TEMPO"])
            Assert.True(WeatherReader.Read(Start + "22012KT 9999 NSC 12/09 Q1009 " + more, metar: true).WeatherTold, more);
        Assert.True(WeatherReader.Read("XEXA INFO C 22012KT 9999 NSC 12/09 Q1009. WINDSHEAR ON FINAL.").WeatherTold);
        Assert.False(WeatherReader.Read("XEXA INFO C 22012KT 9999. CLOUDS BASE 60 METRES. T 5 DP 4 QNH 1009.").WeatherTold);
    }

    /// <summary>X36.</summary>
    [Fact]
    public void A_crafted_text_fills_no_list_beyond_its_count_and_costs_no_time()
    {
        string[] texts = [.. new[]
        {
            "R27/ TEMPO ", "R27/0600 TEMPO 3000 SHRA ", "TEMPO. FOG. ", "PROB30 TEMPO ", "RERA RESN RETS REDZ ", "WS R27 WS R09 ", "WIND SHEAR RUNWAY 27 ", "BECMG X ",
            "BKN///CB // ", "TEMPO FM1030 ", "RVR RUNWAY 27 600 M ", "180V240 ", "LOWEST 4000 M ", "RECENT ", "RECENT RAIN ", "RECENT SNOW RECENT ", "R27/0600VR27/", "/", "WS ",
        }.Select(p => Start + "22012KT 9999 " + string.Concat(Enumerable.Repeat(p, 2000 / p.Length + 1))),
            Start + "22012KT 9999 " + string.Join(' ', Enumerable.Range(1, 200).Select(i => $"R{i % 36 + 1:00}/0{i:000} WS R{i % 36 + 1:00} RE{(i % 2 == 0 ? "RA" : "SN")}{(i % 3 == 0 ? "GR" : "PL")} BKN{i:000}"))];
        // The first reading compiles the patterns.
        foreach (var text in texts) { WeatherReader.Read(text, metar: true); WeatherReader.Read(text); }
        foreach (var text in texts)
            foreach (var metar in new[] { true, false })
            {
                var least = Enumerable.Range(0, 3).Min(_ =>
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    WeatherReader.Read(text, metar);
                    return watch.Elapsed.TotalMilliseconds;
                });
                Assert.True(least < 50, $"{least} ms, metar {metar}: {text[..60]}");
                var r = WeatherReader.Read(text, metar);
                foreach (var report in r.Trend.Select(p => p.Report).Prepend(r))
                {
                    Assert.True(report is { RunwayVisibility.Count: <= 4, Recent.Count: <= 3, WindShear.Count: <= 4, Clouds.Count: <= 6, Weather.Count: <= 6, Trend.Count: <= 3, NotGiven.Count: <= 4, Unread.Count: <= 8, Missing.Count: <= 4 }, text[..60]);
                    Assert.All(report.Unread.Concat(report.NotGiven), p => Assert.InRange(p.Length, 1, 60));
                }
                Assert.All(r.Trend, p => Assert.Empty(p.Report.Trend));
            }
        Assert.True(WeatherReader.Read(texts[0], metar: true).MoreUnread);
        Assert.Equal(4, WeatherReader.Read(texts[^1], metar: true).RunwayVisibility.Count);
    }

    [Theory]
    [InlineData("22012KT 9999 R99/0600 12/09 Q1009")]
    [InlineData("22012KT 9999 R00/0600 12/09 Q1009")]
    [InlineData("22012KT 9999 R27/9999 12/09 Q1009")]
    [InlineData("22012KT 9999 R27/0900V0400 12/09 Q1009")]
    [InlineData("22012KT 9999 99999NE 12/09 Q1009")]
    [InlineData("22012KT 6000 9000NE 12/09 Q1009")]
    [InlineData("22012KT 370V400 9999 12/09 Q1009")]
    [InlineData("22012KT 9999 12/09 Q1009 WS R99")]
    [InlineData("22012KT 9999 12/09 Q1009 PROB99 3000")]
    public void A_new_field_out_of_its_range_is_no_field_and_keeps_its_own_words(string rest)
    {
        var r = WeatherReader.Read(Start + rest, metar: true);
        Assert.Equal((0, null, null, 0, 0), (r.RunwayVisibility.Count, r.LowestM, r.SwingFromDeg, r.WindShear.Count, r.Trend.Count));
        Assert.NotEmpty(r.Unread);
    }

    [Fact]
    public void Digits_of_another_script_are_no_numbers()
    {
        foreach (var metar in new[] { true, false })
        {
            var r = WeatherReader.Read(Start + "22012KT \u0661/\u0662SM R\u0662\u0667/0600 BROKEN \u0661\u0662\u0660\u0660 FEET A2\u0669\u0669\u0662 WS R\u0662\u0667", metar);
            Assert.Equal((12, null, null, 0, 0), (r.WindKt, r.VisibilityM, r.QnhHpa, r.RunwayVisibility.Count, r.Clouds.Count));
        }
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
