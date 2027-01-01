using System.Collections.Immutable;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Plans;

/// <summary>
/// The pilot's plans, asked of the planner's plugin and held to <see cref="PlanLimits"/>. Whatever the plugin does, there is an
/// answer or a reason. The pilot's id goes to this plugin and nowhere else.
/// </summary>
public sealed class PluginPlans : IPlanReads, IProfileSource
{
    /// <summary>A plan kept with a flight is only read, nothing is fetched. Placeholder value.</summary>
    private static readonly TimeSpan KeptWithin = TimeSpan.FromSeconds(5);
    /// <summary>The airframe list may take the time of two answers.</summary>
    private const int ListCalls = 2;

    private readonly Filled<IPlanSource>? _source;
    private readonly Filled<IReadsKeptPlans>? _kept;
    private readonly PlanSourceFacts _facts = new();

    private readonly PluginRegistry? _plugins;
    /// <summary>One for each planner there is, shared by them all.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, PluginPlans> _all;

    private PluginPlans(PluginRegistry? plugins, string? planner, System.Collections.Concurrent.ConcurrentDictionary<string, PluginPlans>? all = null)
    {
        (_plugins, _all) = (plugins, all ?? new(StringComparer.Ordinal));
        if (planner is not null) _all.TryAdd(planner, this);
        // The same one reads back what is kept.
        if (plugins?.Filler<IPlanSource>(planner) is not { } source) return;
        _kept = plugins.Filling<IReadsKeptPlans>().First(p => p.Plugin == source.Plugin);
        // Without them it can still read what is kept.
        if (plugins.PlannerFactsOf(source.Plugin) is not { } facts) return;
        (_source, _facts) = (source, facts);
        Making = PlanMaking.Of(plugins, source.Plugin.Id);
        Types = new([.. facts.Types.Where(t => FlightPick.ParseType(t) == t)]);
    }

    /// <summary>With no planner in use every answer is "can't tell".</summary>
    public static PluginPlans Of(PluginRegistry? plugins) => Of(plugins, plugins?.Scenarios.Pilots.Planner);

    public static PluginPlans Of(PluginRegistry? plugins, string? planner) => new(plugins, planner);

    /// <summary>The plans of this planner and of no other.</summary>
    public PluginPlans By(string? planner) => _all.GetOrAdd(planner ?? "", id => new(_plugins, id, _all));

    IPlanReads IPlanReads.By(string? planner) => By(planner);

    public string Planner => _source?.Plugin.Name ?? IPlanReads.Unknown;

    public string? Site => _source?.Plugin.Manifest?.Sites.FirstOrDefault(s => s.Use == SiteUse.Calls)?.Key;

    /// <summary>A plan is known by the tag wayPoint gave it. True also without a planner: a tag is then never found, and no other plan is taken for the flight's.</summary>
    public bool Tags => _source is null || _facts.Tags;

    /// <summary>How the planner takes a flight to plan; null when it takes none, and the pilot makes the plan there alone.</summary>
    public PlanMaking? Making { get; }

    /// <summary>The types the planner can plan for.</summary>
    public AircraftTypes Types { get; } = AircraftTypes.None;

    public async Task<PlanAnswer> ReadLatestAsync(PlannerId id, CancellationToken ct)
    {
        if (!Tags)
        {
            var recent = await Ask((p, stop) => p.RecentAsync(id.Value, stop), ct);
            if (recent.Is(out var all)) return Newest(all);
            // Left out: it has only the latest.
            if (recent.Given) return Missed(recent);
        }
        return Of(await Ask((p, stop) => p.LatestAsync(id.Value, stop), ct), null);
    }

    public Task<PlanAnswer> PeekLatestAsync(PlannerId id, CancellationToken ct) => ReadLatestAsync(id, ct);

    public async Task<PlanAnswer> ReadByIdAsync(PlannerId id, string staticId, CancellationToken ct) =>
        Tags ? Of(await Ask((p, stop) => p.TaggedAsync(id.Value, staticId, stop), ct), staticId) : new PlanAnswer.NotFound();

    /// <summary>No kept plan is read any more until wayPoint restarts.</summary>
    public bool KeptOff => _kept is not { Plugin: { Failed: null } plugin } || (plugin.Counts.TryGetValue(nameof(IReadsKeptPlans), out var count) && count.Off);

