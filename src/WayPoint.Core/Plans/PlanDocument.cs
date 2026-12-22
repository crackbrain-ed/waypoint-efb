using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Plans;

public sealed record PlanAirport(string Icao, double? Lat, double? Lon)
{
    /// <summary>The airport's name as the plan gives it; null when it gives none.</summary>
    public string? Name { get; init; }
}
public sealed record PlanTimesRaw(
    DateTimeOffset? EstOut, DateTimeOffset? EstOff, DateTimeOffset? EstOn, DateTimeOffset? EstIn, double? EnrouteSeconds, double? TaxiOutSeconds)
{
    public DateTimeOffset? SchedOut { get; init; }
    public DateTimeOffset? SchedIn { get; init; }
    /// <summary>The plan's fuel endurance in seconds; null when it does not say.</summary>
    public double? EnduranceSeconds { get; init; }
}
public sealed record PlanFuel(double? RampKg, double? TakeoffKg, double? LandingKg);
public sealed record PlanFix(string Ident, double Lat, double Lon, double? AltitudeFt, double? SecondsFromTakeOff, double? FuelUsedKg)
{
    /// <summary>The wind the plan expects there, from true north.</summary>
    public double? WindFromDeg { get; init; }
    public double? WindSpeedKt { get; init; }
}

public sealed record PlanSummary(
    string RequestId, string? StaticId, DateTimeOffset MadeAt, string Units, PlanAirport Origin, PlanAirport Destination,
    string? Alternate, string? Callsign, string? AircraftIcao, string? Registration, double? InitialAltitudeFt,
    PlanTimesRaw Times, PlanFuel Fuel, int? PaxCount, IReadOnlyList<PlanFix> Fixes)
{
    /// <summary>These are not needed to accept a plan.</summary>
    public string? OriginRunway { get; init; }
    public string? DestinationRunway { get; init; }
    public string? Route { get; init; }
    /// <summary>The airline's ICAO code and the flight number, as the plan states them.</summary>
    public string? Airline { get; init; }
    public string? FlightNumber { get; init; }
    /// <summary>SimBrief's prefilled address for filing it: untrusted, see <see cref="Network.FilingLink"/>.</summary>
    public string? FilingLink { get; init; }
    /// <summary>The plan as SimBrief's own PDF; null unless it is one of SimBrief's addresses, see <see cref="OfpLink"/>.</summary>
    public string? Ofp { get; init; }
}

public abstract record PlanParse
{
    public sealed record Ok(PlanSummary Plan) : PlanParse;
    public sealed record Bad(string Why) : PlanParse;
}

/// <summary>The SimBrief json=v2 document. A field that is absent or unreadable is null, never 0.</summary>
public static partial class PlanDocument
{
    private const double PoundsToKg = 0.45359237;
    // Outside these a figure is not a figure: it would later break a date, a distance or the JSON.
    private const double MaxSeconds = 172_800;
    private const double MaxMass = 5_000_000;
    private const long MaxUnixSeconds = 32_503_680_000;

    public static PlanParse Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new PlanParse.Bad("not an object");
            var parameters = Get(root, "params");
            var (origin, destination) = (Airport(Get(root, "origin")), Airport(Get(root, "destination")));
            var requestId = Text(parameters, "request_id");
            var madeAt = Time(parameters, "time_generated");
            if (requestId is null || madeAt is null || origin is null || destination is null)
                return new PlanParse.Bad("the plan has no id, time or airports");

            var units = Text(parameters, "units") ?? "";
            double? factor = units.Equals("lbs", StringComparison.OrdinalIgnoreCase) ? PoundsToKg
                : units.Equals("kgs", StringComparison.OrdinalIgnoreCase) ? 1 : null;
            var fuel = Get(root, "fuel");
            double? Kg(JsonElement? node, string name) => Within(Number(node, name), 0, MaxMass) * factor;
            var times = Get(root, "times");
            var alternate = Text(First(Get(root, "alternate")), "icao_code");
            var navlog = Get(root, "navlog");
            if (navlog is { ValueKind: JsonValueKind.Object }) navlog = Get(navlog, "fix");
            List<PlanFix> fixes = [];
            if (navlog is { ValueKind: JsonValueKind.Array } array)
                foreach (var fix in array.EnumerateArray())
                    if (Text(fix, "ident") is { } ident && Latitude(Number(fix, "pos_lat")) is { } lat && Longitude(Number(fix, "pos_long")) is { } lon)
                        fixes.Add(new(ident, lat, lon, Altitude(Number(fix, "altitude_feet")), Duration(fix, "time_total"),
                            Kg(fix, "fuel_totalused"))
                        {
                            WindFromDeg = Within(Number(fix, "wind_dir"), 0, 360), WindSpeedKt = Within(Number(fix, "wind_spd"), 0, 500),
                        });

