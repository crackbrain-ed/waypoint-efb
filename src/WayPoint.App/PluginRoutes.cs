using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WayPoint.Core.Plugins;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>The plugins and how each stands, for the page to draw. Reading only: no route adds, starts or changes a plugin.</summary>
internal static class PluginRoutes
{
    public static void Map(WebApplication app, PluginRegistry plugins) =>
        app.MapGet("/api/plugins", () => Results.Json(PluginCatalogue.Of(plugins), Snapshot.Json));
}
