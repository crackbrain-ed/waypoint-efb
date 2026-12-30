using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using WayPoint.Core.Lock;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>Marks the endpoints the gate lets through while locked.</summary>
public sealed class OpenWhileLocked;

/// <summary>The lock and the PIN settings. Everything not marked <see cref="OpenWhileLocked"/> is behind the gate.</summary>
public static class LockRoutes
{
    public const string TokenHeader = "X-WayPoint-Token";
    public const string TokenItem = "wp-token";
    public const string DeviceCookie = "wp_device";
    private static readonly TimeSpan CookieLife = TimeSpan.FromDays(30);

    private sealed record UnlockBody(string? Pin);
    private sealed record SetBody(string? Pin, string? Current);
    private sealed record RemoveBody(string? Current);
    private sealed record MinutesBody(int? Minutes);

    public static string? TokenOf(HttpContext context) =>
        context.Items.TryGetValue(TokenItem, out var kept) ? kept as string : null;

    /// <summary>The header everywhere; on the socket, the second of the subprotocols (<c>waypoint</c>, token).</summary>
    public static string? ReadToken(HttpRequest request, WebServer.Where where = WebServer.Where.Pc)
    {
        if (request.Path == "/ws")
        {
            var offered = request.Headers.SecWebSocketProtocol.ToString().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (offered.Length == 2 && offered[0] == "waypoint") return offered[1];
            return where == WebServer.Where.Device && request.Cookies[DeviceCookie] is { Length: > 0 } socketCookie ? socketCookie : null;
        }
        var header = request.Headers[TokenHeader].ToString();
        if (header.Length > 0) return header;
        // Only the phone listener reads the cookie, which the page can't touch.
        return where == WebServer.Where.Device && request.Cookies[DeviceCookie] is { Length: > 0 } cookie ? cookie : null;
    }

    public static void Gate(WebApplication app, PinLock pin, WebServer.Where where = WebServer.Where.Pc) =>
        app.Use(async (context, next) =>
        {
            var token = ReadToken(context.Request, where);
            context.Items[TokenItem] = token;
            var allowed = where == WebServer.Where.Device ? pin.AllowsDevice(token) : pin.Allows(token);
            if (context.GetEndpoint()?.Metadata.GetMetadata<OpenWhileLocked>() is null && !allowed)
            {
                await WebServer.Error(context, 401, "locked", "wayPoint is locked. Enter the PIN.");
                return;
            }
            await next();
        });

