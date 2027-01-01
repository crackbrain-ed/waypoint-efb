using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What a plan source says of itself once.</summary>
public sealed record PlanSourceFacts
{
    /// <summary>A link or a page is declared with <see cref="PluginManifest.Planning"/>; without it the pilot makes the plan there alone.</summary>
    public DoneBy Making { get; init; } = DoneBy.None;

    /// <summary>
    /// It keeps what wayPoint gives along when a plan is made, so a plan is known by its <see cref="SourcePlan.Tag"/> alone.
    /// Without that the core finds the flight's plan by route, aircraft and time.
    /// </summary>
    public bool Tags { get; init; }

    /// <summary>The codes of the aircraft types it can plan for; empty when it gives none.</summary>
    public ImmutableList<string> Types { get; init; } = [];
}

public sealed record PlanAirport(string Icao, double? Lat, double? Lon)
{
    /// <summary>The airport's name as the plan gives it; null when it gives none.</summary>
    public string? Name { get; init; }
    /// <summary>Of the field, above the sea.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public double? ElevationFt { get; init; }
}

public sealed record PlanTimesRaw(
    DateTimeOffset? EstOut, DateTimeOffset? EstOff, DateTimeOffset? EstOn, DateTimeOffset? EstIn, double? EnrouteSeconds, double? TaxiOutSeconds)
{
    public static PlanTimesRaw None { get; } = new(null, null, null, null, null, null);

    public DateTimeOffset? SchedOut { get; init; }
    public DateTimeOffset? SchedIn { get; init; }
    /// <summary>The plan's fuel endurance in seconds; null when it does not say.</summary>
    public double? EnduranceSeconds { get; init; }
}

public sealed record PlanFuel(double? RampKg, double? TakeoffKg, double? LandingKg)
{
    public static PlanFuel None { get; } = new(null, null, null);

    /// <summary>The trip fuel as the source states it, from take-off to landing. Null where it states none; don't work it out.</summary>
    public double? TripKg { get; init; }
}

public sealed record PlanFix(string Ident, double Lat, double Lon, double? AltitudeFt, double? SecondsFromTakeOff, double? FuelUsedKg)
{
    /// <summary>The wind the plan expects there, from true north. A source without winds leaves both out.</summary>
    public double? WindFromDeg { get; init; }
    public double? WindSpeedKt { get; init; }
}

/// <summary>
/// A flight plan with what only its source knows of it. Whatever is not known is null, never 0. The core matches it by
/// <paramref name="Tag"/>, or by route, aircraft and time where the source keeps none.
/// </summary>
/// <param name="Id">The plan's own id, a text.</param>
/// <param name="Tag">What wayPoint gave along when the plan was made; null when it has none.</param>
/// <param name="Document">The plan as the source gave it. It is kept with the flight and handed to <see cref="IReadsKeptPlans.KeptAsync"/> later.</param>
public sealed record SourcePlan(string Id, string? Tag, DateTimeOffset MadeAt, PlanAirport From, PlanAirport To, string Document)
{
    /// <summary>Empty when the plan says that it has none; null when it says nothing of one.</summary>
    public string? Alternate { get; init; }
    /// <summary>What air traffic control calls the flight.</summary>
    public string? Callsign { get; init; }
    /// <summary>The airline's three letters and the flight number, as the plan states them.</summary>
    public string? Airline { get; init; }
    public string? FlightNumber { get; init; }
    public string? AircraftType { get; init; }
    public string? Registration { get; init; }
    public string? Route { get; init; }
    public string? DepartureRunway { get; init; }
    public string? ArrivalRunway { get; init; }
    public double? InitialAltitudeFt { get; init; }
    /// <summary>How far the local time at each airport is ahead of UTC, as the plan has it, in minutes; behind is below 0.</summary>
    public int? FromZone { get; init; }
    public int? ToZone { get; init; }
    /// <summary>The two count summer time on the day of the flight. False: it isn't known, and they may be the winter's.</summary>
    public bool ZonesCountSummer { get; init; }
    public PlanTimesRaw Times { get; init; } = PlanTimesRaw.None;
    public PlanFuel Fuel { get; init; } = PlanFuel.None;
    /// <summary>The plan is written in pounds. The figures here are in kilograms all the same.</summary>
    public bool InPounds { get; init; }
    public int? Passengers { get; init; }
    public ImmutableList<PlanFix> Fixes { get; init; } = [];
    /// <summary>Filing links by the id of the flying network. Text from outside: opened only on that network's hosts.</summary>
    public ImmutableDictionary<string, string> FilingLinks { get; init; } = ImmutableDictionary<string, string>.Empty;
    /// <summary>The whole plan to read, as a link on a host the plugin declared.</summary>
    public string? Briefing { get; init; }
}

