using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Weather;

/// <summary>What the weather program wrote last: one METAR for each airport asked for that it has.</summary>
/// <param name="Asked">The airports this read looked for; null: all it holds.</param>
public sealed record FlownWeather(DateTimeOffset WrittenAt, IReadOnlyDictionary<string, string> Metars, IReadOnlyCollection<string>? Asked = null)
{
    /// <summary>Of what the program's plugin gave: the airports asked for and no other, each text in one line of a length to show.</summary>
    public static FlownWeather Of(SimWeather told, IReadOnlyCollection<string> asked) => new(told.WrittenAt,
        asked.Distinct(StringComparer.OrdinalIgnoreCase).Where(told.Metars.ContainsKey).ToDictionary(icao => icao, icao => WeatherReader.Clean(told.Metars[icao]), StringComparer.OrdinalIgnoreCase), asked);
}
