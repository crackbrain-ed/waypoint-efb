using WayPoint.Core.Airports;

namespace WayPoint.App;

/// <summary>An airport as the page shows it: the code big, then the name, city and IATA code small.</summary>
public sealed record AirportView(string Icao, string? Iata, string? Name, string? City, string? Country)
{
    public static AirportView Of(Airport a) => new(a.Icao, a.Iata, a.Name, a.City, a.CountryName ?? a.Country);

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
