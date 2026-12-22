using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Weather;

/// <summary>
/// The one reader of weather text: a METAR, an ATIS that carries one, and an ATIS in sentences. The text comes from
/// outside: it is cut to a length first, every number is held to a range, every list to a count, and what can't be read
/// is left out of the fields. Of a METAR nothing goes missing in silence: a part no field took is told in its own words.
/// </summary>
public static partial class WeatherReader
{
    /// <summary>The longest text looked at, and kept as the original words.</summary>
    public const int Longest = 2000;
    public const int MostClouds = 6;
    public const int MostWeather = 6;
    public const int MostRecent = 3;
    /// <summary>Runways with a visibility of their own, and runways with wind shear.</summary>
    public const int MostRunways = 4;
    public const int MostTrends = 3;
    public const int MostNotGiven = 4;
    public const int MostUnread = 8;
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
    [GeneratedRegex(@"\b(?:RMK|REMARKS?)\b")]
    private static partial Regex Remarks();
    /// <summary>Where a part of the trend begins.</summary>
    [GeneratedRegex(@"\b(?:PROB(?<chance>\d{2})(?:\s+(?<tempo>TEMPO))?|(?<tempo>TEMPO)|(?<becoming>BECMG)|(?<tempo>(?<word>TEMPORARY|TEMPORARILY))|(?<becoming>(?<word>BECOMING)))\b")]
    private static partial Regex TrendKind();
    [GeneratedRegex(@"\G\s+(?<which>FM|TL|AT)(?<hour>\d{2})(?<minute>\d{2})(?![\w/])")]
    private static partial Regex TrendTime();
    [GeneratedRegex(@"\b(?:NOSIG|NO SIG(?:NIFICANT)? CHANGES?)\b")]
    private static partial Regex NoChange();
    [GeneratedRegex(@"(?<![\w/])NSW(?![\w/])")]
    private static partial Regex NoWeather();

    [GeneratedRegex(@"(?<![\w/])AUTO(?![\w/])")]
    private static partial Regex Auto();
    [GeneratedRegex(@"(?<![\w/])COR(?![\w/])")]
    private static partial Regex Cor();
    /// <summary>In an ATIS "AUTO" and "COR" count only where a METAR has them, right after its time.</summary>
    [GeneratedRegex(@"\d{4}Z\s+(?:(?<cor>COR)\s+)?(?:(?<auto>AUTO)\b)?")]
    private static partial Regex AfterTime();

    /// <summary>The place of the wind in a METAR, also of one that can't be read or was not measured: "/////KT". The rest stands behind it.</summary>
    [GeneratedRegex(@"\b\d{6}Z(?:\s+(?:AUTO|COR)\b){0,2}(?:\s+[\w/]{1,12}(?:KT|MPS)\b)?")]
    private static partial Regex WindPlace();
    [GeneratedRegex(@"(?<![\w/+-])(?<a>\d{3})V(?<b>\d{3})(?![\w/])")]
    private static partial Regex SwingCode();
    [GeneratedRegex(@"\b(?:VARYING|VARIABLE|VRB)\s+(?:(?:BETWEEN|BTN|FROM)\s+)?(?<a>\d{3})(?:\s+DEG(?:REES?)?)?\s+(?:AND|TO)\s+(?<b>\d{3})\b")]
    private static partial Regex SwingWords();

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
    [GeneratedRegex(@"\G(?:\s+(?:\d{3}V\d{3}|AUTO|COR))*\s+(?:(?<n>\d{4})(?:(?<ndv>NDV)|(?<side>N[EW]?|S[EW]?|E|W)|M)?|(?<km>\d{1,2})\s?KM)(?![\w/])")]
    private static partial Regex VisibilityBare();

    /// <summary>The lowest visibility stands right behind the prevailing one.</summary>
    [GeneratedRegex(@"\G\s+(?<n>\d{4})(?<side>N[EW]?|S[EW]?|E|W)?(?![\w/])")]
    private static partial Regex LowestCode();
    [GeneratedRegex(@"\b(?:LOWEST|MINIMUM)\s+(?:VIS(?:IBILITY)?\s+)?(?<n>\d{3,4})\s?(?:M|MET(?:ER|RE)S?)\b(?:\s+(?:(?:TO|IN)\s+)?(?:THE\s+)?(?<side>(?:NORTH|SOUTH)(?:[ -]?(?:EAST|WEST))?|EAST|WEST|N[EW]|S[EW])\b)?")]
    private static partial Regex LowestWords();
    [GeneratedRegex(@"(?<![\w/])R(?<rwy>\d{2}[LCR]?)/(?<bound>[PM])?(?<n>\d{4})(?:V(?<to>\d{4}))?(?<ft>FT)?/?(?<tendency>[UDN])?(?![\w/])")]
    private static partial Regex RunwayVisibilityCode();
    [GeneratedRegex(@"\b(?:RVR|RUNWAY VISUAL RANGE)\s+(?:(?:RWY|RUNWAY)\s*)?(?<rwy>\d{2}[LCR]?)\s+(?<n>\d{2,4})\s?(?:(?<ft>FT|FEET)|M|MET(?:ER|RE)S?)\b")]
    private static partial Regex RunwayVisibilityWords();

