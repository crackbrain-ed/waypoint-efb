using System.Collections.Immutable;
using Microsoft.AspNetCore.Http;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.App.CommandAnswers;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

/// <summary>
/// Today's setup, for the settings the plugins declare: which saved value each name is, and the route that saves it. The list is
/// closed. What is wayPoint's own (the logbook backup, the added apps, the start order, the wallpapers, the notifications, the
/// window) is not on it, so no plugin can have it read or named for writing.
/// </summary>
internal sealed class SavedSettings(SetupService setup, Func<IReadOnlyDictionary<string, string>?> sessions, PluginRegistry plugins) : IPluginFacts
{
    /// <summary>What a plugin's row can save, by the name it is declared with. The routes check their own value against the declaration of it.</summary>
    public const string SimBrief = "simBrief", SimBriefInBrowser = "simBriefInBrowser", Vatsim = "vatsim", Airline = "airline",
        RealFlightKey = "fr24Key", CreditCeiling = "fr24Ceiling";

    /// <summary>All the names there are.</summary>
    internal static IReadOnlyList<string> Names { get; } =
        [SimBrief, SimBriefInBrowser, "makePlan", Vatsim, "fileForMe", Airline, "bookForMe", "connectForMe", "handlePegasus", "submitReport", RealFlightKey, CreditCeiling];

    /// <summary>The file of the data folder each secret has, for <see cref="SecretSlots"/>. A name that is not here has none.</summary>
    internal static IReadOnlyDictionary<string, string> SecretFiles { get; } = new Dictionary<string, string> { [RealFlightKey] = "fr24.dat" };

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
            RealFlightKey => setup.RealWorld?.Invoke() is { HasKey: true } account ? Key(true) with { Ending = account.Last4 } : Key(null),
            CreditCeiling => new(s.Fr24Ceiling, new("/api/setup/fr24-ceiling", "ceiling")),
            _ => null,
        };
    }

    private static SavedSetting Switch(bool on, string route) => new(on, new($"/api/setup/{route}", "on"));

    private static SavedSetting Key(object? set) => new(set, new("/api/setup/fr24", "token")) { Remove = new("/api/setup/fr24/remove") };

    public ProgramFacts? Program(string id) => setup.Programs.Has(id)
        ? new(setup.Found.GetValueOrDefault(id), setup.Settings.Tools.GetValueOrDefault(id)) : null;

    public string? Session(string site) => sessions()?.GetValueOrDefault(site);

    /// <summary>SimBrief is signed in to in the window its plan is made in: it has no press of its own today.</summary>
    public SettingRoute? SignIn(string site) => plugins.SignedInByPress(site) is not null ? new("/api/sessions/{site}/sign-in") : null;
}

/// <summary>Which of its lines wayPoint sends to Windows too; one that is left out stays as it is.</summary>
internal sealed record NotificationsBody(bool? NeedsYou, bool? Countdown, bool? FlightDone, string? Version, bool? Updates = null,
    bool? AtcAhead = null, bool? AtcOnline = null, bool? AtcMessages = null, bool? OffVatsim = null, bool? Away = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Empty => (NeedsYou ?? Countdown ?? FlightDone ?? Updates ?? AtcAhead ?? AtcOnline ?? AtcMessages ?? OffVatsim ?? Away) is null;

    public Task<SetupResult> SaveAsync(SetupService setup) =>
        setup.NotificationsAsync(NeedsYou, Countdown, FlightDone, Version, Updates, AtcAhead, AtcOnline, AtcMessages, OffVatsim, Away);
}

/// <summary>What the routes that save a setting answer, and what the core does behind the paths the plugins declare.</summary>
internal static class SetupAnswers
{
    /// <summary>The core's part of every plugin's route. A task that moves a plugin's code takes its own out of here.</summary>
    public static IReadOnlyList<CoreRoute> Routes(WebServer.WebParts parts) =>
        [.. PlannerRoutes.Of(parts), .. NetworkRoutes.Of(parts), .. ClientRoutes.Of(parts), .. TrackerRoutes.Of(parts), .. RealFlightRoutes.Of(parts)];

