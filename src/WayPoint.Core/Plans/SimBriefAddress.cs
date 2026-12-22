using System.Globalization;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Plans;

/// <summary>The only addresses of SimBrief.</summary>
public static class SimBriefAddress
{
    /// <summary>The site its plugin declares for what is read.</summary>
    public const string Site = "SimBrief";

    /// <param name="staticId">Asks for the plan generated with this id; without it, for the latest plan.</param>
    public static Uri Fetcher(SimBriefIdentity id, string version, string? staticId = null) => new(
        "https://www.simbrief.com/api/xml.fetcher.php?"
        + (id.Kind == SimBriefIdKind.UserId ? "userid=" : "username=") + Uri.EscapeDataString(id.Value)
        + (staticId is null ? "" : "&static_id=" + Uri.EscapeDataString(staticId))
        + "&json=v2&client=" + Uri.EscapeDataString($"wayPoint-{version}"));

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
        void Add(string name, string label, FlightValue slot)
        {
            if (slot.Value is { } v) parts.Add(new(name, label, v));
        }
        Add("orig", "From", values.Departure);
        Add("dest", "To", values.Destination);
        if (airframe is null) Add("type", "Type", values.AircraftType);
        else parts.Add(new("type", "Type", airframe));
        Add("reg", "Reg", values.Registration);
        Add("airline", "Airline", values.Airline);
        Add("fltnum", "Flight number", values.FlightNumber);
        Add("callsign", "Callsign", values.Callsign);
        // Hour and minute go together or not at all.
        if (values.DepartureTime.Value is { } time && DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at))
        {
            parts.Add(new("deph", "Off blocks hour", at.Hour.ToString("00", CultureInfo.InvariantCulture)));
            parts.Add(new("depm", "Off blocks minute", at.Minute.ToString("00", CultureInfo.InvariantCulture)));
        }
        parts.Add(new("static_id", "wayPoint's plan id", staticId));
        return parts;
    }

    /// <summary>The planning page with the values in its address.</summary>
    public static Uri Prefill(FlightValues values, string staticId, string? airframe = null) => new(
        "https://dispatch.simbrief.com" + PlanningPath + "?"
        + string.Join('&', Sent(values, staticId, airframe).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Sent)}")));

    /// <summary>wayPoint's own id for a flight's plan; SimBrief takes letters, numbers and underscores only. It follows from the flight id, so it is not stored.</summary>
    public static string StaticId(string flightId) => "wp_" + flightId.Replace("-", "")[..Math.Min(16, flightId.Replace("-", "").Length)];
}
