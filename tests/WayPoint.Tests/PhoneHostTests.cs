using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Lock;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class PhoneHostTests
{
    private static readonly string Pin = Pins.NewPin();
    private static readonly string Wrong = Different(Pin);
    private static string Different(string used) { string p; do p = Pins.NewPin(); while (p == used); return p; }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, string? token = null,
        object? body = null, string? cookie = null, Action<HttpRequestMessage>? change = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Add("X-WayPoint-Token", token);
        if (cookie is not null) request.Headers.Add("Cookie", cookie);
        if (body is not null) request.Content = JsonContent.Create(body);
        change?.Invoke(request);
        return await client.SendAsync(request);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using (response) return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<(Host Host, string Pc)> Started(bool withPin = true, string webRoot = "none", ISimSource? source = null)
    {
        var host = await Host.Start(source ?? new QuietSource(), webRoot, pin: withPin ? Pin : null);
        return (host, withPin ? await LockHostTests.Unlock(host, Pin) : "");
    }

    private static Task<HttpResponseMessage> TurnOn(Host host, string pc, string? address = null) =>
        Send(host.Http, HttpMethod.Post, "/api/settings/phone", pc, new { on = true, address });

    private static async Task<string> DeviceUnlock(HttpClient phone, string? pin = null)
    {
        var answer = await Json(await Send(phone, HttpMethod.Post, "/api/lock/unlock", null, new { pin = pin ?? Pin }));
        return answer.GetProperty("token").GetString()!;
    }

    private static TempFolder WebRoot()
    {
        var folder = new TempFolder();
        File.WriteAllText(Path.Combine(folder.Path, "index.html"), "<html>wayPoint</html>");
        File.WriteAllText(Path.Combine(folder.Path, "manifest.webmanifest"), """{"name":"wayPoint"}""");
        return folder;
    }

    internal static async Task<(Host Host, string Pc, HttpClient Phone, string Device)> Open()
    {
        var (host, pc) = await Started();
        Assert.Equal(HttpStatusCode.OK, (await TurnOn(host, pc)).StatusCode);
        var phone = host.PhoneClient();
        return (host, pc, phone, await DeviceUnlock(phone));
    }

    [Fact]
    public async Task The_switch_refuses_without_a_PIN_and_nothing_listens()
    {
        var (host, _) = await Started(withPin: false);
        await using var _h = host;
        using var response = await TurnOn(host, "");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("no-pin", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetString());
        Assert.Null(host.PhoneListener.Serving);
        Assert.False(host.Setup.Settings.PhoneAccess);
    }

    [Fact]
    public async Task Turning_on_serves_the_page_on_the_chosen_address()
    {
        using var web = WebRoot();
        var (host, pc) = await Started(webRoot: web.Path);
        await using var _h = host;
        var view = await Json(await TurnOn(host, pc));
        Assert.True(view.GetProperty("on").GetBoolean());
        Assert.True(view.GetProperty("listening").GetBoolean());
        Assert.Equal($"http://{host.PhoneListener.Serving!.Address}:{host.PhoneListener.Serving.Port}/", view.GetProperty("url").GetString());
        Assert.True(host.Setup.Settings.PhoneAccess);
        Assert.Equal("192.168.0.20", host.Setup.Settings.PhoneAddress);
        using var phone = host.PhoneClient();
        using var page = await phone.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("wayPoint", await page.Content.ReadAsStringAsync());
        var lockState = await Json(await phone.GetAsync("/api/lock"));
        Assert.Equal("device", lockState.GetProperty("here").GetString());
    }

    [Fact]
    public async Task Url_is_the_bound_address_exactly()
    {
        using var web = WebRoot();
        var (host, pc) = await Started(webRoot: web.Path);
        await using var _h = host;
        var view = await Json(await TurnOn(host, pc));
        var url = view.GetProperty("url").GetString()!;
        // The test host binds the loopback, not the saved 192.168.0.20: the string names what is bound.
        Assert.Equal($"http://{host.PhoneListener.Serving!.Address}:{host.PhoneListener.Serving.Port}/", url);
        Assert.DoesNotContain("192.168.0.20", url);
        Assert.Matches(@"^http://(\d{1,3}\.){3}\d{1,3}:\d+/$", url);
        Assert.Equal(host.PhoneListener.Serving.Port, view.GetProperty("port").GetInt32());
        Assert.False(view.GetProperty("cantTell").GetBoolean());
    }

    [Fact]
    public async Task Url_follows_what_is_bound_not_what_the_network_offers_now()
    {
        using var web = WebRoot();
        var (host, pc) = await Started(webRoot: web.Path);
        await using var _h = host;
        await TurnOn(host, pc);
        var bound = host.PhoneListener.Serving!;
        // The network offers another address B. The phone listener never reacts to a network change (PollNetwork is the VATSIM
        // poll), so the URL stays on what is bound, never on B or the saved address.
        host.Network.Nics.Add(new("Wi-Fi 2", System.Net.IPAddress.Parse("192.168.0.77"), true, false, false, true));
        var offered = host.Phone.View("pc");
        Assert.Equal($"http://{bound.Address}:{bound.Port}/", offered.Url);
        Assert.DoesNotContain("192.168.0.77", offered.Url);
        Assert.Contains(offered.Addresses, a => a.Address == "192.168.0.77");
        host.Network.Nics.Clear();
        var view = host.Phone.View("pc");
        Assert.Equal($"http://{host.PhoneListener.Serving!.Address}:{host.PhoneListener.Serving.Port}/", view.Url);
        Assert.True(view.CantTell);
    }

    [Fact]
    public async Task Without_an_address_the_card_cannot_tell_and_has_no_url()
    {
        var (host, _) = await Started();
        await using var _h = host;
        host.Network.Nics.Clear();
        await host.Setup.PhoneAccessAsync(true, null);
        await host.Phone.RestoreAsync();
        var view = host.Phone.View("pc");
        Assert.True(view.CantTell);
        Assert.Null(view.Url);
    }

    /// <summary>Every route new since 1.0.7 that a phone may use, with why. A route for this PC only stands nowhere here.</summary>
    private static readonly Dictionary<string, string> OpenToThePhone = new()
    {
        ["POST /api/closing/now"] = "Close the apps after Stop for tonight, which a phone shows too, like Keep them open; behind its PIN",
        ["POST /api/flights/{id}/go-on"] = "Go on with a flight more than 12 hours old, which a phone shows too, beside Stop for tonight",
        ["POST /api/flights/{id}/tonight"] = "Stop for tonight at the gate, which a phone shows too, like Stop Dispatch; it opens nothing and presses nothing",
        ["POST /api/flights/{id}/end-question/send"] = "Send it at the question of the end, which a phone shows too; it brings the tracker's window on the PC and presses nothing",
        ["POST /api/flights/{id}/end-question/no-report"] = "No report there, like Leave it out on the asks",
        ["POST /api/flights/{id}/end-question/later"] = "Later there, which folds the question and answers nothing",
        ["POST /api/flights/{id}/end-question/disconnect"] = "Disconnect now there, like Fly on from here with its disconnect",
        ["POST /api/flights/{id}/vpilot/stay"] = "Stay connected at the warning before the disconnect after parking, which a phone shows too; it only holds something back",
        ["POST /api/setup/vpilot/disconnect-after"] = "Disconnect after parking on the client's line of Flows, which a phone shows too; behind its PIN like every setting",
        ["POST /api/flights/{id}/end-correction"] = "This is not right on how a flight ended, which a phone shows too; it changes words and counts and starts nothing",
        ["POST /api/flights/{id}/end-correction/undo"] = "Take it back there",
        ["POST /api/events/read"] = "Check again for VATSIM's events, in the panel a phone shows too",
        ["POST /api/simbrief/profiles/read"] = "Check again for SimBrief's profiles, beside the list a phone shows too",
        ["POST /api/airline/events/read"] = "Check again for the airline's events, as the flights are read from a phone",
        ["POST /api/flights/{id}/report/send"] = "Send it on the debrief, which a phone shows too, like Leave it to me; it presses by the rules of the handling alone",
        ["POST /api/flights/{id}/report/sent"] = "It's sent on Fly's reminder, which a phone shows too; it only ends that line",
        ["POST /api/airline/notices"] = "Open the NOTAMs on Fly, which a phone shows too; it shows the airline's window on the PC and does nothing in it",
        ["POST /api/airline/jumpseat"] = "The press stands in Fly's row, which a phone shows too, like Dispatch; it works in a window on the PC",
        ["GET /api/report/facts"] = "What a report adds, which the phone's own sheet shows; nothing personal is in it",
        ["GET /api/plugins"] = "The plugins and how each stands, which the Plugins section shows on a phone too; read only, behind its PIN like the setup",
        ["GET /api/insights/approaches"] = "The approach view of Insights, which a phone shows too; the pilot's own flights, read only",
        ["GET /api/insights/answer/{id}"] = "The page of an answer in Insights, which a phone shows too; the pilot's own flights, read only",
        ["GET /api/insights/answers"] = "The answers of Insights for another type, which a phone shows too; the pilot's own flights, read only",
        ["GET /api/insights/flight/{id}"] = "The page of a flight in Insights, which a phone shows too; a flight of the pilot's own book, read only",
        ["GET /api/insights/flight/{id}/moments"] = "The minutes on the page of a flight, which a phone shows too; a flight of the pilot's own book without its positions, read only",
        ["GET /api/insights/set"] = "The flights behind a number in Insights, which a phone shows too; the ids of the pilot's own flights, read only",
        ["POST /api/insights/answer/{id}/seen"] = "Opening an answer on a phone counts for the whole book; it keeps the time of it and changes nothing else",
        ["POST /api/page/fault"] = "A part of the page that can't be drawn, which can be so on a phone alone; it writes one line of names into wayPoint's log",
        ["POST /api/setup/briefing"] = "Text or Figures at the top of More on the flight page, which a phone shows too; behind its PIN like every setting",
        ["POST /api/report/crash/seen"] = "Report it and Not now on Fly, which a phone shows too",
        ["POST /api/flights/{id}/booking/none"] = "No booking there at the booking, which a phone shows too, like Try again; it opens nothing and presses nothing",
        ["POST /api/flights/{id}/booking/again"] = "Book again, where the booking is gone, which a phone shows too, like Try again; the look and the one press are in a window on the PC",
        ["POST /api/flights/{id}/booking/fly"] = "Fly this booking, where the booking is another one now; it looks once more and starts that flight, and books nothing",
        ["POST /api/flights/{id}/filing/again"] = "File it again, where the plan is no longer on the network, which a phone shows too; the look and the one press are in a window on the PC",
        ["POST /api/flights/{id}/filing/without"] = "Go on without it, at the same question; it passes over the filing, opens nothing and presses nothing",
        ["POST /api/flights/{id}/booking/without"] = "Go on without a booking, or without the tracker where the booking is another one; it closes the question, opens nothing and presses nothing",
        ["POST /api/found/look"] = "Look again at the question before a flight, which a phone shows too, like Dispatch; the reading works in a window on the PC",
        ["POST /api/found/back"] = "The same look when the page is in front again after Open bookings",
        ["POST /api/found/fly"] = "Fly this booking at that question; it starts the flight as Dispatch does, and books nothing",
        ["POST /api/found/not-its-plan"] = "Not this plan at that question; it opens nothing and presses nothing",
        ["POST /api/found/other"] = "Another flight at that question; it opens nothing and changes no booking",
        ["POST /api/found/go-on"] = "Go on at that question; it starts the flight as Dispatch does, and books nothing before a look",
        ["POST /api/found/sign-in"] = "Sign in at that question; it shows the airline's window on the PC, like Sign in on Fly",
        ["POST /api/found/leave"] = "Fly without the airline at that question; it opens nothing",
        ["POST /api/flights/{id}/going/{press}"] = "Going back or to another airport on the flight page, which a phone shows too; it changes what is shown, and files, books and presses nothing",
        ["POST /api/flights/{id}/hung/{press}"] = "Whether MSFS crashed, asked on the flight page, which a phone shows too; it interrupts the flight as a closing of MSFS does, and answers one silence only.",
        ["POST /api/airline/switch"] = "The airline's pick list on Account and Fly, which a phone shows too; it works in a window on the PC, like the jumpseat",
        ["POST /api/flights/{id}/emergency/{turn}"] = "Emergency and End emergency under More, which a phone has too; it sends nothing and holds everything that would",
        ["POST /api/apps/updates/later"] = "Not now at the line about newer versions of your apps on Fly, which a phone shows too; it hides that line and changes nothing else",
    };

    /// <summary>The routes open to the phone in 1.0.7. Nothing is added here.</summary>
    private static readonly string[] OpenIn107 =
    [
        "ANY /ws", "GET /api/airline/lists", "GET /api/airports", "GET /api/airports/names", "GET /api/events", "GET /api/flights/{id}/debrief",
        "GET /api/history", "GET /api/insights", "GET /api/lock", "GET /api/settings/phone", "GET /api/settings/pin", "GET /api/setup",
        "GET /api/simbrief/profiles", "GET /api/state", "GET /api/wallpapers/{id}", "GET /api/wallpapers/{id}/thumb", "POST /api/airline/aircraft",
        "POST /api/airline/choose", "POST /api/airline/open", "POST /api/airline/read", "POST /api/airline/show", "POST /api/closing/keep", "POST /api/flights",
        "POST /api/flights/{id}/asks/{ask}/done", "POST /api/flights/{id}/asks/{ask}/skip", "POST /api/flights/{id}/away/{press}",
        "POST /api/flights/{id}/booking/retry", "POST /api/flights/{id}/cancel", "POST /api/flights/{id}/done", "POST /api/flights/{id}/end",
        "POST /api/flights/{id}/end-now", "POST /api/flights/{id}/filing/open", "POST /api/flights/{id}/filing/read", "POST /api/flights/{id}/messages/clear",
        "POST /api/flights/{id}/network/track", "POST /api/flights/{id}/next", "POST /api/flights/{id}/pegasus/leave", "POST /api/flights/{id}/pegasus/open",
        "POST /api/flights/{id}/plan/browser", "POST /api/flights/{id}/plan/open", "POST /api/flights/{id}/plan/read", "POST /api/flights/{id}/plan/use",
        "POST /api/flights/{id}/plan/use-airports", "POST /api/flights/{id}/real/compare", "POST /api/flights/{id}/resume",
        "POST /api/flights/{id}/starting/anyway", "POST /api/flights/{id}/starting/rest", "POST /api/flights/{id}/starting/retry",
        "POST /api/flights/{id}/vpilot/again", "POST /api/flights/{id}/vpilot/anyway", "POST /api/flights/{id}/vpilot/stop", "POST /api/history/bring-in",
        "POST /api/history/drop", "POST /api/history/read", "POST /api/history/remove", "POST /api/insights/goals", "POST /api/insights/mutes",
        "POST /api/insights/mutes/remove", "POST /api/lock/input", "POST /api/lock/now", "POST /api/lock/unlock", "POST /api/plan/check",
        "POST /api/sessions/{site}/sign-in", "POST /api/sessions/check", "POST /api/setup/airline", "POST /api/setup/airline/skip",
        "POST /api/setup/airline/window", "POST /api/setup/charts", "POST /api/setup/closing", "POST /api/setup/closing/tool", "POST /api/setup/done",
        "POST /api/setup/fr24-ceiling", "POST /api/setup/fr24/usage", "POST /api/setup/notifications", "POST /api/setup/pegasus",
        "POST /api/setup/pegasus/submit", "POST /api/setup/scenarios", "POST /api/setup/simbrief", "POST /api/setup/simbrief/browser",
        "POST /api/setup/simbrief/make", "POST /api/setup/simbrief/skip", "POST /api/setup/starting", "POST /api/setup/starting/tool", "POST /api/setup/tools",
        "POST /api/setup/vatsim", "POST /api/setup/vatsim/skip", "POST /api/setup/vatsim/window", "POST /api/setup/vpilot/connect", "POST /api/setup/wallpaper",
        "POST /api/setup/wallpapers/add", "POST /api/setup/wallpapers/remove",
    ];

    [Fact]
    public async Task Every_new_route_is_for_the_PC_only_or_named_as_open_to_the_phone()
    {
        var pc = new InventedPc();
        await using var host = await Host.Start(apps: pc.Parts, starting: pc.Starting);
        var open = host.OpenRoutes();
        Assert.Equal([], open.Except(OpenIn107).Except(OpenToThePhone.Keys).Order());
        // And none is named that is gone, or is for the PC only.
        Assert.Equal([], OpenToThePhone.Keys.Except(open));
    }

    [Fact]
    public async Task Every_gated_route_is_refused_on_the_phone_listener_without_a_session()
    {
        var (host, pc, phone, device) = await Open();
        await using var _h = host;
        var routes = host.Routes().Where(r => r.Pattern is not ("/api/lock" or "/api/lock/unlock") && r.Pattern.StartsWith("/api")).ToList();
        Assert.True(routes.Count > 40);
        var odd = new List<string>();
        foreach (var (pattern, methods) in routes)
            foreach (var method in methods.DefaultIfEmpty("GET"))
            {
                var path = System.Text.RegularExpressions.Regex.Replace(pattern, @"\{[^}]+\}", "x");
                using var none = await Send(phone, new HttpMethod(method), path, body: method == "POST" ? new { } : null);
                if (none.StatusCode != HttpStatusCode.Unauthorized) odd.Add($"{method} {path} {(int)none.StatusCode}");
                // A PC token is no session here either.
                using var wrongKind = await Send(phone, new HttpMethod(method), path, pc, method == "POST" ? new { } : null);
                if (wrongKind.StatusCode != HttpStatusCode.Unauthorized) odd.Add($"{method} {path} pc-token {(int)wrongKind.StatusCode}");
            }
        Assert.Empty(odd);
        Assert.NotEmpty(device);
    }

    [Fact]
    public async Task Unlocking_on_the_phone_sets_a_session_cookie_that_opens_the_api()
    {
        var (host, _) = await Started();
        await using var _h = host;
        await TurnOn(host, await LockHostTests.Unlock(host, Pin));
        using var phone = host.PhoneClient();
        using var response = await Send(phone, HttpMethod.Post, "/api/lock/unlock", body: new { pin = Pin });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = response.Headers.GetValues("Set-Cookie").Single();
        Assert.StartsWith("wp_device=", cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("max-age=2592000", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", cookie, StringComparison.OrdinalIgnoreCase);
        var pair = cookie.Split(';')[0];
        using var opened = await Send(phone, HttpMethod.Get, "/api/state", cookie: pair);
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        var status = await Json(await Send(phone, HttpMethod.Get, "/api/lock", cookie: pair));
        Assert.False(status.GetProperty("locked").GetBoolean());
        // A cookie that opens nothing is cleared.
        using var bad = await Send(phone, HttpMethod.Get, "/api/lock", cookie: "wp_device=nope");
        var cleared = bad.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains("max-age=0", cleared, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cleared, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cleared, StringComparison.OrdinalIgnoreCase);
        // The cookie is not read on the PC's listener.
        using var onPc = await Send(host.Http, HttpMethod.Get, "/api/state", cookie: pair);
        Assert.Equal(HttpStatusCode.Unauthorized, onPc.StatusCode);
    }

    [Fact]
    public async Task A_device_session_ends_after_30_days()
    {
        var (host, _, phone, device) = await Open();
        await using var _h = host;
        host.LockClock.Advance(TimeSpan.FromDays(29));
        using var still = await Send(phone, HttpMethod.Get, "/api/state", device);
        Assert.Equal(HttpStatusCode.OK, still.StatusCode);
        host.LockClock.Advance(TimeSpan.FromDays(2));
        using var gone = await Send(phone, HttpMethod.Get, "/api/state", device);
        Assert.Equal(HttpStatusCode.Unauthorized, gone.StatusCode);
    }

    [Fact]
    public async Task A_PC_token_does_not_open_the_phone_listener_and_a_device_token_not_the_PC()
    {
        var (host, pc, phone, device) = await Open();
        await using var _h = host;
        using var a = await Send(phone, HttpMethod.Get, "/api/state", pc);
        using var b = await Send(host.Http, HttpMethod.Get, "/api/state", device);
        using var c = await Send(phone, HttpMethod.Get, "/api/state", device);
        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.OK], [a.StatusCode, b.StatusCode, c.StatusCode]);
    }

    [Fact]
    public async Task Wrong_PINs_from_a_phone_wait_and_the_PC_does_not()
    {
        var (host, pc) = await Started();
        await using var _h = host;
        await TurnOn(host, pc);
        using var phone = host.PhoneClient();
        for (var i = 1; i <= 5; i++)
        {
            using var response = await Send(phone, HttpMethod.Post, "/api/lock/unlock", body: new { pin = Wrong });
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(i == 5 ? 60 : 0, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("waitSeconds").GetInt32());
        }
        using var waiting = await Send(phone, HttpMethod.Post, "/api/lock/unlock", body: new { pin = Pin });
        Assert.Equal(HttpStatusCode.TooManyRequests, waiting.StatusCode);
        Assert.Equal("pin-wait", (await waiting.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(60, (await Json(await phone.GetAsync("/api/lock"))).GetProperty("waitSeconds").GetInt32());
        // The PC is not delayed.
        Assert.NotEmpty(await LockHostTests.Unlock(host, Pin));
        host.LockClock.Advance(TimeSpan.FromSeconds(61));
        Assert.NotEmpty(await DeviceUnlock(phone));
    }

    [Fact]
    public async Task The_phone_listener_checks_host_and_origin()
    {
        var (host, _, phone, device) = await Open();
        await using var _h = host;
        using var foreignHost = await Send(phone, HttpMethod.Get, "/api/lock", change: r => r.Headers.Host = "evil.example:80");
        Assert.Equal(HttpStatusCode.Forbidden, foreignHost.StatusCode);
        Assert.Equal("host-refused", (await foreignHost.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetString());
        // The PC's own names are not this listener's.
        using var loopbackName = await Send(phone, HttpMethod.Get, "/api/lock", change: r => r.Headers.Host = $"localhost:{host.PhoneListener.Serving!.Port}");
        Assert.Equal(HttpStatusCode.Forbidden, loopbackName.StatusCode);

        using var foreignOrigin = await Send(phone, HttpMethod.Post, "/api/lock/now", device, change: r => { r.Headers.Remove("Origin"); r.Headers.Add("Origin", "http://evil.example"); });
        // A client that sends no Origin at all.
        using var bare = new HttpClient { BaseAddress = phone.BaseAddress };
        using var noOrigin = await Send(bare, HttpMethod.Post, "/api/lock/now", device);
        Assert.Equal([HttpStatusCode.Forbidden, HttpStatusCode.Forbidden], [foreignOrigin.StatusCode, noOrigin.StatusCode]);
        Assert.Equal("origin-refused", (await noOrigin.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetString());
        // A plain read needs none.
        using var read = await Send(bare, HttpMethod.Get, "/api/state", device);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        await Assert.ThrowsAsync<WebSocketException>(() => host.PhoneSocket(device, origin: null));
        await Assert.ThrowsAsync<WebSocketException>(() => host.PhoneSocket(device, origin: "http://evil.example"));
        using var open = await host.PhoneSocket(device);
        Assert.Equal(WebSocketState.Open, open.State);
    }

    [Fact]
    public async Task The_PIN_and_the_switch_are_changed_on_the_PC_only()
    {
        var (host, pc, phone, device) = await Open();
        await using var _h = host;
        var routes = new Dictionary<string, string>
        {
            ["/api/settings/pin"] = "The PIN is changed on the PC.",
            ["/api/settings/pin/remove"] = "The PIN is changed on the PC.",
            ["/api/settings/lock-after"] = "The PIN is changed on the PC.",
            ["/api/settings/phone"] = "Phone and tablet access is switched on and off on the PC.",
            ["/api/settings/phone/sign-out"] = "Phone and tablet access is switched on and off on the PC.",
            ["/api/setup/window"] = "Window settings are changed on the PC.",
            ["/api/setup/app-versions"] = "Whether wayPoint tells you about newer versions is changed on the PC.",
            ["/api/setup/left-off/seen"] = "The note about your settings file is closed on the PC.",
            ["/api/setup/closing/administrator"] = "Whether wayPoint closes apps that run as administrator is changed on the PC.",
            ["/api/setup/notifications/sound"] = "The sound of the notifications is changed on the PC.",
            ["/api/setup/notifications/where"] = "Where the notifications appear is changed on the PC.",
            ["/api/setup/notifications/test"] = "A test of the notifications is sent on the PC.",
            ["/api/setup/fr24"] = "The Flightradar24 key is changed on the PC.",
            ["/api/setup/fr24/remove"] = "The Flightradar24 key is changed on the PC.",
        };
        foreach (var (path, message) in routes)
        {
            using var response = await Send(phone, HttpMethod.Post, path, device, new { on = false, keepAwake = false, closeToTray = false, startWithWindows = true, current = Pin, pin = Wrong, minutes = 5 });
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            var error = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error");
            Assert.Equal(("pc-only", message), (error.GetProperty("code").GetString(), error.GetProperty("message").GetString()));
        }
        // Still on, still serving, the PIN unchanged; the GET is open to the phone.
        Assert.NotNull(host.PhoneListener.Serving);
        Assert.True(host.Lock.PinHeld);
        Assert.True(host.Setup.Settings is { KeepAwake: true, CloseToTray: true, StartWithWindows: false, AppVersions: true, Notifications: null or { Sound: true } });
        // One that is off is not switched on from there either.
        await host.Setup.AppVersionsAsync(false, host.Setup.Version);
        using (var on = await Send(phone, HttpMethod.Post, "/api/setup/app-versions", device, new { on = true, version = host.Setup.Version }))
            Assert.Equal(HttpStatusCode.Forbidden, on.StatusCode);
        Assert.False(host.Setup.Settings.AppVersions);
        using (var on = await Send(phone, HttpMethod.Post, "/api/setup/closing/administrator", device, new { on = true, version = host.Setup.Version }))
            Assert.Equal(HttpStatusCode.Forbidden, on.StatusCode);
        Assert.False(host.Setup.Settings.CloseAdministrators);
        var view = await Json(await Send(phone, HttpMethod.Get, "/api/settings/phone", device));
        Assert.Equal("device", view.GetProperty("here").GetString());
        Assert.NotEmpty(pc);
    }

    [Fact]
    public async Task Turning_off_closes_the_phone_listener_and_keeps_the_PC_one()
    {
        var (host, pc, phone, device) = await Open();
        await using var _h = host;
        var serving = host.PhoneListener.Serving!;
        using var phoneSocket = await host.PhoneSocket(device);
        using var pcSocket = new ClientWebSocket();
        pcSocket.Options.AddSubProtocol("waypoint");
        pcSocket.Options.AddSubProtocol(pc);
        await pcSocket.ConnectAsync(new Uri($"ws://{host.Address.Authority}/ws"), CancellationToken.None);
        await Host.Read(phoneSocket);
        await Host.Read(pcSocket);
        var view = await Json(await Send(host.Http, HttpMethod.Post, "/api/settings/phone", pc, new { on = false }));
        Assert.False(view.GetProperty("on").GetBoolean());
        Assert.False(view.GetProperty("listening").GetBoolean());
        Assert.False(host.Setup.Settings.PhoneAccess);
        await Assert.ThrowsAnyAsync<HttpRequestException>(async () =>
        {
            using var again = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            await again.GetAsync($"http://{serving}/");
        });
        // The phone's socket ends within 3 s; the PC's stays open.
        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var buffer = new byte[65536];
        try { while (phoneSocket.State == WebSocketState.Open) await phoneSocket.ReceiveAsync(buffer, wait.Token); }
        catch (WebSocketException) { }
        Assert.NotEqual(WebSocketState.Open, phoneSocket.State);
        Assert.Equal(WebSocketState.Open, pcSocket.State);
        Assert.Equal(HttpStatusCode.OK, (await host.Http.GetAsync("/api/lock")).StatusCode);
    }

    [Fact]
    public async Task Removing_the_PIN_closes_the_phone_listener_and_turns_the_switch_off()
    {
        var (host, pc, _, _) = await Open();
        await using (host)
        {
            using var removed = await Send(host.Http, HttpMethod.Post, "/api/settings/pin/remove", pc, new { current = Pin });
            Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
            await host.Phone.Settled;
            Assert.Null(host.PhoneListener.Serving);
            Assert.False(host.Setup.Settings.PhoneAccess);
        }
        // The tray's removal, after Windows confirmed.
        var (second, _) = await Started();
        await using (second)
        {
            await TurnOn(second, await LockHostTests.Unlock(second, Pin));
            Assert.True(second.Lock.RemoveConfirmed());
            await second.Phone.Settled;
            Assert.Null(second.PhoneListener.Serving);
            Assert.False(second.Setup.Settings.PhoneAccess);
        }
    }

    [Fact]
    public async Task A_PIN_removed_while_turning_on_leaves_it_off()
    {
        var (host, pc) = await Started();
        await using var _h = host;
        host.PhoneBuilding = _ => host.Lock.RemoveConfirmed();
        using var response = await TurnOn(host, pc);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await host.Phone.Settled;
        Assert.Null(host.PhoneListener.Serving);
        Assert.False(host.Setup.Settings.PhoneAccess);
    }

    [Fact]
    public async Task A_port_in_use_refuses_plainly_and_saves_nothing()
    {
        var (host, pc) = await Started();
        await using var _h = host;
        host.PhoneBuilding = _ => throw new IOException("Failed to bind to address");
        using var response = await TurnOn(host, pc);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("phone-unavailable", body.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains("another program uses port", body.GetProperty("error").GetProperty("message").GetString());
        Assert.Contains("--port", body.GetProperty("fix").GetString());
        Assert.False(host.Setup.Settings.PhoneAccess);
        Assert.Null(host.PhoneListener.Serving);
        var view = await Json(await Send(host.Http, HttpMethod.Get, "/api/settings/phone", pc));
        Assert.Equal("phone-unavailable", view.GetProperty("problem").GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_port_really_in_use_is_refused_by_the_real_listener()
    {
        var (host, pc) = await Started();
        await using var _h = host;
        using var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        var port = ((IPEndPoint)taken.LocalEndpoint).Port;
        var own = new PhoneListener(at => WebServer.BuildPhone(
            new WebServer.WebParts(null!, null!, TimeSpan.Zero, "none", host.Lock), new IPEndPoint(IPAddress.Loopback, port)), _ => { });
        var result = await own.StartAsync(new IPEndPoint(IPAddress.Loopback, port));
        Assert.False(result.Ok);
        Assert.Contains("another program uses port", result.Message);
        // The PC's own page comes up on the same server.
        await using var page = WebServer.BuildPhone(new(null!, null!, TimeSpan.Zero, "none", host.Lock), new IPEndPoint(IPAddress.Loopback, port));
        Assert.Contains("another program uses port", StartFailure.OfPort(await Assert.ThrowsAnyAsync<Exception>(() => page.StartAsync()), port));
        Assert.NotEmpty(pc);
    }

    [Fact]
    public async Task A_bad_address_changes_nothing()
    {
        var (host, pc) = await Started();
        await using var _h = host;
        using var response = await TurnOn(host, pc, "10.9.9.9");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad-address", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetString());
        Assert.False(host.Setup.Settings.PhoneAccess);
        Assert.Null(host.PhoneListener.Serving);
        host.Network.Nics.Clear();
        using var none = await TurnOn(host, pc);
        var error = (await none.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error");
        Assert.Equal(("no-address", "This PC has no home-network address now. Connect it to your network, then try again."), (error.GetProperty("code").GetString(), error.GetProperty("message").GetString()));
    }

    [Fact]
    public async Task An_address_the_PC_lacks_refuses_plainly()
    {
        var (host, pc) = await Started();
        await using var _h = host;
        host.PhoneBuilding = _ => throw new SocketException((int)SocketError.AddressNotAvailable);
        using var response = await TurnOn(host, pc);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var refused = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("no longer has that address", refused.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal("Switch phone access on again.", refused.GetProperty("fix").GetString());
        // On since an earlier run: only off and on asks for an address anew.
        await host.Setup.PhoneAccessAsync(true, "192.168.0.20");
        await host.Phone.RestoreAsync();
        Assert.Equal("Switch phone access off and on again.", host.Phone.View("pc").Problem!.Fix);
        Assert.Equal(HttpStatusCode.OK, (await host.Http.GetAsync("/api/lock")).StatusCode);
    }

    [Fact]
    public async Task A_watching_phone_is_a_seen_screen_but_never_the_window()
    {
        var (host, pc, phone, device) = await Open();
        await using var _h = host;
        host.Lock.LockAll();
        host.Hub.WindowShown = () => false;
        Assert.False(host.ScreenSeen());
        // The phone presents the desktop window's own User-Agent: it is still no window.
        var serving = host.PhoneListener.Serving!;
        var token = await DeviceUnlock(phone);
        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Origin", $"http://{serving}");
        socket.Options.SetRequestHeader("User-Agent", WayPoint.App.DesktopWindow.UserAgent);
        socket.Options.AddSubProtocol("waypoint");
        socket.Options.AddSubProtocol(token);
        await socket.ConnectAsync(new Uri($"ws://{serving}/ws"), CancellationToken.None);
        await Host.Read(socket);
        Assert.True(host.Hub.DeviceWatched);
        Assert.True(host.ScreenSeen());
        using var lockNow = await Send(phone, HttpMethod.Post, "/api/lock/now", token);
        Assert.Equal(HttpStatusCode.OK, lockNow.StatusCode);
        for (var i = 0; i < 100 && host.Hub.DeviceWatched; i++) await Task.Delay(50);
        Assert.False(host.Hub.DeviceWatched);
        Assert.False(host.ScreenSeen());
        Assert.NotEmpty(pc + device);
    }

    [Fact]
    public async Task Changing_the_address_moves_the_listener()
    {
        var (host, pc, _, _) = await Open();
        await using var _h = host;
        var asked = new List<string>();
        host.PhoneBuilding = at => asked.Add(at.Address.ToString());
        var view = await Json(await TurnOn(host, pc, "10.0.0.20"));
        Assert.Equal("10.0.0.20", view.GetProperty("address").GetString());
        Assert.Equal(["10.0.0.20"], asked);
        Assert.NotNull(host.PhoneListener.Serving);
        Assert.Equal("10.0.0.20", host.Setup.Settings.PhoneAddress);
        // A failed change leaves the old one serving.
        host.PhoneBuilding = _ => throw new IOException("in use");
        using var failed = await TurnOn(host, pc, "192.168.0.20");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.NotNull(host.PhoneListener.Serving);
        Assert.Equal("10.0.0.20", host.Setup.Settings.PhoneAddress);
    }

    [Fact]
    public async Task A_refused_save_after_the_bind_puts_the_old_address_back()
    {
        var (host, pc, _, _) = await Open();
        await using var _h = host;
        Assert.Equal("192.168.0.20", host.Setup.Settings.PhoneAddress);
        Assert.NotNull(host.PhoneListener.Serving);
        var asked = new List<string>();
        host.PhoneBuilding = at => asked.Add(at.Address.ToString());
        // The write goes through a temp file: a folder of that name makes the save fail, the settings already read stay held.
        var block = Path.Combine(host.DataFolder, "replay", "settings.json.tmp");
        Directory.CreateDirectory(block);
        using var refused = await TurnOn(host, pc, "10.0.0.20");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
        var error = (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error");
        Assert.Equal("settings-unavailable", error.GetProperty("code").GetString());
        Assert.Contains("Nothing was changed", error.GetProperty("message").GetString());
        // The new address was bound, then the old one was started again: the port itself is new, the listener is up.
        Assert.Equal(["10.0.0.20", "127.0.0.1"], asked);
        Assert.NotNull(host.PhoneListener.Serving);
        Assert.Equal("192.168.0.20", host.Setup.Settings.PhoneAddress);

        // When the old address can't start again either, the answer says phones were disconnected.
        host.PhoneBuilding = at => { if (at.Address.ToString() == "127.0.0.1") throw new IOException("in use"); };
        using var gone = await TurnOn(host, pc, "10.0.0.20");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, gone.StatusCode);
        Assert.Contains("phones were disconnected", (await gone.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("message").GetString());
        Assert.Null(host.PhoneListener.Serving);
        Assert.Equal("settings-unavailable", host.Phone.View("pc").Problem?.Code);
    }

    [Fact]
    public async Task Two_toggles_at_once_end_in_the_last_state()
    {
        var (host, _) = await Started();
        await using var _h = host;
        var on = host.Phone.TurnOnAsync(null);
        var off = host.Phone.TurnOffAsync();
        await Task.WhenAll(on, off);
        Assert.Null(host.PhoneListener.Serving);
        Assert.False(host.Setup.Settings.PhoneAccess);
        var off2 = host.Phone.TurnOffAsync();
        var on2 = host.Phone.TurnOnAsync(null);
        await Task.WhenAll(on2, off2);
        Assert.NotNull(host.PhoneListener.Serving);
        Assert.True(host.Setup.Settings.PhoneAccess);
    }

    [Fact]
    public async Task Restore_brings_the_listener_back_with_a_PIN()
    {
        var (host, _) = await Started();
        await using var _h = host;
        await host.Setup.PhoneAccessAsync(true, "10.0.0.20");
        Assert.Null(host.PhoneListener.Serving);
        await host.Phone.RestoreAsync();
        Assert.NotNull(host.PhoneListener.Serving);
        Assert.Equal("10.0.0.20", host.Setup.Settings.PhoneAddress);
    }

    [Fact]
    public async Task Restore_without_a_PIN_turns_the_switch_off()
    {
        var (host, _) = await Started(withPin: false);
        await using var _h = host;
        await host.Setup.PhoneAccessAsync(true, "10.0.0.20");
        await host.Phone.RestoreAsync();
        Assert.Null(host.PhoneListener.Serving);
        Assert.False(host.Setup.Settings.PhoneAccess);
    }

    [Fact]
    public async Task Restore_uses_the_preferred_address_when_the_saved_one_is_gone()
    {
        var (host, _) = await Started();
        await using var _h = host;
        await host.Setup.PhoneAccessAsync(true, "10.77.0.1");
        await host.Phone.RestoreAsync();
        Assert.Equal("192.168.0.20", host.Setup.Settings.PhoneAddress);
        Assert.NotNull(host.PhoneListener.Serving);
        // With no address at all the switch stays on and says why.
        var (second, _) = await Started();
        await using var _s = second;
        second.Network.Nics.Clear();
        await second.Setup.PhoneAccessAsync(true, "10.77.0.1");
        await second.Phone.RestoreAsync();
        Assert.True(second.Setup.Settings.PhoneAccess);
        Assert.Null(second.PhoneListener.Serving);
        Assert.Equal("This PC has no home-network address now. Connect it to your network, then switch phone access off and on again.", second.Phone.View("pc").Problem!.Message);
    }

    [Fact]
    public async Task The_view_shows_address_url_firewall_and_devices()
    {
        var (host, pc, phone, _) = await Open();
        await using var _h = host;
        host.Firewall.Guess = FirewallGuess.LikelyBlocked;
        var view = await Json(await Send(host.Http, HttpMethod.Get, "/api/settings/phone", pc));
        Assert.Equal("pc", view.GetProperty("here").GetString());
        Assert.Equal("likely-blocked", view.GetProperty("firewall").GetString());
        Assert.Contains($"localport={host.PhoneListener.Serving!.Port}", view.GetProperty("fix").GetString());
        Assert.Equal(1, view.GetProperty("devices").GetInt32());
        Assert.Equal(host.PhoneListener.Serving!.Port, view.GetProperty("port").GetInt32());
        Assert.Equal(["192.168.0.20", "10.0.0.20"], view.GetProperty("addresses").EnumerateArray().Select(a => a.GetProperty("address").GetString()));
        Assert.True(view.GetProperty("addresses")[0].GetProperty("preferred").GetBoolean());
        host.Firewall.Guess = FirewallGuess.Open;
        Assert.Equal(JsonValueKind.Null, (await Json(await Send(host.Http, HttpMethod.Get, "/api/settings/phone", pc))).GetProperty("fix").ValueKind);
        Assert.NotNull(phone);
    }

    [Fact]
    public async Task Lock_now_on_a_phone_ends_its_session_and_clears_the_cookie()
    {
        var (host, _, phone, device) = await Open();
        await using var _h = host;
        using var response = await Send(phone, HttpMethod.Post, "/api/lock/now", device);
        Assert.Contains("max-age=0", response.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
        using var after = await Send(phone, HttpMethod.Get, "/api/state", device);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task Sign_out_all_ends_every_device()
    {
        var (host, pc, phone, device) = await Open();
        await using var _h = host;
        var second = await DeviceUnlock(phone);
        var view = await Json(await Send(host.Http, HttpMethod.Post, "/api/settings/phone/sign-out", pc, new { }));
        Assert.Equal(0, view.GetProperty("devices").GetInt32());
        foreach (var token in new[] { device, second })
        {
            using var response = await Send(phone, HttpMethod.Get, "/api/state", token);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_locked_phone_is_told_no_asks()
    {
        var (host, _, phone, _) = await Open();
        await using var _h = host;
        var status = await Json(await phone.GetAsync("/api/lock"));
        Assert.True(status.GetProperty("locked").GetBoolean());
        Assert.Equal(0, status.GetProperty("asksWaiting").GetInt32());
    }

    [Fact]
    public async Task A_phone_with_a_session_reaches_the_vPilot_stop_route()
    {
        var (host, _, phone, device) = await Open();
        await using var _h = host;
        // The route is the PC's own handler: the countdown itself is stopped in VPilotHostTests. Here the gate lets a phone through.
        using var response = await Send(phone, HttpMethod.Post, "/api/flights/none/vpilot/stop", device, new { round = 1 });
        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task The_PC_listener_is_unchanged_while_the_phone_listener_runs()
    {
        var (host, pc, _, _) = await Open();
        await using var _h = host;
        var status = await Json(await host.Http.GetAsync("/api/lock"));
        Assert.Equal("pc", status.GetProperty("here").GetString());
        using var foreign = await Send(host.Http, HttpMethod.Get, "/api/lock", change: r => r.Headers.Host = "192.168.0.20:80");
        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        using var state = await Send(host.Http, HttpMethod.Get, "/api/state", pc);
        Assert.Equal(HttpStatusCode.OK, state.StatusCode);
    }

    [Fact]
    public async Task The_manifest_is_served_without_a_session()
    {
        using var web = WebRoot();
        var (host, pc) = await Started(webRoot: web.Path);
        await using var _h = host;
        await TurnOn(host, pc);
        using var phone = host.PhoneClient();
        using var response = await phone.GetAsync("/manifest.webmanifest");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/manifest+json", response.Content.Headers.ContentType!.MediaType);
    }
}
