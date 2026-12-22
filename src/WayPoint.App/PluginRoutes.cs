using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using WayPoint.Core.Plugins;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>The plugins, how each stands and what is set, for the page to draw. No route adds, starts or runs a plugin.</summary>
internal static class PluginRoutes
{
    /// <summary>The folder of the pilot's own aircraft profiles, in the place of a plugin's id and of a shape no id has.</summary>
    internal const string OwnFolder = "aircraft.own", OpenKey = "open";

    /// <param name="Key">What is set of the plugin in the path.</param>
    /// <param name="Version">What the page showed when it was pressed, as the catalogue gave it.</param>
    private sealed record SettingBody(string? Key, JsonElement? Value, string? Version);

    public static void Map(WebApplication app, PluginRegistry plugins, IPluginFacts? facts, OwnAircraft? own)
    {
        IResult Now(HttpContext context)
        {
            var here = WebServer.FromThisPc(context);
            return Results.Json(PluginCatalogue.Of(plugins, facts, route => MayUse(app, route, here), own?.Look()), Snapshot.Json);
        }
        app.MapGet("/api/plugins", Now);
        // For what has no route from before: in this version the pilot's own aircraft profiles alone. The key is looked up at the plugin in the path only.
        WebServer.PcOnlyRoute(app.MapPost("/api/plugins/{id}/settings", async (string id, HttpContext context) =>
        {
            if (await WebServer.Body<SettingBody>(context.Request) is not { Key: { } key } body) return BadRequest();
            if (own is null) return Unknown();
            if ((id, key) is (OwnFolder, OpenKey))
                return own.OpenFolder() ? Now(context) : WebServer.Refused(503, "folder-not-opened", "Windows could not open the folder.");
            if (key != PluginCatalogue.UseKey) return Unknown();
            if (body.Value is not { ValueKind: JsonValueKind.True or JsonValueKind.False } value) return BadRequest();
            return await own.SwitchAsync(id, value.GetBoolean(), body.Version) switch
            {
                OwnAnswer.Ok => Now(context),
                OwnAnswer.Unknown => Unknown(),
                OwnAnswer.Changed => WebServer.Refused(409, "profile-changed", "That file has changed since this page showed it. Nothing was switched: press Read again."),
                OwnAnswer.TooMuch => WebServer.Refused(409, "too-many-variables", "Your profiles together ask for more values than wayPoint reads from the sim. Nothing was switched."),
                _ => WebServer.Refused(503, "settings-unavailable", "wayPoint can't save your setup. Nothing was changed."),
            };
        }).WithMetadata(new OpensWindow()), "Your own aircraft profiles are changed on the PC.");
    }

    private static IResult BadRequest() => WebServer.Refused(400, "bad-request", "wayPoint didn't understand that. Nothing was changed.");

    private static IResult Unknown() => WebServer.Refused(400, "unknown-setting", "wayPoint has no such setting there. Nothing was changed.");

    /// <summary>From the route's own guard, so that the page is told what the route will do.</summary>
    private static bool MayUse(IEndpointRouteBuilder app, string route, bool here) =>
        app.DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().FirstOrDefault(e => e.RoutePattern.RawText == route) is { } endpoint
        && (here || endpoint.Metadata.GetMetadata<WebServer.PcOnly>() is null);
}
