using System.Text.Json.Serialization;

namespace WayPoint.Core.Aircraft;

/// <param name="TypeFrom">found, remembered or null.</param>
/// <param name="Source">sim, livery or last.</param>
public sealed record OfferedAircraft(string Registration, string? AircraftType, string? TypeFrom, string Source)
{
    public string? Livery { get; init; }
    public string? Airline { get; init; }
    /// <summary>The ICAO code of the livery's own airline; left out where it can't be told.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AirlineCode { get; init; }
    /// <summary>The airlines it was flown for before, from the callsigns in the logbook; left out when none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? FlownFor { get; init; }
}

/// <summary>The aircraft of the last flight in the logbook that moved or finished.</summary>
public sealed record LastFlown(string Registration, string? AircraftType);

/// <param name="Source">sim or lastFlight.</param>
public sealed record SuggestedFrom(string Icao, string Source);

/// <summary>What was typed on Start for a flight that was then cancelled. The aircraft fields are null after a free flight.</summary>
/// <param name="DepartureTime">HH:mm, UTC.</param>
public sealed record KeptStart(
    string Scenario, string From, string? To, string? Registration, string? AircraftType, string? Callsign, string? DepartureTime)
{
    /// <summary>The row of the airline's list; null for another flight.</summary>
    public Booking.Lists.RowKey? Row { get; init; }
    /// <summary>The plan already made that was chosen; null when the route was typed.</summary>
    public string? PlanId { get; init; }
    public string? Airframe { get; init; }
    /// <summary>The flight had a booking wayPoint saw: it is still at the airline. Left out where wayPoint knows of none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StillBooked? Booked { get; init; }
}

/// <param name="Plan">Its plan is there too.</param>
public sealed record StillBooked(string From, string To, bool Plan);

/// <param name="State">checking, found or failed.</param>
/// <param name="ReadAt">When the planner last gave a plan.</param>
public sealed record PlanLook(string State, string? Message, DateTimeOffset? ReadAt = null);

