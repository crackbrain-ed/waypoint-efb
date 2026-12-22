using System.Collections.Immutable;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>
/// Today's setup, for the settings the plugins declare: which saved value each name is, and the route that saves it. The list is
/// closed. What is wayPoint's own (the logbook backup, the added apps, the start order, the wallpapers, the notifications, the
/// window) is not on it, so no plugin can have it read or named for writing.
/// </summary>
internal sealed class SavedSettings(SetupService setup, Func<SessionsView?> sessions) : IPluginFacts
{
    /// <summary>What a plugin's row can save, by the name it is declared with. The routes check their own value against the declaration of it.</summary>
    public const string SimBrief = "simBrief", SimBriefInBrowser = "simBriefInBrowser", Vatsim = "vatsim", Airline = "airline",
        Fr24Key = "fr24Key", Fr24Ceiling = "fr24Ceiling";

    /// <summary>All the names there are.</summary>
    internal static IReadOnlyList<string> Names { get; } =
        [SimBrief, SimBriefInBrowser, "makePlan", Vatsim, "fileForMe", Airline, "bookForMe", "connectForMe", "handlePegasus", "submitReport", Fr24Key, Fr24Ceiling];

    public SavedSetting? Saved(string name)
    {
        var s = setup.Settings;
        return name switch
        {
            SimBrief => new(s.SimBrief?.Value, new("/api/setup/simbrief", "value") { With = ImmutableDictionary<string, string>.Empty.Add("from", "connections") }),
            SimBriefInBrowser => Switch(s.SimBriefInBrowser, "simbrief/browser"),
            "makePlan" => Switch(s.MakePlan, "simbrief/make"),
            Vatsim => new(s.Vatsim?.Value, new("/api/setup/vatsim", "value")),
            "fileForMe" => Switch(s.FileForMe, "vatsim/window"),
            Airline => new(s.Airline?.Address, new("/api/setup/airline", "value")),
            "bookForMe" => Switch(s.BookForMe, "airline/window"),
            "connectForMe" => Switch(s.ConnectForMe, "vpilot/connect"),
            "handlePegasus" => Switch(s.HandlePegasus, "pegasus"),
            "submitReport" => Switch(s.SubmitsReport, "pegasus/submit"),
            // The key itself never comes this way: only that there is one, and its last four.
            Fr24Key => setup.RealWorld?.Invoke() is { HasKey: true } account ? Key(true) with { Ending = account.Last4 } : Key(null),
            Fr24Ceiling => new(s.Fr24Ceiling, new("/api/setup/fr24-ceiling", "ceiling")),
            _ => null,
        };
    }

    private static SavedSetting Switch(bool on, string route) => new(on, new($"/api/setup/{route}", "on"));

    private static SavedSetting Key(object? set) => new(set, new("/api/setup/fr24", "token")) { Remove = new("/api/setup/fr24/remove") };

    public ProgramFacts? Program(string id) => Tools.Parse(id) is { } tool && Tools.Programs.Contains(tool)
        ? new(setup.Found.GetValueOrDefault(tool), setup.Settings.Tools.GetValueOrDefault(id)) : null;

    public string? Session(string site) => sessions() is not { } seen ? null : site switch
    {
        "simbrief" => seen.Simbrief,
        "vamsys" => seen.Vamsys,
        "vatsim" => seen.Vatsim,
        _ => null,
    };

    /// <summary>SimBrief is signed in to in the window its plan is made in: it has no press of its own today.</summary>
    public SettingRoute? SignIn(string site) => site is "vamsys" or "vatsim" ? new("/api/sessions/{site}/sign-in") : null;
}
