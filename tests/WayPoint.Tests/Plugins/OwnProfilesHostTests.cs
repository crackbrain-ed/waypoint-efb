using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Plugins.OwnProfilesTests;

namespace WayPoint.Tests.Plugins;

/// <summary>K28 on the running server: the list of the pilot's own aircraft profiles, their switch and their folder.</summary>
public sealed class OwnProfilesHostTests
{
    private const string Id = "example-xtwn", FolderRoute = "/api/plugins/aircraft.own/settings";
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

    private static string Route(string id) => $"/api/plugins/{id}/settings";
    /// <summary>The example flights have a data folder of their own.</summary>
    private static string Folder(TempFolder data) => Path.Combine(data.Path, "replay", "profiles");

    private static void Put(TempFolder data, string name, string text)
    {
        Directory.CreateDirectory(Folder(data));
        File.WriteAllText(Path.Combine(Folder(data), name), text);
    }

    private static List<JsonNode> Yours(string answer) => JsonNode.Parse(answer)!["plugins"]!.AsArray().Where(p => p!["yours"] is not null).Select(p => p!).ToList();

    private static async Task<List<JsonNode>> Listed(Host host, string? token = null) => Yours((await Send(host.Http, HttpMethod.Get, "/api/plugins", token: token)).Body);

    private static string? Code(string answer) => JsonNode.Parse(answer)!["error"]?["code"]?.GetValue<string>();

    /// <summary>What the page sends for a row, as the catalogue gives it.</summary>
    private static string Body(JsonNode row, bool on)
    {
        var use = row["use"]!;
        var body = use["with"]!.DeepClone().AsObject();
        body[use["field"]!.GetValue<string>()] = on;
        return body.ToJsonString();
    }

    private static Task<string?> Flaps(Host host) => host.Command((s, _) =>
    {
        var at = Support.At(0);
        s.Handle(new SimConnected(at, "MSFS 2024"));
        s.Handle(new SimFlightLoaded(at, false, true));
        s.Handle(new SimRunning(at, true));
        s.Handle(new SimSampled(at, Support.Ground() with { AtcModel = "XTWN", AircraftTitle = "Example Twin", FlapsIndex = 3 }));
        return s.Snapshot(at).Values["flapName"].Value?.ToString();
    });

    /// <summary>Done when, K28.2: the file's flap names show after its switch, also after a restart, and not once the file changed.</summary>
    [Fact]
    public async Task Its_flap_names_show_after_its_switch_and_not_after_a_change()
    {
        using var data = new TempFolder();
        Put(data, "example.json", Example);
        await using (var host = await Host.Start(new QuietSource(), folder: data))
        {
            var row = Assert.Single(await Listed(host));
            Assert.Equal((Id, "Example XTWN", "aircraft", "off", "Types: XTWN"),
                (row["id"]!.GetValue<string>(), row["name"]!.GetValue<string>(), row["group"]!.GetValue<string>(), row["state"]!.GetValue<string>(), row["benefit"]!.GetValue<string>()));
            Assert.Equal(
                ["Reads: flap names; parking brake from the aircraft's own switch; autopilot from the aircraft's own switch.",
                    "Once switched on: the flap names count at once, the rest from the next start of the sim. No automatic step goes by it."],
                row["settings"]!.AsArray().Select(s => $"{s!["label"]}: {s["words"]}"));
            Assert.Null(await Flaps(host));
            var version = host.Setup.View().Version;
            var (status, answer) = await Send(host.Http, HttpMethod.Post, Route(Id), Body(row, true));
            Assert.True(status == HttpStatusCode.OK, answer);
            // The answer is the list as it stands now, and a setup page that is open stays good.
            Assert.Equal("on", Assert.Single(Yours(answer))["state"]!.GetValue<string>());
            Assert.Equal(version, host.Setup.View().Version);
            Assert.Equal("FULL", await Flaps(host));
        }
        await using (var host = await Host.Start(new QuietSource(), folder: data))
        {
            // Before any page asked.
            Assert.Equal("FULL", await Flaps(host));
            Put(data, "example.json", Changed(f => f["flapNames"] = new JsonArray("0", "1", "2", "LAND")));
            var row = Assert.Single(await Listed(host));
            Assert.Equal("off", row["state"]!.GetValue<string>());
            Assert.Null(await Flaps(host));
            // On as it is now, and off again: nothing of it is left in the settings file.
            Assert.Equal(HttpStatusCode.OK, (await Send(host.Http, HttpMethod.Post, Route(Id), Body(row, true))).Status);
            Assert.Equal("LAND", await Flaps(host));
            Assert.Single(host.Setup.Settings.OwnProfiles!);
            Assert.Equal(HttpStatusCode.OK, (await Send(host.Http, HttpMethod.Post, Route(Id), Body(row, false))).Status);
            Assert.Null(await Flaps(host));
            Assert.Null(host.Setup.Settings.OwnProfiles);
        }
    }

