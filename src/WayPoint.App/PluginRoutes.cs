using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WayPoint.Core;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>What wayPoint does behind a plugin's path, by the key the plugin declares it with.</summary>
/// <param name="Method">The one it is for: only what is posted is asked for its Origin, so a declaration can't make it another.</param>
/// <param name="ThisPcOnly">Kept to this PC whatever the plugin declares.</param>
/// <param name="OpensWindow">It can open a window on the PC: the tablet's page asks first.</param>
/// <param name="Always">The path as it was built in, for what must work also while the plugin is refused or has failed. Null: only while it is in use.</param>
internal sealed record CoreRoute(string Plugin, string Key, RouteMethod Method, Delegate Run, bool ThisPcOnly = false, bool OpensWindow = false, PluginRoute? Always = null)
{
    /// <summary>The field of the body that takes the value, for a path that saves a setting.</summary>
    public string? Field { get; init; }

    /// <summary>It only changes what is saved, so it also works while the plugin is switched off.</summary>
    public bool Saves { get; init; }

    /// <summary>For this id of the path it works also while the plugin is not in use: what it does there is another plugin's. Null: never.</summary>
    public Func<string, Task<bool>>? AnotherDoes { get; init; }

    /// <summary>What else such a body holds.</summary>
    public System.Collections.Immutable.ImmutableDictionary<string, string>? With { get; init; }
}

/// <summary>
/// The plugins, how each stands and what is set, for the page to draw: no route adds, starts or runs a plugin. And the paths the
/// plugins declare: every guard before them is wayPoint's own.
/// </summary>
internal static class PluginRoutes
{
    /// <summary>The folder of the pilot's own aircraft profiles, in the place of a plugin's id and of a shape no id has.</summary>
    internal const string OwnFolder = "aircraft.own", OpenKey = "open";

    /// <param name="Key">What is set of the plugin in the path.</param>
    /// <param name="Version">What the page showed when it was pressed, as the catalogue gave it.</param>
    private sealed record SettingBody(string? Key, JsonElement? Value, string? Version);

    public static void Map(WebApplication app, PluginRegistry plugins, IPluginFacts? facts, OwnAircraft? own, WebServer.WebParts? parts = null, IReadOnlyList<CoreRoute>? routes = null)
    {
        IResult Now(HttpContext context)
        {
            var here = WebServer.FromThisPc(context);
            // The running server's own list: a map's builds every route anew each time it is asked, which took over a second for one answer.
            var paths = context.RequestServices.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToLookup(e => e.RoutePattern.RawText);
            // Asked for by name: a page of an earlier wayPoint gets the answer it knows, with no switch it would draw wrongly.
            var page = context.Request.Method == HttpMethods.Get && context.Request.Query["with"] == "page";
            var shown = PluginCatalogue.Of(plugins, facts, route => MayUse(paths, route, here), own?.Look(), switches: page);
            if (page)
                shown = shown with { Page = CataloguePage.Of(plugins, parts is null ? null : [.. RealFlightRoutes.Kept(parts, route => MayUse(paths, route, here))]) };
            return Results.Json(shown, Snapshot.Json);
        }
        app.MapGet("/api/plugins", Now);
        // For what has no route of its own: a plugin's settings, and the pilot's own aircraft profiles. The key is looked up at the plugin in the path only.
        WebServer.PcOnlyRoute(app.MapPost("/api/plugins/{id}/settings", async (string id, HttpContext context) =>
        {
            if (await WebServer.Body<SettingBody>(context.Request) is not { Key: { } key } body) return BadRequest();
            // Whether a plugin is used at all, also one that has failed. A program has its tick for that, and no second switch here.
            if (key == PluginCatalogue.UseKey && plugins.Find(id) is { } used)
            {
                if (parts?.Setup is not { } held || used.Manifest is not { Kind: not PluginKind.App } switched) return Unknown();
                return body.Value is { ValueKind: JsonValueKind.True or JsonValueKind.False } on
                    ? await SetupAnswers.Applied(parts, held, await held.UsePluginAsync(switched, on.GetBoolean(), body.Version)) : BadRequest();
            }
            if (parts?.Setup is { } setup && plugins.Find(id)?.Manifest is { } plugin && plugin.Settings.Find(s => s.Key == key) is { Saved: not null } setting)
            {
                if (PluginFacts.RouteOf(plugin, setting.SavedBy, routes ?? []) is not null) return Unknown();
                if (setting.Kind == SettingKind.Secret)
                {
                    // Without a value it is taken away; what is no text is neither.
                    if (setting.ShowsEnding || body.Value is not (null or { ValueKind: JsonValueKind.Null or JsonValueKind.String })) return Unknown();
                    return await SetupAnswers.Applied(parts, setup, await setup.KeyAsync(plugin, setting, body.Value?.GetString(), body.Version));
                }
                object? given = body.Value switch
                {
                    { ValueKind: JsonValueKind.True } => true, { ValueKind: JsonValueKind.False } => false, { ValueKind: JsonValueKind.String } text => text.GetString(),
                    { ValueKind: JsonValueKind.Number } number when number.TryGetInt32(out var whole) => whole, _ => null,
                };
                return await SetupAnswers.Applied(parts, setup, await setup.SaveAsync(plugin, setting, given, body.Version));
            }
            if (own is null) return Unknown();
            if ((id, key) is (OwnFolder, OpenKey))
                return own.OpenFolder() ? Now(context) : WebServer.Refused(503, "folder-not-opened", $"Windows didn't open the folder. It is in wayPoint's data folder as {OwnProfiles.FolderName}.");
            if (key != PluginCatalogue.UseKey) return Unknown();
            if (body.Value is not { ValueKind: JsonValueKind.True or JsonValueKind.False } value) return BadRequest();
            return await own.SwitchAsync(id, value.GetBoolean(), body.Version) switch
            {
                OwnAnswer.Ok => Now(context),
                OwnAnswer.Unknown => Unknown(),
                OwnAnswer.Changed => WebServer.Refused(409, "profile-changed", "That file has changed since this page showed it. Nothing was switched: press Check again."),
                OwnAnswer.TooMuch => WebServer.Refused(409, "too-many-variables", "Your profiles together ask for more values than wayPoint reads from the sim. Nothing was switched."),
                _ => WebServer.Refused(503, "settings-unavailable", parts?.Setup?.NotSaved ?? Words.SetupNotSaved),
            };
        }).WithMetadata(new OpensWindow()), "Your own aircraft profiles are changed on the PC.");
    }

