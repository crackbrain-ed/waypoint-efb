using Microsoft.AspNetCore.Http;
using WayPoint.Core;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using static WayPoint.App.CommandAnswers;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

/// <summary>What the routes that save a setting answer, and what the core does behind the paths the plugins declare.</summary>
internal static class SetupAnswers
{
    /// <summary>The core's part of every plugin's route. A task that moves a plugin's code takes its own out of here.</summary>
    public static IReadOnlyList<CoreRoute> Routes(WebServer.WebParts parts) =>
        [.. PlannerRoutes.Of(parts), .. AirlineRoutes.Of(parts), .. NetworkRoutes.Of(parts), .. ClientRoutes.Of(parts), .. TrackerRoutes.Of(parts), .. RealFlightRoutes.Of(parts)];

    /// <param name="plugin">Whose setting it is; null for one of wayPoint's own.</param>
    public static IResult Told(SetupService setup, AppsService? apps, SetupResult result, PluginManifest? plugin = null) => result switch
    {
        SetupResult.Ok => new SetupAnswer(setup, apps),
        SetupResult.UnknownScenario => Refusal(CommandResult.UnknownScenario),
        SetupResult.UnknownTool => Failure(400, "unknown-tool", "wayPoint doesn't know that app."),
        SetupResult.BadIdentifier => Failure(400, "bad-identifier", $"Type your {plugin?.Name ?? "planner's"} name or pilot ID."),
        SetupResult.BadMemberId => Failure(400, $"bad-{plugin?.Id ?? "network"}-id", BadId(plugin)),
        SetupResult.BadAirlineSite => Failure(400, "bad-airline-site", "That is not a site address. Copy it from the address bar; it starts with https."),
        SetupResult.UnknownWallpaper => Failure(400, "unknown-wallpaper", "wayPoint doesn't know that wallpaper. Nothing was changed."),
        SetupResult.BadCeiling => Failure(400, "bad-ceiling", "Choose a whole number of credits from 0 to 100,000."),
        SetupResult.BadPanel => Failure(400, "bad-panel", "Panels go from 70 to 100 %."),
        SetupResult.BadTint => Failure(400, "bad-tint", "Choose a tint from 0 to 90 % and one of the colours. Nothing was changed."),
        SetupResult.NotAPicture => Failure(400, "not-a-picture", "That file is not a picture wayPoint can use. Nothing was saved."),
        SetupResult.BadPictureName => Failure(400, "bad-picture-name", "That file name can't be used. Nothing was saved. Rename the file, then choose it again."),
        SetupResult.PictureTooLarge => Failure(413, "picture-too-large", "The picture is too large: 20 MB at most. Nothing was saved."),
        SetupResult.WallpapersFull => Failure(409, "wallpapers-full", "You have six pictures. Remove one to add another."),
        SetupResult.PictureNotRemoved => Failure(503, "picture-not-removed", "wayPoint can't delete that picture now. Try again."),
        SetupResult.NotInWindows => Failure(503, "not-in-windows", "wayPoint couldn't set this in Windows. Nothing was changed. Try again."),
        SetupResult.BadValue => Failure(400, "bad-value", "That can't be saved there. Nothing was changed."),
        SetupResult.BadName => Failure(400, "bad-name", $"A name has at most {WayPoint.Core.Setup.PilotName.Longest} letters, and none of < > & \" `. Nothing was changed."),
        SetupResult.SetupChanged => Failure(409, "setup-changed",
            "Your setup has changed since this page showed it. Nothing was saved: check it and try again."),
        _ => Failure(503, "settings-unavailable", Words.SetupNotSaved),
    };

    /// <summary>By the form the network declares for its ids.</summary>
    private static string BadId(PluginManifest? network) => network?.Settings.Find(s => s.Kind == SettingKind.Account) is not { } id ? "That is no ID of your network."
        : id.Shapes.TrueForAll(s => s.Kind == ShapeKind.Digits) ? $"Digits only: the number you sign in to {network.Name} with." : $"That is no {id.Label}.";

    /// <summary>For the settings that can take back a press in a window, or a connect: answered once it is ended.</summary>
    public static async Task<IResult> Applied(WebServer.WebParts parts, SetupService setup, SetupResult result, PluginManifest? plugin = null)
    {
        if (result == SetupResult.Ok) await parts.Worker.SettingAppliedAsync();
        return Told(setup, parts.Apps, result, plugin);
    }

    /// <summary>A switch, and what saves it. Answered once what it takes back has ended.</summary>
    public static Delegate Switch(WebServer.WebParts parts, SetupService setup, Func<bool, string?, Task<SetupResult>> save) => async (HttpRequest request) =>
    {
        if (await WebServer.Body<WebServer.WindowBody>(request) is not { On: { } on } body) return BadRequest();
        return await Applied(parts, setup, await save(on, body.Version));
    };
}

/// <summary>Behind the paths an airline's plugin declares. They stand also while it has failed: what is saved for it stays the pilot's to change.</summary>
internal static class AirlineRoutes
{
    public static IEnumerable<CoreRoute> Of(WebServer.WebParts parts)
    {
        if (parts.Setup is not { } setup) yield break;
        foreach (var airline in parts.Plugins?.Filling<IAirline>() ?? [])
        {
            var (id, plugin) = (airline.Plugin.Id, airline.Plugin.Manifest!);
            PluginRoute? Own(string key) => plugin.Routes.Find(r => r.Key == key);
            yield return new(id, "site", RouteMethod.Post, async (HttpRequest request) =>
                await Body<ValueBody>(request) is { Value: { } value } body
                    ? await SetupAnswers.Applied(parts, setup, await setup.AccountAsync(plugin, value, body.Version, SetupResult.BadAirlineSite))
                    : SetupAnswers.Told(setup, parts.Apps, SetupResult.BadAirlineSite), Always: Own("site")) { Field = "value" };
            yield return new(id, "skip", RouteMethod.Post, async (HttpRequest request) =>
                await SetupAnswers.Applied(parts, setup, await setup.SkipAsync(plugin, (await Body<SkipBody>(request))?.Version)), Always: Own("skip"));
            yield return new(id, "bookForMe", RouteMethod.Post, SetupAnswers.Switch(parts, setup, (on, shown) => setup.SwitchAsync(plugin, SettingUse.Book, on, shown)),
                Always: Own("bookForMe")) { Field = "on" };
        }
    }
}