    /// <summary>A plan kept with a flight. Only <see cref="KeptPlans"/> asks: it holds what comes of it.</summary>
    public async Task<KeptPlan> KeptAsync(string document)
    {
        if (_kept is not { } kept) return KeptPlan.NotNow;
        var answer = await kept.AskAsync((p, stop) => p.KeptAsync(document, stop), CancellationToken.None, KeptWithin, kept: true).ConfigureAwait(false);
        if (answer.Is(out var plan)) return Held(plan) is { } held ? KeptPlan.Of(held) : KeptPlan.Broken;
        // A planner that has no such part will not read it later either.
        return !answer.Given || answer.Miss is { Why: NoAnswerReason.BadAnswer } ? KeptPlan.Broken : KeptPlan.NotNow;
    }

    public async Task<ProfilesRead> ReadAsync(CancellationToken ct)
    {
        if (_source is not { } source) return new(null, NoPlanner);
        var answer = await source.AskAsync((p, stop) => p.AirframesAsync(stop), ct, outsideCalls: ListCalls);
        if (!answer.Is(out var all)) return new(null, answer.Miss?.Why.ToString() ?? "no answer");
        return all.Count > PlanLimits.MostAirframes ? new(null, "too long")
            : new([.. all.Where(a => a is { Name.Length: > 0 and <= PlanLimits.LongestAirframe, AircraftType.Length: > 0 and <= PlanLimits.LongestCode } && FlightPick.ParseAirframe(a.Key) is not null)
                .Select(a => new AirframeProfile(a.Key, a.Name, a.AircraftType, FlightPick.ParseType(a.IcaoType)))], null);
    }

    private const string NoPlanner = "no planner is in use";

    private Task<Answer<T>> Ask<T>(Func<IPlanSource, CancellationToken, Task<Answer<T>>> call, CancellationToken ct) where T : notnull =>
        _source?.AskAsync(call, ct, outsideCalls: 1) ?? Task.FromResult(Answer.CantTell<T>(NoPlanner));

    /// <summary>
    /// The words of a limit that kept it from asking; an answer that brought the limit is an answer. The plugin's own reason is not
    /// taken over: it was given the pilot's id.
    /// </summary>
    private static PlanAnswer Missed<T>(Answer<T> answer) where T : notnull =>
        new PlanAnswer.NoAnswer(answer.Miss?.Why.ToString() ?? "no answer", answer.Miss is { Asked: false, Held: { } held } ? held.Words : null);

    private PlanAnswer Of(Answer<PlanFound> answer, string? tag)
    {
        if (!answer.Is(out var look)) return Missed(answer);
        if (!look.PilotKnown) return new PlanAnswer.UnknownPilot();
        if (look.Plan is not { } plan) return tag is null ? new PlanAnswer.NoAnswer("no plan") : new PlanAnswer.NotFound();
        if (Held(plan) is not { } held) return CantRead;
        return tag is null || held.StaticId == tag ? new PlanAnswer.Got(held, plan.Document) : new PlanAnswer.NotFound();
    }

    private static readonly PlanAnswer CantRead = new PlanAnswer.NoAnswer("not a plan");

    /// <summary>One that can't be read is left out. When that is all of them there is no answer.</summary>
    private PlanAnswer Newest(ImmutableList<SourcePlan> all)
    {
        if (all.Count > PlanLimits.MostPlans) return CantRead;
        if (all.Count == 0) return new PlanAnswer.NoAnswer("no plan");
        var held = all.Select(p => Held(p) is { } plan ? new PlanAnswer.Got(plan, p.Document) : null).OfType<PlanAnswer.Got>()
            .DistinctBy(g => g.Plan.RequestId).OrderByDescending(g => g.Plan.MadeAt).ToList();
        return held.Count == 0 ? CantRead : held[0] with { Earlier = held[1..] };
    }

    private static string? Text(string? text, int longest) => text?.Length > 0 && text.Length <= longest ? text : null;
    private static string? Code(string? text) => Text(text, PlanLimits.LongestCode);
    /// <summary>"9L" is "09L", as the sim, the list and an ATIS have it.</summary>
    private static string? Runway(string? text) => Code(text) is { } name ? char.IsAsciiDigit(name[0]) && !(name.Length > 1 && char.IsAsciiDigit(name[1])) ? "0" + name : name : null;
    private static DateTimeOffset? Time(DateTimeOffset? at) => at is { } t && PlanLimits.IsTime(t) ? t : null;
    private static double? Seconds(double? v) => PlanLimits.Within(v, 0, PlanLimits.MostSeconds);
    private static int? Zone(int? v) => v is >= PlanLimits.LeastZone and <= PlanLimits.MostZone ? v : null;
    private static double? Mass(double? v) => PlanLimits.Within(v, 0, PlanLimits.MostMass);
    private static double? Altitude(double? v) => PlanLimits.Within(v, PlanLimits.LeastAltitude, PlanLimits.MostAltitude);

