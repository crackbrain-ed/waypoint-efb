using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>What wayPoint does behind a plugin's path, by the key the plugin declares it with.</summary>
/// <param name="Method">The one it is for: only what is posted is asked for its Origin, so a declaration can't make it another.</param>
/// <param name="ThisPcOnly">Kept to this PC whatever the plugin declares.</param>
internal sealed record CoreRoute(string Plugin, string Key, RouteMethod Method, Delegate Run, bool ThisPcOnly = false);

/// <summary>
/// The plugins, how each stands and what is set, for the page to draw: no route adds, starts or changes a plugin. And the paths the
/// plugins declare: every guard before them is wayPoint's own.
/// </summary>
internal static class PluginRoutes
{
    public static void Map(WebApplication app, PluginRegistry plugins, IPluginFacts? facts) =>
        app.MapGet("/api/plugins", (HttpContext context) =>
        {
            var here = WebServer.FromThisPc(context);
            return Results.Json(PluginCatalogue.Of(plugins, facts, route => MayUse(app, route, here)), Snapshot.Json);
        });

    /// <summary>
    /// Each declared path, once wayPoint's own stand: one that could be taken for a path there is already is left out. The address,
    /// the Origin and the PIN are asked before any route.
    /// </summary>
    public static void MapDeclared(IEndpointRouteBuilder app, PluginRegistry plugins, IReadOnlyList<CoreRoute> known, Action<string>? log)
    {
        var taken = app.DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().Select(e => e.RoutePattern.RawText).OfType<string>().Select(StepsOf).ToList();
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
                var mapped = route.Method == RouteMethod.Get ? app.MapGet(route.Path, core!.Run) : app.MapPost(route.Path, core!.Run);
                if (core.ThisPcOnly || route.OnThePc is not null) WebServer.PcOnlyRoute(mapped, route.OnThePc ?? "This is changed on the PC.");
                mapped.AddEndpointFilter(async (context, next) =>
                    plugin.Failed is null ? await next(context) : WebServer.Failure(409, "not-in-use", plugin.Trouble!));
            }
        // What a plugin that was refused would have declared is not known: a path nobody has may be one of its own.
        if (AnyRefused(plugins)) app.MapFallback("/api/{**path}", OfARefusedOne);
    }

    /// <summary>What it declared is not known.</summary>
    public static bool AnyRefused(PluginRegistry plugins) => plugins.All.Any(p => p.Manifest is null);

    public static IResult OfARefusedOne() => WebServer.Failure(404, "not-in-use", "That belongs to a plugin that is not in use.");

    private static string[] StepsOf(string path) => path.Trim('/').Split('/');

    /// <summary>Whether one address could be both. A step in braces stands for any.</summary>
    private static bool Meet(string[] a, string[] b) => a.Length == b.Length
        && a.Zip(b).All(s => s.First.StartsWith('{') || s.Second.StartsWith('{') || s.First.Equals(s.Second, StringComparison.OrdinalIgnoreCase));

    /// <summary>From the route's own guard, so that the page is told what the route will do.</summary>
    private static bool MayUse(IEndpointRouteBuilder app, string route, bool here) =>
        app.DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().FirstOrDefault(e => e.RoutePattern.RawText == route) is { } endpoint
        && (here || endpoint.Metadata.GetMetadata<WebServer.PcOnly>() is null);
}
