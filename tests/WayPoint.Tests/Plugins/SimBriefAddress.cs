using System.Globalization;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

/// <summary>The addresses of SimBrief's planning page as the core made them in 1.0.12: the yardstick for what comes of the plugin's declaration now.</summary>
public static class SimBriefAddress
{
    /// <summary>The planning page and where the plan is shown once it is made.</summary>
    public const string PlanningPath = "/options/custom";
    public const string BriefingPath = "/briefing";
    /// <summary>The planning page without values: where a look tells whether the pilot is signed in.</summary>
    public static Uri Planning { get; } = new("https://dispatch.simbrief.com" + PlanningPath);
    /// <summary>The pilot's own account page, where the Pilot ID is shown.</summary>
    public static Uri Account { get; } = new("https://dispatch.simbrief.com/account");
    /// <summary>Navigraph's sign-in. Not proven on the real site: no source in the repository names it.</summary>
    public const string SignInHost = "identity.api.navigraph.com";

    /// <summary>The pages wayPoint's own window may show.</summary>
    public static IReadOnlyList<Uri> Origins { get; } =
        [new("https://dispatch.simbrief.com"), new("https://www.simbrief.com"), new("https://" + SignInHost)];

    /// <summary>Every name a value may be sent under.</summary>
    public static IReadOnlyList<string> Names { get; } =
        ["orig", "dest", "type", "reg", "airline", "fltnum", "callsign", "deph", "depm", "static_id"];

    /// <summary>The values that are known, as they are sent. A slot without a value adds none.</summary>
    /// <param name="airframe">The pilot's saved airframe: sent as the type, and compared with the page's field as the type is.</param>
    public static IReadOnlyList<PlanField> Sent(FlightValues values, string staticId, string? airframe = null)
    {
        List<PlanField> parts = [];
        void Add(string name, string label, FlightValue slot, PlanningValue holds)
        {
            if (slot.Value is { } v) parts.Add(new(name, label, v, holds));
        }
        Add("orig", "From", values.Departure, PlanningValue.From);
        Add("dest", "To", values.Destination, PlanningValue.To);
        if (airframe is null) Add("type", "Type", values.AircraftType, PlanningValue.AircraftType);
        else parts.Add(new("type", "Type", airframe, PlanningValue.AircraftType) { Airframe = true });
        Add("reg", "Reg", values.Registration, PlanningValue.Registration);
        Add("airline", "Airline", values.Airline, PlanningValue.AirlineCode);
        Add("fltnum", "Flight number", values.FlightNumber, PlanningValue.FlightNumber);
        Add("callsign", "Callsign", values.Callsign, PlanningValue.Callsign);
        // Hour and minute go together or not at all.
        if (values.DepartureTime.Value is { } time && DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at))
        {
            parts.Add(new("deph", "Off blocks hour", at.Hour.ToString("00", CultureInfo.InvariantCulture), PlanningValue.DepartsHour));
            parts.Add(new("depm", "Off blocks minute", at.Minute.ToString("00", CultureInfo.InvariantCulture), PlanningValue.DepartsMinute));
        }
        parts.Add(new("static_id", "wayPoint's plan id", staticId, PlanningValue.Tag));
        return parts;
    }

    /// <summary>The planning page with the values in its address.</summary>
    public static Uri Prefill(FlightValues values, string staticId, string? airframe = null) => new(
        "https://dispatch.simbrief.com" + PlanningPath + "?"
        + string.Join('&', Sent(values, staticId, airframe).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Sent)}")));

    /// <summary>wayPoint's own id for a flight's plan; SimBrief takes letters, numbers and underscores only. It follows from the flight id, so it is not stored.</summary>
    public static string StaticId(string flightId) => "wp_" + flightId.Replace("-", "")[..Math.Min(16, flightId.Replace("-", "").Length)];
}