    private static PlanAirport? Airport(PlanAirport? a) => Code(a?.Icao) is null ? null : a! with
    {
        Lat = PlanLimits.Within(a.Lat, -90, 90), Lon = PlanLimits.Within(a.Lon, -180, 180), Name = Text(a.Name, PlanLimits.LongestName), ElevationFt = Altitude(a.ElevationFt),
    };

    /// <summary>The plan within the limits; null when it can't be read.</summary>
    private PlanSummary? Held(SourcePlan? plan)
    {
        if (plan is not { Document.Length: > 0 and <= PlanLimits.LongestDocument, Fixes: { Count: <= PlanLimits.MostFixes } fixes, Times: { } times, Fuel: { } fuel }
            || Text(plan.Id, PlanLimits.LongestId) is not { } id || !PlanLimits.IsTime(plan.MadeAt) || Airport(plan.From) is not { } from || Airport(plan.To) is not { } to) return null;
        return new(id, Text(plan.Tag, PlanLimits.LongestId), plan.MadeAt, plan.InPounds, from, to, string.IsNullOrWhiteSpace(plan.Alternate) && plan.Alternate is not null ? "" : Code(plan.Alternate), Code(plan.Callsign), Code(plan.AircraftType),
            Code(plan.Registration), Altitude(plan.InitialAltitudeFt),
            new(Time(times.EstOut), Time(times.EstOff), Time(times.EstOn), Time(times.EstIn), Seconds(times.EnrouteSeconds), Seconds(times.TaxiOutSeconds))
            {
                SchedOut = Time(times.SchedOut), SchedIn = Time(times.SchedIn), EnduranceSeconds = Seconds(times.EnduranceSeconds),
            },
            new(Mass(fuel.RampKg), Mass(fuel.TakeoffKg), Mass(fuel.LandingKg)) { TripKg = Mass(fuel.TripKg) }, plan.Passengers is >= 0 and < PlanLimits.Passengers ? plan.Passengers : null,
            [.. fixes.Where(IsFix).Select(f => f with
            {
                AltitudeFt = Altitude(f.AltitudeFt), SecondsFromTakeOff = Seconds(f.SecondsFromTakeOff), FuelUsedKg = Mass(f.FuelUsedKg),
                WindFromDeg = PlanLimits.Within(f.WindFromDeg, 0, 360), WindSpeedKt = PlanLimits.Within(f.WindSpeedKt, 0, PlanLimits.MostWind),
            })])
        {
            OriginRunway = Runway(plan.DepartureRunway), DestinationRunway = Runway(plan.ArrivalRunway), Route = Text(plan.Route, PlanLimits.LongestRoute),
            OriginZone = Zone(plan.FromZone), DestinationZone = Zone(plan.ToZone), ZonesCountSummer = plan.ZonesCountSummer,
            Airline = Code(plan.Airline), FlightNumber = Code(plan.FlightNumber),
            FilingLinks = plan.FilingLinks is { Count: <= PlanLimits.MostFilingLinks } links
                // Made anew: the plugin's own way to compare keys goes no further.
                ? links.Where(l => Text(l.Value, PlanLimits.LongestLink) is not null).ToImmutableDictionary(l => l.Key, l => l.Value, StringComparer.Ordinal) : [],
            Ofp = OwnLink(plan.Briefing),
        };
    }

    private static bool IsFix(PlanFix? f) => f is not null && Code(f.Ident) is not null && PlanLimits.Within(f.Lat, -90, 90) is not null && PlanLimits.Within(f.Lon, -180, 180) is not null;

    /// <summary>The pilot's browser opens it, so it stays on what the plugin declared.</summary>
    private string? OwnLink(string? link) => Text(link, PlanLimits.LongestLink) is { } l && Uri.TryCreate(l, UriKind.Absolute, out var to) && to.Scheme == Uri.UriSchemeHttps
        && to.UserInfo == "" && to.IsDefaultPort && _kept!.Plugin.Manifest!.Sites.Any(s => s.Hosts.Contains(to.Host, StringComparer.OrdinalIgnoreCase)) ? l : null;
}
