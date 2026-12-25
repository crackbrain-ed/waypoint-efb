using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;

namespace WayPoint.Core.Plans;

/// <summary>What the planning page said about itself. Values are for display and comparison only.</summary>
public sealed record PageLook(bool Ready, bool SignIn, int Buttons, double Origin, IReadOnlyDictionary<string, string?> Fields, bool Robot = false)
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static PageLook Checking { get; } = new(true, false, 0, 0, new Dictionary<string, string?>(), Robot: true);

    /// <summary>The options of the type field that are not a plain type; empty where the field is no list.</summary>
    public IReadOnlyList<RawAirframe> Airframes { get; init; } = [];
}

/// <summary>wayPoint's own id for a flight's plan, of letters, numbers and an underscore only. It follows from the flight id, so it is not stored.</summary>
public static class PlanTag
{
    public static string Of(string flightId) => "wp_" + flightId.Replace("-", "")[..Math.Min(16, flightId.Replace("-", "").Length)];
}

/// <summary>
/// How the flight's planner lets a plan be made. The core decides whether, when, with which values and that it is once; what is
/// read and pressed on the page is the planner's plugin's, and it goes to no other.
/// </summary>
public sealed class PlanMaking
{
    /// <summary>The longest value and name that are taken from the page, in characters.</summary>
    private const int Longest = 40, LongestName = 60;

    private readonly PluginEntry _planner;
    private readonly PlanSourceFacts _facts;
    private readonly PluginPlanning _page;
    private readonly FlightRoles _roles;
    private readonly Filled<IPlanningPage>? _form;

    private PlanMaking(PluginEntry planner, PlanSourceFacts facts, PluginPlanning page, FlightRoles roles, Filled<IPlanningPage>? form) =>
        (_planner, _facts, _page, _roles, _form) = (planner, facts, page, roles, form);

    /// <summary>It is looked up; nothing is asked of the plugin. Null when the planner takes no flight: the pilot makes the plan there alone.</summary>
    /// <param name="planner">The id of the flight's planner.</param>
    public static PlanMaking? Of(PluginRegistry? plugins, string planner)
    {
        if (plugins?.Find(planner) is not { Manifest.Planning: { } page } entry
            || plugins.PlannerFactsOf(entry) is not { Making: DoneBy.Page or DoneBy.Link } facts) return null;
        var roles = new FlightRoles(plugins);
        return roles.Choose<IPlanSource>(planner) == RoleChoice.Chosen
            ? new(entry, facts, page, roles, plugins.Filling<IPlanningPage>().FirstOrDefault(p => p.Plugin == entry)) : null;
    }

    public string Plugin => _planner.Id;

    /// <summary>What sentences call the planner, and the button that makes the plan.</summary>
    public string Name => _planner.Name;
    public string? Button => _page.Button;

    /// <summary>wayPoint can open the page in a window of its own. Without it the pilot makes the plan on the filled page in their browser.</summary>
    public bool InWindow => _facts.Making == DoneBy.Page && _page.Script is not null && _form is not null && _planner.Failed is null;

    /// <summary>The values that are known, as they are sent, in the fields the planner declared and no others. A slot without a value adds none.</summary>
    /// <param name="airframe">The pilot's saved airframe: sent as the type, and compared with the page's field as the type is.</param>
    public IReadOnlyList<PlanField> Sent(FlightValues values, string tag, string? airframe = null)
    {
        // Hour and minute go together or not at all.
        DateTimeOffset? off = values.DepartureTime.Value is { } time && DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? at : null;
        return [.. _page.Fields.Select(f => Of(f.Holds) is (var label, { } sent, var source)
            ? new PlanField(f.Name, label, sent, f.Holds) { Airframe = f.Holds == PlanningValue.AircraftType && airframe is not null, Source = source } : null).OfType<PlanField>()];

        (string Label, string? Sent, ValueSource? Source) Of(PlanningValue holds) => holds switch
        {
            PlanningValue.From => ("From", values.Departure.Value, values.Departure.Source),
            PlanningValue.To => ("To", values.Destination.Value, values.Destination.Source),
            PlanningValue.AircraftType => ("Type", airframe ?? values.AircraftType.Value, airframe is null ? values.AircraftType.Source : ValueSource.Pilot),
            PlanningValue.Registration => ("Reg", values.Registration.Value, values.Registration.Source),
            PlanningValue.AirlineCode => ("Airline", values.Airline.Value, values.Airline.Source),
            PlanningValue.FlightNumber => ("Flight number", values.FlightNumber.Value, values.FlightNumber.Source),
            PlanningValue.Callsign => ("Callsign", values.Callsign.Value, values.Callsign.Source),
            PlanningValue.DepartsHour => ("Off blocks hour", off?.Hour.ToString("00", CultureInfo.InvariantCulture), values.DepartureTime.Source),
            PlanningValue.DepartsMinute => ("Off blocks minute", off?.Minute.ToString("00", CultureInfo.InvariantCulture), values.DepartureTime.Source),
            PlanningValue.Tag => ("wayPoint's plan id", tag, null),
            _ => ("", null, null),
        };
    }