    private static IResult BadRequest() => WebServer.Refused(400, "bad-request", Words.NotUnderstood);

    private static IResult Unknown() => WebServer.Refused(400, "unknown-setting", "wayPoint has no such setting there. Nothing was changed.");

    /// <summary>
    /// Each declared path, once wayPoint's own stand: one that could be taken for a path there is already is left out. The address,
    /// the Origin and the PIN are asked before any route.
    /// </summary>
    public static void MapDeclared(IEndpointRouteBuilder app, PluginRegistry plugins, IReadOnlyList<CoreRoute> known, Action<string>? log)
    {
        var taken = app.DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().Select(e => e.RoutePattern.RawText).OfType<string>().Select(StepsOf).ToList();
        List<CoreRoute> there = [];
        foreach (var plugin in plugins.All.Where(p => p.Manifest is not null))
            foreach (var route in plugin.Manifest!.Routes)
            {
                var steps = StepsOf(route.Path);
                var core = known.FirstOrDefault(k => k.Plugin == plugin.Id && k.Key == route.Key && k.Method == route.Method);
                var refused = core is null ? "wayPoint has nothing to do there" : taken.Any(t => Meet(t, steps)) ? "that path exists already" : null;
                if (refused is not null)
                {
                    log?.Invoke($"The route {route.Key} of plugin {plugin.Id} is not used: {refused}.");
                    continue;
                }
                taken.Add(steps);
                there.Add(core!);
                var mapped = Put(app, route, core!);
                if (core!.Always is null) mapped.AddEndpointFilter(async (context, next) =>
                    plugin.Failed is null && (plugin.Off is null || core.Field is not null || core.Saves)
                    || (core.AnotherDoes is { } does && context.HttpContext.GetRouteValue("id") is string id && await does(id)) ? await next(context) : WebServer.Failure(409, "not-in-use", plugin.NotUsed!));
            }
        foreach (var core in known.Where(k => k.Always is not null && !there.Contains(k)))
            if (!taken.Any(t => Meet(t, StepsOf(core.Always!.Path)))) Put(app, core.Always!, core);
        // What a plugin that was refused would have declared is not known: a path nobody has may be one of its own.
        if (AnyRefused(plugins)) app.MapFallback("/api/{**path}", OfARefusedOne);
    }

    private static RouteHandlerBuilder Put(IEndpointRouteBuilder app, PluginRoute route, CoreRoute core)
    {
        var mapped = route.Method == RouteMethod.Get ? app.MapGet(route.Path, core.Run) : app.MapPost(route.Path, core.Run);
        if (core.ThisPcOnly || route.OnThePc is not null) WebServer.PcOnlyRoute(mapped, route.OnThePc ?? "This is changed on the PC.");
        if (core.OpensWindow) mapped.WithMetadata(new OpensWindow());
        return mapped;
    }

    public const string NotInUse = "That belongs to a plugin that is not in use.";

    /// <summary>What it declared is not known.</summary>
    public static bool AnyRefused(PluginRegistry plugins) => plugins.All.Any(p => p.Manifest is null);

    public static IResult OfARefusedOne() => WebServer.Failure(404, "not-in-use", NotInUse);

    private static string[] StepsOf(string path) => path.Trim('/').Split('/');

    /// <summary>Whether one address could be both. A step in braces stands for any.</summary>
    private static bool Meet(string[] a, string[] b) => a.Length == b.Length
        && a.Zip(b).All(s => s.First.StartsWith('{') || s.Second.StartsWith('{') || s.First.Equals(s.Second, StringComparison.OrdinalIgnoreCase));

    /// <summary>From the route's own guard, so that the page is told what the route will do.</summary>
    private static bool MayUse(ILookup<string?, RouteEndpoint> paths, string route, bool here) =>
        paths[route].FirstOrDefault() is { } endpoint
        && (here || endpoint.Metadata.GetMetadata<WebServer.PcOnly>() is null);
}
