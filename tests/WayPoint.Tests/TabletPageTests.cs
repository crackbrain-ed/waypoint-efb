using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using static WayPoint.Tests.FramingHeaderTests;

namespace WayPoint.Tests;

/// <summary>The tablet's version of the page: its address, its content policy, and who gets it.</summary>
public sealed class TabletPageTests
{
    private const string Mark = "the tablet's version";
    private static readonly string[] Files = ["index.html", "assets/index-Ab_1.js", "assets/index-Ab_1.css", "assets/Font-Ab_1.woff2", "assets/Font-Ab_1.ttf", "assets/scene-Ab_1.svg"];

    /// <summary>A web output of its own, with today's page and the tablet's.</summary>
    private static TempFolder Web()
    {
        var web = new TempFolder();
        Directory.CreateDirectory(Path.Combine(web.Path, "tablet", "assets"));
        File.WriteAllText(Path.Combine(web.Path, "index.html"), "today's version");
        foreach (var file in Files) File.WriteAllText(Path.Combine(web.Path, "tablet", file), Mark);
        return web;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_tablets_version_is_served_at_its_own_address_locked_or_not(bool locked)
    {
        using var web = Web();
        await using var host = await Host.Start(new QuietSource(), web.Path, pin: locked ? Pin : null);
        async Task<HttpResponseMessage> Get(string path, HttpStatusCode status, string? type = null)
        {
            var answer = await host.Http.GetAsync(path);
            Assert.True(answer.StatusCode == status && ForTheTablet(answer), $"{path}: {answer}");
            Assert.Equal(type, answer.Content.Headers.ContentType?.MediaType);
            if (status == HttpStatusCode.OK) Assert.Equal(Mark, await answer.Content.ReadAsStringAsync());
            return answer;
        }

        using var start = await Get("/tablet/", HttpStatusCode.OK, "text/html");
        using var index = await Get("/tablet/index.html", HttpStatusCode.OK, "text/html");
        Assert.All([start, index], a => Assert.Equal("no-store", a.Headers.CacheControl?.ToString()));
        (await Get("/tablet/assets/index-Ab_1.js", HttpStatusCode.OK, "text/javascript")).Dispose();
        (await Get("/tablet/assets/index-Ab_1.css", HttpStatusCode.OK, "text/css")).Dispose();
        (await Get("/tablet/assets/Font-Ab_1.woff2", HttpStatusCode.OK, "font/woff2")).Dispose();
        (await Get("/tablet/assets/Font-Ab_1.ttf", HttpStatusCode.OK, "font/ttf")).Dispose();
        (await Get("/tablet/assets/scene-Ab_1.svg", HttpStatusCode.OK, "image/svg+xml")).Dispose();
        (await Get("/tablet/no-such-file.js", HttpStatusCode.NotFound)).Dispose();
        var (status, headers) = await Raw(host.Address, "/tablet");
        Assert.Equal(("HTTP/1.1 301 Moved Permanently", new Uri(host.Address, "/tablet/").AbsoluteUri, TabletPolicy(host.Address)),
            (status, headers["Location"], headers["Content-Security-Policy"]));
        Assert.Equal("today's version", await host.Http.GetStringAsync("/"));
    }

    [Fact]
    public async Task Every_kind_of_answer_under_the_tablets_address_has_its_policy()
    {
        using var web = Web();
        await using var host = await Host.Start(new QuietSource(), web.Path, pin: Pin);
        async Task<HttpResponseMessage> Is(HttpStatusCode status, HttpMethod method, string path, Action<HttpRequestMessage>? change = null)
        {
            using var request = new HttpRequestMessage(method, path);
            change?.Invoke(request);
            var answer = await host.Http.SendAsync(request);
            Assert.True(status == answer.StatusCode && ForTheTablet(answer), $"{method} {path}: {answer}");
            return answer;
        }
        const string Script = "/tablet/assets/index-Ab_1.js";
        using var file = await Is(HttpStatusCode.OK, HttpMethod.Get, Script);
        (await Is(HttpStatusCode.OK, HttpMethod.Head, Script)).Dispose();
        (await Is(HttpStatusCode.NotModified, HttpMethod.Get, Script, r => r.Headers.IfNoneMatch.Add(file.Headers.ETag!))).Dispose();
        (await Is(HttpStatusCode.PartialContent, HttpMethod.Get, Script, r => r.Headers.Range = new(0, 3))).Dispose();
        (await Is(HttpStatusCode.NoContent, HttpMethod.Get, "/tablet/here")).Dispose();
        (await Is(HttpStatusCode.NotFound, HttpMethod.Post, "/tablet/")).Dispose();
        (await Is(HttpStatusCode.Unauthorized, HttpMethod.Post, "/tablet/here")).Dispose();
        (await Is(HttpStatusCode.Forbidden, HttpMethod.Get, "/tablet/", r => r.Headers.Host = "example.invalid")).Dispose();
        (await Is(HttpStatusCode.Forbidden, HttpMethod.Post, "/tablet/here", r => r.Headers.TryAddWithoutValidation("Origin", "https://example.invalid"))).Dispose();
        host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, Pin));
        (await Is(HttpStatusCode.MethodNotAllowed, HttpMethod.Post, "/tablet/here")).Dispose();
    }

    [Fact]
    public async Task Here_says_the_same_to_everyone()
    {
        using var web = Web();
        await using var locked = await Host.Start(new QuietSource(), web.Path, pin: Pin);
        await using var open = await Host.Start(new QuietSource(), web.Path);
        var token = await LockHostTests.Unlock(locked, Pin);
        foreach (var host in new[] { locked, open })
            foreach (var more in new[] { "", "Origin: coui://html_ui\r\n", "Origin: https://example.invalid\r\n", "Origin: null\r\n", $"X-WayPoint-Token: {token}\r\n", "X-WayPoint-Token: wrong\r\n" })
            {
                var (status, headers) = await Raw(host.Address, "/tablet/here", more);
                Assert.Equal("HTTP/1.1 204 No Content", status);
                Assert.Equal(["Cache-Control", "Content-Security-Policy", "Date", "Server"], headers.Keys.Order());
                Assert.Equal(("no-store", TabletPolicy(host.Address)), (headers["Cache-Control"], headers["Content-Security-Policy"]));
            }
    }

    [Fact]
    public async Task The_phones_listener_has_nothing_under_the_tablets_address_locked_or_open()
    {
        using var web = Web();
        await using var host = await Host.Start(new QuietSource(), web.Path, pin: Pin);
        using var phone = await Phone(host);
        foreach (var turn in new[] { "locked", "open" })
        {
            if (turn == "open") await Unlock(phone);
            foreach (var path in Files.Select(f => $"/tablet/{f}").Concat(["/tablet", "/tablet/", "/tablet/here", "/Tablet/", "/tablet//index.html", "/tablet/nothing"]))
                foreach (var method in new[] { HttpMethod.Get, HttpMethod.Head, HttpMethod.Post })
                {
                    using var answer = await phone.SendAsync(new HttpRequestMessage(method, path));
                    Assert.Equal((turn, path, HttpStatusCode.NotFound, ""), (turn, path, answer.StatusCode, await answer.Content.ReadAsStringAsync()));
                }
        }
    }

    /// <summary>Windows reads these names as the tablet's files, but the answers don't have the tablet's policy.</summary>
    [Theory]
    [InlineData("/Tablet/index.html")]
    [InlineData("/TABLET/")]
    [InlineData("//tablet/index.html")]
    [InlineData("/tablet//index.html")]
    [InlineData("/tablet./index.html")]
    [InlineData("/%74ablet/index.html")]
    [InlineData("/tablet%5cindex.html")]
    [InlineData(@"/tablet\index.html")]
    [InlineData(@"/x/..\tablet\index.html")]
    [InlineData("/x/../tablet/index.html")]
    [InlineData("/tablet/assets/../index.html")]
    [InlineData("/tablet/assets/..%2f..%2findex.html")]
    public async Task Another_way_to_write_the_address_gets_no_file_of_the_tablets(string target)
    {
        using var web = Web();
        await using var host = await Host.Start(new QuietSource(), web.Path, pin: Pin);
        using var phone = await Phone(host);
        // Locked, "not found" is told as "locked".
        foreach (var at in new[] { host.Address, phone.BaseAddress! })
            Assert.Contains((await Raw(at, target)).Status, new[] { "HTTP/1.1 404 Not Found", "HTTP/1.1 401 Unauthorized" });
    }

    [Fact]
    public async Task A_foreign_origin_and_a_wrong_host_are_refused_on_every_route_that_changes_something()
    {
        await using var host = await Whole(Pin);
        using var phone = await Phone(host);
        await Unlock(phone);
        host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, Pin));
        var changing = Routes(host).Where(r => r.Method == "POST").ToList();
        Assert.True(changing.Count > 60);
        foreach (var client in new[] { host.Http, phone })
            foreach (var (header, value, code) in new[] { ("Origin", "https://example.invalid", "origin-refused"), ("Origin", "coui://html_ui", "origin-refused"), ("Host", "example.invalid", "host-refused") })
                foreach (var (method, path) in changing.Append((Method: "GET", Path: "/ws")))
                {
                    using var request = new HttpRequestMessage(new(method), path) { Content = method == "POST" ? JsonContent.Create(new { }) : null };
                    request.Headers.TryAddWithoutValidation(header, value);
                    using var answer = await client.SendAsync(request);
                    Assert.Equal((path, HttpStatusCode.Forbidden, code), (path, answer.StatusCode, (await answer.Content.ReadFromJsonAsync<JsonElement>()).Code()));
                    Assert.DoesNotContain(answer.Headers, h => h.Key.StartsWith("Access-Control", StringComparison.OrdinalIgnoreCase));
                }
        await Assert.ThrowsAsync<WebSocketException>(() => host.Socket("https://example.invalid"));
        await Assert.ThrowsAsync<WebSocketException>(() => host.PhoneSocket(origin: "https://example.invalid"));
    }
}
