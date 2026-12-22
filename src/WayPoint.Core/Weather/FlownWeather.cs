using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Weather;

/// <summary>What the weather program wrote last: one METAR for each airport asked for that it has.</summary>
/// <param name="Asked">The airports this read looked for; null: all it holds.</param>
public sealed record FlownWeather(DateTimeOffset WrittenAt, IReadOnlyDictionary<string, string> Metars, IReadOnlyCollection<string>? Asked = null)
{
    /// <summary>
    /// Of what the program's plugin gave: the airports asked for and no other, each text in one line of a length to show. Null
    /// when it was not read: without a list, or written at a time that is still far off, which would never grow old.
    /// </summary>
    public static FlownWeather? Of(SimWeather told, IReadOnlyCollection<string> asked, DateTimeOffset now)
    {
        if (told.Metars is not { } metars || told.WrittenAt - now > WeatherLimits.WrittenAhead) return null;
        var read = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var icao in asked)
            if (metars.TryGetValue(icao, out var metar) && metar is not null) read.TryAdd(icao, WeatherReader.Clean(metar));
        return new(told.WrittenAt, read, asked);
    }
}