    [GeneratedRegex(@"(?<![\w/])RE(?<code>(?:MI|PR|BC|DR|BL|SH|TS|FZ)?(?:DZ|RA|SN|SG|IC|PL|GR|GS|BR|FG|FU|VA|DU|SA|HZ|PO|SQ|FC|SS|DS|UP){0,3})(?![\w/])")]
    private static partial Regex RecentCode();
    [GeneratedRegex(@"\bRECENT\s+")]
    private static partial Regex RecentWord();
    [GeneratedRegex(@"(?<![\w/])WS\s+(?:(?<all>ALL\s+RWYS?)|(?:RWY\s?|R)(?<rwy>\d{2}[LCR]?))(?![\w/])")]
    private static partial Regex ShearCode();
    [GeneratedRegex(@"(?<!\bNO\s)\bWIND\s?SHEAR\b(?:\s+(?:WARNING|REPORTED|ALERT|ADVISORY))?(?:\s+(?:ON|FOR|IN))?(?:\s+(?:(?<all>ALL\s+(?:RWYS?|RUNWAYS?))|(?:RWYS?|RUNWAYS?)\s*(?<rwy>\d{2}[LCR]?)(?:\s+AND\s+(?:(?:RWY|RUNWAY)\s*)?(?<rwy>\d{2}[LCR]?))?)(?![\w/]))?")]
    private static partial Regex ShearWords();

    [GeneratedRegex(@"(?<![\w/+-])(?<sign>[+-]|VC|FBL |HVY |MOD )?(?<d>MI|PR|BC|DR|BL|SH|TS|FZ)?(?<p>(?:DZ|RA|SN|SG|IC|PL|GR|GS|BR|FG|FU|VA|DU|SA|HZ|PO|SQ|FC|SS|DS|UP){0,3})(?![\w/])")]
    private static partial Regex WeatherCode();
    [GeneratedRegex(@"\b(?:(?<sign>LIGHT|FEEBLE|MODERATE|HEAVY)\s+)?(?:(?<shower>SHOWERS?(?:\s+OF)?\s+)?(?<what>FREEZING RAIN|FREEZING DRIZZLE|FREEZING FOG|RAIN|DRIZZLE|SNOW|HAIL|SLEET|MIST|FOG|HAZE|SMOKE|DUST|THUNDERSTORMS?)(?<after>\s+SHOWERS?)?|(?<what>SHOWERS))\b")]
    private static partial Regex WeatherWords();

    [GeneratedRegex(@"\b(?<cover>FEW|SCT|BKN|OVC|VV)(?<hundreds>\d{3})(?:(?<untyped>///)|(?<kind>CB|TCU))?(?![\dA-Z])")]
    private static partial Regex CloudCode();
    [GeneratedRegex(@"\b(?<cover>FEW|SCT|SCATTERED|BKN|BROKEN|OVC|OVERCAST|VV|VERTICAL VISIBILITY)(?:\s+CLOUDS?)?(?:\s+(?<kind>CB|TCU|CUMULONIMBUS))?(?:\s+AT)?\s+(?<n>\d{1,2},\d{3}|\d{2,5})\s?(?<unit>FT|FEET|M|MET(?:RE|ER)S)?\b(?:\s+(?<kind>CB|TCU|CUMULONIMBUS)\b)?")]
    private static partial Regex CloudWords();
    [GeneratedRegex(@"\b(?:FEW|SCT|SCATTERED|BKN|BROKEN|OVC|OVERCAST)(?![A-Z])")]
    private static partial Regex CoverWord();
    [GeneratedRegex(@"\b(?:SKC|CLR|NSC|NCD|NO CLOUDS? DETECTED|(?:NIL|NO) SIGNIFICANT CLOUDS?|SKY CLEAR)\b")]
    private static partial Regex NoCloud();

