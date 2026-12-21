using System.Text.RegularExpressions;

namespace WayPoint.Core.Sim;

/// <summary>What the sim says about the loaded aircraft. null = not read, "" = the sim reports it empty.</summary>
public sealed record AircraftText(string? Model, string? Type, string? Id, string? Airline, string? FlightNumber)
{
    public const string NotRead = "notRead";
    public const string Empty = "empty";
    public const string NotUsable = "notUsable";

    private static readonly Regex Wrapped = new(@"^ATCCOM\.AC_MODEL[_ ](.+?)\.0\.text\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TypeShape = new(@"^[A-Z][A-Z0-9]{1,3}\z", RegexOptions.CultureInvariant);
    private static readonly Regex AirlineShape = new(@"^[A-Z]{3}\z", RegexOptions.CultureInvariant);
    private static readonly Regex NumberShape = new(@"^[0-9]{1,4}\z", RegexOptions.CultureInvariant);

    // ATC TYPE is read because the aircraft test names it; no value uses it.

    public static (string? Value, string? Reason) AircraftType(string? model) =>
        Normalise(model, t =>
        {
            var m = Wrapped.Match(t);
            var x = m.Success ? m.Groups[1].Value : t;
            return TypeShape.IsMatch(x) ? x : null;
        });

    public static (string? Value, string? Reason) Registration(string? id) => Normalise(id, t => t);

    public static (string? Value, string? Reason) AirlineCode(string? airline) =>
        Normalise(airline, t => AirlineShape.IsMatch(t) ? t : null);

    public static (string? Value, string? Reason) Number(string? flightNumber) =>
        Normalise(flightNumber, t => NumberShape.IsMatch(t) ? t : null);

    private static (string? Value, string? Reason) Normalise(string? text, Func<string, string?> accept)
    {
        if (text is null) return (null, NotRead);
        var t = text.Trim();
        if (t.Length == 0) return (null, Empty);
        return accept(t) is { } v ? (v, null) : (null, NotUsable);
    }
}
