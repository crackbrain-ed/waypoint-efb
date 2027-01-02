using System.Globalization;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

/// <summary>Stored as a number: never reorder.</summary>
public enum ValueSource { Pilot, Sim, Booking, Plan, Soonest }

/// <summary>A value with where it came from, or the reason there is none. Never both, never neither.</summary>
public sealed record FlightValue(string? Value, ValueSource? Source, string? Reason)
{
    public static FlightValue Of(string value, ValueSource source) => new(value, source, null);
    public static FlightValue None(string reason) => new(null, null, reason);
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Known => Value is not null;
}

/// <summary>What is passed on to the planner for one flight, one slot each.</summary>
public sealed record FlightValues(FlightValue Departure, FlightValue Destination, FlightValue AircraftType,
    FlightValue Registration, FlightValue Airline, FlightValue FlightNumber, FlightValue Callsign,
    FlightValue DepartureTime, FlightValue Network)
{
    public const string NotTyped = "notTyped", NotRead = AircraftText.NotRead, NoSource = "noSource", NotChosen = "notChosen";

    /// <param name="pick">What the pilot chose on Start. Per slot it comes first, then the sim, then the plan.</param>
    /// <param name="booked">The booking's press was made, with the time the pick has.</param>
    public static FlightValues Resolve(StartInfo? start, AircraftText? aircraft, PlanSummary? plan, FlightPick? pick = null, FlightPlugins? on = null, bool booked = false)
    {
        FlightValue Typed(string? code) => string.IsNullOrEmpty(code) ? FlightValue.None(NotTyped) : FlightValue.Of(code, ValueSource.Pilot);

        // The pick, then the sim, then the plan; the reason is the sim's.
        FlightValue PickSimPlan(string? picked, (string? Value, string? Reason) sim, string? planValue) =>
            picked is { } p0 ? FlightValue.Of(p0, ValueSource.Pilot)
            : sim.Value is { } v ? FlightValue.Of(v, ValueSource.Sim)
            : planValue is { } p ? FlightValue.Of(p, ValueSource.Plan)
            : FlightValue.None(sim.Reason ?? NotRead);

        var type = AircraftText.AircraftType(aircraft?.Model);
        var reg = AircraftText.Registration(aircraft?.Id);
        var airline = AircraftText.AirlineCode(aircraft?.Airline);
        var number = AircraftText.Number(aircraft?.FlightNumber);

        var pickedCallsign = pick?.Callsign is { Length: > 0 } c0 ? c0 : null;
        FlightValue airlineValue, numberValue, callsign;
        if (pickedCallsign is not null)
        {
            // What the pilot typed is the callsign; the sim's airline and number are not mixed in.
            var split = FlightPick.SplitCallsign(pickedCallsign);
            airlineValue = split is { } sp ? FlightValue.Of(sp.Airline, ValueSource.Pilot) : FlightValue.None(AircraftText.NotUsable);
            numberValue = split is { } sn ? FlightValue.Of(sn.Number, ValueSource.Pilot) : FlightValue.None(AircraftText.NotUsable);
            callsign = FlightValue.Of(pickedCallsign, ValueSource.Pilot);
        }
        else
        {
            if (pick is not null && !string.Equals(reg.Value, pick.Registration, StringComparison.OrdinalIgnoreCase))
            {
                // wayPoint can't tell that the sim's airline and number belong to the picked aircraft.
                var why = aircraft is null ? NotRead : AircraftText.NotUsable;
                airline = (null, why);
                number = (null, why);
            }
            airlineValue = PickSimPlan(null, airline, plan?.Airline);
            numberValue = PickSimPlan(null, number, plan?.FlightNumber);
            // Never mixed: the sim's airline with the plan's number is not a callsign.
            callsign = airline.Value is { } a && number.Value is { } n ? FlightValue.Of(a + n, ValueSource.Sim)
                : plan?.Callsign is { } c ? FlightValue.Of(c, ValueSource.Plan)
                : FlightValue.None(NotRead);
        }

        static string Utc(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        var time = pick is not null ? FlightValue.Of(Utc(pick.DepartureTime), booked ? ValueSource.Booking : pick.Soon ? ValueSource.Soonest : ValueSource.Pilot)
            : plan?.Times.EstOut is { } out_ ? FlightValue.Of(Utc(out_), ValueSource.Plan)
            : FlightValue.None(NoSource);

        var network = on switch
        {
            { Network: { } id } => FlightValue.Of(id, ValueSource.Pilot),
            { HasPlan: true } => FlightValue.Of("offline", ValueSource.Pilot),
            _ => FlightValue.None(NotChosen),
        };

        return new(Typed(start?.From), Typed(start?.To), PickSimPlan(pick?.AircraftType, type, plan?.AircraftIcao),
            PickSimPlan(pick?.Registration, reg, plan?.Registration), airlineValue, numberValue,
            callsign, time, network);
    }

    /// <summary>Known slots stay; "can't tell" slots take the next set's.</summary>
    public FlightValues Fill(FlightValues next)
    {
        static FlightValue Keep(FlightValue now, FlightValue later) => now.Known ? now : later;
        return new(Keep(Departure, next.Departure), Keep(Destination, next.Destination), Keep(AircraftType, next.AircraftType),
            Keep(Registration, next.Registration), Keep(Airline, next.Airline), Keep(FlightNumber, next.FlightNumber),
            Keep(Callsign, next.Callsign), Keep(DepartureTime, next.DepartureTime), Keep(Network, next.Network));
    }
}