    [GeneratedRegex(@"(?<![\w/+-])(?<t>M?\d{2})/(?<d>M?\d{2}|/{1,2}|XX)?(?![\w/])")]
    private static partial Regex TemperatureCode();
    /// <summary>"///09": a dew point whose temperature was not measured.</summary>
    [GeneratedRegex(@"(?<![\w/+-])(?:/{1,2}|XX)/(?<d>M?\d{2})(?![\w/])")]
    private static partial Regex DewPointAlone();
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

    /// <summary>A part whose place is held by slashes: the station did not measure it.</summary>
    [GeneratedRegex(@"^(?:[A-Z]{0,3}\d{0,3}|R\d{2}[LCR]?)/{2,9}(?:\d{2,3}|KT|MPS|SM|CB|TCU)?$")]
    private static partial Regex Slashes();
    /// <summary>A part that is no weather, though nothing reads it: one with figures, a cloud word, what has passed, wind shear.</summary>
    [GeneratedRegex(@"^(?:[^+\d-][^\d]*\d.*|\d.*|/+(?:CB|TCU)?|\$|WS|RE[A-Z]{2,6}|SKC|CLR|NSC|NCD|CAVOK|NOSIG|AUTO|COR|METAR|SPECI)$")]
    private static partial Regex NotWeather();
    [GeneratedRegex(@"\G(?:\s*(?:METAR|SPECI|COR)\b)*\s*(?<station>[A-Z][A-Z0-9]{3})(?![\w/])")]
    private static partial Regex Station();
    [GeneratedRegex(@"\G\s*(?:METAR|SPECI)\b")]
    private static partial Regex Label();
    [GeneratedRegex(@"\S+")]
    private static partial Regex Part();

    /// <summary>Which characters of a text went into a field.</summary>
    private sealed class Taken
    {
        private readonly List<(int At, int End)> _spans = [];
        public void Add(int at, int length) => _spans.Add((at, at + length));
        public void Add(Match m, int offset = 0) => Add(offset + m.Index, m.Length);
        public bool Whole(Match part)
        {
            for (var i = part.Index; i < part.Index + part.Length;)
            {
                var end = _spans.Where(s => s.At <= i && s.End > i).Select(s => s.End).DefaultIfEmpty(i).Max();
                if (end == i) return false;
                i = end;
            }
            return true;
        }
    }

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
        // A digit of another script passes for one in a pattern and is none as a number.
        var all = string.Concat(Clean(original).ToUpperInvariant().Select(c => char.IsDigit(c) && !char.IsAsciiDigit(c) ? '?' : c));
        // A METAR may end in "=".
        all = metar ? all.TrimEnd('=', ' ') : SpokenAgain().Replace(all, " ");
        var remarks = Remarks().Match(all) is { Success: true } rmk ? rmk.Index : all.Length;
        // Everything of a METAR up to its remarks is looked at; an ATIS ends for this at its NOTAMs too.
        var body = metar ? all[..remarks] : all[..Math.Min(remarks, Notams().Match(all) is { Success: true } notams ? notams.Index : all.Length)];
        var later = metar ? TrendKind().Match(body) : Later().Match(body);
        var now = later.Success ? body[..later.Index] : body;

