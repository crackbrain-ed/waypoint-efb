using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Weather;

/// <summary>
/// The one reader of weather text: a METAR, an ATIS that carries one, and an ATIS in sentences. The text comes from
/// outside: it is cut to a length first, every number is held to a range, and what can't be read is left out.
/// </summary>
public static partial class WeatherReader
{
    /// <summary>The longest text looked at, and kept as the original words.</summary>
    public const int Longest = 2000;
    private const int MostClouds = 4;
    private const int MostWeather = 4;
    private const int MostUnread = 4;
    private const int LongestUnread = 60;

    private const string Speed = @"(?<speed>\d{1,3})\s*(?<unit>KNOTS?|KTS?|MPS|MET(?:RE|ER)S PER SECOND)\b";
    private const string Gust = @"(?:[,.]?\s+(?:GUSTS?|GUSTING|G|MAX(?:IMUM)?)(?:\s+(?:UP TO|TO|OF|AT))?\s*(?<gust>\d{1,3}))?";

    [GeneratedRegex(@"\((?:ZERO|ONE|TWO|THREE|FOUR|FIVE|SIX|SEVEN|EIGHT|NINE|NINER|\s)+\)")]
    private static partial Regex SpokenAgain();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Gaps();

    [GeneratedRegex(@"\b(?:(?<day>\d{2})(?<hour>\d{2})(?<minute>\d{2})Z|(?<hour>\d{2})(?<minute>\d{2})\s?Z\b|TIME\s+(?<hour>\d{2})(?<minute>\d{2})\b|INFORMATION\s+[A-Z]\s+(?<hour>\d{2})(?<minute>\d{2})\b)")]
    private static partial Regex Time();
    /// <summary>From here on the text tells what comes, or remarks.</summary>
    [GeneratedRegex(@"\b(?:RMK|REMARKS?|TEMPO(?:RARY|RARILY)?|BECMG|BECOMING|TREND|NOTAMS?|PROB\d{2})\b")]
    private static partial Regex Later();

    [GeneratedRegex(@"(?<![\dA-Z/])(?:WI?ND\s+)?(?<from>\d{3}|VRB)P?(?<speed>\d{2,3})(?:GP?(?<gust>\d{2,3}))?\s?(?<unit>KTS?|MPS)\b")]
    private static partial Regex WindCode();
    [GeneratedRegex($@"\bWI?ND\b[\s.:]*(?:(?:RWY|RUNWAY)\s*\d{{2}}[LCR]?\s+)?(?:TDZ\s+)?(?:(?<from>\d{{3}})\s*(?:DEG(?:REES?)?\b)?[\s,./]*(?:AT\s+)?|(?<from>VRB|VARIABLE)[\s,./]*(?:AT\s+)?){Speed}{Gust}")]
    private static partial Regex WindWords();
    [GeneratedRegex(@"\bWI?ND\b[\s.:]*(?:(?:RWY|RUNWAY)\s*\d{2}[LCR]?\s+)?(?:TDZ\s+)?CALM\b")]
    private static partial Regex WindCalm();

    [GeneratedRegex(@"\bCAVOK\b|\bCLOUDS AND VISIBILITY OK\b")]
    private static partial Regex Cavok();
    [GeneratedRegex(@"(?<![\dA-Z/])(?:(?<more>P)|(?<less>M))?(?:(?<whole>\d{1,2})\s)?(?<miles>\d{1,3}(?:/\d{1,2})?)\s?SM\b")]
    private static partial Regex Miles();
    [GeneratedRegex(@"\bVIS(?:IBILITY)?\b[\s.:]*(?:VIS\s+)?(?:(?<more>ABV|ABOVE|GREATER THAN|MORE THAN)\s+)?(?<n>\d{1,5})(?:\s?(?<unit>KM|KILO\s?MET(?:ER|RE)S?|M|MET(?:ER|RE)S?|FT|FEET|MILES?|SM)\b)?(?<more>\s+OR MORE)?")]
    private static partial Regex VisibilityWords();
    /// <summary>A bare "6000", "9999M" or "10KM" counts only straight after the wind.</summary>
    [GeneratedRegex(@"\G(?:\s+(?:\d{3}V\d{3}|AUTO|COR))*\s+(?:(?<n>\d{4})(?:NDV|[NSEW]{1,2}|M)?|(?<km>\d{1,2})\s?KM)(?![\w/])")]
    private static partial Regex VisibilityBare();

