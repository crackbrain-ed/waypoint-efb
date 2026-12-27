using System.Text.Json.Serialization;

namespace WayPoint.Core.Weather;

/// <param name="Cover">FEW, SCT, BKN, OVC, or VV where the sky can't be seen.</param>
/// <param name="Kind">CB or TCU.</param>
public sealed record CloudLayer(string Cover, int? BaseFt, string? Kind);

/// <summary>How far one sees along a runway.</summary>
/// <param name="ToMetres">Where it swings between two values, the higher one.</param>
/// <param name="Bound">more or less: it is more than that, or below it. Null: just that.</param>
/// <param name="Tendency">rising, falling or steady; null where the report does not say.</param>
public sealed record RunwayVisibility(string Runway, int Metres, int? ToMetres, string? Bound, string? Tendency);

/// <summary>One part of what the report expects next.</summary>
/// <param name="Kind">tempo (at times), becoming, or chance.</param>
/// <param name="Chance">In percent, where the report gives one.</param>
/// <param name="From">"10:30", UTC; so are <paramref name="Until"/> and <paramref name="At"/>.</param>
/// <param name="Report">What changes. It has no trend of its own.</param>
public sealed record WeatherTrend(string Kind, int? Chance, string? From, string? Until, string? At, WeatherReport Report);

/// <summary>What one weather report says, in fields. A null or empty field was not in it, or could not be read.</summary>
public sealed record WeatherReport
{
    /// <summary>As written: "1620", with the day where the report names it.</summary>
    [JsonIgnore]
    public (int? Day, int Hour, int Minute)? Time { get; init; }

    /// <summary>Null with a wind that varies.</summary>
    public int? WindFromDeg { get; init; }
    public bool WindVariable { get; init; }
    public int? WindKt { get; init; }
    public int? GustKt { get; init; }
    /// <summary>The two directions a wind swings between, 0 to 360.</summary>
    public int? SwingFromDeg { get; init; }
    public int? SwingToDeg { get; init; }

    public int? VisibilityM { get; init; }
    /// <summary>The visibility is that or more.</summary>
    public bool VisibilityOrMore { get; init; }
    /// <summary>Where the report gives the visibility to one side only: N, NE, E and so on.</summary>
    public string? VisibilitySide { get; init; }
    /// <summary>The lowest visibility, where the report gives one beside the prevailing.</summary>
    public int? LowestM { get; init; }
    /// <summary>N, NE, E and so on; null where the report names no side.</summary>
    public string? LowestSide { get; init; }
    public IReadOnlyList<RunwayVisibility> RunwayVisibility { get; init; } = [];

    /// <summary>The codes of the weather: "-SHRA", "BR", "TS".</summary>
    public IReadOnlyList<string> Weather { get; init; } = [];
    /// <summary>The report says that no weather matters (NSW).</summary>
    public bool NoWeather { get; init; }
    /// <summary>The codes of weather that has passed: "RA".</summary>
    public IReadOnlyList<string> Recent { get; init; } = [];
    public IReadOnlyList<CloudLayer> Clouds { get; init; } = [];
    /// <summary>The report says that no clouds matter.</summary>
    public bool NoClouds { get; init; }

    public int? TemperatureC { get; init; }
    public int? DewPointC { get; init; }
    public int? QnhHpa { get; init; }
    /// <summary>Where the report gives inches of mercury.</summary>
    public double? QnhInHg { get; init; }

    /// <summary>The runways with wind shear reported.</summary>
    public IReadOnlyList<string> WindShear { get; init; } = [];
    public bool WindShearAll { get; init; }

    /// <summary>The report expects no change that matters (NOSIG).</summary>
    public bool NoChange { get; init; }
    public IReadOnlyList<WeatherTrend> Trend { get; init; } = [];

    public bool Automatic { get; init; }
    public bool Corrected { get; init; }
    /// <summary>Made between the usual times (SPECI).</summary>
    public bool Special { get; init; }
    /// <summary>There are remarks. They differ by country and are not read.</summary>
    public bool HasRemarks { get; init; }

    /// <summary>From an ATIS: the approaches to expect ("ILS"), at most two.</summary>
    public IReadOnlyList<string> Approaches { get; init; } = [];
    public int? TransitionLevel { get; init; }

    /// <summary>What the station did not measure of a part that was read: sides (of the visibility), temperature, dewPoint, cloudKind.</summary>
    public IReadOnlyList<string> Missing { get; init; } = [];
    /// <summary>Parts whose place the station held with slashes, as written: "VV///". They were not measured.</summary>
    public IReadOnlyList<string> NotGiven { get; init; } = [];
    /// <summary>Parts that are there and could not be read, in the report's own words.</summary>
    public IReadOnlyList<string> Unread { get; init; } = [];
    /// <summary>More could not be read than <see cref="Unread"/> has room for.</summary>
    public bool MoreUnread { get; init; }

    /// <summary>Rain, storms and the like were read, or the report was read whole and names none: only then "dry" may be said.</summary>
    [JsonIgnore]
    public bool WeatherTold => Weather.Count > 0 || WindKt is not null && WeatherRead;
    /// <summary>The weather was measured, and nothing that may be weather was left unread.</summary>
    [JsonIgnore]
    public bool WeatherRead { get; init; }

    /// <summary>The weather in values alone: without the report's own words, and without what else an ATIS tells.</summary>
    public WeatherReport ValuesOnly() => this with
    {
        Unread = [], NotGiven = [], Approaches = [], TransitionLevel = null, Trend = [.. Trend.Select(t => t with { Report = t.Report.ValuesOnly() })],
    };

    /// <summary>It says something of the weather, not only of runways.</summary>
    [JsonIgnore]
    public bool HasWeather => WindKt is not null || QnhHpa is not null || TemperatureC is not null || VisibilityM is not null;
}