        Taken took = new();
        List<string> over = [];
        var r = Fields(now, metar, false, took, over);
        List<string> notGiven = [];
        var left = metar ? Left(now, took, notGiven) : Unsaid(now, r.WindKt, r.VisibilityM, r.Clouds.Count, r.NoClouds, r.TemperatureC, r.QnhHpa);
        // Before the trend adds its parts: they tell nothing of now.
        var weatherRead = metar ? left.Count <= MostUnread && left.All(p => NotWeather().IsMatch(p)) && !notGiven.Contains("//") : left.Count == 0;
        if (!metar)
        {
            // Wind shear without a runway that can be read.
            if (!r.WindShearAll && r.WindShear.Count == 0 && ShearWords().Match(now) is { Success: true } named)
                left.Add(Cut(string.Join(' ', now[named.Index..].Split('.', 2)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6))));
            left.AddRange(over);
        }
        List<WeatherTrend> trend = later.Success ? Trend(body[later.Index..], metar, left) : [];
        return r with
        {
            Approaches = metar ? [] : Approaches(all),
            TransitionLevel = !metar && Transition().Match(all) is { Success: true } t && Int(t, "level") is >= 20 and <= 250 and var level ? level : null,
            NoChange = NoChange().IsMatch(metar ? now : body), Trend = trend, HasRemarks = remarks < all.Length,
            NotGiven = notGiven, Unread = left.Take(MostUnread).ToList(), MoreUnread = left.Count > MostUnread, WeatherRead = weatherRead,
        };
    }

    /// <param name="part">A part of the trend: it stands without a wind before it, and has no temperature and no pressure.</param>
    /// <param name="took">What went into a field.</param>
    /// <param name="over">Of an ATIS: the words of what a full list had no room for.</param>
    private static WeatherReport Fields(string now, bool metar, bool part, Taken took, List<string> over)
    {
        var (from, variable, speed, gust, windAt, windEnd) = Wind(now, took);
        if (windAt < 0 && metar && WindPlace().Match(now) is { Success: true } place) windAt = windEnd = place.Index + place.Length;
        // Bare figures at the start are a visibility in the codes, and may be anything in a sentence.
        if (windAt < 0 && part) (windAt, windEnd) = (0, metar ? 0 : -1);
        // The weather stands together, from the wind on: a runway "09/27" before it is no temperature.
        var start = Math.Max(windAt, 0);
        var rest = now[start..];
        (int From, int To)? swing = null;
        // Without a wind there is nothing that swings: an ATIS that names one keeps its own words.
        if (speed is not null)
        {
            var s = SwingCode().Match(now);
            if (!s.Success && !metar) s = SwingWords().Match(now);
            if (s.Success && Int(s, "a") is >= 0 and <= 360 && Int(s, "b") is >= 0 and <= 360)
            {
                swing = (Int(s, "a"), Int(s, "b"));
                took.Add(s);
            }
        }
        var cavok = Cavok().Match(now);
        var ok = cavok.Success;
        if (ok) took.Add(cavok);
        var (visibility, orMore, visibilitySide, visibilityEnd) = ok ? (10000, true, null, -1) : Visibility(now, windEnd, took);
        var (lowest, side) = Lowest(now, metar, visibility, visibilityEnd, took);
        List<string> recent = part ? [] : Recent(now, took, over);
        List<string> weather = windAt < 0 || ok ? [] : Phenomena(rest, start, metar, took, over);
        List<CloudLayer> clouds = ok ? [] : Clouds(now, took, over);
        var noCloud = NoCloud().Match(now);
        if (noCloud.Success && clouds.Count == 0) took.Add(noCloud);
        var nsw = NoWeather().Match(now);
        var noWeather = (metar || part) && nsw.Success && weather.Count == 0;
        if (noWeather) took.Add(nsw);
        var (temperature, dewPoint) = part ? (null, null) : Temperature(rest, start, took);
        if (metar && !part && temperature is null && DewPointAlone().Match(rest) is { Success: true } alone && Degrees(alone.Groups["d"]) is { } dew)
        {
            dewPoint = dew;
            took.Add(alone, start);
        }
        var (hpa, inches) = part ? (null, null) : Pressure(now, metar, took);
        var (shearAll, shear) = part ? (false, new List<string>()) : Shear(now, metar, took, over);
        var (time, automatic, corrected, special) = part ? (null, false, false, false) : Head(now, metar, took);

        List<string> missing = [];
        if (metar)
        {
            if (!ok && visibility is not null && windEnd >= 0 && VisibilityBare().Match(now, windEnd).Groups["ndv"].Success) missing.Add("sides");
            if (temperature is null && dewPoint is not null) missing.Add("temperature");
            if (temperature is not null && dewPoint is null && CodedTemperature(rest) is { } coded && !coded.Groups["d"].Value.Any(char.IsAsciiDigit)) missing.Add("dewPoint");
            if (clouds.Count > 0 && CloudCode().Matches(now).Any(m => m.Groups["untyped"].Success)) missing.Add("cloudKind");
        }

        return new()
        {
            Missing = missing, Time = time, Automatic = automatic, Corrected = corrected, Special = special,
            WindFromDeg = from, WindVariable = variable, WindKt = speed, GustKt = gust, SwingFromDeg = swing?.From, SwingToDeg = swing?.To,
            VisibilityM = visibility, VisibilityOrMore = orMore, VisibilitySide = visibilitySide, LowestM = lowest, LowestSide = side, RunwayVisibility = RunwayVisibilities(now, took, over),
            Weather = weather, NoWeather = noWeather, Recent = recent,
            Clouds = clouds, NoClouds = ok || (clouds.Count == 0 && noCloud.Success),
            TemperatureC = temperature, DewPointC = dewPoint, QnhHpa = hpa, QnhInHg = inches,
            WindShear = shear, WindShearAll = shearAll,
        };
    }

    private static ((int?, int, int)? Time, bool Automatic, bool Corrected, bool Special) Head(string now, bool metar, Taken took)
    {
        var time = TimeOf(now);
        if (!metar)
        {
            var after = AfterTime().Match(now);
            return (time, after.Groups["auto"].Success, after.Groups["cor"].Success, false);
        }
        if (time is not null) took.Add(Time().Match(now));
        if (Station().Match(now) is { Success: true } head) took.Add(head.Groups["station"].Index, 4);
        var label = Label().Match(now);
        if (label.Success) took.Add(label);
        var (auto, cor) = (Auto().Match(now), Cor().Match(now));
        if (auto.Success) took.Add(auto);
        if (cor.Success) took.Add(cor);
        if (NoChange().Match(now) is { Success: true } same) took.Add(same);
        return (time, auto.Success, cor.Success, label.Value.EndsWith('I'));
    }

    private static bool IsRunway(string text) => int.TryParse(text.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 36;

    private static (int?, string?) Lowest(string text, bool metar, int? visibility, int end, Taken took)
    {
        var m = end >= 0 ? LowestCode().Match(text, end) : Match.Empty;
        // Without a side, four figures in an ATIS may be anything.
        if (m.Success && !metar && !m.Groups["side"].Success) m = Match.Empty;
        if (!m.Success && !metar) m = LowestWords().Match(text);
        if (!m.Success || visibility is null) return (null, null);
        var n = Int(m, "n");
        if (n > visibility) return (null, null);
        took.Add(m);
        var side = m.Groups["side"].Value.Replace("NORTH", "N").Replace("SOUTH", "S").Replace("EAST", "E").Replace("WEST", "W").Replace(" ", "").Replace("-", "");
        return (n, side.Length == 0 ? null : side);
    }

    private static List<RunwayVisibility> RunwayVisibilities(string text, Taken took, List<string> over)
    {
        List<RunwayVisibility> found = [];
        foreach (var m in RunwayVisibilityCode().Matches(text).Concat(RunwayVisibilityWords().Matches(text)))
        {
            int Metres(string group) => m.Groups["ft"].Success ? (int)Math.Round(Int(m, group) * 0.3048 / 10) * 10 : Int(m, group);
            var runway = m.Groups["rwy"].Value;
            var metres = Metres("n");
            int? to = m.Groups["to"].Success ? Metres("to") : null;
            if (!IsRunway(runway) || metres > 5000 || to > 5000 || to < metres) continue;
            if (found.Count == MostRunways) { over.Add(Cut(m.Value)); continue; }
            found.Add(new(runway, metres, to, m.Groups["bound"].Value switch { "P" => "more", "M" => "less", _ => null },
                m.Groups["tendency"].Value switch { "U" => "rising", "D" => "falling", "N" => "steady", _ => null }));
            took.Add(m);
        }
        return found;
    }

    private static List<string> Recent(string text, Taken took, List<string> over)
    {
        List<string> found = [];
        void Add(string code, int at, int length)
        {
            if (!found.Contains(code))
            {
                if (found.Count == MostRecent) { over.Add(Cut(text.Substring(at, length))); return; }
                found.Add(code);
            }
            took.Add(at, length);
        }
        foreach (Match m in RecentCode().Matches(text))
            if (m.Groups["code"].Length > 0) Add(m.Groups["code"].Value, m.Index, m.Length);
        var words = RecentWord().Matches(text);
        if (words.Count == 0) return found;
        // The weather in words is looked for once, not once for each "recent".
        var weather = WeatherWords().Matches(text).ToDictionary(m => m.Index);
        foreach (Match m in words)
            if (weather.TryGetValue(m.Index + m.Length, out var what)) Add(Coded(what), m.Index, m.Length + what.Length);
        return found;
    }

    private static (bool, List<string>) Shear(string text, bool metar, Taken took, List<string> over)
    {
        var all = false;
        List<string> runways = [];
        foreach (var m in metar ? ShearCode().Matches(text) : ShearCode().Matches(text).Concat(ShearWords().Matches(text)))
        {
            var named = m.Groups["rwy"].Captures.Select(c => c.Value).ToList();
            if (!named.All(IsRunway)) continue;
            var both = runways.Union(named).ToList();
            if (both.Count > MostRunways) { over.Add(Cut(m.Value)); continue; }
            all |= m.Groups["all"].Success;
            runways = both;
            took.Add(m);
        }
        return (all, runways);
    }

    /// <param name="left">Gets the words of what no part of the trend took.</param>
    private static List<WeatherTrend> Trend(string text, bool metar, List<string> left)
    {
        List<WeatherTrend> found = [];
        var kinds = TrendKind().Matches(text);
        // The words of an ATIS are tried in two ways each: so many and no more.
        for (var i = 0; i < kinds.Count && (metar || i < MostUnread); i++)
        {
            var m = kinds[i];
            var words = text[(m.Index + m.Length)..(i + 1 < kinds.Count ? kinds[i + 1].Index : text.Length)];
            int? chance = m.Groups["chance"].Success ? Int(m, "chance") : null;
            if (found.Count < MostTrends && chance is null or (>= 10 and <= 90))
            {
                var (from, until, at, end) = Times(words);
                var rest = words[end..];
                var report = metar ? Told(rest) : m.Groups["word"].Success ? Sentences(rest) : Codes(rest) ?? Sentences(rest);
                if (report is not null)
                {
                    found.Add(new(m.Groups["tempo"].Success ? "tempo" : m.Groups["becoming"].Success ? "becoming" : "chance", chance, from, until, at, report));
                    continue;
                }
            }
            if (left.Count > MostUnread) break;
            // An ATIS may call anything temporary: only the code of a trend is told in its own words.
            if (metar) left.AddRange(Part().Matches(m.Value + words).Select(p => Cut(p.Value)).Take(MostUnread + 1));
            else if (!m.Groups["word"].Success && (m.Value + words).Split('.')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 1 } own) left.Add(Cut(string.Join(' ', own.Take(6))));
        }
        return found;
    }

    private static (string? From, string? Until, string? At, int End) Times(string words)
    {
        string? from = null, until = null, at = null;
        var end = 0;
        while (TrendTime().Match(words, end) is { Success: true } m && Int(m, "hour") * 60 + Int(m, "minute") <= 24 * 60 && Int(m, "minute") < 60)
        {
            var which = m.Groups["which"].Value;
            // The same twice: the second stays in its own words.
            if ((which == "FM" ? from : which == "TL" ? until : at) is not null) break;
            var time = $"{m.Groups["hour"].Value}:{m.Groups["minute"].Value}";
            if (which == "FM") from = time;
            else if (which == "TL") until = time;
            else at = time;
            end = m.Index + m.Length;
        }
        return (from, until, at, end);
    }

    /// <summary>A part of a METAR's trend, with what of it could not be read. Null when it is empty.</summary>
    private static WeatherReport? Told(string words)
    {
        if (string.IsNullOrWhiteSpace(words)) return null;
        Taken took = new();
        var r = Fields(words, true, true, took, []);
        List<string> notGiven = [];
        var left = Left(words, took, notGiven);
        return r with { NotGiven = notGiven, Unread = left.Take(MostUnread).ToList(), MoreUnread = left.Count > MostUnread };
    }

    /// <summary>The codes behind "TEMPO" in an ATIS, up to the first word that is none.</summary>
    private static WeatherReport? Codes(string words)
    {
        words = words.Split('.')[0].Replace(',', ' ');
        Taken took = new();
        Fields(words, true, true, took, []);
        if (Part().Matches(words).FirstOrDefault(p => !took.Whole(p)) is { } other) words = words[..other.Index];
        return Changes(Fields(words, true, true, new(), []));
    }

    /// <summary>The sentences behind it that tell of the weather to come, up to the first that does not.</summary>
    private static WeatherReport? Sentences(string words)
    {
        const int Most = 4;
        var sentences = words.Split('.', Most + 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(Most)
            .Select(s => s.Length <= 200 ? s : s[..200])
            // The temperature and the pressure are those of now.
            .TakeWhile(s => Changes(Fields(s, false, true, new(), [])) is not null && Temperature(s, 0, new()) is (null, _) && Pressure(s, false, new()) is (null, _));
        return Changes(Fields(string.Join(" . ", sentences), false, true, new(), []));
    }

    private static WeatherReport? Changes(WeatherReport r) =>
        r.WindKt is not null || r.VisibilityM is not null || r.Weather.Count > 0 || r.NoWeather || r.Clouds.Count > 0 || r.NoClouds || r.RunwayVisibility.Count > 0 ? r : null;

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

    private static (int? From, bool Variable, int? Kt, int? Gust, int At, int End) Wind(string text, Taken took)
    {
        (int?, bool, int?, int?, int, int) none = (null, false, null, null, -1, -1);
        var m = WindCode().Match(text);
        if (!m.Success) m = WindWords().Match(text);
        if (!m.Success)
        {
            if (WindCalm().Match(text) is not { Success: true } calm) return none;
            took.Add(calm);
            return (null, false, 0, null, calm.Index, calm.Index + calm.Length);
        }
        var metric = m.Groups["unit"].Value[0] == 'M';
        int Knots(string group) => Int(m, group) is var n && metric ? (int)Math.Round(n * 1.943844) : n;
        var variable = m.Groups["from"].Value[0] == 'V';
        var from = variable ? 0 : Int(m, "from");
        var kt = Knots("speed");
        if (from > 360 || kt > 200) return none;
        int? gust = m.Groups["gust"].Success && Knots("gust") is var g && g > kt && g <= 250 ? g : null;
        // A gust that can't be one is told in its own words.
        if (gust is not null || !m.Groups["gust"].Success) took.Add(m);
        // "00000KT" is a calm, not a wind from the north.
        return (variable || kt == 0 ? null : from == 0 ? 360 : from, variable && kt > 0, kt, gust, m.Index, m.Index + m.Length);
    }

    private static (int?, bool, string? Side, int End) Visibility(string text, int windEnd, Taken took)
    {
        (int?, bool, string?, int) none = (null, false, null, -1);
        (int?, bool, string?, int) Metres(double metres, bool more, int at, int end, string? side = null)
        {
            if (metres is < 0 or > 100_000) return none;
            took.Add(at, end - at);
            return metres >= 9999 ? (10000, true, side, end) : ((int)Math.Round(metres), more, side, end);
        }
        if (windEnd >= 0 && VisibilityBare().Match(text, windEnd) is { Success: true } bare)
        {
            var end = bare.Index + bare.Length;
            if (bare.Groups["km"].Success) return Metres(Int(bare, "km") * 1000, false, bare.Groups["km"].Index, end);
            return Metres(Int(bare, "n"), false, bare.Groups["n"].Index, end, bare.Groups["side"] is { Success: true } side ? side.Value : null);
        }
        if (Miles().Match(text) is { Success: true } sm)
        {
            // "Less than": no figure says that, and its own words do.
            if (sm.Groups["less"].Success) return none;
            var parts = sm.Groups["miles"].Value.Split('/');
            var miles = double.Parse(parts[0], CultureInfo.InvariantCulture);
            if (parts.Length == 2)
            {
                var under = double.Parse(parts[1], CultureInfo.InvariantCulture);
                if (under == 0) return none;
                miles = miles / under + (sm.Groups["whole"].Success ? Int(sm, "whole") : 0);
            }
            return Metres(miles * 1609.344, sm.Groups["more"].Success, sm.Index, sm.Index + sm.Length);
        }
        if (VisibilityWords().Match(text) is not { Success: true } m) return none;
        var n = Int(m, "n");
        var unit = m.Groups["unit"].Value;
        // "VIS 10" without a unit is kilometres to one and statute miles to the next.
        if (unit.Length == 0 && m.Groups["n"].Length != 4 || unit.StartsWith('F') || unit.StartsWith("MI", StringComparison.Ordinal) || unit == "SM") return none;
        return Metres(unit.StartsWith('K') ? n * 1000.0 : n, m.Groups["more"].Success, m.Index, m.Index + m.Length);
    }

    private static List<CloudLayer> Clouds(string text, Taken took, List<string> over)
    {
        List<(Match At, CloudLayer Layer)> found = [];
        foreach (Match m in CloudCode().Matches(text))
            found.Add((m, new(m.Groups["cover"].Value, Int(m, "hundreds") * 100, m.Groups["kind"].Success ? m.Groups["kind"].Value : null)));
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
            found.Add((m, new(cover, feet, kind)));
        }
        List<CloudLayer> layers = [];
        foreach (var (m, layer) in found.Where(f => f.Layer.BaseFt is >= 0 and <= 60000).OrderBy(f => f.At.Index))
            Keep(layers, layer, MostClouds, m, 0, took, over);
        return layers;
    }

    /// <summary>Into the list once, while it has room. What finds none is not taken.</summary>
    private static void Keep<T>(List<T> list, T one, int most, Match m, int offset, Taken took, List<string> over)
    {
        if (!list.Contains(one))
        {
            if (list.Count == most) { over.Add(Cut(m.Value)); return; }
            list.Add(one);
        }
        took.Add(m, offset);
    }

    private static List<string> Phenomena(string text, int offset, bool metar, Taken took, List<string> over)
    {
        // It stands before the temperature; behind it "VA" is a visual approach and no ash.
        var end = new[] { CodedTemperature(text), TemperatureWords().Match(text), Qnh().Match(text) }.OfType<Match>().Where(m => m.Success).Select(m => m.Index).DefaultIfEmpty(text.Length).Min();
        text = text[..end];
        List<(Match At, string Code)> found = [];
        foreach (Match m in WeatherCode().Matches(text))
        {
            var (descriptor, what) = (m.Groups["d"].Value, m.Groups["p"].Value);
            if (descriptor.Length + what.Length == 0) continue;
            // Alone, only a thunderstorm and showers nearby say anything; "PO" and "UP" are also plain words in an ATIS.
            if (what.Length == 0 && descriptor is not ("TS" or "SH") || !metar && m.Value is "PO" or "UP" or "SA" or "SH" or "IC") continue;
            var sign = m.Groups["sign"].Value switch { "FBL " => "-", "HVY " => "+", "MOD " => "", var s => s };
            found.Add((m, sign + descriptor + what));
        }
        // "Recent rain" is not rain now.
        var before = RecentWord().Matches(text).Select(m => m.Index + m.Length).ToHashSet();
        foreach (Match m in WeatherWords().Matches(text))
            if (!before.Contains(m.Index)) found.Add((m, Coded(m)));
        List<string> codes = [];
        foreach (var (m, code) in found.OrderBy(f => f.At.Index)) Keep(codes, code, MostWeather, m, offset, took, over);
        return codes;
    }

    /// <summary>The code for the weather in words.</summary>
    private static string Coded(Match m)
    {
        var sign = m.Groups["sign"].Value switch { "LIGHT" or "FEEBLE" => "-", "HEAVY" => "+", _ => "" };
        var shower = m.Groups["shower"].Success || m.Groups["after"].Success;
        var code = m.Groups["what"].Value switch
        {
            "FREEZING RAIN" => "FZRA", "FREEZING DRIZZLE" => "FZDZ", "FREEZING FOG" => "FZFG", "RAIN" => "RA", "DRIZZLE" => "DZ",
            "SNOW" => "SN", "HAIL" => "GR", "SLEET" => "RASN", "MIST" => "BR", "FOG" => "FG", "HAZE" => "HZ", "SMOKE" => "FU", "DUST" => "DU",
            "SHOWERS" => "SHRA", _ => "TS",
        };
        return sign + (shower && code is ("RA" or "SN" or "GR" or "RASN") ? "SH" : "") + code;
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

    private static (int?, int?) Temperature(string text, int offset, Taken took)
    {
        if (CodedTemperature(text) is { } m)
        {
            var (temperature, dewPoint) = (Degrees(m.Groups["t"]), Degrees(m.Groups["d"]));
            // A dew point that is written and can't be one is told in its own words; one that was not measured is named so.
            if (temperature is not null && (dewPoint is not null || !m.Groups["d"].Value.Any(char.IsAsciiDigit))) took.Add(m, offset);
            return (temperature, dewPoint);
        }
        if (TemperatureWords().Match(text) is not { Success: true } t) return (null, null);
        var after = t.Index + t.Length;
        return (Degrees(t.Groups["t"]), DewPointWords().Match(text, after) is { Success: true } d && d.Index - after < 12 ? Degrees(d.Groups["d"]) : null);
    }

    private static (int?, double?) Pressure(string text, bool metar, Taken took)
    {
        var a = Altimeter().Match(text);
        double? inches = a.Success && int.Parse(a.Groups["inches"].Value.Replace(".", ""), CultureInfo.InvariantCulture) is >= 2500 and <= 3200 and var hundredths ? hundredths / 100.0 : null;
        int? read = inches is { } i ? (int)Math.Round(i * 33.8639) : null;
        if (Qnh().Match(text) is { Success: true } q && Int(q, "hpa") is >= 850 and <= 1090 and var hpa)
        {
            took.Add(q);
            // Some stations write both. Where they do not agree the second is told in its own words.
            if (!metar || read is null || Math.Abs(read.Value - hpa) > 1) return (hpa, null);
            took.Add(a);
            return (hpa, inches);
        }
        if (read is not null)
        {
            took.Add(a);
            return (read, inches);
        }
        if (AltimeterHpa().Match(text) is not { Success: true } h) return (null, null);
        took.Add(h);
        return (Int(h, "hpa"), null);
    }

    /// <summary>The parts of a METAR no field took. Those the station did not measure go into a list of their own.</summary>
    private static List<string> Left(string text, Taken took, List<string> notGiven)
    {
        List<string> left = [];
        foreach (Match part in Part().Matches(text))
        {
            if (took.Whole(part) || notGiven.Contains(part.Value)) continue;
            if (notGiven.Count < MostNotGiven && Slashes().IsMatch(part.Value))
            {
                notGiven.Add(part.Value);
                continue;
            }
            left.Add(Cut(part.Value));
            // One more than is shown: the report then says that there is more.
            if (left.Count > MostUnread) break;
        }
        return left;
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
        if (layers > 0 && CoverWord().Matches(text) is { } covers && covers.Count > layers)
            left.Add(Cut(text[covers[^1].Index..].Split('.', 2)[0].Trim()));
        Look(temperature is not null, "TEMPERATURE", "TEMP");
        Look(hpa is not null, "QNH", "ALTIMETER");
        return left;
    }
}