            var pax = Number(Get(root, "weights"), "pax_count");
            return new PlanParse.Ok(new PlanSummary(
                requestId, Text(parameters, "static_id"), madeAt.Value, units, origin, destination, alternate,
                Text(Get(root, "atc"), "callsign"), Text(Get(root, "aircraft"), "icaocode"), Text(Get(root, "aircraft"), "reg"),
                Altitude(Number(Get(root, "general"), "initial_altitude")),
                new(Time(times, "est_out"), Time(times, "est_off"), Time(times, "est_on"), Time(times, "est_in"),
                    Duration(times, "est_time_enroute"), Duration(times, "taxi_out"))
                {
                    SchedOut = Time(times, "sched_out"), SchedIn = Time(times, "sched_in"),
                    EnduranceSeconds = Duration(times, "endurance"),
                },
                new(Kg(fuel, "plan_ramp"), Kg(fuel, "plan_takeoff"), Kg(fuel, "plan_landing")),
                pax is { } p and >= 0 and < 10000 ? (int)p : null, fixes)
            {
                OriginRunway = Text(Get(root, "origin"), "plan_rwy"),
                DestinationRunway = Text(Get(root, "destination"), "plan_rwy"),
                Route = Text(Get(root, "general"), "route"),
                Airline = Text(Get(root, "general"), "icao_airline"),
                FlightNumber = Text(Get(root, "general"), "flight_number"),
                FilingLink = Text(Get(Get(root, "prefile"), Setup.Tools.FiledOn), "link"),
                Ofp = OfpLink.Of(Text(Get(Get(root, "files"), "pdf"), "link")),
            });
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            return new PlanParse.Bad("not a plan");
        }
    }

    /// <summary>
    /// A plan's "origin", "destination" or "alternate" node by itself, by the same rules as in <see cref="Parse"/>.
    /// </summary>
    public static PlanAirport? ReadAirport(string? json)
    {
        if (json is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return Airport(First(doc.RootElement));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>SimBrief gives the alternates as an array or as one object: the first is the one shown.</summary>
    private static JsonElement? First(JsonElement? node) => node is { ValueKind: JsonValueKind.Array } list
        ? list.GetArrayLength() > 0 ? list[0] : null
        : node;

    private static PlanAirport? Airport(JsonElement? node) =>
        Text(node, "icao_code") is { } icao
            ? new(icao, Latitude(Number(node, "pos_lat")), Longitude(Number(node, "pos_long"))) { Name = Text(node, "name") }
            : null;

    private static double? Within(double? v, double min, double max) => v >= min && v <= max ? v : null;
    private static double? Latitude(double? v) => Within(v, -90, 90);
    private static double? Longitude(double? v) => Within(v, -180, 180);
    private static double? Altitude(double? v) => Within(v, -2000, 100_000);

    [GeneratedRegex(@"^([0-9]{1,3}):([0-5][0-9]):([0-5][0-9])\z")]
    private static partial Regex Clock();

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]+)?)?(Z|[+-][0-9]{2}:?[0-9]{2})?\z")]
    private static partial Regex DatedTime();

    /// <summary>Seconds, as a number or as H:MM:SS.</summary>
    private static double? Duration(JsonElement? node, string name)
    {
        var seconds = Number(node, name);
        if (seconds is null && Text(node, name) is { } text && Clock().Match(text) is { Success: true } clock)
        {
            int Part(int group) => int.Parse(clock.Groups[group].ValueSpan, CultureInfo.InvariantCulture);
            seconds = 3600 * Part(1) + 60 * Part(2) + Part(3);
        }
        return Within(seconds, 0, MaxSeconds);
    }

    private static JsonElement? Get(JsonElement? node, string name) =>
        node is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var value) ? value : null;

    private static string? Text(JsonElement? node, string name) => Get(node, name) switch
    {
        { ValueKind: JsonValueKind.String } s when s.GetString() is { Length: > 0 } text => text,
        { ValueKind: JsonValueKind.Number } n => n.GetRawText(),
        _ => null,
    };

    private static double? Number(JsonElement? node, string name) =>
        double.TryParse(Text(node, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    private static double? Number(JsonElement node, string name) => Number((JsonElement?)node, name);

    /// <summary>A year-first date with a time, or a string of digits as Unix seconds. A bare clock or date would be a guess.</summary>
    private static DateTimeOffset? Time(JsonElement? node, string name)
    {
        if (Text(node, name) is not { } text) return null;
        if (text.All(char.IsAsciiDigit))
            return long.TryParse(text, out var seconds) && seconds is > 0 and < MaxUnixSeconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
        return DatedTime().IsMatch(text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t)
            && t.ToUnixTimeSeconds() is > 0 and < MaxUnixSeconds ? t : null;
    }
}