    [GeneratedRegex(@"(?<![\w/+-])(?<sign>[+-]|VC|FBL |HVY |MOD )?(?<d>MI|PR|BC|DR|BL|SH|TS|FZ)?(?<p>(?:DZ|RA|SN|SG|IC|PL|GR|GS|BR|FG|FU|VA|DU|SA|HZ|PO|SQ|FC|SS|DS|UP){0,3})(?![\w/])")]
    private static partial Regex WeatherCode();
    [GeneratedRegex(@"\b(?:(?<sign>LIGHT|FEEBLE|MODERATE|HEAVY)\s+)?(?:(?<shower>SHOWERS?(?:\s+OF)?\s+)?(?<what>FREEZING RAIN|FREEZING DRIZZLE|FREEZING FOG|RAIN|DRIZZLE|SNOW|HAIL|SLEET|MIST|FOG|HAZE|SMOKE|DUST|THUNDERSTORMS?)(?<after>\s+SHOWERS?)?|(?<what>SHOWERS))\b")]
    private static partial Regex WeatherWords();

    [GeneratedRegex(@"\b(?<cover>FEW|SCT|BKN|OVC|VV)(?<hundreds>\d{3})(?:///|(?<kind>CB|TCU))?(?![\dA-Z])")]
    private static partial Regex CloudCode();
    [GeneratedRegex(@"\b(?<cover>FEW|SCT|SCATTERED|BKN|BROKEN|OVC|OVERCAST|VV|VERTICAL VISIBILITY)(?:\s+CLOUDS?)?(?:\s+(?<kind>CB|TCU|CUMULONIMBUS))?(?:\s+AT)?\s+(?<n>\d{1,2},\d{3}|\d{2,5})\s?(?<unit>FT|FEET|M|MET(?:RE|ER)S)?\b(?:\s+(?<kind>CB|TCU|CUMULONIMBUS)\b)?")]
    private static partial Regex CloudWords();
    [GeneratedRegex(@"\b(?:FEW|SCT|SCATTERED|BKN|BROKEN|OVC|OVERCAST)(?![A-Z])")]
    private static partial Regex CoverWord();
    [GeneratedRegex(@"\b(?:SKC|CLR|NSC|NCD|NO CLOUDS? DETECTED|(?:NIL|NO) SIGNIFICANT CLOUDS?|SKY CLEAR)\b")]
    private static partial Regex NoCloud();

    [GeneratedRegex(@"(?<![\w/+-])(?<t>M?\d{2})/(?<d>M?\d{2}|//|XX)?(?![\w/])")]
    private static partial Regex TemperatureCode();
    /// <summary>Right before it, "16/34" is a pair of runways.</summary>
    [GeneratedRegex(@"\b(?:RWYS?|RUNWAYS?)(?:\s+\d{2}[LCR]?(?:/\d{2}[LCR]?)?(?:\s+AND|\s+OR|,)?)*\s+$")]
    private static partial Regex RunwayBefore();
    [GeneratedRegex(@"\b(?:TEMPERATURE|TEMP|T)[\s:]*(?<t>(?:MINUS\s+|M|-|\+|PLUS\s+)?\d{1,2})\b")]
    private static partial Regex TemperatureWords();
    [GeneratedRegex(@"\b(?:DEW\s?POINT|DP|D)[\s:]*(?<d>(?:MINUS\s+|M|-|\+|PLUS\s+)?\d{1,2})\b")]
    private static partial Regex DewPointWords();

    [GeneratedRegex(@"\b(?:QNH[\s:]*|Q)(?<hpa>\d{3,4})(?:\s?HPA)?(?!\d)")]
    private static partial Regex Qnh();
    [GeneratedRegex(@"\b(?:A|ALTIMETER\s+|QNH\s+)(?<inches>[23]\d\.?\d{2})\b")]
    private static partial Regex Altimeter();
    /// <summary>One station writes hPa behind the A.</summary>
    [GeneratedRegex(@"\bA(?<hpa>0?9\d{2}|10\d{2})\b")]
    private static partial Regex AltimeterHpa();

