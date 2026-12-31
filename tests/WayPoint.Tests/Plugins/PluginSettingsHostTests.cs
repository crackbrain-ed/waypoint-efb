using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Plugins;
using WayPoint.Core.RealWorld;

namespace WayPoint.Tests.Plugins;

/// <summary>K2b on the running server: the catalogue's settings, and today's routes that save them.</summary>
public sealed class PluginSettingsHostTests
{
    private const string Token = "11111111-2222-3333-4444-5555aaaabbbb|MarkerKeyThatIsNowhereWXYZ";
    private static readonly string Pin = Pins.NewPin();

    private static async Task<(HttpStatusCode Status, string Body)> Send(HttpClient http, HttpMethod method, string path, string? body = null, string? token = null,
        Action<HttpRequestMessage>? change = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Add("X-WayPoint-Token", token);
        if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        change?.Invoke(request);
        using var response = await http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<JsonNode> Plugin(Host host, string id) =>
        JsonNode.Parse(await host.Http.GetStringAsync("/api/plugins"))!["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == id)!;

    private static async Task<JsonNode> Setting(Host host, string id, string key) =>
        (await Plugin(host, id))["settings"]!.AsArray().Single(s => Text(s, "key") == key)!;

    private static string? Text(JsonNode? node, string name) => node?[name]?.GetValue<string>();

    private static async Task<string> State(Host host, string id) => Text(await Plugin(host, id), "state")!;

    private static byte[] Saved(Host host) => File.ReadAllBytes(Directory.GetFiles(host.DataFolder, "settings.json", SearchOption.AllDirectories).Single());

    /// <summary>K2b.2, K2b.4: what is saved through the named routes is what the setup view and the catalogue say next.</summary>
    [Fact]
    public async Task A_setting_is_saved_through_the_route_the_catalogue_names()
    {
        await using var host = await Host.Start(new QuietSource());
        Assert.Equal("notSetUp", await State(host, "simbrief"));
        Assert.Equal("notSetUp", await State(host, "fr24"));
        Assert.Equal("on", await State(host, "adsblol"));
        foreach (var (plugin, key, value) in new (string, string, object)[]
        {
            ("simbrief", "identity", "example-pilot"), ("simbrief", "browser", true), ("simbrief", "browser", false), ("vatsim", "id", "9000001"),
            ("vamsys", "site", "https://airline.example"), ("fr24", "ceiling", 100_000), ("fr24", "ceiling", 0),
        })
        {
            var save = (await Setting(host, plugin, key))["save"]!;
            var body = new JsonObject { [Text(save, "field")!] = JsonSerializer.SerializeToNode(value), ["version"] = host.Setup.View().Version };
            foreach (var (name, more) in save["with"]?.AsObject() ?? []) body[name] = more!.DeepClone();
            var (status, answer) = await Send(host.Http, HttpMethod.Post, Text(save, "route")!, body.ToJsonString());
            Assert.True(status == HttpStatusCode.OK, answer);
            Assert.Equal(JsonSerializer.Serialize(value), (await Setting(host, plugin, key))["value"]!.ToJsonString());
        }
        var view = host.Setup.View();
        Assert.Equal(("example-pilot", "9000001", "https://airline.example", 0), (view.Identifier, view.Member, view.AirlineSite, host.Setup.Settings.CreditCeiling));
        Assert.Equal("on", await State(host, "simbrief"));

        await host.Setup("tools", new { ticked = new[] { "msfs2024", "gsx" } });
        Assert.Equal(("on", true), (await State(host, "gsx"), (await Plugin(host, "gsx"))["ticked"]!.GetValue<bool>()));
        Assert.Equal(("off", false), (await State(host, "pegasus"), (await Plugin(host, "pegasus"))["ticked"]!.GetValue<bool>()));
        Assert.Null((await Plugin(host, "vatsim"))["ticked"]);

        // A sign-in as the last state had it.
        await host.Command((s, _) => { s.SessionsSeen(new Dictionary<string, string> { [SessionSite.SimBrief] = "signedOut", [SessionSite.Vamsys] = "signedIn" }); return true; });
        await host.State();
        Assert.Equal(("signInNeeded", "signedOut"), (await State(host, "simbrief"), Text(await Setting(host, "simbrief", "signIn"), "session")));
        Assert.Equal(("on", "/api/sessions/vamsys/sign-in"), (await State(host, "vamsys"), Text((await Setting(host, "vamsys", "signIn"))["save"], "route")));
    }

    /// <summary>X25, risk 1: the token is in no answer and no line, right, wrong or refused.</summary>
    [Fact]
    public async Task The_key_is_in_no_answer_and_no_line()
    {
        await using var host = await Host.Start(new QuietSource());
        List<string> said = [];
        async Task Post(string path, object body)
        {
            var node = JsonSerializer.SerializeToNode(body)!.AsObject();
            node["version"] = host.Setup.View().Version;
            said.Add((await Send(host.Http, HttpMethod.Post, path, node.ToJsonString())).Body);
        }
        await Post("/api/setup/fr24", new { token = Token + " MarkerKeyThat" });
        Assert.Null(host.Keys.Key);
        await Post("/api/setup/fr24", new { token = Token });
        Assert.Equal(SecretKey.Parse(Token), host.Keys.Key);
        // Sent where it does not belong, it is not said back either.
        foreach (var route in new[] { "simbrief", "vatsim", "airline" }) await Post($"/api/setup/{route}", new { value = Token + " x", from = "connections" });
        await Post("/api/setup/fr24-ceiling", new { ceiling = Token });
        await Post("/api/setup/fr24-ceiling", new { ceiling = 5 });
        await Post("/api/setup/fr24/usage", new { });
        said.Add(await host.Http.GetStringAsync("/api/setup"));
        said.Add(await host.Http.GetStringAsync("/api/plugins"));
        said.Add(await host.Http.GetStringAsync("/api/state"));
        var key = await Setting(host, "fr24", "key");
        Assert.Equal(("set", "WXYZ"), (Text(key, "value"), Text(key, "ending")));
        await Post(Text(key["remove"], "route")!, new { });
        Assert.Null(host.Keys.Key);
        key = await Setting(host, "fr24", "key");
        Assert.Equal(("not set", null, null), (Text(key, "value"), key["ending"], key["remove"]));
        Assert.All(said.Concat(host.Log), text => Assert.DoesNotContain("MarkerKeyThat", text));
    }

    /// <summary>X26, risk 2: the routes and guards are the pinned ones, and the catalogue tells each page what they will do.</summary>
    [Fact]
    public async Task Each_setting_s_route_and_guard_are_the_pinned_ones()
    {
        var pinned = JsonNode.Parse(File.ReadAllText(Path.Combine(PinnedFile.Folder, "routes.json")))!.AsArray().Select(r => r!.GetValue<string>()).ToList();
        var (host, pc, phone, device) = await PhoneHostTests.Open();
        await using var _ = host;
        using var __ = phone;
        static List<(string Key, JsonNode Setting)> All(string answer) => JsonNode.Parse(answer)!["plugins"]!.AsArray()
            .SelectMany(p => (p!["settings"]?.AsArray() ?? []).Select(s => ($"{p["id"]}.{s!["key"]}", s))).ToList();
        var onPc = All((await Send(host.Http, HttpMethod.Get, "/api/plugins", token: pc)).Body);
        var onPhone = All((await Send(phone, HttpMethod.Get, "/api/plugins", token: device)).Body).ToDictionary(s => s.Key, s => s.Setting);
        Assert.Equal(21 + Support.Aircraft.All.Count, onPc.Count);
        var seen = new List<string>();
        foreach (var (key, setting) in onPc)
        {
            if (Text(setting, "kind") == "info")
            {
                // Words, with a link where they are a plugin's that has something to change: nothing to post.
                Assert.True(setting["save"] is null && setting["canChange"] is null && setting["link"] is null == key.EndsWith(".reads"), key);
                continue;
            }
            // SimBrief has no press of its own to sign in.
            if (setting["save"] is not { } save)
            {
                Assert.Equal(("simbrief.signIn", false), (key, setting["canChange"]!.GetValue<bool>()));
                continue;
            }
            var route = "POST " + Text(save, "route")!.Replace("/sessions/vamsys/", "/sessions/{site}/").Replace("/sessions/vatsim/", "/sessions/{site}/");
            var onlyHere = pinned.Contains(route + " (this PC only)");
            Assert.True(onlyHere || pinned.Contains(route), $"{key}: {route}");
            Assert.Equal((true, !onlyHere), (setting["canChange"]!.GetValue<bool>(), onPhone[key]["canChange"]!.GetValue<bool>()));
            seen.Add($"{key} {onlyHere}");
        }
        Assert.Equal(["fr24.ceiling False", "fr24.key True", "simbrief.browser False", "simbrief.identity False", "vamsys.signIn False", "vamsys.site False",
            "vatsim.id False", "vatsim.signIn False", "vpilot.disconnectAfter False"], seen.Order(StringComparer.Ordinal));
        Assert.Contains("POST /api/setup/fr24/remove (this PC only)", pinned);

        // And the routes do so: each refused from a foreign page, under another name and while locked, and the PC's own from any phone.
        var before = Saved(host);
        foreach (var route in onPc.Select(s => Text(s.Setting["save"], "route")).OfType<string>().Append("/api/setup/fr24/remove"))
        {
            async Task Refused(HttpStatusCode status, HttpClient from, string? token, Action<HttpRequestMessage>? change = null) =>
                Assert.Equal((route, status), (route, (await Send(from, HttpMethod.Post, route, "{}", token, change)).Status));
            await Refused(HttpStatusCode.Forbidden, host.Http, pc, r => r.Headers.Add("Origin", "https://example.invalid"));
            await Refused(HttpStatusCode.Forbidden, host.Http, pc, r => r.Headers.Host = "example.invalid");
            await Refused(HttpStatusCode.Unauthorized, host.Http, null);
            await Refused(HttpStatusCode.Unauthorized, phone, null);
            if (host.PcOnlyRoutes().Contains(route)) await Refused(HttpStatusCode.Forbidden, phone, device);
        }
        Assert.Equal(before, Saved(host));
    }

    /// <summary>X27, risk 3: sent straight to the route, past any page.</summary>
    [Fact]
    public async Task A_wrong_value_is_refused_by_the_core_and_the_file_stays()
    {
        await using var host = await Host.Start(new QuietSource());
        await host.Setup("simbrief", new { value = "example-pilot", from = "firstRun" });
        await host.Setup("vatsim", new { value = "9000001" });
        await host.Setup("airline", new { value = "airline.example" });
        var before = Saved(host);
        var version = $"\"version\":\"{host.Setup.View().Version}\"";
        var large = new string('x', 1024 * 1024);
        foreach (var (path, bodies) in new (string, string[])[]
        {
            ("simbrief/browser", ["\"on\":\"true\"", "\"on\":1", "\"on\":null", "\"off\":true", $"\"on\":\"{large}\""]),
            ("fr24-ceiling", ["\"ceiling\":-1", "\"ceiling\":100001", "\"ceiling\":2.5", "\"ceiling\":\"five\"", "\"ceiling\":99999999999", "\"limit\":5", $"\"ceiling\":\"{large}\""]),
            ("simbrief", ["\"from\":\"connections\",\"value\":\"two words\"", "\"from\":\"connections\",\"value\":\"\"", "\"from\":\"connections\",\"value\":7",
                "\"from\":\"connections\",\"name\":\"x\"", $"\"from\":\"connections\",\"value\":\"{large}\""]),
            ("vatsim", ["\"value\":\"12a\"", "\"value\":\"12345678901\"", "\"value\":\"\"", "\"id\":\"1\"", $"\"value\":\"{large}\""]),
            ("airline", ["\"value\":\"http://airline.example\"", "\"value\":\"https://127.0.0.1\"", "\"value\":\"javascript:alert(1)\"", "\"site\":\"x\"", $"\"value\":\"{large}\""]),
            ("fr24", ["\"token\":\"short\"", "\"token\":\"with a space inside it\"", "\"key\":\"0123456789abcdef\"", $"\"token\":\"{large}\""]),
        })
            foreach (var body in bodies)
            {
                var (status, answer) = await Send(host.Http, HttpMethod.Post, $"/api/setup/{path}", $"{{{body},{version}}}");
                Assert.True(status == HttpStatusCode.BadRequest, $"{path} {body[..Math.Min(60, body.Length)]}: {status} {answer}");
                Assert.DoesNotContain("xxxx", answer);
            }
        Assert.Equal(before, Saved(host));
        Assert.Null(host.Keys.Key);
    }

    /// <summary>K2b.5: the declaration itself is asked, not only the check that was there before it.</summary>
    [Fact]
    public async Task What_is_declared_decides()
    {
        // In place of what the program's own plugins declare for these values. Their paths stay theirs.
        PluginSetting[] narrow =
        [
            new("name", SettingKind.Account, "Name") { Saved = "simBrief", SavedBy = "identity", Shapes = [new(ShapeKind.Digits, 7, 7)] },
            new("id", SettingKind.Account, "ID") { Saved = "vatsim", SavedBy = "id", Shapes = [new(ShapeKind.Digits, 7, 7)] },
            new("site", SettingKind.Account, "Site") { Saved = "airline", SavedBy = "site", Shapes = [new(ShapeKind.Address, 1, 20)] },
            new("key", SettingKind.Secret, "Key") { Saved = "fr24Key", SavedBy = "key", Shapes = [new(ShapeKind.Token, 100, 100)] },
            new("limit", SettingKind.Number, "Limit") { Saved = "fr24Ceiling", SavedBy = "ceiling", Min = 0, Max = 10 },
        ];
        var plugins = BuiltIn.All.Select(make => make().Manifest)
            .Select(m => Whatever.Make(m with { Settings = [.. m.Settings.Select(s => narrow.FirstOrDefault(n => n.Saved == s.Saved) ?? s)] }, _ => null));
        await using var host = await Host.Start(new QuietSource(), plugins: TestPlugin.Started(plugins).Registry);
        async Task<string?> Code(string path, object body)
        {
            var node = JsonSerializer.SerializeToNode(body)!;
            node["version"] = host.Setup.View().Version;
            using var response = await host.Http.PostAsJsonAsync($"/api/setup/{path}", node);
            return response.IsSuccessStatusCode ? null : (await response.Content.ReadFromJsonAsync<JsonElement>()).Code();
        }
        Assert.Equal("bad-identifier", await Code("simbrief", new { value = "example-pilot", from = "connections" }));
        Assert.Equal("bad-vatsim-id", await Code("vatsim", new { value = "123456" }));
        Assert.Equal("bad-airline-site", await Code("airline", new { value = "https://airline.example/long" }));
        Assert.Equal("fr24-bad-format", await Code("fr24", new { token = Token }));
        Assert.Equal("bad-ceiling", await Code("fr24-ceiling", new { ceiling = 11 }));
        Assert.Null(await Code("vatsim", new { value = "9000001" }));
        Assert.Null(await Code("airline", new { value = "airline.example" }));
        Assert.Null(await Code("fr24-ceiling", new { ceiling = 10 }));
    }

    /// <summary>K2b.9, risk 8: asked for by the name it has in the settings file, or by what it is called.</summary>
    [Fact]
    public async Task What_is_wayPoint_s_own_can_t_be_had_by_a_plugin()
    {
        string[] own =
        [
            "backUp", "apps", "startOrder", "wallpaper", "wallpapers", "notifications", "window", "keepOnTop", "keepAwake", "startTools", "closeTools", "dontStart", "keepOpen",
            "tools", "scenarios", "phoneAccess", "phoneAddress", "chartsButton", "briefFigures", "pin",
        ];
        // Beside them, every name of the settings file that is not on the plugins' list.
        var file = JsonNode.Parse(File.ReadAllText(Path.Combine(PinnedFile.Folder, "settings-names.json")))!.AsArray()
            .Select(n => n!.GetValue<string>().Split(':')[0].Split('.', '[')[0]).Distinct().ToList();
        Assert.Contains("backUp", file);
        await using var host = await Host.Start(new QuietSource());
        var facts = new PluginFacts(host.Setup, () => null, Support.BuiltIns(), []);
        SavedSetting? Had(string name) => facts.Saved(TestPlugin.Manifested("example"), new("mine", SettingKind.Switch, "Mine") { Saved = name });
        Assert.All(own.Concat(file.Except(PluginNames.FromBefore)).Append(""), name => Assert.Null(Had(name)));
        Assert.All(PluginNames.FromBefore.Append("exampleOwn"), name => Assert.NotNull(Had(name)));

        // One that declares it all the same gets no field, no value and no route for it.
        var (registry, _) = TestPlugin.Started([new TestPlugin(TestPlugin.Manifested("example") with
        {
            Settings = [.. own.Select(n => new PluginSetting(n, SettingKind.Switch, "Mine") { Saved = n })],
        })]);
        Assert.Null(registry.All[0].Failed);
        Assert.Null(PluginCatalogue.Of(registry, facts, _ => true).Plugins[0].Settings);
    }

    /// <summary>The press of a sign-in is there where its plugin declares one, whichever plugin that is.</summary>
    [Fact]
    public async Task The_press_of_a_sign_in_comes_from_the_declaration()
    {
        await using var host = await Host.Start(new QuietSource());
        IReadOnlyList<string> Pressed(Func<PluginSignIn, PluginSignIn> change)
        {
            var (registry, _) = TestPlugin.Started(BuiltIn.All.Select(make => make().Manifest).Select(m => new TestPlugin(m.SignIn is { } s ? m with { SignIn = change(s) } : m)));
            var facts = new PluginFacts(host.Setup, () => null, registry, []);
            return [.. new[] { "simbrief", "vamsys", "vatsim", "example" }.Where(s => facts.SignIn(s)?.Route == "/api/sessions/{site}/sign-in")];
        }
        Assert.Equal(["vamsys", "vatsim"], Pressed(s => s));
        Assert.Equal(["simbrief", "vatsim"], Pressed(s => s with { ByPress = s.Site != "vamsys" }));
    }

    /// <summary>X31, risk 6: locked it says what the setup says locked; open it holds nothing the setup view does not, and it changes nothing.</summary>
    [Fact]
    public async Task Reading_the_catalogue_changes_nothing_and_tells_nothing_new()
    {
        await using var host = await Host.Start(new QuietSource(), pin: Pin);
        var token = await LockHostTests.Unlock(host, Pin);
        foreach (var (path, body) in new (string, string)[]
        {
            ("simbrief", """{"value":"example-pilot","from":"connections","version":"VERSION"}"""), ("vatsim", """{"value":"9000001","version":"VERSION"}"""),
            ("airline", """{"value":"https://airline.example/x","version":"VERSION"}"""),
        })
            Assert.Equal(HttpStatusCode.OK, (await Send(host.Http, HttpMethod.Post, $"/api/setup/{path}", body.Replace("VERSION", host.Setup.View().Version), token)).Status);
        var (before, version) = (Saved(host), host.Setup.View().Version);
        var open = await Send(host.Http, HttpMethod.Get, "/api/plugins", token: token);
        for (var i = 0; i < 3; i++) Assert.Equal(open, await Send(host.Http, HttpMethod.Get, "/api/plugins", token: token));
        Assert.Equal(before, Saved(host));
        Assert.Equal(version, host.Setup.View().Version);

        // Each value the pilot gave is in the setup view word for word.
        var setup = (await Send(host.Http, HttpMethod.Get, "/api/setup", token: token)).Body;
        var values = JsonNode.Parse(open.Body)!["plugins"]!.AsArray().SelectMany(p => p!["settings"]?.AsArray() ?? [])
            .Where(s => Text(s, "kind") == "account").Select(s => s!["value"]!.ToJsonString()).ToList();
        Assert.Equal(["\"https://airline.example/x\"", "\"example-pilot\"", "\"9000001\""], values);
        Assert.All(values, v => Assert.Contains(v, setup));
        Assert.DoesNotContain("\\\\", open.Body);
        Assert.DoesNotMatch(@"\b[A-Za-z]:[\\/](?!/)", open.Body);
        // The run's folder stands in for the path: the test's own is a number, which any answer may hold.
        Assert.DoesNotContain(Path.GetFileName(Path.GetDirectoryName(host.DataFolder)!), open.Body);

        var locked = await Send(host.Http, HttpMethod.Get, "/api/plugins");
        Assert.Equal(HttpStatusCode.Unauthorized, locked.Status);
        Assert.Equal(await Send(host.Http, HttpMethod.Get, "/api/setup"), locked);
    }

    /// <summary>X31, risk 6, from a phone: nothing without the PIN, and with it nothing its own setup view does not say.</summary>
    [Fact]
    public async Task A_phone_gets_the_filled_catalogue_with_its_PIN_alone()
    {
        var (host, pc, phone, device) = await PhoneHostTests.Open();
        await using var _ = host;
        using var __ = phone;
        async Task Post(string path, object body)
        {
            var node = JsonSerializer.SerializeToNode(body)!.AsObject();
            node["version"] = host.Setup.View().Version;
            var (status, answer) = await Send(host.Http, HttpMethod.Post, $"/api/setup/{path}", node.ToJsonString(), pc);
            Assert.True(status == HttpStatusCode.OK, answer);
        }
        await Post("simbrief", new { value = "example-pilot", from = "connections" });
        await Post("vatsim", new { value = "9000001" });
        await Post("airline", new { value = "https://airline.example/x" });
        await Post("fr24", new { token = Token });
        var before = Saved(host);

        foreach (var token in new[] { null, "not-a-token" })
        {
            var refused = await Send(phone, HttpMethod.Get, "/api/plugins", token: token);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.Status);
            Assert.Equal(await Send(phone, HttpMethod.Get, "/api/setup", token: token), refused);
            Assert.All(new[] { "example-pilot", "9000001", "airline.example", "WXYZ" }, v => Assert.DoesNotContain(v, refused.Body));
        }

        var open = await Send(phone, HttpMethod.Get, "/api/plugins", token: device);
        var setup = (await Send(phone, HttpMethod.Get, "/api/setup", token: device)).Body;
        Assert.Equal(HttpStatusCode.OK, open.Status);
        // The versions are there, and where a program lies is not.
        Assert.Contains("\"programVersion\":\"1.2.3\"", open.Body);
        Assert.DoesNotMatch(@"\b[A-Za-z]:[\\/](?!/)|\\\\|\.exe", open.Body);
        var settings = JsonNode.Parse(open.Body)!["plugins"]!.AsArray().SelectMany(p => p!["settings"]?.AsArray() ?? []).ToList();
        var values = settings.Where(s => Text(s, "kind") == "account").Select(s => s!["value"]!.ToJsonString())
            .Concat(settings.Where(s => s!["ending"] is not null).Select(s => s!["ending"]!.ToJsonString())).ToList();
        Assert.Equal(["\"https://airline.example/x\"", "\"example-pilot\"", "\"9000001\"", "\"WXYZ\""], values);
        Assert.All(values, v => Assert.Contains(v, setup));
        Assert.DoesNotContain("MarkerKeyThat", open.Body);
        Assert.Equal(before, Saved(host));
    }
}
