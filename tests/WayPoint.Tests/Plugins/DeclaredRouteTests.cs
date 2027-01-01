using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using WayPoint.App;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K8.4 and X18: a plugin says which paths are for it, and every guard before them is wayPoint's own.</summary>
public sealed class DeclaredRouteTests
{
    private static PluginManifest With(string id, params PluginRoute[] routes) => Manifested(id) with { Routes = [.. routes] };

    private static PluginRoute Post(string key, string path) => new(key, RouteMethod.Post, path);

    private static async Task<(HttpStatusCode Status, string? Code, string? Message)> Send(HttpClient http, string method, string path, Action<HttpRequestMessage>? change = null)
    {
        using var request = new HttpRequestMessage(new(method), path);
        if (method == "POST") request.Content = JsonContent.Create(new { });
        change?.Invoke(request);
        using var response = await http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (body.Length == 0 || JsonDocument.Parse(body).RootElement is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty("error", out var error)) return (response.StatusCode, null, null);
        return (response.StatusCode, error.GetProperty("code").GetString(), error.GetProperty("message").GetString());
    }

    /// <summary>A server with one path of its own, and these plugins' after it. A request can say that it came from a phone.</summary>
    private static async Task<(WebApplication App, HttpClient Http, PluginRegistry Plugins, ConcurrentQueue<string> Log)> Served(IReadOnlyList<CoreRoute> known, params IPlugin[] plugins)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
        var app = builder.Build();
        app.Use((context, next) =>
        {
            if (context.Request.Headers.ContainsKey("From-Phone")) context.Items[WebServer.WhereItem] = WebServer.Where.Device;
            return next();
        });
        app.MapPost("/api/things/{id}/own", () => Results.Json(new { own = true }));
        var (registry, _) = Started(plugins);
        var log = new ConcurrentQueue<string>();
        PluginRoutes.MapDeclared(app, registry, known, log.Enqueue);
        await app.StartAsync();
        return (app, new() { BaseAddress = new(app.Urls.Single()) }, registry, log);
    }

    private static CoreRoute Known(string plugin, string key, bool thisPcOnly = false, RouteMethod method = RouteMethod.Post) =>
        new(plugin, key, method, () => Results.Json(new { said = $"{plugin} {key}" }), thisPcOnly);

    private static IReadOnlyList<string> Mapped(WebApplication app) => [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
        .Select(e => $"{e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Single()} {e.RoutePattern.RawText}")];

    [Fact]
    public async Task A_path_that_exists_already_is_refused_and_so_is_one_nothing_stands_behind()
    {
        var (app, http, _, log) = await Served([.. new[] { "same", "named", "wide", "method", "good", "taken" }.Select(k => Known("one", k)), Known("two", "again"), Known("two", "theirs")],
            new TestPlugin(With("one", Post("same", "/api/things/{id}/own"), Post("named", "/api/things/{other}/{own}"), Post("wide", "/api/things/all/own"),
                new("method", RouteMethod.Get, "/api/example/method"), Post("unknown", "/api/example/unknown"), Post("theirs", "/api/example/theirs"), Post("good", "/api/example/{id}"))),
            new TestPlugin(With("two", Post("again", "/api/example/word"))));
        await using var _a = app;
        using var _h = http;
        Assert.Equal(["POST /api/things/{id}/own", "POST /api/example/{id}"], Mapped(app));
        Assert.Equal(
        [
            "The route same of plugin one is not used: that path exists already.",
            "The route named of plugin one is not used: that path exists already.",
            "The route wide of plugin one is not used: that path exists already.",
            // What is posted is asked for its Origin: a plugin can't have it read by a GET.
            "The route method of plugin one is not used: wayPoint has nothing to do there.",
            "The route unknown of plugin one is not used: wayPoint has nothing to do there.",
            // What is behind another plugin's path is not for this one.
            "The route theirs of plugin one is not used: wayPoint has nothing to do there.",
            "The route again of plugin two is not used: that path exists already.",
        ], log);
        Assert.Equal("""{"own":true}""", await (await http.PostAsync("/api/things/all/own", null)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_plugin_can_ask_for_this_PC_only_and_can_t_leave_it_out()
    {
        var (app, http, _, log) = await Served([Known("one", "open"), Known("one", "asked"), Known("one", "kept", thisPcOnly: true)],
            new TestPlugin(With("one", Post("open", "/api/example/open"), Post("asked", "/api/example/asked") with { OnThePc = "An example is changed on the PC." }, Post("kept", "/api/example/kept"))));
        await using var _a = app;
        using var _h = http;
        Assert.Empty(log);
        foreach (var key in new[] { "open", "asked", "kept" }) Assert.Equal((HttpStatusCode.OK, null, null), await Send(http, "POST", $"/api/example/{key}"));
        Task<(HttpStatusCode, string?, string?)> Phone(string key) => Send(http, "POST", $"/api/example/{key}", r => r.Headers.Add("From-Phone", "1"));
        Assert.Equal((HttpStatusCode.OK, null, null), await Phone("open"));
        Assert.Equal((HttpStatusCode.Forbidden, "pc-only", "An example is changed on the PC."), await Phone("asked"));
        Assert.Equal((HttpStatusCode.Forbidden, "pc-only", "This is changed on the PC."), await Phone("kept"));
    }

    [Fact]
    public async Task The_path_of_a_plugin_that_is_not_in_use_answers_with_a_sentence()
    {
        IPluginHost host = null!;
        var (app, http, plugins, _) = await Served([Known("one", "open"), Known("two", "open")],
            new TestPlugin(With("one", Post("open", "/api/example/open")), start: h => host = h),
            // Refused: another one has the path.
            new TestPlugin(With("two", Post("open", "/api/example/open"), Post("more", "/api/example/more"))));
        await using var _a = app;
        using var _h = http;
        Assert.Equal((HttpStatusCode.OK, null, null), await Send(http, "POST", "/api/example/open"));
        Assert.Equal((HttpStatusCode.NotFound, "not-in-use", "That belongs to a plugin that is not in use."), await Send(http, "POST", "/api/example/more"));
        Assert.Throws<ServiceRefusedException>(() => host.Get<IOutsideClient>());
        Assert.Equal((HttpStatusCode.Conflict, "not-in-use", plugins.All[0].Trouble), await Send(http, "POST", "/api/example/open"));
    }

    /// <summary>The press of a sign-in is wayPoint's own path, and answers as the others do.</summary>
    [Fact]
    public async Task The_sign_in_of_a_plugin_that_was_refused_answers_that_it_is_not_in_use()
    {
        var plugins = WayPoint.Plugins.BuiltIn.All.Select(make => make().Manifest).Select(m => new TestPlugin(m.Id == "vamsys" ? m with { Version = "" } : m));
        var pages = new ScriptedPages();
        await using var host = await Host.Start(new QuietSource(), pages: pages, plugins: Started(plugins).Registry);
        Assert.Equal((HttpStatusCode.NotFound, "not-in-use", "That belongs to a plugin that is not in use."), await Send(host.Http, "POST", "/api/sessions/vamsys/sign-in"));
        Assert.Empty(pages.Windows);
    }

    [Fact]
    public void A_route_that_is_not_in_order_leaves_the_plugin_out()
    {
        var good = Post("example", "/api/example/{id}");
        Assert.Null(ManifestCheck.Refuse(With("one", good, Post("other", "/api/example/{id}/other") with { OnThePc = "On the PC." })));
        PluginRoute[] refused =
        [
            null!, good with { Key = "" }, good with { Key = "two words" }, good with { Method = (RouteMethod)9 }, good with { Path = "/ws" }, good with { Path = "/api" }, good with { Path = "api/example" },
            good with { Path = "/api/{**all}" }, good with { Path = "/api/Example" }, good with { Path = "/api/example?a=b" }, good with { Path = "/api/../example" }, good with { Path = "/api/" + new string('a', 64) },
            good with { OnThePc = "" }, good with { OnThePc = "two\nlines" },
        ];
        Assert.All(refused, r => Assert.Equal("it declares a route that is not valid", ManifestCheck.Refuse(With("one", r))));
        Assert.Equal("it declares a route that is not valid", ManifestCheck.Refuse(With("one", [.. Enumerable.Range(0, 21).Select(i => Post($"a{i}", $"/api/a{i}"))])));
        Assert.Equal("it declares a route twice", ManifestCheck.Refuse(With("one", good, Post("example", "/api/other"))));
        Assert.Equal("it declares a route twice", ManifestCheck.Refuse(With("one", good, new("read", RouteMethod.Get, "/api/example/{other}"))));
    }

    /// <summary>Every path the plugins declare, the one it is for, and which are for this PC alone.</summary>
    private static readonly string[] All =
    [
        "simbrief GET /api/simbrief/profiles", "simbrief POST /api/simbrief/profiles/read", "simbrief POST /api/setup/simbrief", "simbrief POST /api/setup/simbrief/skip",
        "simbrief POST /api/setup/simbrief/make", "simbrief POST /api/setup/simbrief/browser",
        // Theirs since K24; before it they were wayPoint's own paths.
        "vamsys POST /api/setup/airline", "vamsys POST /api/setup/airline/skip", "vamsys POST /api/setup/airline/window",
        "vatsim POST /api/setup/vatsim", "vatsim POST /api/setup/vatsim/skip", "vatsim POST /api/setup/vatsim/window",
        "vpilot POST /api/setup/vpilot/connect", "vpilot POST /api/flights/{id}/vpilot/stop", "vpilot POST /api/flights/{id}/vpilot/anyway", "vpilot POST /api/flights/{id}/vpilot/again",
        "vpilot POST /api/setup/vpilot/disconnect-after", "vpilot POST /api/flights/{id}/vpilot/stay",
        "pegasus POST /api/setup/pegasus", "pegasus POST /api/setup/pegasus/submit", "pegasus POST /api/flights/{id}/pegasus/leave", "pegasus POST /api/flights/{id}/pegasus/open",
        "pegasus POST /api/flights/{id}/report/send", "pegasus POST /api/flights/{id}/report/sent",
        "fr24 POST /api/setup/fr24 (this PC only)", "fr24 POST /api/setup/fr24/remove (this PC only)", "fr24 POST /api/setup/fr24/usage", "fr24 POST /api/setup/fr24-ceiling",
        "fr24 POST /api/flights/{id}/real/compare",
    ];

    [Fact]
    public async Task Every_declared_route_has_the_guards_of_the_core()
    {
        var declared = Support.BuiltIns().All.SelectMany(p => p.Manifest!.Routes.Select(r => (p.Id, Route: r))).ToList();
        Assert.Equal(All.Order(), declared.Select(d => $"{d.Id} {(d.Route.Method == RouteMethod.Get ? "GET" : "POST")} {d.Route.Path}{(d.Route.OnThePc is null ? "" : " (this PC only)")}").Order());
        var (host, pc, phone, device) = await PhoneHostTests.Open();
        await using var _h = host;
        using var _p = phone;
        // None was left out.
        Assert.DoesNotContain(host.Log, l => l.StartsWith("The route ", StringComparison.Ordinal));
        foreach (var (_, route) in declared)
        {
            var (path, method) = (route.Path.Replace("{id}", "example"), route.Method == RouteMethod.Get ? "GET" : "POST");
            void Signed(HttpRequestMessage r) => r.Headers.Add("X-WayPoint-Token", pc);
            async Task Refused(HttpClient http, HttpStatusCode status, string code, Action<HttpRequestMessage> change) =>
                Assert.Equal((path, status, code), (path, (await Send(http, method, path, change)) is var a ? a.Status : default, (await Send(http, method, path, change)).Code));
            await Refused(host.Http, HttpStatusCode.Forbidden, "host-refused", r => { Signed(r); r.Headers.Host = $"evil.example:{host.Address.Port}"; });
            await Refused(host.Http, HttpStatusCode.Unauthorized, "locked", _ => { });
            await Refused(phone, HttpStatusCode.Unauthorized, "locked", _ => { });
            await Refused(phone, HttpStatusCode.Forbidden, "host-refused", r => { r.Headers.Add("X-WayPoint-Token", device); r.Headers.Host = "evil.example"; });
            if (method == "POST")
            {
                await Refused(host.Http, HttpStatusCode.Forbidden, "origin-refused", r => { Signed(r); r.Headers.Add("Origin", "http://evil.example"); });
                await Refused(phone, HttpStatusCode.Forbidden, "origin-refused", r => { r.Headers.Add("X-WayPoint-Token", device); r.Headers.Remove("Origin"); r.Headers.Add("Origin", "http://evil.example"); });
            }
            if (route.OnThePc is { } words)
                Assert.Equal((HttpStatusCode.Forbidden, "pc-only", words), await Send(phone, method, path, r => r.Headers.Add("X-WayPoint-Token", device)));
        }
    }
}