    /// <summary>Risk 3: swapped between the page's look and the press, it is not what the pilot agreed to.</summary>
    [Fact]
    public async Task A_file_swapped_since_the_page_showed_it_is_not_switched_on()
    {
        using var data = new TempFolder();
        Put(data, "example.json", Example);
        await using var host = await Host.Start(new QuietSource(), folder: data);
        var body = Body(Assert.Single(await Listed(host)), true);
        Put(data, "example.json", Changed(f => f["flapNames"] = new JsonArray("0", "1", "2", "LAND")));
        var (status, answer) = await Send(host.Http, HttpMethod.Post, Route(Id), body);
        Assert.Equal((HttpStatusCode.Conflict, "profile-changed"), (status, Code(answer)));
        Assert.Null(host.Setup.Settings.OwnProfiles);
        Assert.Null(await Flaps(host));
    }

    /// <summary>K28.2, risk 6, X25, X26: only this PC's own page, unlocked. A phone sees the list and nothing to press.</summary>
    [Fact]
    public async Task Only_the_PC_s_own_page_may_switch_one_or_open_the_folder()
    {
        var (host, pc, phone, device) = await PhoneHostTests.Open();
        await using var _ = host;
        using var __ = phone;
        Directory.CreateDirectory(Path.Combine(host.DataFolder, "replay", "profiles"));
        File.WriteAllText(Path.Combine(host.DataFolder, "replay", "profiles", "example.json"), Example);
        var row = Assert.Single(await Listed(host, pc));
        var seen = Yours((await Send(phone, HttpMethod.Get, "/api/plugins", token: device)).Body);
        Assert.Equal(("off", null), (Assert.Single(seen)["state"]!.GetValue<string>(), seen[0]["use"]));
        var before = host.Setup.Settings;
        foreach (var (route, body) in new[] { (Route(Id), Body(row, true)), (FolderRoute, """{"key":"open"}"""), (Route("vpilot"), """{"key":"use","value":false}""") })
        {
            async Task Refused(HttpStatusCode status, HttpClient from, string? token, string? code = null, Action<HttpRequestMessage>? change = null)
            {
                var got = await Send(from, HttpMethod.Post, route, body, token, change);
                Assert.Equal((route, status), (route, got.Status));
                if (code is not null) Assert.Equal(code, Code(got.Body));
            }
            await Refused(HttpStatusCode.Forbidden, host.Http, pc, change: r => r.Headers.Add("Origin", "https://example.invalid"));
            await Refused(HttpStatusCode.Forbidden, host.Http, pc, change: r => r.Headers.Host = "example.invalid");
            await Refused(HttpStatusCode.Unauthorized, host.Http, null, "locked");
            await Refused(HttpStatusCode.Unauthorized, phone, null, "locked");
            await Refused(HttpStatusCode.Forbidden, phone, device, "pc-only");
        }
        Assert.Same(before, host.Setup.Settings);
        Assert.Empty(host.FoldersOpened);
        Assert.Equal(HttpStatusCode.OK, (await Send(host.Http, HttpMethod.Post, Route(Id), Body(row, true), pc)).Status);
    }