    [GeneratedRegex(@"\bTR(?:ANSITION)?[\s-]?L(?:E?VE?L)?[\s:]*(?:FL\s?|F)?(?<level>\d{2,3})\b|\bTL\s?(?<level>\d{2,3})\b")]
    private static partial Regex Transition();
    [GeneratedRegex(@"\b(?<kind>ILS|LOC|LOCALIZER|RNP|RNAV|GLS|VOR|NDB|LDA|VISUAL)(?:[/ ]?DME)?(?:\s+(?:[A-Z]|XRAY|YANKEE|ZULU|WHISKEY))?\s+(?:OR\s+(?<kind>ILS|RNP|RNAV|VISUAL|VOR)(?:\s+[A-Z])?\s+)?(?:APPROACH(?:ES)?|APPR?|APCHS?|RWYS?|RUNWAYS?|\d{2}[LCR]?\b)")]
    private static partial Regex Approach();

    [GeneratedRegex(@"\bNOTAMS?\b")]
    private static partial Regex Notams();
    [GeneratedRegex(@"\b(?:OUT OF SERVICE|OTS|U/S|UNSERVICEABLE|NOT AVAILABLE|UNAVAILABLE|CLOSED)\b")]
    private static partial Regex Closed();

    /// <summary>Parts of a METAR that carry nothing wayPoint shows.</summary>
    [GeneratedRegex(@"^(?:AUTO|COR|NOSIG|METAR|SPECI|\$|\d{3}V\d{3}|R\d{2}[LCR]?/\S+|/+|/+(?:CB|TCU)|\S*///\S*|RE[A-Z]{2,6}|WS|TS|\d{4}(?:N|S|E|W|NE|NW|SE|SW))$")]
    private static partial Regex Passed();

