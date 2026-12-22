using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K24: the saved key of an airline that is asked by calls. The core puts it on the question; these are the real-flights key's tests.</summary>
public sealed class AirlineKeyTests : IDisposable
{
    public const string Token = "MARKERexample-air-key-0123456789";
    private const string Address = $"https://{ExampleAir.Host}/place";
    private static readonly SecretKey Key = SecretKey.Parse(Token)!;
    private readonly TempFolder _folder = new();
    private readonly List<string> _log = [];

    public void Dispose() => _folder.Dispose();

    private sealed class Server(HttpStatusCode status = HttpStatusCode.OK, string body = "XEXA", string? to = null, string? fails = null) : HttpMessageHandler
    {
        public List<(Uri Address, string? Key)> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add((request.RequestUri!, request.Headers.Authorization?.ToString()));
            if (fails is not null) throw new HttpRequestException(fails);
            var answer = new HttpResponseMessage(status) { Content = new StringContent(body) };
            if (to is not null) answer.Headers.Location = new(to);
            return Task.FromResult(answer);
        }
    }

    private static readonly PluginManifest Air = new ExampleAir().Manifest, Net = new ExampleNet().Manifest;

    /// <summary>What a plugin gets in its hand, over this server; both plugins' sites are declared.</summary>
    private static IOutsideClient Client(Server server, PluginManifest? of = null, Func<PluginManifest, SecretKey?>? keys = null) =>
        PluginOutside.Through(new HttpClient(server), new([Air, Net]), "1.2").WithKeys(keys ?? (_ => Key)).For(of ?? Air);

    private static NoAnswerReason? Why(Answer<string> answer) => answer.Miss?.Why;

    [Theory]
    [InlineData("https://elsewhere.example/place")]
    [InlineData("https://data.example-net.example/online")]
    [InlineData("https://www.example-air.example/place")]
    [InlineData("https://ops.example-air.example.elsewhere.example/place")]
    [InlineData("http://ops.example-air.example/place")]
    [InlineData("https://ops.example-air.example:8443/place")]
    [InlineData("https://one@ops.example-air.example/place")]
    [InlineData("/place")]
    public async Task A_question_with_the_key_reaches_the_airlines_declared_host_or_nobody(string address)
    {
        var server = new Server();
        var read = 0;
        Assert.Equal(NoAnswerReason.Unreachable, Why(await Client(server, keys: _ => { read++; return Key; }).GetWithKeyAsync(address, default)));
        Assert.Empty(server.Asked);
        Assert.Equal(0, read);
        Assert.True((await Client(server).GetWithKeyAsync(Address, default)).Is(out var text));
        Assert.Equal(("XEXA", new Uri(Address), "Bearer " + Token), (text, server.Asked.Single().Address, server.Asked.Single().Key));
    }

    [Theory]
    [InlineData(HttpStatusCode.Redirect, "echo")]
    [InlineData(HttpStatusCode.TemporaryRedirect, "echo")]
    [InlineData(HttpStatusCode.Unauthorized, Token)]
    [InlineData(HttpStatusCode.Forbidden, Token)]
    [InlineData(HttpStatusCode.BadRequest, Token)]
    [InlineData(HttpStatusCode.OK, "you sent " + Token)]
    public async Task A_redirect_is_not_followed_and_the_key_is_in_no_answer(HttpStatusCode status, string body)
    {
        var server = new Server(status, body, "https://other.example/" + Token);
        var answer = await Client(server).GetWithKeyAsync(Address, default);
        Assert.False(answer.Is(out string? _));
        Assert.Equal(status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? NoAnswerReason.BadKey : NoAnswerReason.BadAnswer, Why(answer));
        Assert.Single(server.Asked);
        Assert.DoesNotContain("MARKER", answer.ToString());
        Assert.DoesNotContain("MARKER", JsonSerializer.Serialize(answer.Miss));
    }

    [Fact]
    public async Task The_key_is_in_no_answer_of_a_call_that_threw()
    {
        var answer = await Client(new Server(fails: "failed with Bearer " + Token)).GetWithKeyAsync(Address, default);
        Assert.Equal(NoAnswerReason.Unreachable, Why(answer));
        Assert.DoesNotContain("MARKER", answer.ToString());
    }

    [Fact]
    public async Task The_key_goes_only_on_a_question_that_asks_for_it_of_a_plugin_that_may_have_one()
    {
        var server = new Server();
        // Handed a key, a plugin that may have no secret gets none; and nothing is asked without it either.
        Assert.Equal(NoAnswerReason.NoKey, Why(await Client(server, Air with { Capabilities = [Capability.OutsideHttp] }).GetWithKeyAsync(Address, default)));
        Assert.Equal(NoAnswerReason.NoKey, Why(await Client(server, keys: _ => null).GetWithKeyAsync(Address, default)));
        Assert.Empty(server.Asked);
        Assert.True((await Client(server).GetAsync(Address, default)).Given);
        Assert.True((await Client(server).ReplyAsync(Address, default, null)).Given);
        Assert.Equal([null, null], server.Asked.Select(a => a.Key));
    }

    /// <summary>The slot is the plugin's own, and an airline's alone: the real flights' key goes only with the client that counts the credits.</summary>
    [Fact]
    public void Only_an_airlines_own_key_is_put_on_what_a_plugin_asks()
    {
        var plugins = Registries.Start([.. WayPoint.Plugins.BuiltIn.All, () => new ExampleAir(), () => new ExampleNet()], _log.Add);
        var slots = new SecretSlots(_folder.Path, new FakeProtector(), _log.Add);
        Assert.True(slots.For(WayPoint.Plugins.BuiltIn.KeyedFlights)!.Save(SecretKey.Parse("11111111-2222-3333-4444-5555aaaabbbb|OtherKeyThatIsWXYZ")!));
        Assert.All(plugins.All, p => Assert.Null(slots.OfAirline(plugins, p.Manifest!)));
        Assert.True(slots.For(Air)!.Save(Key));
        Assert.Equal([("exampleair", Key)], plugins.All.Select(p => (p.Id, Of: slots.OfAirline(plugins, p.Manifest!))).Where(p => p.Of is not null).Select(p => (p.Id, p.Of!)));
        Assert.Null(slots.OfAirline(null, Air));
        Assert.DoesNotContain(_log, l => l.Contains("MARKER"));
    }

    /// <summary>Saved, told as "set", never shown, refused where it is not one, and taken away: only as asked.</summary>
    [Fact]
    public async Task The_pilot_saves_it_and_takes_it_away_and_nothing_ever_says_it()
    {
        var plugins = Registries.Start([.. WayPoint.Plugins.BuiltIn.All, () => new ExampleAir()], _ => { });
        await using var host = await Host.Start(new QuietSource(), plugins: plugins);
        var slots = new SecretSlots(host.DataFolder, new FakeProtector(), host.Log.Enqueue);
        host.Setup.Keys = slots.For;
        List<string> said = [];
        async Task<HttpStatusCode> Post(object body, string plugin = "exampleair")
        {
            using var answer = await host.Http.PostAsJsonAsync($"/api/plugins/{plugin}/settings", body);
            said.Add(await answer.Content.ReadAsStringAsync());
            return answer.StatusCode;
        }
        async Task<JsonNode> Shown(string plugin = "exampleair")
        {
            var text = await host.Http.GetStringAsync("/api/plugins");
            said.AddRange([text, await host.Http.GetStringAsync("/api/setup"), await host.Http.GetStringAsync("/api/state")]);
            return JsonNode.Parse(text)!["plugins"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == plugin)!["settings"]!.AsArray().Single(s => s!["key"]!.GetValue<string>() == "key")!;
        }
        string Version() => host.Setup.View().Version;

        // The real flights' key is another plugin's: this one has none for that, and shows none of it.
        host.Keys.Key = SecretKey.Parse("11111111-2222-3333-4444-5555aaaabbbb|OtherKeyThatIsWXYZ");
        var shown = await Shown();
        Assert.Equal(("not set", null, null), (shown["value"]!.GetValue<string>(), shown["ending"], shown["remove"]));
        Assert.Equal("/api/plugins/exampleair/settings", shown["save"]!["route"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.Conflict, await Post(new { key = "key", value = Token, version = "old" }));
        foreach (var no in new object[] { "short", "with a space in the middle of it", 5, true, new[] { Token } })
            Assert.True(await Post(new { key = "key", value = no, version = Version() }) == HttpStatusCode.BadRequest);
        Assert.Null(slots.For(Air)!.Load());

        Assert.Equal(HttpStatusCode.OK, await Post(new { key = "key", value = Token, version = Version() }));
        Assert.Equal(Key, slots.For(Air)!.Load());
        shown = await Shown();
        Assert.Equal(("set", null), (shown["value"]!.GetValue<string>(), shown["ending"]));
        // What is no key takes away none that is saved.
        Assert.NotEqual(HttpStatusCode.OK, await Post(new { key = "key", value = 5, version = Version() }));
        Assert.NotEqual(HttpStatusCode.OK, await Post(new { key = "key", value = "", version = Version() }));
        Assert.Equal(Key, slots.For(Air)!.Load());
        // The real flights' stays with its own routes, which also count.
        Assert.Equal(HttpStatusCode.BadRequest, await Post(new { key = "key", value = (string?)null, version = Version() }, "fr24"));
        Assert.NotNull(host.Keys.Key);

        Assert.Equal(HttpStatusCode.OK, await Post(new { key = "key", value = (string?)null, version = Version() }));
        Assert.Null(slots.For(Air)!.Load());
        Assert.Equal("not set", (await Shown())["value"]!.GetValue<string>());
        var settings = Directory.GetFiles(host.DataFolder, "settings.json", SearchOption.AllDirectories).Select(File.ReadAllText);
        Assert.All(said.Concat(host.Log).Concat(settings), text => Assert.DoesNotContain("MARKER", text));
    }
}
