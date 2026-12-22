using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using WayPoint.Core.Lock;

namespace WayPoint.Tests;

/// <summary>Edge without a window, with a profile of its own, driven as src/web/scripts/edge.mjs does.</summary>
internal sealed class HeadlessEdge : IAsyncDisposable
{
    private readonly TempFolder _profile = new();
    private readonly ClientWebSocket _socket = new();
    private Process _edge = null!;
    private int _asked;

    public static async Task<HeadlessEdge> Start()
    {
        string?[] places = [Environment.GetEnvironmentVariable("WAYPOINT_EDGE"),
            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", @"C:\Program Files\Microsoft\Edge\Application\msedge.exe"];
        var exe = places.FirstOrDefault(File.Exists) ?? throw new FileNotFoundException("Microsoft Edge was not found; set WAYPOINT_EDGE to msedge.exe");
        var edge = new HeadlessEdge();
        edge._edge = Process.Start(new ProcessStartInfo(exe, ["--headless=new", "--remote-debugging-port=0", $"--user-data-dir={edge._profile.Path}",
            "--no-first-run", "--no-default-browser-check", "--disable-extensions", "about:blank"]) { UseShellExecute = false })!;
        try
        {
            var file = Path.Combine(edge._profile.Path, "DevToolsActivePort");
            string? port = null;
            await Until(async () =>
            {
                try { port = (await File.ReadAllLinesAsync(file)).FirstOrDefault(); }
                catch (IOException) { }
                return port is not null;
            }, "Edge's debugging port");
            using var http = new HttpClient();
            var targets = await http.GetFromJsonAsync<JsonElement>($"http://127.0.0.1:{port}/json/list");
            var page = targets.EnumerateArray().First(t => t.GetProperty("type").GetString() == "page");
            await edge._socket.ConnectAsync(new Uri(page.GetProperty("webSocketDebuggerUrl").GetString()!), CancellationToken.None);
            await edge.Send("Page.enable");
            return edge;
        }
        catch
        {
            await edge.DisposeAsync();
            throw;
        }
    }

    public static async Task Until(Func<Task<bool>> done, string what)
    {
        for (var until = DateTime.UtcNow.AddSeconds(30); DateTime.UtcNow < until; await Task.Delay(100))
            if (await done()) return;
        throw new TimeoutException($"Waited for {what}.");
    }

    private async Task<JsonElement> Send(string method, object? with = null)
    {
        var id = ++_asked;
        await _socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new { id, method, @params = with ?? new { } }), WebSocketMessageType.Text, true, CancellationToken.None);
        while (true)
        {
            var told = await Host.Read(_socket);
            if (!told.TryGetProperty("id", out var of) || of.GetInt32() != id) continue;
            return told.TryGetProperty("result", out var result) ? result : throw new InvalidOperationException($"{method}: {told}");
        }
    }

    public Task Go(Uri address) => Send("Page.navigate", new { url = address.AbsoluteUri });

    public async Task<JsonElement> Js(string expression)
    {
        var answer = await Send("Runtime.evaluate", new { expression, awaitPromise = true, returnByValue = true });
        if (answer.TryGetProperty("exceptionDetails", out var wrong)) throw new InvalidOperationException(wrong.ToString());
        return answer.GetProperty("result").TryGetProperty("value", out var value) ? value : default;
    }

    public Task Sees(string expression) => Until(async () =>
    {
        // The page may be on its way to another one.
        try { return (await Js(expression)).ValueKind == JsonValueKind.True; }
        catch (InvalidOperationException) { return false; }
    }, expression);

    /// <summary>What wayPoint has drawn in the page's one frame; null where the frame doesn't hold wayPoint.</summary>
    public async Task<string?> Framed(Uri address)
    {
        var tree = (await Send("Page.getFrameTree")).GetProperty("frameTree");
        if (!tree.TryGetProperty("childFrames", out var frames)) return null;
        var frame = frames.EnumerateArray().Single().GetProperty("frame");
        if (frame.GetProperty("url").GetString() != address.AbsoluteUri) return null;
        var world = (await Send("Page.createIsolatedWorld", new { frameId = frame.GetProperty("id").GetString() })).GetProperty("executionContextId").GetInt32();
        var answer = await Send("Runtime.evaluate", new { expression = "document.querySelector('main h1')?.textContent ?? ''", contextId = world, returnByValue = true });
        return answer.GetProperty("result").GetProperty("value").GetString();
    }

    public async ValueTask DisposeAsync()
    {
        _socket.Dispose();
        _edge.Kill(entireProcessTree: true);
        await _edge.WaitForExitAsync();
        _edge.Dispose();
        // The profile may still be held for a moment.
        for (var i = 0; i < 20; i++, await Task.Delay(250))
        {
            try { _profile.Dispose(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}

/// <summary>What a real browser makes of the headers.</summary>
[Collection(WebView2Tests.Name)]
public sealed class FramingBrowserTests
{
    private static readonly string Pin = Pins.NewPin();
    private const string Drawn = "!!document.querySelector('main h1')?.textContent";
    private static Task<Host> Started(string? pin = null) => Host.Start(new QuietSource(), Path.Combine(AppContext.BaseDirectory, "page"), pin: pin);

    /// <summary>In the page: a frame with this address, and a mark once it has loaded, wayPoint or Edge's own "refused".</summary>
    private static string Frame(Uri address) =>
        $"(() => {{ const f = document.createElement('iframe'); f.onload = () => window.loaded = true; f.src = '{address}'; document.body.append(f); }})()";

    [Theory]
    [InlineData("")]
    [InlineData("tablet/")]
    public async Task A_page_of_another_origin_shows_nothing_of_wayPoint_and_wayPoint_itself_can(string path)
    {
        await using var host = await Started();
        await using var other = await LocalPages.Start();
        await using var edge = await HeadlessEdge.Start();
        var address = new Uri(host.Address, path);

        await edge.Go(other.Origin);
        await edge.Sees("document.querySelector('p')?.textContent === 'page'");
        await edge.Js(Frame(address));
        await edge.Sees("window.loaded === true");
        // Long enough for the page to draw and to open its socket, if it were there.
        await Task.Delay(3000);
        Assert.Null(await edge.Framed(address));
        Assert.False(host.Hub.Watched);

        // The same frame in a page of wayPoint's own shows it, so the look above would have seen it.
        await edge.Go(new Uri(host.Address, "icons/"));
        await edge.Sees($"location.origin === '{address.GetLeftPart(UriPartial.Authority)}' && !!document.body");
        await edge.Js(Frame(address));
        await HeadlessEdge.Until(async () => await edge.Framed(address) is { Length: > 0 }, "wayPoint in its own frame");
    }

    [Fact]
    public async Task The_PCs_page_and_the_phones_page_still_open_and_draw()
    {
        await using var host = await Started(Pin);
        using var on = new HttpRequestMessage(HttpMethod.Post, "/api/settings/phone") { Content = JsonContent.Create(new { on = true }) };
        on.Headers.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, Pin));
        (await host.Http.SendAsync(on)).EnsureSuccessStatusCode();
        var unlock = $"fetch('/api/lock/unlock', {{ method: 'POST', headers: {{ 'Content-Type': 'application/json' }}, body: '{{\"pin\":\"{Pin}\"}}' }}).then((r) => r.ok)";
        await using var edge = await HeadlessEdge.Start();

        // The phone's cookie opens its page once it is loaded anew; its socket makes it a screen somebody watches.
        var phone = new Uri($"http://{host.PhoneListener.Serving}/");
        await edge.Go(phone);
        await edge.Sees("document.querySelector('#root')?.childElementCount > 0");
        Assert.True((await edge.Js(unlock)).GetBoolean());
        await edge.Go(new Uri(phone, "?again"));
        await edge.Sees(Drawn);
        await HeadlessEdge.Until(() => Task.FromResult(host.Hub.DeviceWatched), "the phone's socket");

        // The PC's page has no cookie, so its PIN is taken away.
        Assert.Equal(PinResult.Ok, (await host.Lock.RemoveAsync(Pin)).Result);
        await edge.Go(host.Address);
        await edge.Sees(Drawn);
        await HeadlessEdge.Until(() => Task.FromResult(host.Hub.Watched && !host.Hub.DeviceWatched), "the PC's socket");
    }
}
