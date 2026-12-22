using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K2.7: the catalogue route, read only and behind the guards /api/setup is behind.</summary>
public sealed class PluginRoutesTests
{
    private static readonly string Pin = Pins.NewPin();

    /// <summary>The plugins the program was built with, but for the aircraft, which are not shown yet; and those of an answer.</summary>
    internal static IReadOnlyList<string> BuiltInIds => WayPoint.Plugins.BuiltIn.All.Select(make => make().Manifest).Where(m => m.Kind != PluginKind.Aircraft).Select(m => m.Id).ToList();

    internal static IReadOnlyList<string> Ids(string answer) =>
        JsonDocument.Parse(answer).RootElement.GetProperty("plugins").EnumerateArray().Select(p => p.GetProperty("id").GetString()!).ToList();

    private static async Task<(HttpStatusCode Status, string? Code, string Body)> Get(HttpClient http, string path, string? token = null, Action<HttpRequestMessage>? change = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null) request.Headers.Add("X-WayPoint-Token", token);
        change?.Invoke(request);
        using var response = await http.SendAsync(request);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        var body = await response.Content.ReadAsStringAsync();
        var json = JsonDocument.Parse(body).RootElement;
        return (response.StatusCode, json.TryGetProperty("error", out var error) ? error.GetProperty("code").GetString() : null, body);
    }

    [Fact]
    public async Task The_catalogue_says_how_each_plugin_is_shown_and_how_it_stands()
    {
        var (registry, _) = Started(
        [
            new TestPlugin(Manifested("one", PluginKind.Network, Capability.Secret) with { Icon = "globe", Claims = [new(ClaimKind.SecretSlot, "hidden-slot"), new(ClaimKind.Host, "hidden.example")] }),
            new TestPlugin(Manifested("two") with { Icon = "none" }),
            new TestPlugin(Manifested("three"), _ => throw new InvalidOperationException()),
        ]);
        var part = registry.Filling<IReadsSample>()[1];
        for (var i = 0; i < 3; i++) part.Ask(p => p.Height(Support.Ground()));
        await using var host = await Host.Start(new QuietSource(), plugins: registry);
        var body = await host.Http.GetStringAsync("/api/plugins");
        var shown = JsonDocument.Parse(body).RootElement.GetProperty("plugins").EnumerateArray().Select(p => p.GetRawText()).ToList();
        Assert.Equal(
        [
            """{"id":"one","name":"Example one","group":"networks","icon":"globe","tint":"teal","benefit":"An example.","state":"on","reason":null}""",
            """{"id":"two","name":"Example two","group":null,"icon":null,"tint":null,"benefit":null,"state":"failed","reason":"Example two is not used: its icon is not known."}""",
            """{"id":"three","name":"Example three","group":"apps","icon":"app","tint":"teal","benefit":"An example.","state":"failed","reason":"Example three stopped answering. It is off until wayPoint restarts."}""",
        ], shown);
        Assert.DoesNotContain("hidden", body);
        // Reading only.
        using var posted = await host.Http.PostAsJsonAsync("/api/plugins", new { });
        Assert.False(posted.IsSuccessStatusCode);
    }

    [Fact]
    public async Task A_foreign_page_a_wrong_host_and_a_locked_screen_get_what_the_setup_route_gives_them()
    {
        await using var host = await Host.Start(new QuietSource(), pin: Pin);
        var token = await LockHostTests.Unlock(host, Pin);
        foreach (var path in new[] { "/api/setup", "/api/plugins" })
        {
            // A GET changes nothing; without a header that shares it, a foreign page can't read the answer.
            Assert.Equal(HttpStatusCode.OK, (await Get(host.Http, path, token, r => r.Headers.Add("Origin", "https://example.invalid"))).Status);
            var wrong = await Get(host.Http, path, token, r => r.Headers.Host = "example.invalid");
            Assert.Equal((HttpStatusCode.Forbidden, "host-refused"), (wrong.Status, wrong.Code));
        }
        var (setup, plugins) = (await Get(host.Http, "/api/setup"), await Get(host.Http, "/api/plugins"));
        Assert.Equal((HttpStatusCode.Unauthorized, "locked"), (plugins.Status, plugins.Code));
        Assert.Equal(setup, plugins);
    }

    [Fact]
    public async Task A_phone_needs_its_PIN()
    {
        var (host, pc, phone, device) = await PhoneHostTests.Open();
        await using var _ = host;
        using var __ = phone;
        var (setup, plugins) = (await Get(phone, "/api/setup"), await Get(phone, "/api/plugins"));
        Assert.Equal((HttpStatusCode.Unauthorized, "locked"), (plugins.Status, plugins.Code));
        Assert.Equal(setup, plugins);
        Assert.NotEmpty(pc);
        Assert.Equal(BuiltInIds, Ids((await Get(phone, "/api/plugins", device)).Body));
    }
}