    /// <param name="wallpaper">The picture the pages show now; a locked page is told a shipped one only.</param>
    public static void Map(WebApplication app, PinLock pin, Func<WallpaperView?> wallpaper, WebServer.Where where = WebServer.Where.Pc)
    {
        var here = where == WebServer.Where.Device ? "device" : "pc";
        var device = where == WebServer.Where.Device;
        object Settings() => new { pinSet = pin.PinSet, lockAfterMinutes = pin.LockAfterMinutes };
        string Peer(HttpContext context) =>
            context.Connection.RemoteIpAddress is { } from ? (from.IsIPv4MappedToIPv6 ? from.MapToIPv4() : from).ToString() : "unknown";
        LockStatus StatusOf(HttpContext context) => device ? pin.DeviceStatus(TokenOf(context), Peer(context)) : pin.Status(TokenOf(context));
        void Forget(HttpContext context) => context.Response.Cookies.Append(DeviceCookie, "", new CookieOptions
            { HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = TimeSpan.Zero });

        app.MapGet("/api/lock", (HttpContext context) =>
            {
                var status = StatusOf(context);
                // A cookie that no longer opens anything is cleared.
                if (device && status.Locked && context.Request.Cookies.ContainsKey(DeviceCookie)) Forget(context);
                return Results.Json(Status(status, wallpaper(), here));
            })
            .WithMetadata(new OpenWhileLocked());
        app.MapPost("/api/lock/unlock", async (HttpRequest request, HttpContext context) =>
        {
            var pinText = (await WebServer.Body<UnlockBody>(request))?.Pin;
            var answer = device ? await pin.UnlockDeviceAsync(pinText, Peer(context)) : await pin.UnlockAsync(pinText);
            if (answer.Result != PinResult.Ok) return Refusal(answer, saving: false);
            if (device)
                context.Response.Cookies.Append(DeviceCookie, answer.Token!, new CookieOptions
                    { HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = CookieLife });
            return Results.Json(new { token = answer.Token });
        }).WithMetadata(new OpenWhileLocked());
        app.MapPost("/api/lock/input", (HttpContext context) =>
        {
            // A device session has no idle time to renew.
            if (!device) pin.Input(TokenOf(context));
            return Results.Json(Status(StatusOf(context), wallpaper(), here));
        });
        app.MapPost("/api/lock/now", (HttpContext context) =>
        {
            if (!pin.PinSet) return Refusal(new PinAnswer(PinResult.NoPin), saving: false);
            if (device)
            {
                pin.EndDevice(TokenOf(context));
                Forget(context);
            }
            else pin.Lock(TokenOf(context));
            return Results.Json(Status(StatusOf(context), wallpaper(), here));
        });
        app.MapGet("/api/settings/pin", () => Results.Json(Settings()));
        WebServer.PcOnlyRoute(app.MapPost("/api/settings/pin", async (HttpRequest request, HttpContext context) =>
        {
            var body = await WebServer.Body<SetBody>(request);
            var answer = await pin.SetAsync(body?.Pin, body?.Current, TokenOf(context));
            return answer.Result == PinResult.Ok
                ? Results.Json(new { pinSet = pin.PinSet, lockAfterMinutes = pin.LockAfterMinutes, token = answer.Token })
                : Refusal(answer, saving: true);
        }), PinOnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/settings/pin/remove", async (HttpRequest request) =>
        {
            var answer = await pin.RemoveAsync((await WebServer.Body<RemoveBody>(request))?.Current);
            return answer.Result == PinResult.Ok ? Results.Json(Settings()) : Refusal(answer, saving: true);
        }), PinOnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/settings/lock-after", async (HttpRequest request, HttpContext context) =>
        {
            var result = (await WebServer.Body<MinutesBody>(request))?.Minutes is { } minutes ? pin.SetLockAfter(minutes, TokenOf(context)) : PinResult.BadMinutes;
            return result == PinResult.Ok ? Results.Json(Settings()) : Refusal(new PinAnswer(result), saving: true);
        }), PinOnThePc);
    }

    private const string PinOnThePc = "The PIN is changed on the PC.";

    private sealed record LockAnswer(bool Locked, bool PinSet, int WaitSeconds, int AsksWaiting, string Here)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public WallpaperView? Wallpaper { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int MessagesWaiting { get; init; }
    }

    /// <summary>An own picture is neither shown nor hinted at, locked or not.</summary>
    private static LockAnswer Status(LockStatus s, WallpaperView? shown, string here) =>
        new(s.Locked, s.PinSet, s.WaitSeconds, s.AsksWaiting, here) { Wallpaper = shown is { Own: false } ? shown : null, MessagesWaiting = s.MessagesWaiting };

    private static IResult Refusal(PinAnswer answer, bool saving)
    {
        var (status, code, message) = answer.Result switch
        {
            PinResult.BadPin => (400, "bad-pin", "Use 4 to 8 digits."),
            PinResult.WrongPin => (403, "wrong-pin", "Wrong PIN."),
            PinResult.Waiting => (429, "pin-wait", $"Wait {answer.WaitSeconds} s, then try again."),
            PinResult.NoPin => (409, "no-pin", "No PIN is set."),
            PinResult.BadMinutes => (400, "bad-minutes", "Choose one of the times in the list."),
            _ when saving => (503, "pin-unavailable", "wayPoint can't save the PIN. Nothing was changed."),
            _ => (503, "pin-unavailable", "wayPoint can't read the PIN. Use Remove PIN in the tray menu."),
        };
        return Results.Json(new { error = new { code, message }, waitSeconds = answer.WaitSeconds }, statusCode: status);
    }
}