    public static IResult Told(SetupService setup, AppsService? apps, SetupResult result) => result switch
    {
        SetupResult.Ok => new SetupAnswer(setup, apps),
        SetupResult.UnknownScenario => Refusal(CommandResult.UnknownScenario),
        SetupResult.UnknownTool => Failure(400, "unknown-tool", "wayPoint doesn't know that tool."),
        SetupResult.BadIdentifier => Failure(400, "bad-identifier", "Type your SimBrief name or pilot ID."),
        SetupResult.BadVatsimId => Failure(400, "bad-vatsim-id", "Digits only: the number you sign in to VATSIM with."),
        SetupResult.BadAirlineSite => Failure(400, "bad-airline-site", "That is not a site address. Copy it from the address bar; it starts with https."),
        SetupResult.UnknownWallpaper => Failure(400, "unknown-wallpaper", "wayPoint doesn't know that wallpaper. Nothing was changed."),
        SetupResult.BadCeiling => Failure(400, "bad-ceiling", "Choose a whole number of credits from 0 to 100,000."),
        SetupResult.BadPanel => Failure(400, "bad-panel", "Panels go from 70 to 100 %."),
        SetupResult.BadTint => Failure(400, "bad-tint", "Pick a tint from 0 to 90 % and one of the colours. Nothing was changed."),
        SetupResult.NotAPicture => Failure(400, "not-a-picture", "That file is not a picture wayPoint can use. Nothing was saved."),
        SetupResult.BadPictureName => Failure(400, "bad-picture-name", "That file name can't be used. Nothing was saved."),
        SetupResult.PictureTooLarge => Failure(413, "picture-too-large", "The picture is too large: 20 MB at most. Nothing was saved."),
        SetupResult.WallpapersFull => Failure(409, "wallpapers-full", "You have six pictures. Remove one to add another."),
        SetupResult.PictureNotRemoved => Failure(503, "picture-not-removed", "wayPoint can't delete that picture now. Try again."),
        SetupResult.SetupChanged => Failure(409, "setup-changed",
            "Your setup has changed since this page showed it. Nothing was saved: check it and try again."),
        _ => Failure(503, "settings-unavailable", "wayPoint can't save your setup. Nothing was changed."),
    };

    /// <summary>For the settings that can take back a press, in Pegasus or in one of wayPoint's windows: answered once it is ended.</summary>
    public static async Task<IResult> Applied(WebServer.WebParts parts, SetupService setup, SetupResult result)
    {
        if (result == SetupResult.Ok) await parts.Worker.SettingAppliedAsync();
        return Told(setup, parts.Apps, result);
    }

    /// <summary>A switch, and what saves it.</summary>
    /// <param name="waits">Answered once what it takes back has ended.</param>
    public static Delegate Switch(WebServer.WebParts parts, SetupService setup, Func<bool, string?, Task<SetupResult>> save, bool waits = true) => async (HttpRequest request) =>
    {
        if (await WebServer.Body<WebServer.WindowBody>(request) is not { On: { } on } body) return BadRequest();
        var result = await save(on, body.Version);
        return waits ? await Applied(parts, setup, result) : Told(setup, parts.Apps, result);
    };

    /// <summary>What was typed, if it is what the plugin with this saved value declares; else an empty text, which today's code refuses in its own words.</summary>
    public static string Checked(PluginRegistry? plugins, string saved, string? typed) => typed is not null && Fits(plugins, saved, typed) ? typed : "";

    public static bool Fits(PluginRegistry? plugins, string saved, object value) =>
        plugins?.Declared(saved) is not { } declared || SettingCheck.Fits(declared.Manifest, declared.Setting, value);
}
