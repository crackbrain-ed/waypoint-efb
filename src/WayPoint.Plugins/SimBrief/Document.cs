using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.SimBrief;

/// <summary>The SimBrief json=v2 document. A field that is absent or unreadable is null, never 0. No plan at all: null.</summary>
public static partial class SimBriefDocument
{
    private const double PoundsToKg = 0.45359237;

    /// <summary>
    /// Whether the plan's zones count summer time is not proven: they were seen in winter only, and SimBrief doesn't say. Until then
    /// the core takes them for either. A plan with summer time in force settles it: this is the one switch.
    /// </summary>
    private const bool ZonesCountSummer = false;

    public static SourcePlan? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var parameters = Get(root, "params");
            var (origin, destination) = (Airport(Get(root, "origin")), Airport(Get(root, "destination")));
            var requestId = Text(parameters, "request_id");
            var madeAt = Time(parameters, "time_generated");
            if (requestId is null || madeAt is null || origin is null || destination is null)
                return null;

            var units = Text(parameters, "units") ?? "";
            double? factor = units.Equals("lbs", StringComparison.OrdinalIgnoreCase) ? PoundsToKg
                : units.Equals("kgs", StringComparison.OrdinalIgnoreCase) ? 1 : null;
            var fuel = Get(root, "fuel");
            double? Kg(JsonElement? node, string name) => PlanLimits.Within(Number(node, name), 0, PlanLimits.MostMass) * factor;
            var times = Get(root, "times");
            var navlog = Get(root, "navlog");
            if (navlog is { ValueKind: JsonValueKind.Object }) navlog = Get(navlog, "fix");
            var fixes = ImmutableList.CreateBuilder<PlanFix>();
            if (navlog is { ValueKind: JsonValueKind.Array } array)
                foreach (var fix in array.EnumerateArray())
                    if (Text(fix, "ident") is { } ident && Latitude(Number(fix, "pos_lat")) is { } lat && Longitude(Number(fix, "pos_long")) is { } lon)
                        fixes.Add(new(ident, lat, lon, Altitude(Number(fix, "altitude_feet")), Duration(fix, "time_total"),
                            Kg(fix, "fuel_totalused"))
                        {
                            WindFromDeg = PlanLimits.Within(Number(fix, "wind_dir"), 0, 360), WindSpeedKt = PlanLimits.Within(Number(fix, "wind_spd"), 0, PlanLimits.MostWind),
                        });

            var (aircraft, general) = (Get(root, "aircraft"), Get(root, "general"));
            return new(requestId, Text(parameters, "static_id"), madeAt.Value, origin, destination, json)
            {
                InPounds = units.Equals("lbs", StringComparison.OrdinalIgnoreCase),
                // As in 1.0.12: a plan of SimBrief that names no alternate has none, whichever way it leaves it out.
                Alternate = Text(First(Get(root, "alternate")), "icao_code") ?? "",
                Callsign = Text(Get(root, "atc"), "callsign"), AircraftType = Text(aircraft, "icaocode"), Registration = Text(aircraft, "reg"),
                InitialAltitudeFt = Altitude(Number(general, "initial_altitude")),
                Times = new(Time(times, "est_out"), Time(times, "est_off"), Time(times, "est_on"), Time(times, "est_in"),
                    Duration(times, "est_time_enroute"), Duration(times, "taxi_out"))
                {
                    SchedOut = Time(times, "sched_out"), SchedIn = Time(times, "sched_in"),
                    EnduranceSeconds = Duration(times, "endurance"),
                },
                Fuel = new(Kg(fuel, "plan_ramp"), Kg(fuel, "plan_takeoff"), Kg(fuel, "plan_landing")) { TripKg = Kg(fuel, "enroute_burn") },
                Passengers = Number(Get(root, "weights"), "pax_count") is { } pax and >= 0 and < PlanLimits.Passengers ? (int)pax : null,
                Fixes = fixes.ToImmutable(),
                DepartureRunway = Text(Get(root, "origin"), "plan_rwy"), ArrivalRunway = Text(Get(root, "destination"), "plan_rwy"),
                FromZone = Zone(Text(times, "orig_timezone")), ToZone = Zone(Text(times, "dest_timezone")), ZonesCountSummer = ZonesCountSummer,
                Route = Text(general, "route"), Airline = Text(general, "icao_airline"), FlightNumber = Text(general, "flight_number"),
                // SimBrief's own prefilled address, one for each network it knows.
                FilingLinks = Text(Get(Get(root, "prefile"), "vatsim"), "link") is { } link ? ImmutableDictionary<string, string>.Empty.Add("vatsim", link) : ImmutableDictionary<string, string>.Empty,
                Briefing = OfpLink.Of(Text(Get(Get(root, "files"), "pdf"), "link")),
            };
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
            ? new(icao, Latitude(Number(node, "pos_lat")), Longitude(Number(node, "pos_long"))) { Name = Text(node, "name"), ElevationFt = Altitude(Number(node, "elevation")) }
            : null;

    private static double? Latitude(double? v) => PlanLimits.Within(v, -90, 90);
    private static double? Longitude(double? v) => PlanLimits.Within(v, -180, 180);
    private static double? Altitude(double? v) => PlanLimits.Within(v, PlanLimits.LeastAltitude, PlanLimits.MostAltitude);

    [GeneratedRegex(@"^([0-9]{1,3}):([0-5][0-9]):([0-5][0-9])\z")]
    private static partial Regex Clock();

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}(:[0-9]{2}(\.[0-9]+)?)?(Z|[+-][0-9]{2}:?[0-9]{2})?\z")]
    private static partial Regex DatedTime();

    [GeneratedRegex(@"^([+-])([0-9]{2}):([0-5][0-9]):00\z")]
    private static partial Regex Ahead();

    /// <summary>Minutes ahead of UTC, from "+05:30:00". Any other form, or one outside the limits, is none.</summary>
    public static int? Zone(string? text)
    {
        if (text is null || Ahead().Match(text) is not { Success: true } zone) return null;
        int Part(int group) => int.Parse(zone.Groups[group].ValueSpan, CultureInfo.InvariantCulture);
        var minutes = (60 * Part(2) + Part(3)) * (zone.Groups[1].ValueSpan is "-" ? -1 : 1);
        return minutes is >= PlanLimits.LeastZone and <= PlanLimits.MostZone ? minutes : null;
    }

    /// <summary>Seconds, as a number or as H:MM:SS.</summary>
    private static double? Duration(JsonElement? node, string name)
    {
        var seconds = Number(node, name);
        if (seconds is null && Text(node, name) is { } text && Clock().Match(text) is { Success: true } clock)
        {
            int Part(int group) => int.Parse(clock.Groups[group].ValueSpan, CultureInfo.InvariantCulture);
            seconds = 3600 * Part(1) + 60 * Part(2) + Part(3);
        }
        return PlanLimits.Within(seconds, 0, PlanLimits.MostSeconds);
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
            return long.TryParse(text, out var seconds) && PlanLimits.IsTime(seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
        return DatedTime().IsMatch(text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t)
            && PlanLimits.IsTime(t) ? t : null;
    }
}