    /// <summary>
    /// Whether a form filled in with the first values still holds the flight of the second. Another value never does. A value that is
    /// there on one side only does when it is the sim's: it comes as the aircraft loads, and may be missing for a moment.
    /// </summary>
    public static bool StillHolds(IReadOnlyList<PlanField> filled, IReadOnlyList<PlanField> now) =>
        filled.All(f => now.FirstOrDefault(n => n.Name == f.Name) is { } n ? n.Sent == f.Sent : f.Source == ValueSource.Sim)
        && now.All(n => n.Source == ValueSource.Sim || filled.Any(f => f.Name == n.Name));

    /// <summary>The planner's page with the values in its address.</summary>
    public Uri AddressOf(IReadOnlyList<PlanField> sent) =>
        new($"https://{_page.Host}{_page.Path}?" + string.Join('&', sent.Select(p => $"{p.Name}={Uri.EscapeDataString(p.Sent)}")));

    /// <summary>Whether the address is the planning page of one of the planners.</summary>
    public static bool Is(PluginRegistry? plugins, Uri address) => address is { Scheme: "https", IsDefaultPort: true, UserInfo: "" }
        && plugins?.Filling<IPlanSource>().Any(p => p.Plugin.Manifest!.Planning is { } page && page.Host == address.Host && page.Path == address.AbsolutePath) == true;

    public static string Look(IReadOnlyList<PlanField> sent) => JsonSerializer.Serialize(new { @do = "look", fields = sent.Select(f => f.Name) });

    /// <summary>The press: the document that was judged and what it showed. The plugin adds nothing to it.</summary>
    public static string Press(double origin, IReadOnlyDictionary<string, string> shown) => JsonSerializer.Serialize(new { @do = "press", origin, values = shown });

    /// <summary>What the page's look says, by the plugin. Null, as for a page that says nothing, when that can't be told. Of a name that was not sent nothing is taken.</summary>
    public async Task<PageLook?> ReadAsync(string json, IReadOnlyList<PlanField> sent, CancellationToken ct)
    {
        if (_form is null || json.Length > PluginPages.LongestAnswer) return null;
        if (!(await _form.AskAsync((p, _) => Task.FromResult(p.Read(json)), ct, kept: true).ConfigureAwait(false)).Is(out var look)
            || look is not { Fields: { } fields, Airframes: { } airframes, Buttons: >= 0 } || !double.IsFinite(look.Origin)) return null;
        return new(look.Ready, look.SignIn, look.Buttons, look.Origin,
            sent.ToDictionary(f => f.Name, f => fields.GetValueOrDefault(f.Name) is { } value ? Cut(value, Longest) : null), look.Robot)
        {
            Airframes = [.. airframes.Where(a => a is { Value: not null, Text: not null }).Take(Plans.Airframes.Most).Select(a => new RawAirframe(a.Value, Cut(a.Text, LongestName)))],
        };
    }

    /// <summary>Cut for display. The mark of the cut is in no value wayPoint sends, so a cut value never matches.</summary>
    private static string Cut(string value, int longest)
    {
        var clean = new string(value.Where(c => !char.IsControl(c)).ToArray());
        return clean.Length <= longest ? clean : clean[..(longest - 1)] + "…";
    }

    /// <summary>The one press, by the plugin of this planner and no other. It is never tried again.</summary>
    /// <param name="allowed">Whether the pilot's switch is on now.</param>
    /// <param name="shown">What each field that was sent showed, found to be the same.</param>
    public Task<Answer<ActState>> MakeAsync(Func<bool> allowed, IReadOnlyList<PlanField> sent, IReadOnlyDictionary<string, string> shown, IOpenForm form, CancellationToken ct)
    {
        string? Shown(PlanningValue holds) => sent.FirstOrDefault(f => f.Holds == holds) is { } field ? shown.GetValueOrDefault(field.Name) : null;
        if (Shown(PlanningValue.From) is not { } from || Shown(PlanningValue.To) is not { } to) return Task.FromResult(Answer.CantTell<ActState>("the flight has no route"));
        var (type, airframe) = (Shown(PlanningValue.AircraftType), sent.Any(f => f.Airframe));
        var flight = new PlanningHandOver(from, to, airframe ? null : type, Shown(PlanningValue.Registration), airframe ? type : null, Shown(PlanningValue.Callsign),
            Shown(PlanningValue.AirlineCode), Shown(PlanningValue.FlightNumber), Shown(PlanningValue.DepartsHour), Shown(PlanningValue.DepartsMinute), Shown(PlanningValue.Tag));
        return new PluginActions(action => action == Capability.MakePlan && allowed()).DoAsync<IMakesPlans>(_roles, (p, stop) => p.MakeAsync(flight, form, stop), ct, onAPage: true);
    }
}
