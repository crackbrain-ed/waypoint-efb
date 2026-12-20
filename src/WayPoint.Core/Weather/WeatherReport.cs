using System.Text.Json.Serialization;

namespace WayPoint.Core.Weather;

/// <param name="Cover">FEW, SCT, BKN, OVC, or VV where the sky can't be seen.</param>
/// <param name="Kind">CB or TCU.</param>
public sealed record CloudLayer(string Cover, int? BaseFt, string? Kind);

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

    public int? VisibilityM { get; init; }
    /// <summary>The visibility is that or more.</summary>
    public bool VisibilityOrMore { get; init; }

    /// <summary>The codes of the weather: "-SHRA", "BR", "TS".</summary>
    public IReadOnlyList<string> Weather { get; init; } = [];
    public IReadOnlyList<CloudLayer> Clouds { get; init; } = [];
    /// <summary>The report says that no clouds matter.</summary>
    public bool NoClouds { get; init; }

    public int? TemperatureC { get; init; }
    public int? DewPointC { get; init; }
    public int? QnhHpa { get; init; }
    /// <summary>Where the report gives inches of mercury.</summary>
    public double? QnhInHg { get; init; }

    /// <summary>From an ATIS: the approaches to expect ("ILS"), at most two.</summary>
    public IReadOnlyList<string> Approaches { get; init; } = [];
    public int? TransitionLevel { get; init; }

    /// <summary>Parts that are there and could not be read, in the report's own words.</summary>
    public IReadOnlyList<string> Unread { get; init; } = [];

    /// <summary>Rain, storms and the like were read, or the report was read whole and names none: only then "dry" may be said.</summary>
    [JsonIgnore]
    public bool WeatherTold => Weather.Count > 0 || WindKt is not null && Unread.Count == 0;

    /// <summary>It says something of the weather, not only of runways.</summary>
    [JsonIgnore]
    public bool HasWeather => WindKt is not null || QnhHpa is not null || TemperatureC is not null || VisibilityM is not null;
}
