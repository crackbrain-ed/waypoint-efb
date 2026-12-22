using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using WayPoint.Core.Plugins;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>The plugins, how each stands and what is set, for the page to draw. Reading only: no route adds, starts or changes a plugin.</summary>
internal static class PluginRoutes
{
    public static void Map(WebApplication app, PluginRegistry plugins, IPluginFacts? facts) =>
        app.MapGet("/api/plugins", (HttpContext context) =>
        {
            var here = WebServer.FromThisPc(context);
            return Results.Json(PluginCatalogue.Of(plugins, facts, route => MayUse(app, route, here)), Snapshot.Json);
        });

    /// <summary>From the route's own guard, so that the page is told what the route will do.</summary>
    private static bool MayUse(IEndpointRouteBuilder app, string route, bool here) =>
        app.DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().FirstOrDefault(e => e.RoutePattern.RawText == route) is { } endpoint
        && (here || endpoint.Metadata.GetMetadata<WebServer.PcOnly>() is null);
}
