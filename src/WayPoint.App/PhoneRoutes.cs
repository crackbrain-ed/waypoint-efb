using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WayPoint.Core.Lock;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>The phone and tablet switch. The view is for anyone unlocked; the changes are for this PC only.</summary>
public static class PhoneRoutes
{
    private sealed record SwitchBody(bool? On, string? Address);

    private const string OnThePc = "Phone and tablet access is turned on and off on the PC.";

    public static void Map(WebApplication app, PhoneAccess phone, PinLock pin, WebServer.Where where)
    {
        var here = where == WebServer.Where.Device ? "device" : "pc";
        app.MapGet("/api/settings/phone", () => Results.Json(phone.View(here), Snapshot.Json));
        WebServer.PcOnlyRoute(app.MapPost("/api/settings/phone", async (HttpRequest request) =>
        {
            if (await WebServer.Body<SwitchBody>(request) is not { On: { } on } body)
                return WebServer.Refused(400, "bad-body", "wayPoint didn't understand that. Nothing was changed.");
            if (!on)
            {
                await phone.TurnOffAsync();
                return Results.Json(phone.View(here), Snapshot.Json);
            }
            var answer = await phone.TurnOnAsync(body.Address);
            if (answer.Refusal is { } refusal)
                return Results.Json(new { error = new { code = refusal.Code, message = refusal.Message }, fix = refusal.Fix },
                    Snapshot.Json, statusCode: refusal.Status);
            return Results.Json(phone.View(here), Snapshot.Json);
        }), OnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/settings/phone/sign-out", () => Results.Json(phone.SignOut(), Snapshot.Json)), OnThePc);
    }
}