    /// <summary>
    /// Risk 6, X28: nothing but a pilot's own profile, whatever is asked. A built-in plugin that is no program has its switch there too:
    /// the version of a profile is none of the setup's, so it changes nothing.
    /// </summary>
    [Fact]
    public async Task Everything_but_a_pilots_own_profile_is_refused()
    {
        using var data = new TempFolder();
        Put(data, "example.json", Example);
        Put(data, "wrong.json", Changed(f => f["script"] = "x"));
        await using var host = await Host.Start(new QuietSource(), folder: data);
        var rows = await Listed(host);
        var version = rows[0]["use"]!["with"]!["version"]!.GetValue<string>();
        var before = host.Setup.Settings;
        var ids = JsonNode.Parse(await host.Http.GetStringAsync("/api/plugins"))!["plugins"]!.AsArray().Select(p => p!["id"]!.GetValue<string>()).Where(id => id != Id).ToList();
        Assert.Contains("yours.2", ids);
        foreach (var id in ids.Concat(["nothing", "aircraft.own", "..%2Fexample", "example.json", "EXAMPLE-XTWN"]))
        {
            var (status, answer) = await Send(host.Http, HttpMethod.Post, Route(id), $$"""{"key":"use","value":true,"version":"{{version}}"}""");
            var service = Support.BuiltIns().Find(id)?.Manifest is { Kind: not PluginKind.App };
            Assert.Equal(service ? (id, HttpStatusCode.Conflict, "setup-changed") : (id, HttpStatusCode.BadRequest, "unknown-setting"), (id, status, Code(answer)));
        }
        foreach (var (body, code) in new[]
        {
            ("""{"key":"flapNames","value":true}""", "unknown-setting"), ("""{"key":"open"}""", "unknown-setting"), ("""{"key":"backUp","value":false}""", "unknown-setting"),
            ($$"""{"key":"use","value":"true","version":"{{version}}"}""", "bad-request"), ($$"""{"key":"use","value":1,"version":"{{version}}"}""", "bad-request"),
            ($$"""{"key":"use","version":"{{version}}"}""", "bad-request"), ("{}", "bad-request"), ("[]", "bad-request"), ("{", "bad-request"), ("null", "bad-request"),
        })
        {
            var (status, answer) = await Send(host.Http, HttpMethod.Post, Route(Id), body);
            Assert.Equal((body, HttpStatusCode.BadRequest, code), (body, status, Code(answer)));
        }
        Assert.Equal(HttpStatusCode.Conflict, (await Send(host.Http, HttpMethod.Post, Route(Id), """{"key":"use","value":true}""")).Status);
        // Another type of body, however good its words; and a large one, of which nothing comes back.
        var good = $$"""{"key":"use","value":true,"version":"{{version}}"}""";
        foreach (var type in new[] { "text/plain", "application/x-www-form-urlencoded", "multipart/form-data" })
        {
            var (status, answer) = await Send(host.Http, HttpMethod.Post, Route(Id), good, change: r => r.Content!.Headers.ContentType = new(type));
            Assert.Equal((type, HttpStatusCode.BadRequest, "bad-request"), (type, status, Code(answer)));
        }
        var large = await Send(host.Http, HttpMethod.Post, Route(Id), $$"""{"key":"{{new string('x', 1024 * 1024)}}","value":true}""");
        Assert.Equal((HttpStatusCode.BadRequest, "unknown-setting"), (large.Status, Code(large.Body)));
        Assert.DoesNotContain("xxxx", large.Body);
        Assert.Same(before, host.Setup.Settings);
        Assert.Empty(host.FoldersOpened);
    }

    /// <summary>Risk 4: told, not saved.</summary>
    [Fact]
    public async Task One_that_asks_for_too_much_is_not_switched_on()
    {
        using var data = new TempFolder();
        Put(data, "large.json", Changed(f => (f["variables"], f["readings"]) = (new JsonArray([.. Enumerable.Range(0, 40).Select(i =>
            (JsonNode)new JsonObject { ["key"] = $"v{i}", ["name"] = $"L:EXAMPLE_{i}", ["unit"] = "number", ["min"] = 0, ["max"] = 1 })]), new JsonObject())));
        await using var host = await Host.Start(new QuietSource(), folder: data);
        var (status, answer) = await Send(host.Http, HttpMethod.Post, Route(Id), Body(Assert.Single(await Listed(host)), true));
        Assert.Equal((HttpStatusCode.Conflict, "too-many-variables"), (status, Code(answer)));
        Assert.Null(host.Setup.Settings.OwnProfiles);
    }

