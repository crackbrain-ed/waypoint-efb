using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>
/// Settings, Notifications: where they appear, whether the sim can show a card now, and "Send a test". For the PC alone, and behind the lock.
/// The test reads nothing of its request, its words are wayPoint's own, and no answer names a path.
/// </summary>
internal static class NotifyRoutes
{
    private const string OnThePc = "Where the notifications appear is changed on the PC.";

    private sealed record WhereBody(string? Where, string? Version);

    public static void Map(WebApplication app, WebServer.WebParts parts, SetupService setup, Func<SetupResult, IResult> told)
    {
        WebServer.PcOnlyRoute(app.MapPost("/api/setup/notifications/where", async (HttpRequest request) =>
            await WebServer.Body<WhereBody>(request) is { } body && NotifyWhereText.Of(body.Where) is { } where
                ? told(await setup.NotifyWhereAsync(where, body.Version)) : WebServer.Refused(400, "bad-request", "wayPoint doesn't know that place. Nothing was changed.")), OnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/setup/notifications/test", async () =>
        {
            if (parts.NotifyTest?.Invoke() is not { } test) return WebServer.Refused(503, "test-not-sent", "wayPoint can't send a test now. Nothing was sent.");
            return await test switch
            {
                null => WebServer.Refused(409, "test-too-soon", "The last test was a moment ago. Press again in a few seconds."),
                { Windows: false, Sim: false } => WebServer.Refused(503, "test-not-sent", "Windows didn't take the test. Nothing was sent."),
                var went => Results.Json(went, Snapshot.Json),
            };
        }), "A test of the notifications is sent on the PC.");
        if (parts.Tablet is not { } tablet) return;
        WebServer.PcOnlyRoute(app.MapGet("/api/setup/notifications/sim", () =>
        {
            var (loaded, alive, settled) = parts.Cards?.State ?? default;
            var now = SimPlaces.Of(tablet.View().State, tablet.SimRuns, loaded, alive, settled);
            return Results.Json(new { state = System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(now.ToString()) }, Snapshot.Json);
        }), OnThePc);
    }
}
