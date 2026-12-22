using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What a field of the planning page takes. The core gives a page these values of the flight and no others.</summary>
public enum PlanningValue
{
    From, To,
    /// <summary>The type, or the plan source's own key of the airframe the pilot chose there.</summary>
    AircraftType,
    Registration, AirlineCode, FlightNumber, Callsign,
    /// <summary>Of the off-block time in UTC, two digits each. They are sent together or not at all.</summary>
    DepartsHour, DepartsMinute,
    /// <summary>Drawn by wayPoint, to know the plan by.</summary>
    Tag,
}

/// <param name="Name">What the page calls it: in its address, and in the look and the press of its script.</param>
public sealed record PlanningField(string Name, PlanningValue Holds);

/// <summary>
/// For <see cref="Capability.MakePlan"/>, by a plan source: the page a plan is made on. It is data: the core puts the flight's values
/// into its address, each as a value, and opens a window or the pilot's browser on this page alone.
/// </summary>
/// <param name="Host">One of the plugin's own pages.</param>
/// <param name="Path">The page that takes the values in its address.</param>
/// <param name="Fields">In the order of the address. Each value once at most; from and to are among them.</param>
public sealed record PluginPlanning(string Host, string Path, ImmutableList<PlanningField> Fields)
{
    /// <summary>
    /// For <see cref="DoneBy.Page"/>: the name of the page's file, as <see cref="PluginSignIn.Script"/> is. It answers one look,
    /// <c>{"do":"look","fields":[names]}</c>, which presses nothing, and one press, which <see cref="IMakesPlans"/> asks for.
    /// </summary>
    public string? Script { get; init; }

    /// <summary>For <see cref="DoneBy.Page"/>: what the button that makes the plan is called, in a sentence.</summary>
    public string? Button { get; init; }

    /// <summary>For <see cref="DoneBy.Page"/>: how the path begins on which the site shows a plan that was made.</summary>
    public string? MadePath { get; init; }
}

/// <summary>What the planning page said about itself. No page text but these values.</summary>
/// <param name="Origin">Which document it was, as the page itself tells it.</param>
/// <param name="Buttons">Buttons that make a plan and can be pressed.</param>
/// <param name="Fields">By <see cref="PlanningField.Name"/>. One that is absent or ambiguous is null.</param>
public sealed record PlanningLook(bool Ready, bool SignIn, bool Robot, double Origin, int Buttons, ImmutableDictionary<string, string?> Fields)
{
    /// <summary>The pilot's own airframes, where the page lists them.</summary>
    public ImmutableList<PageOption> Airframes { get; init; } = [];
}

/// <summary>Reads the page of <see cref="PluginPlanning.Script"/>.</summary>
public interface IPlanningPage : IContract
{
    /// <summary>A pure function of what the look returned. An answer of the page with a wrong shape is "can't tell".</summary>
    Answer<PlanningLook> Read(string json);
}

/// <summary>A page the core has open, for the one press that is under way.</summary>
public interface IOpenForm
{
    /// <summary>
    /// Hands the script its one press, once. When it is no longer wanted, was asked before or comes too late, nothing goes to the
    /// page and the answer is "can't tell". The command is the core's own, a value and never a part of the script:
    /// <c>{"do":"press","origin":…,"values":{…}}</c>, with the origin of the document that was judged, and every value it showed by
    /// the field's name. The script presses only where the form still holds exactly these.
    /// </summary>
    /// <returns>What the script returned, as JSON.</returns>
    Task<Answer<string>> PressAsync(CancellationToken ct);
}
