using System.Text.Json.Serialization;
using WayPoint.Core.Airports;

namespace WayPoint.App;

/// <summary>
/// An airport as the page shows it: the code big, then the name, city and IATA code small, and where it lies in degrees.
/// Without a position the answer leaves <see cref="Lat"/> and <see cref="Lon"/> out, always both.
/// </summary>
public sealed record AirportView(string Icao, string? Iata, string? Name, string? City, string? Country,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Lat,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Lon)
{
    public static AirportView Of(Airport a)
    {
        var place = Place(a);
        return new(a.Icao, a.Iata, a.Name, a.City, a.CountryName ?? a.Country, place?.Lat, place?.Lon);
    }

    /// <summary>Half a position, one off the globe and the placeholder at exactly 0, 0 are no position.</summary>
    private static (double Lat, double Lon)? Place(Airport a) =>
        a is { Lat: >= -90 and <= 90 and var lat, Lon: >= -180 and <= 180 and var lon } && !(lat == 0 && lon == 0) ? (lat, lon) : null;

    /// <summary>At most this many codes in one ask.</summary>
    public const int MaxCodes = 200;

    /// <summary>The known ones of the codes, by code; a code nobody knows is left out, never given a guessed name.</summary>
    public static IReadOnlyDictionary<string, AirportView> Names(AirportDirectory? airports, string? codes)
    {
        var found = new Dictionary<string, AirportView>(StringComparer.Ordinal);
        if (airports is null || string.IsNullOrWhiteSpace(codes)) return found;
        foreach (var code in codes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(MaxCodes))
            if (airports.Find(code) is { } a) found[a.Icao] = Of(a);
        return found;
    }
}
