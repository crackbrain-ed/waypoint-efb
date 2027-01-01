using System.Text.Json.Serialization;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Weather;

/// <summary>What the sim flies where that matters: only the values that are not those of the report.</summary>
public sealed record WeatherDiffers(int? WindFromDeg, int? WindKt, int? QnhHpa);

/// <param name="Source">atis, sim or the id of the weather program; null without a report.</param>
/// <param name="Letter">Of the ATIS.</param>
/// <param name="Was">The letter before it, for a while after it changed.</param>
/// <param name="At">When the report was made, by its own words; else null.</param>
/// <param name="Text">The report's original words.</param>
/// <param name="Why">Without a report: what was looked for.</param>
/// <param name="Differs">The sim's weather program flies other weather than the ATIS tells.</param>
public sealed record AirportWeatherView(
    string Icao, string? Source, string? Letter, string? Was, DateTimeOffset? At, DateTimeOffset? ReadAt, WeatherReport? Report,
    string? Text, string? Why, WeatherDiffers? Differs)
{
    /// <summary>What the weather program is called, where the report is from it. The page has its own table of names.</summary>
    [JsonIgnore]
    public string? Program { get; init; }

    /// <summary>No source gives one as new any more: it is shown with a mark, and nothing is worked out or told from it as from one of now.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Old { get; init; }

    private bool Reported => Source is not (null or "sim");
    /// <summary>It is a report that a source gives now, not the sim's own values.</summary>
    [JsonIgnore]
    public bool Given => Reported && !Old;

    public AirportWeatherView AsOld() => this with { Old = true, Was = null, Differs = null };

    /// <summary>Another source made it earlier. What one source gives after another is its newer one, whatever time it names.</summary>
    public bool IsBefore(AirportWeatherView? other) => other is { At: { } then } && At < then && Source != other.Source;

    /// <summary>The wind's part across the runway, as the arrival's brief says it; left out where the brief would have none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AcrossKt { get; init; }
    /// <summary>The same of the gusts, where the report gives some.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AcrossGustKt { get; init; }
    /// <summary>left or right: where it comes from. Left out when nothing comes across.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AcrossSide { get; init; }

    /// <summary>
    /// The local time ahead of UTC, in minutes: now, and at the arrival what is in force at the landing until that is over. Left
    /// out where it isn't certain.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Zone { get; init; }

    /// <summary>Only at the arrival, until the landing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LandingForecast? AtLanding { get; init; }

    public AirportWeatherView On(string? runway) => Reported && Report is { } report && RunwayWind.Of(report, runway) is { } wind
        ? this with { AcrossKt = wind.AcrossKt, AcrossGustKt = wind.AcrossGustKt, AcrossSide = wind.Side } : this;
}

/// <summary>What the forecast has for the landing. See <see cref="ForecastAt"/>.</summary>
/// <param name="For">The landing time it was asked for, in whole minutes.</param>
/// <param name="IssuedAt">By the forecast's own words; null when it doesn't say.</param>
public sealed record LandingForecast(DateTimeOffset For, DateTimeOffset? IssuedAt, DateTimeOffset ReadAt, string Storms,
    string? Rain, string? RainHow, int? GustKt, string? GustHow, string? CloudCover, int? CloudBaseFt)
{
    /// <summary>An estimate that moves by less than this is the same landing.</summary>
    public static readonly TimeSpan Same = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The time to ask for, in whole minutes. The one asked before stands until the estimate is five minutes from it: at the edge
    /// of a forecast's part the estimate goes back and forth, and the answer must not.
    /// </summary>
    public static DateTimeOffset Asked(DateTimeOffset? before, DateTimeOffset estimate) =>
        before is { } held && (estimate - held).Duration() < Same ? held
            : new((estimate.UtcTicks + TimeSpan.TicksPerMinute / 2) / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute, TimeSpan.Zero);

    /// <summary>Null where the forecast does not reach.</summary>
    public static LandingForecast? Of(Forecast forecast, DateTimeOffset readAt, DateTimeOffset landing) => ForecastDocument.At(forecast, landing) is { } told
        ? new(landing, forecast.IssuedAt, readAt, told.Storms, told.Rain, told.RainHow, told.GustKt, told.GustHow, told.CloudCover, told.CloudBaseFt) : null;
}

/// <param name="Arrival">Null while the destination is not known.</param>
public sealed record WeatherView(AirportWeatherView Departure, AirportWeatherView? Arrival);

/// <param name="Read">False when the list of ATIS could not be read.</param>
public sealed record AtisFound(bool Read, string? Letter, string? Was, string? Text, DateTimeOffset? ReadAt)
{
    /// <summary>The network's name, when it gives no ATIS to read at all; else null.</summary>
    public string? NoneFrom { get; init; }
}

/// <summary>Picks the report for an airport: the ATIS, else the weather program's, else the sim where the aircraft stands.</summary>
public static class AirportWeather
{
    /// <summary>What a weather program is called whose name is not known: its plugin is not there any more.</summary>
    public const string Unnamed = "the sim's weather program";
    /// <summary>
    /// A weather program can take 15 minutes to write its file anew, and it is read twice a minute. The three on top are for a
    /// file written late and for reads that met half of it.
    /// </summary>
    public static readonly TimeSpan SkyFresh = TimeSpan.FromMinutes(18);
    /// <summary>A report a little ahead of this PC's clock is still of now.</summary>
    private static readonly TimeSpan Ahead = TimeSpan.FromMinutes(15);

