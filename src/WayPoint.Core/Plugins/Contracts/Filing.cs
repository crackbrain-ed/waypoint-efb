using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// For <see cref="Capability.File"/>, by a flying network: where a plan is filed, and what the plan's own filing link for it looks
/// like. It is data: the core reads the link, and opens a window or the pilot's browser on this page alone.
/// </summary>
/// <param name="Host">One of the plugin's own pages.</param>
/// <param name="Path">The page the link leads to, and the only one.</param>
/// <param name="Text">The name of the link's value that holds the plan, as an ICAO flight plan message.</param>
public sealed record PluginFiling(string Host, string Path, string Text)
{
    /// <summary>The name of the link's value that holds the endurance, as hours and minutes; null when it has none.</summary>
    public string? Endurance { get; init; }

    /// <summary>
    /// For <see cref="DoneBy.Page"/>: the name of the form's file, as <see cref="PluginSignIn.Script"/> is. It answers one look, which
    /// presses nothing, and one press, which <see cref="IFilesPlans"/> asks for.
    /// </summary>
    public string? Script { get; init; }

    /// <summary>For <see cref="DoneBy.Page"/>: what the button that files is called, in a sentence.</summary>
    public string? Button { get; init; }
}

/// <param name="Name">As a sentence calls it.</param>
public sealed record FilingField(string Key, string Name);

/// <summary>The values of a filing form, by the names both sides know them by.</summary>
public static class FilingFields
{
    /// <summary>Nothing is filed on a form that lacks one of these.</summary>
    public static ImmutableList<FilingField> Required { get; } =
    [
        new("callsign", "callsign"), new("type", "aircraft type"), new("departure", "departure"), new("destination", "arrival"),
        new("alternate", "alternate"), new("level", "level"), new("offBlock", "off block"), new("route", "route"),
    ];

    /// <summary>Compared with the plan only where the form has them, and never demanded.</summary>
    public static ImmutableList<FilingField> More { get; } =
    [
        new("equipment", "equipment"), new("transponder", "transponder"), new("speed", "cruise speed"), new("eet", "time enroute"),
        new("endurance", "endurance"), new("pob", "persons on board"), new("remarks", "remarks"),
    ];

    public static ImmutableList<FilingField> All { get; } = [.. Required, .. More];

    /// <summary>The longest value that is read, in characters.</summary>
    public const int Longest = 4000;
}

/// <summary>What the filing form said about itself. No page text but these values.</summary>
/// <param name="Origin">Which document it was, as the page itself tells it.</param>
/// <param name="Errors">How many error marks are visible; never their words.</param>
/// <param name="Buttons">Visible buttons that file.</param>
/// <param name="Usable">Those of them that can be pressed.</param>
/// <param name="Fields">By <see cref="FilingField.Key"/>. One that is absent or ambiguous is null.</param>
public sealed record FilingLook(bool Ready, bool SignIn, bool Robot, double Origin, int Errors, int Buttons, int Usable,
    ImmutableDictionary<string, string?> Fields);

/// <summary>
/// Reads the form of <see cref="PluginFiling.Script"/>. The page's script and <see cref="Read"/> are the plugin's, and the core trusts
/// what they say of the page. The core itself holds which values are pressed, that it is once, and which page it is.
/// </summary>
public interface IFilingPage : IContract
{
    /// <summary>A pure function of what the look returned. An answer of the page with a wrong shape is "can't tell".</summary>
    Answer<FilingLook> Read(string json);
}

/// <summary>The form as the core has it open, for the one filing under way.</summary>
public interface IFilingForm
{
    /// <summary>
    /// Hands the script the filing's one press, once. When it is no longer wanted, was asked before or comes too late, nothing goes
    /// to the page and the answer is "can't tell". The command is the core's own, a value and never a part of the script:
    /// <c>{"do":"press","origin":…,"values":{…}}</c>, with the <see cref="FilingLook.Origin"/> of the document that was judged, and
    /// every value it showed by <see cref="FilingField.Key"/>. The script presses only where the form still holds exactly these.
    /// </summary>
    /// <returns>What the script returned, as JSON.</returns>
    Task<Answer<string>> PressAsync(CancellationToken ct);
}