    /// <summary>K28.5, K28.7, risk 5, risk 7, X13, X29: where the folder is and who the pilot is stay with the core, and what the files say is only text.</summary>
    [Fact]
    public async Task The_folder_is_opened_by_the_core_and_its_place_is_said_nowhere()
    {
        using var data = new TempFolder();
        await using var host = await Host.Start(new QuietSource(), folder: data);
        Assert.Empty(await Listed(host));
        Assert.False(Directory.Exists(Folder(data)));
        var said = new StringBuilder();
        async Task<List<JsonNode>> Say(HttpMethod method, string path, string? body = null)
        {
            var got = await Send(host.Http, method, path, body);
            said.Append(got.Body);
            return got.Status == HttpStatusCode.OK ? Yours(got.Body) : [];
        }
        await Say(HttpMethod.Post, FolderRoute, """{"key":"open"}""");
        Assert.Equal([Folder(data)], host.FoldersOpened);
        Assert.True(Directory.Exists(Folder(data)));

        Put(data, "a.json", Changed(f => f["name"] = "<b>XTWN</b>"));
        Put(data, "b.json", Example);
        Put(data, "c.json", "<script>alert(1)</script>");
        Put(data, "d;d.json", Example);
        using (var held = new FileStream(Path.Combine(Folder(data), "e.json"), FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var rows = await Say(HttpMethod.Get, "/api/plugins");
            Assert.Equal(
                [("<b>XTWN</b>", "off", null), ("b.json", "notUsed", "Another file of yours has its id."), ("c.json", "notUsed", "It is not written as a profile is."),
                    ("A file with an odd name", "notUsed", "Its file name is too long or has signs wayPoint doesn't take."), ("e.json", "notUsed", "It can't be read now.")],
                rows.Select(r => (r["name"]!.GetValue<string>(), r["state"]!.GetValue<string>(), r["reason"]?.GetValue<string>())));
            Assert.All(rows.Skip(1), r => Assert.Equal((null, null), (r["use"], r["settings"])));
            await Say(HttpMethod.Post, Route(Id), Body(rows[0], true));
        }
        Assert.DoesNotContain("<script>", said.ToString());
        var log = string.Join("\n", host.Log);
        Assert.Contains("Aircraft profiles of the pilot's own: 5, of them 1 in use and 4 not usable.", log);
        // Neither the folder, in any writing, nor the account's name; the run's folder stands in for the whole path (the test's own is a number).
        foreach (var words in new[] { said.ToString(), log })
            Assert.All(new[] { data.Path, data.Path.Replace("\\", "\\\\"), Path.GetFileName(Path.GetDirectoryName(data.Path)!), "profiles\\" }, place => Assert.DoesNotContain(place, words, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotMatch(@"[A-Za-z]:\\", said.ToString());
    }

    /// <summary>Risk 2: what stands in the folder's place is not opened.</summary>
    [Theory]
    [InlineData("link")]
    [InlineData("file")]
    public async Task Something_else_in_the_folder_s_place_is_not_opened(string what)
    {
        using var data = new TempFolder();
        using var away = new TempFolder();
        await using var host = await Host.Start(new QuietSource(), folder: data);
        if (what == "link") Junction(Folder(data), away.Path);
        else File.WriteAllText(Folder(data), "");
        var (status, answer) = await Send(host.Http, HttpMethod.Post, FolderRoute, """{"key":"open"}""");
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "folder-not-opened"), (status, Code(answer)));
        Assert.Empty(host.FoldersOpened);
        if (what == "link") Directory.Delete(Folder(data));
    }

    /// <summary>Risk 9, X39: the list of what is on is in the settings file and nowhere in the logbook's.</summary>
    [Fact]
    public async Task The_logbook_and_the_flights_state_say_nothing_of_the_list()
    {
        using var data = new TempFolder();
        Put(data, "marked-file.json", Example);
        await using var host = await Host.Start(new QuietSource(), folder: data);
        var row = Assert.Single(await Listed(host));
        await Send(host.Http, HttpMethod.Post, Route(Id), Body(row, true));
        var hash = row["use"]!["with"]!["version"]!.GetValue<string>();
        Assert.Contains(hash, File.ReadAllText(Directory.GetFiles(data.Path, "settings.json", SearchOption.AllDirectories).Single()));
        var backup = new WayPoint.Core.Recording.StoreBackup(data.Db, new ManualClock(), _ => null);
        backup.Make(() => false);
        var copy = Encoding.Latin1.GetString(File.ReadAllBytes(Assert.Single(Directory.GetFiles(backup.Folder))));
        var setup = await host.Http.GetStringAsync("/api/setup");
        Assert.All(new[] { hash, "marked-file" }, mark => Assert.All(new[] { copy, setup, host.Latest.ToString()! }, words => Assert.DoesNotContain(mark, words)));
    }

    /// <summary>K28.4: what the sim is asked for is looked up for each connection, so a profile counts from the next one.</summary>
    [Fact]
    public async Task The_next_connection_asks_for_what_is_on_then()
    {
        using var data = new TempFolder();
        Put(data, "example.json", Example);
        var own = new WayPoint.Core.Plugins.OwnProfiles(Path.Combine(data.Path, "replay"), Registries.Start([], _ => { }));
        own.Read();
        var asked = Channel.CreateUnbounded<int>();
        using var go = new SemaphoreSlim(0);
        using var stop = new CancellationTokenSource();
        var run = new SimLinkSource(new Asked(list => { asked.Writer.TryWrite(list.Declared.Count); go.Wait(stop.Token); }), () => new(own.Variables), TimeProvider.System,
            new SimLinkTiming { RetryDelay = TimeSpan.FromMilliseconds(1) }).RunAsync(Channel.CreateUnbounded<SimSignal>().Writer, stop.Token);
        async Task<int> Next() => await asked.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(0, await Next());
        own.Use([new("example.json", own.Files[0].Sha256!)]);
        go.Release();
        Assert.Equal(2, await Next());
        stop.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(30));
    }

    private sealed class Asked(Action<SimReadList> told) : ISimLinkFactory
    {
        public ISimLink Open(SimReadList variables)
        {
            told(variables);
            throw new SimNotRunningException();
        }
    }
}