/// <summary>What a question for one plan found.</summary>
/// <param name="Plan">Null when there is no such plan.</param>
/// <param name="PilotKnown">False when the service knows no pilot by the name that was asked for.</param>
public sealed record PlanFound(SourcePlan? Plan, bool PilotKnown = true);

/// <summary>An aircraft with the figures the source has for it. It is chosen in place of the plain type.</summary>
/// <param name="Key">What the source knows it by.</param>
/// <param name="AircraftType">The type it stands under at the source; not always the ICAO type.</param>
public sealed record PlanAirframe(string Key, string Name, string AircraftType, string? IcaoType);

/// <summary>
/// Reads the plan kept with a flight, long after it was made. A contract of its own: what goes wrong while plans are fetched says
/// nothing about the ones that are here, so it is judged apart.
/// </summary>
public interface IReadsKeptPlans : IContract
{
    /// <summary>From its <see cref="SourcePlan.Document"/>. Nothing is asked outside. A document that is no plan is <see cref="Answer.Unreadable"/>; "can't tell" is asked again later.</summary>
    Task<Answer<SourcePlan>> KeptAsync(string document, CancellationToken ct) => Answer.NoneAsync<SourcePlan>();
}

/// <summary>Where the flight plan comes from. Every part is optional. It is read on a press or a changed plan id, never by itself: the core's rule.</summary>
public interface IPlanSource : IRole, IReadsKeptPlans
{
    PlanSourceFacts Facts { get; }

    Task<Answer<PlanFound>> LatestAsync(string pilot, CancellationToken ct) => Answer.NoneAsync<PlanFound>();

    /// <summary>The plan that was made with this tag.</summary>
    Task<Answer<PlanFound>> TaggedAsync(string pilot, string tag, CancellationToken ct) => Answer.NoneAsync<PlanFound>();

    /// <summary>The pilot's plans of late, the newest first. Asked of a source that keeps no tag; one that has only the latest leaves this out.</summary>
    Task<Answer<ImmutableList<SourcePlan>>> RecentAsync(string pilot, CancellationToken ct) => Answer.NoneAsync<ImmutableList<SourcePlan>>();

    /// <summary>The airframes the source has for everyone. Nothing about the pilot is asked.</summary>
    Task<Answer<ImmutableList<PlanAirframe>>> AirframesAsync(CancellationToken ct) => Answer.NoneAsync<ImmutableList<PlanAirframe>>();
}

/// <summary><c>action.makePlan</c>, by a plan source whose <see cref="PlanSourceFacts.Making"/> is <see cref="DoneBy.Page"/>.</summary>
public interface IMakesPlans : IAct
{
    /// <summary>Presses the button that makes the plan, on a page that holds the flight. The core allowed this one press and calls it once.</summary>
    /// <returns>Done when the page said that it was pressed. Whether there is a plan, only what the site shows after it tells.</returns>
    Task<Answer<ActState>> MakeAsync(PlanningHandOver flight, IOpenForm form, CancellationToken ct);
}