/// <param name="RememberedTypes">By registration, for a registration typed on Start.</param>
public sealed record StartOffer(
    ScanState Scan, IReadOnlyList<OfferedAircraft> Aircraft, IReadOnlyList<string> Types,
    IReadOnlyDictionary<string, string> RememberedTypes, string? Callsign, DateTimeOffset DepartureTime)
{
    /// <summary>The airport wayPoint would fill in as From; null when it knows none.</summary>
    public SuggestedFrom? From { get; init; }

    /// <summary>
    /// Every airport within reach of the aircraft standing in the running sim, the file's and the plans', by code; empty
    /// where the sim tells none. From is filled from it only when it holds one.
    /// </summary>
    public IReadOnlyList<string> Near { get; init; } = [];

    /// <summary>Set after a cancel, until the next Start.</summary>
    public KeptStart? Kept { get; init; }
    /// <summary>The registration of the last flight, whatever its place in the list.</summary>
    public string? LastFlown { get; init; }
    /// <summary>The pilot's saved airframes at the planner; null where none was read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Plans.Airframe>? Airframes { get; init; }
    /// <summary>Routes flown before, from the logbook: the suggested From's first.</summary>
    public IReadOnlyList<Insights.FlownRoute> Flown { get; init; } = [];
    /// <summary>The pilot's latest plan at the planner, already made; null while none was read.</summary>
    public PlanOffer? Plan { get; init; }

    /// <summary>What became of the press that looks for it; left out before one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlanLook? PlanLook { get; init; }
    /// <summary>
    /// Each registration once: the aircraft in the sim, the last flown, then the others by registration, those whose type
    /// can't be told after those with one.
    /// </summary>
    public static StartOffer Build(
        Sim.AircraftText? loaded, InstalledAircraft installed, AircraftMemory memory, AircraftTypes types, DateTimeOffset now, LastFlown? lastFlown,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? flownFor = null)
    {
        var list = new List<OfferedAircraft>();
        // The sim's and the last flown: at the top, whether their type can be told or not.
        var top = new List<string>();
        void Add(string registration, string? type, string? from, string source, string? livery = null, string? airline = null)
        {
            var i = list.FindIndex(a => string.Equals(a.Registration, registration, StringComparison.OrdinalIgnoreCase));
            if (i < 0) { list.Add(new(registration, type, from, source) { Livery = livery, Airline = airline }); return; }
            // The earlier one keeps its place and source; a type it can't tell, or only remembers, is filled from a later one that is found.
            if ((list[i].AircraftType is null || (list[i].TypeFrom == "remembered" && from == "found")) && type is not null) list[i] = list[i] with { AircraftType = type, TypeFrom = from };
            list[i] = list[i] with { Livery = list[i].Livery ?? livery, Airline = list[i].Airline ?? airline };
        }

        string? Remembered(string registration, string? modelKey) =>
            memory.TypeByRegistration.GetValueOrDefault(registration) ?? (modelKey is null ? null : memory.TypeByModel.GetValueOrDefault(modelKey));

        if (Sim.AircraftText.Registration(loaded?.Id).Value is { } id && FlightPick.ParseRegistration(id) is { } simReg)
        {
            var simType = Sim.AircraftText.AircraftType(loaded?.Model).Value;
            if (simType is not null) Add(simReg, simType, "found", "sim");
            else Add(simReg, Remembered(simReg, null), memory.TypeByRegistration.ContainsKey(simReg) ? "remembered" : null, "sim");
            top.Add(simReg);
        }
        if (lastFlown is not null)
        {
            var type = memory.TypeByRegistration.GetValueOrDefault(lastFlown.Registration) ?? lastFlown.AircraftType;
            Add(lastFlown.Registration, type, type is null ? null : "remembered", "last");
            top.Add(lastFlown.Registration);
        }
        foreach (var livery in installed.Liveries)
        {
            var found = types.CodeFor(livery.Model);
            var type = found ?? Remembered(livery.Registration, StartRemembered.KeyOf(livery.Model));
            Add(livery.Registration, type, found is not null ? "found" : type is null ? null : "remembered", "livery", livery.Livery, livery.Airline);
        }
        // Two liveries of one registration that name different airlines say nothing.
        var codes = installed.Liveries.Where(l => l.AirlineCode is not null).GroupBy(l => l.Registration, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Select(l => l.AirlineCode).Distinct().Count() == 1)
            .ToDictionary(g => g.Key, g => g.First().AirlineCode, StringComparer.OrdinalIgnoreCase);
        int Rank(OfferedAircraft a)
        {
            var at = top.FindIndex(r => string.Equals(r, a.Registration, StringComparison.OrdinalIgnoreCase));
            return at >= 0 ? at : top.Count + (a.AircraftType is null ? 1 : 0);
        }
        var ordered = list.OrderBy(Rank).ThenBy(a => a.Registration, StringComparer.OrdinalIgnoreCase)
            .Select(a => a with { AirlineCode = codes.GetValueOrDefault(a.Registration), FlownFor = flownFor?.GetValueOrDefault(a.Registration) }).ToList();
        return new(installed.State, ordered, types.Codes, memory.TypeByRegistration, memory.Callsign, FlightPick.DefaultDeparture(now))
            { LastFlown = lastFlown?.Registration };
    }
}

/// <summary>A plan already made at the planner, as Fly lists it. A value the plan does not carry is null.</summary>
/// <param name="Id">The planner's request id: what Start names to use this very plan.</param>
/// <param name="Departs">The plan's scheduled off-blocks time.</param>
public sealed record PlanOffer(string Id, string From, string To, DateTimeOffset MadeAt, string? Callsign, string? AircraftIcao, string? Registration,
    DateTimeOffset? Departs, int? BlockMinutes)
{
    public static PlanOffer Of(Plans.PlanSummary plan)
    {
        var times = plan.Times;
        var (off, on) = times.SchedOut is { } so && times.SchedIn is { } si ? (so, si)
            : times.EstOut is { } eo && times.EstIn is { } ei ? (eo, ei) : (default(DateTimeOffset?), default(DateTimeOffset?));
        int? block = off is { } a && on is { } b && b > a ? (int)Math.Round((b - a).TotalMinutes) : null;
        var callsign = plan.Callsign ?? (plan.Airline is not null && plan.FlightNumber is not null ? plan.Airline + plan.FlightNumber : null);
        return new(plan.RequestId, plan.Origin.Icao, plan.Destination.Icao, plan.MadeAt, callsign, plan.AircraftIcao, plan.Registration,
            times.SchedOut ?? times.EstOut, block);
    }
}