    /// <summary>The text as it is kept: one line, no control characters, cut.</summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var kept = new StringBuilder(Math.Min(text.Length, Longest));
        foreach (var c in text.AsSpan(0, Math.Min(text.Length, 4 * Longest)))
            kept.Append(char.IsControl(c) || char.IsWhiteSpace(c) || char.IsSurrogate(c) ? ' ' : c);
        var line = Gaps().Replace(kept.ToString(), " ").Trim();
        return line.Length <= Longest ? line : line[..Longest].TrimEnd();
    }

    /// <param name="metar">The text is one METAR and nothing else: a part of it that can't be read is told.</param>
    public static WeatherReport Read(string? original, bool metar = false)
    {
        var all = SpokenAgain().Replace(Clean(original).ToUpperInvariant(), " ");
        var now = Later().Match(all) is { Success: true } later ? all[..later.Index] : all;

        var (from, variable, speed, gust, windAt, windEnd) = Wind(now);
        // The weather stands together, from the wind on: a runway "09/27" before it is no temperature.
        var rest = windAt >= 0 ? now[windAt..] : now;
        var ok = Cavok().IsMatch(now);
        var (visibility, orMore) = ok ? (10000, true) : Visibility(now, windEnd);
        var (temperature, dewPoint) = Temperature(rest);
        var (hpa, inches) = Pressure(now);
        var clouds = ok ? [] : Clouds(now);

        return new()
        {
            Time = TimeOf(now), WindFromDeg = from, WindVariable = variable, WindKt = speed, GustKt = gust,
            VisibilityM = visibility, VisibilityOrMore = orMore,
            Weather = windAt < 0 || ok ? [] : Phenomena(rest), Clouds = clouds, NoClouds = ok || (clouds.Count == 0 && NoCloud().IsMatch(now)),
            TemperatureC = temperature, DewPointC = dewPoint, QnhHpa = hpa, QnhInHg = inches,
            Approaches = metar ? [] : Approaches(all),
            TransitionLevel = !metar && Transition().Match(all) is { Success: true } t && Int(t, "level") is >= 20 and <= 250 and var level ? level : null,
            Unread = metar ? Left(now) : Unsaid(now, speed, visibility, clouds.Count, NoCloud().IsMatch(now) || ok, temperature, hpa),
        };
    }

    /// <summary>What the ATIS says to expect. A sentence that goes on to say it is closed names none, and neither does a NOTAM.</summary>
    private static List<string> Approaches(string all)
    {
        var text = Notams().Match(all) is { Success: true } notams ? all[..notams.Index] : all;
        return Approach().Matches(text).Where(m =>
        {
            var end = text.IndexOf('.', m.Index);
            return !Closed().IsMatch(end < 0 ? text[m.Index..] : text[m.Index..end]);
        }).SelectMany(m => m.Groups["kind"].Captures).Select(c => Kind(c.Value)).Distinct().Take(2).ToList();
    }

    private static string Kind(string word) => word switch { "LOCALIZER" => "LOC", "RNAV" => "RNP", _ => word };

    private static int Int(Match m, string group) =>
        int.TryParse(m.Groups[group].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1;

    private static (int?, int, int)? TimeOf(string text)
    {
        if (Time().Match(text) is not { Success: true } m) return null;
        int? day = m.Groups["day"].Success ? Int(m, "day") : null;
        return day is < 1 or > 31 || Int(m, "hour") is var hour && hour > 23 || Int(m, "minute") is var minute && minute > 59
            ? null : (day, Int(m, "hour"), Int(m, "minute"));
    }

    private static (int? From, bool Variable, int? Kt, int? Gust, int At, int End) Wind(string text)
    {
        (int?, bool, int?, int?, int, int) none = (null, false, null, null, -1, -1);
        var m = WindCode().Match(text);
        if (!m.Success) m = WindWords().Match(text);
        if (!m.Success)
            return WindCalm().Match(text) is { Success: true } calm ? (null, false, 0, null, calm.Index, calm.Index + calm.Length) : none;
        var metric = m.Groups["unit"].Value[0] == 'M';
        int Knots(string group) => Int(m, group) is var n && metric ? (int)Math.Round(n * 1.943844) : n;
        var variable = m.Groups["from"].Value[0] == 'V';
        var from = variable ? 0 : Int(m, "from");
        var kt = Knots("speed");
        if (from > 360 || kt > 200) return none;
        int? gust = m.Groups["gust"].Success && Knots("gust") is var g && g > kt && g <= 250 ? g : null;
        // "00000KT" is a calm, not a wind from the north.
        return (variable || kt == 0 ? null : from == 0 ? 360 : from, variable && kt > 0, kt, gust, m.Index, m.Index + m.Length);
    }

    private static (int?, bool) Visibility(string text, int windEnd)
    {
        (int?, bool) Metres(double metres, bool more) => metres is < 0 or > 100_000 ? (null, false)
            : metres >= 9999 ? (10000, true) : ((int)Math.Round(metres), more);
        if (windEnd >= 0 && VisibilityBare().Match(text, windEnd) is { Success: true } bare)
            return bare.Groups["km"].Success ? Metres(Int(bare, "km") * 1000, false) : Metres(Int(bare, "n"), false);
        if (Miles().Match(text) is { Success: true } sm)
        {
            // "Less than": no figure says that, and its own words do.
            if (sm.Groups["less"].Success) return (null, false);
            var parts = sm.Groups["miles"].Value.Split('/');
            var miles = double.Parse(parts[0], CultureInfo.InvariantCulture);
            if (parts.Length == 2)
            {
                var under = double.Parse(parts[1], CultureInfo.InvariantCulture);
                if (under == 0) return (null, false);
                miles = miles / under + (sm.Groups["whole"].Success ? Int(sm, "whole") : 0);
            }
            return Metres(miles * 1609.344, sm.Groups["more"].Success);
        }
        if (VisibilityWords().Match(text) is not { Success: true } m) return (null, false);
        var n = Int(m, "n");
        var unit = m.Groups["unit"].Value;
        // "VIS 10" without a unit is kilometres to one and statute miles to the next.
        if (unit.Length == 0 && m.Groups["n"].Length != 4 || unit.StartsWith('F') || unit.StartsWith("MI", StringComparison.Ordinal) || unit == "SM") return (null, false);
        return Metres(unit.StartsWith('K') ? n * 1000.0 : n, m.Groups["more"].Success);
    }

    private static List<CloudLayer> Clouds(string text)
    {
        List<(int At, CloudLayer Layer)> found = [];
        foreach (Match m in CloudCode().Matches(text))
            found.Add((m.Index, new(m.Groups["cover"].Value, Int(m, "hundreds") * 100, m.Groups["kind"].Success ? m.Groups["kind"].Value : null)));
        foreach (Match m in CloudWords().Matches(text))
        {
            var metric = m.Groups["unit"].Value.StartsWith('M');
            var bare = !m.Groups["unit"].Success;
            var n = int.Parse(m.Groups["n"].Value.Replace(",", ""), CultureInfo.InvariantCulture);
            if (bare && m.Groups["n"].Length < 3) continue;
            // "SCATTERED 013" is the code's way: hundreds of feet.
            var feet = metric ? (int)Math.Round(n * 3.28084 / 100) * 100 : n * (bare && m.Groups["n"].Length == 3 ? 100 : 1);
            var cover = m.Groups["cover"].Value switch
            {
                "SCATTERED" => "SCT", "BROKEN" => "BKN", "OVERCAST" => "OVC", "VERTICAL VISIBILITY" => "VV", var c => c,
            };
            var kind = m.Groups["kind"].Success ? m.Groups["kind"].Value == "TCU" ? "TCU" : "CB" : null;
            found.Add((m.Index, new(cover, feet, kind)));
        }
        return found.Where(f => f.Layer.BaseFt is >= 0 and <= 60000).OrderBy(f => f.At).Select(f => f.Layer).Distinct().Take(MostClouds).ToList();
    }

    private static List<string> Phenomena(string text)
    {
        // It stands before the temperature; behind it "VA" is a visual approach and no ash.
        var end = new[] { CodedTemperature(text), TemperatureWords().Match(text), Qnh().Match(text) }.OfType<Match>().Where(m => m.Success).Select(m => m.Index).DefaultIfEmpty(text.Length).Min();
        text = text[..end];
        List<(int At, string Code)> found = [];
        foreach (Match m in WeatherCode().Matches(text))
        {
            var (descriptor, what) = (m.Groups["d"].Value, m.Groups["p"].Value);
            if (descriptor.Length + what.Length == 0) continue;
            // Alone, only a thunderstorm and showers nearby say anything; "PO" and "UP" are also plain words.
            if (what.Length == 0 && descriptor is not ("TS" or "SH") || m.Value is "PO" or "UP" or "SA" or "SH" or "IC") continue;
            var sign = m.Groups["sign"].Value switch { "FBL " => "-", "HVY " => "+", "MOD " => "", var s => s };
            found.Add((m.Index, sign + descriptor + what));
        }
        foreach (Match m in WeatherWords().Matches(text))
        {
            var sign = m.Groups["sign"].Value switch { "LIGHT" or "FEEBLE" => "-", "HEAVY" => "+", _ => "" };
            var shower = m.Groups["shower"].Success || m.Groups["after"].Success;
            var code = m.Groups["what"].Value switch
            {
                "FREEZING RAIN" => "FZRA", "FREEZING DRIZZLE" => "FZDZ", "FREEZING FOG" => "FZFG", "RAIN" => "RA", "DRIZZLE" => "DZ",
                "SNOW" => "SN", "HAIL" => "GR", "SLEET" => "RASN", "MIST" => "BR", "FOG" => "FG", "HAZE" => "HZ", "SMOKE" => "FU", "DUST" => "DU",
                "SHOWERS" => "SHRA", _ => "TS",
            };
            found.Add((m.Index, sign + (shower && code is ("RA" or "SN" or "GR" or "RASN") ? "SH" : "") + code));
        }
        return found.OrderBy(f => f.At).Select(f => f.Code).Distinct().Take(MostWeather).ToList();
    }

    private static int? Degrees(Group g)
    {
        if (!g.Success) return null;
        var below = g.Value[0] is 'M' or '-';
        var digits = new string(g.Value.Where(char.IsAsciiDigit).ToArray());
        return int.TryParse(digits, CultureInfo.InvariantCulture, out var n) && n <= 70 ? below ? -n : n : null;
    }

    /// <summary>The first "08/M01" that can be one: a dew point is never above its temperature, and a pair of runways is none.</summary>
    private static Match? CodedTemperature(string text) => TemperatureCode().Matches(text).FirstOrDefault(m =>
        !(Degrees(m.Groups["d"]) > Degrees(m.Groups["t"])) && !RunwayBefore().IsMatch(text[Math.Max(0, m.Index - 60)..m.Index]));

    private static (int?, int?) Temperature(string text)
    {
        if (CodedTemperature(text) is { } m) return (Degrees(m.Groups["t"]), Degrees(m.Groups["d"]));
        if (TemperatureWords().Match(text) is not { Success: true } t) return (null, null);
        var after = t.Index + t.Length;
        return (Degrees(t.Groups["t"]), DewPointWords().Match(text, after) is { Success: true } d && d.Index - after < 12 ? Degrees(d.Groups["d"]) : null);
    }

    private static (int?, double?) Pressure(string text)
    {
        if (Qnh().Match(text) is { Success: true } q && Int(q, "hpa") is >= 850 and <= 1090 and var hpa) return (hpa, null);
        if (Altimeter().Match(text) is { Success: true } a && int.Parse(a.Groups["inches"].Value.Replace(".", ""), CultureInfo.InvariantCulture) is >= 2500 and <= 3200 and var hundredths)
            return ((int)Math.Round(hundredths / 100.0 * 33.8639), hundredths / 100.0);
        return AltimeterHpa().Match(text) is { Success: true } h ? (Int(h, "hpa"), null) : (null, null);
    }

    /// <summary>The parts of a METAR nothing here knows.</summary>
    private static List<string> Left(string text)
    {
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        List<string> left = [];
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            // The airport's code, and a visibility in two parts ("1 1/2SM").
            if (i == 0 && part.Length == 4 || part.Length == 1 && i + 1 < parts.Length && parts[i + 1].EndsWith("SM", StringComparison.Ordinal)) continue;
            if (Passed().IsMatch(part) || Whole(Time(), part) || Whole(WindCode(), part) || Cavok().IsMatch(part) || !part.StartsWith('M') && Whole(Miles(), part)
                || Whole(CloudCode(), part) || Whole(NoCloud(), part) || Whole(TemperatureCode(), part) || Whole(Qnh(), part) || Whole(Altimeter(), part)
                || Whole(AltimeterHpa(), part) || Whole(WeatherCode(), part)
                || VisibilityBare().Match(" " + part) is { Success: true } v && v.Length == part.Length + 1) continue;
            left.Add(Cut(part));
            if (left.Count == MostUnread) break;
        }
        return left;

        static bool Whole(Regex of, string part) => of.Match(part) is { Success: true } m && m.Length == part.Length;
    }

    private static string Cut(string words) => words.Length <= LongestUnread ? words : words[..LongestUnread].TrimEnd();

    /// <summary>What an ATIS names and this could not read: its own words from there to the end of the sentence.</summary>
    private static List<string> Unsaid(string text, int? wind, int? visibility, int layers, bool noClouds, int? temperature, int? hpa)
    {
        List<string> left = [];
        void Look(bool read, params string[] names)
        {
            if (read) return;
            foreach (var name in names)
            {
                var at = text.IndexOf(" " + name + " ", StringComparison.Ordinal);
                if (at < 0) continue;
                var words = text[(at + 1)..].Split('.', 2)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                // The keyword alone says nothing.
                if (words.Length > 1) left.Add(Cut(string.Join(' ', words.Take(6))));
                return;
            }
        }
        Look(wind is not null, "WIND", "WND");
        Look(visibility is not null, "VISIBILITY", "VIS");
        Look(layers > 0 || noClouds, "CLOUDS", "CLOUD", "CLD");
        // A layer more than was read: the words from the last one on, so no ceiling goes missing unsaid.
        if (layers is > 0 and < MostClouds && CoverWord().Matches(text) is { } covers && covers.Count > layers)
            left.Add(Cut(text[covers[^1].Index..].Split('.', 2)[0].Trim()));
        Look(temperature is not null, "TEMPERATURE", "TEMP");
        Look(hpa is not null, "QNH", "ALTIMETER");
        return left;
    }
}