    // From here on ATIS and the sim's weather differ enough to say so. Placeholder values.
    private const int WindTurn = 40;
    private const int WindWorthATurn = 6;
    private const int WindMore = 8;
    private const int QnhMore = 3;

    /// <param name="atis">Null for a flight that is not on the network.</param>
    /// <param name="program">The sim's weather program; null when no plugin is one. Then nothing is said of it.</param>
    /// <param name="skyRuns">Null when it can't be told.</param>
    /// <param name="aircraft">The sim's values while the aircraft stands at this airport; else null.</param>
    /// <param name="simReadAt">When those were read.</param>
    public static AirportWeatherView At(string icao, AtisFound? atis, KnownProgram? program, FlownWeather? sky, bool? skyRuns, SimSample? aircraft, DateTimeOffset now, DateTimeOffset? simReadAt = null)
    {
        var fresh = program is not null && skyRuns == true && sky is { } s && now - s.WrittenAt <= SkyFresh ? s : null;
        var metar = fresh?.Metars.GetValueOrDefault(icao);
        var flown = metar is null ? null : WeatherReader.Read(metar, metar: true);
        if (flown is { HasWeather: false }) flown = null;

        if (atis is { Text: { Length: > 0 } text } && WeatherReader.Read(text) is { HasWeather: true } told)
            return new(icao, "atis", atis.Letter, atis.Was, Made(told, now), atis.ReadAt, told, WeatherReader.Clean(text), null,
                flown is null ? null : Differ(told, flown));
        // A report with a time of its own that fits no day near now is not given the file's.
        if (flown is not null)
            return new(icao, program!.Id, null, null, Made(flown, now) ?? (flown.Time is null ? fresh!.WrittenAt : null), fresh!.WrittenAt, flown, metar, null, null) { Program = program.Name };
        if (aircraft is not null && Of(aircraft) is { HasWeather: true } here)
            return new(icao, "sim", null, null, null, simReadAt ?? now, here, null, null, null);

        List<string> why = [];
        if (atis is not null)
            why.Add(atis.NoneFrom is { } network ? $"{network} gives no ATIS." : !atis.Read ? "The ATIS list was not read." : atis.Text is null ? "No ATIS online." : "Its ATIS gives no weather.");
        if (program?.Name is not { } name) why.Add("wayPoint has nothing to read the sim's weather with.");
        else if (skyRuns == false) why.Add($"{name} isn't running.");
        else if (skyRuns == true) why.Add(sky is null || sky.Asked is { } asked && !asked.Contains(icao, StringComparer.OrdinalIgnoreCase) ? $"{name}'s file is not read yet."
            : fresh is null ? $"{name}'s file was not read or is old." : $"{name} has no report for it.");
        else why.Add($"wayPoint doesn't know if {name} is running.");
        return new(icao, null, atis?.Letter, atis?.Was, null, null, null, atis?.Text is { } own ? WeatherReader.Clean(own) : null, string.Join(' ', why), null);
    }

    private static WeatherReport Of(SimSample s)
    {
        var kt = Whole(s.WindSpeedKt);
        return new()
        {
            WindKt = kt, WindFromDeg = kt is null or 0 || s.WindFromDeg is not { } from ? null : Whole(from) is 0 ? 360 : Whole(from),
            TemperatureC = Whole(s.TemperatureC), QnhHpa = Whole(s.SeaLevelPressureHpa),
            VisibilityM = s.VisibilityM is { } m ? m >= 9999 ? 10000 : Whole(m) : null, VisibilityOrMore = s.VisibilityM >= 9999,
        };
    }

    private static int? Whole(double? value) => value is { } v ? (int)Math.Round(v) : null;

    /// <summary>The newest moment the report's "201620Z" or "1620Z" can stand for.</summary>
    private static DateTimeOffset? Made(WeatherReport report, DateTimeOffset now)
    {
        if (report.Time is not var (day, hour, minute)) return null;
        var latest = now + Ahead;
        var today = new DateTimeOffset(latest.UtcDateTime.Date, TimeSpan.Zero);
        for (var back = 0; back < 3; back++)
        {
            var at = today.AddDays(-back).AddHours(hour).AddMinutes(minute);
            if (at <= latest && (day is null || at.Day == day)) return at;
        }
        return null;
    }

    private static WeatherDiffers? Differ(WeatherReport told, WeatherReport flown)
    {
        var wind = told.WindKt is { } a && flown.WindKt is { } b
            && (Math.Abs(a - b) >= WindMore
                || Math.Min(a, b) >= WindWorthATurn && told.WindFromDeg is { } from && flown.WindFromDeg is { } other && Math.Abs(Geo.TurnDeg(from, other)) >= WindTurn);
        var qnh = told.QnhHpa is { } p && flown.QnhHpa is { } q && Math.Abs(p - q) >= QnhMore;
        return wind || qnh ? new(wind ? flown.WindFromDeg : null, wind ? flown.WindKt : null, qnh ? flown.QnhHpa : null) : null;
    }
}
