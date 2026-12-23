using WayPoint.Tests.Plugins;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Events;
using WayPoint.Core.Lock;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Plans;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>Every press that reads a service again: one read each, never against a limit, never between wayPoint's own work.</summary>
public sealed class ReadAgainTests
{
    private const string Profiles = "/api/simbrief/profiles/read", Plan = "/api/plan/check", Network = "/api/events/read";
    private const string Flights = "/api/airline/read", Events = "/api/airline/events/read";

    private static object Body(string path) => path == Profiles ? new { type = "XTWN", registration = "X-EXMP" } : new { again = true };

    private static async Task<(HttpStatusCode Status, string? Code)> Press(Host host, string path)
    {
        var (status, body) = await host.Post(path, Body(path));
        return (status, (int)status >= 400 ? body.Code() : null);
    }

    /// <summary>Each of them is refused while something works: vAMSYS and the plan check for the open flight, the others for <paramref name="busy"/>.</summary>
    internal static async Task Refused(Host host, string busy, bool flight = true, string vamsys = "flight-open")
    {
        foreach (var path in new[] { Flights, Events, Network, Profiles, Plan })
        {
            var (status, code) = await Press(host, path);
            Assert.Equal((path, HttpStatusCode.Conflict, !flight ? busy : path is Flights or Events ? vamsys : path == Plan ? "flight-open" : busy), (path, status, code));
        }
    }

    /// <summary>The services behind the limiter, as the real sources stand behind it.</summary>
    private sealed class Services : IProfileSource, INetworkEventsSource, IPlanReads
    {
        public readonly ManualClock Clock = new();
        public readonly OutsideCalls Calls;
        public readonly Dictionary<string, int> Asked = new() { [Profiles] = 0, [Plan] = 0, [Network] = 0 };
        public IPlanReads Inner = null!;
        /// <summary>The services take until then to answer.</summary>
        public Task Slow = Task.CompletedTask;

        public Services(OutsideSites? sites = null) => Calls = new(null, Clock, _ => { }, sites ?? OutsideLimits.Sites);

        private async Task<bool> Ask(string what, string site)
        {
            if (Calls.Take(site).No) return false;
            lock (Asked) Asked[what]++;
            await Slow;
            return true;
        }

        public string Planner => Inner.Planner;
        public string? Site => Inner.Site;

        public async Task<ProfilesRead> ReadAsync(CancellationToken ct) =>
            await Ask(Profiles, OutsideSite.SimBrief) ? await Plugins.SimBriefPlugged.Listed(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "simbrief", "airframes.json"))) : new(null, "held");

        public async Task<NetworkRead<NetworkEventsRead>> ReadEventsAsync(CancellationToken ct) => await Ask(Network, OutsideSite.VatsimEvents)
            ? new NetworkRead<NetworkEventsRead>.Got(new([], DateTimeOffset.UtcNow), DateTimeOffset.UtcNow) : new NetworkRead<NetworkEventsRead>.NoAnswer(NoAnswerReason.Refused);

        public Task<PlanAnswer> ReadLatestAsync(PlannerId id, CancellationToken ct) => Inner.ReadLatestAsync(id, ct);
        public Task<PlanAnswer> ReadByIdAsync(PlannerId id, string staticId, CancellationToken ct) => Inner.ReadByIdAsync(id, staticId, ct);
        public async Task<PlanAnswer> PeekLatestAsync(PlannerId id, CancellationToken ct) =>
            await Ask(Plan, OutsideSite.SimBrief) ? await Inner.PeekLatestAsync(id, ct) : new PlanAnswer.NoAnswer("held");

        public async Task<Host> Host(string? pin = null)
        {
            var host = await Tests.Host.Start(new PumpedSource(), pages: new ScriptedPages(), events: this, outside: Calls, profiles: this, pin: pin,
                simBrief: inner => { Inner = inner; return this; });
            if (pin is not null) host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, pin));
            await host.SetUp();
            return host;
        }

        public async Task Looked(Host host) => await host.Until(s => s.GetProperty("offer").TryGetProperty("planLook", out var look) && look.GetProperty("state").GetString() != "checking");
    }

    [Theory]
    [InlineData(Profiles)]
    [InlineData(Plan)]
    [InlineData(Network)]
    public async Task A_hundred_presses_in_one_second_are_one_outside_call(string path)
    {
        var services = new Services();
        await using var host = await services.Host();
        var answer = new TaskCompletionSource();
        services.Slow = answer.Task;
        // Together while one runs, then one after the other.
        var together = Enumerable.Range(0, 50).Select(_ => Press(host, path)).ToList();
        for (var i = 0; i < 100 && services.Asked[path] == 0; i++) await Task.Delay(20);
        answer.SetResult();
        foreach (var (_, code) in await Task.WhenAll(together)) Assert.True(code is null or "too-early", code);
        if (path == Plan) await services.Looked(host);
        for (var i = 0; i < 50; i++) Assert.Equal((HttpStatusCode.Conflict, "too-early"), await Press(host, path));
        Assert.Equal(1, services.Asked[path]);
        services.Clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Null((await Press(host, path)).Code);
    }

    [Fact]
    public async Task The_plan_check_keeps_the_time_and_past_the_limit_the_plan_too()
    {
        var services = new Services();
        await using var host = await services.Host();
        Assert.Null((await Press(host, Plan)).Code);
        await services.Looked(host);
        var offer = (await host.State()).GetProperty("offer");
        var read = offer.GetProperty("planLook").GetProperty("readAt").GetDateTimeOffset();
        Assert.Equal(JsonValueKind.Object, offer.GetProperty("plan").ValueKind);
        services.Calls.Answered(OutsideSite.SimBrief, 429, TimeSpan.FromMinutes(15));
        var (status, body) = await host.Post(Plan);
        Assert.Equal((HttpStatusCode.Conflict, "too-early", "SimBrief asked wayPoint to wait. It can ask again at 10:15Z.", 900),
            (status, body.Code(), body.GetProperty("error").GetProperty("message").GetString(), body.GetProperty("waitSeconds").GetInt32()));
        offer = (await host.State()).GetProperty("offer");
        Assert.Equal((read, "found", JsonValueKind.Object), (offer.GetProperty("planLook").GetProperty("readAt").GetDateTimeOffset(),
            offer.GetProperty("planLook").GetProperty("state").GetString(), offer.GetProperty("plan").ValueKind));
        Assert.Equal(1, services.Asked[Plan]);
    }

    [Fact]
    public async Task The_plan_of_the_flight_is_not_read_again_before_the_time()
    {
        var services = new Services();
        await using var host = await services.Host();
        var id = (await host.Ok("/api/flights", Calls.Offline)).GetProperty("flight").GetProperty("id").GetString();
        services.Calls.Answered(OutsideSite.SimBrief, 429, TimeSpan.FromMinutes(15));
        var reads = host.SimBrief.Requests;
        var (status, body) = await host.Post($"/api/flights/{id}/plan/read", new { reason = "made" });
        Assert.Equal((HttpStatusCode.Conflict, "too-early", 900, reads), (status, body.Code(), body.GetProperty("waitSeconds").GetInt32(), host.SimBrief.Requests));
    }

    [Fact]
    public async Task The_profiles_carry_their_time_and_without_a_list_the_reason()
    {
        var services = new Services();
        await using var host = await services.Host();
        services.Calls.Answered(OutsideSite.SimBrief, 429, TimeSpan.FromMinutes(15));
        var none = await host.Http.GetFromJsonAsync<JsonElement>("/api/simbrief/profiles?type=XTWN&registration=X-EXMP");
        Assert.Equal(("cantRead", "SimBrief asked wayPoint to wait. It can ask again at 10:15Z.", 900),
            (none.GetProperty("state").GetString(), none.GetProperty("limit").GetString(), none.GetProperty("limitSeconds").GetInt32()));
        Assert.Equal(0, services.Asked[Profiles]);
        services.Clock.Advance(TimeSpan.FromMinutes(15));
        var (status, view) = await host.Post(Profiles, Body(Profiles));
        Assert.Equal((HttpStatusCode.OK, "ready"), (status, view.GetProperty("state").GetString()));
        Assert.InRange(view.GetProperty("readAt").GetDateTimeOffset(), DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.NotEmpty(view.GetProperty("listed").EnumerateArray());
        Assert.Equal("bad-type", (await host.Post(Profiles, new { type = "https://evil.example/" })).Item2.Code());
    }

    /// <summary>Nobody knows when a plugin that is not in use is back: the sentence, and no time that would hold the press.</summary>
    [Fact]
    public async Task The_profiles_of_a_planner_that_is_not_in_use_carry_the_reason_and_no_time()
    {
        var services = new Services(WayPoint.Core.Plugins.PluginRegistry.SitesDeclaredBy(WayPoint.Plugins.BuiltIn.All.Where(p => p().Manifest.Id != "simbrief")));
        await using var host = await services.Host();
        const string Words = "wayPoint did not ask this service: its plugin is not in use.";
        var none = await host.Http.GetFromJsonAsync<JsonElement>("/api/simbrief/profiles?type=XTWN&registration=X-EXMP");
        Assert.Equal(("cantRead", Words, JsonValueKind.Null),
            (none.GetProperty("state").GetString(), none.GetProperty("limit").GetString(), none.GetProperty("limitSeconds").ValueKind));
        var (status, body) = await host.Post(Profiles, Body(Profiles));
        Assert.Equal((HttpStatusCode.Conflict, "not-in-use", Words, false),
            (status, body.Code(), body.GetProperty("error").GetProperty("message").GetString(), body.TryGetProperty("waitSeconds", out _)));
        Assert.Equal(0, services.Asked[Profiles]);
    }

    [Fact]
    public async Task The_press_for_the_profiles_is_the_pages_own_only()
    {
        var pin = Pins.NewPin();
        var services = new Services();
        await using var host = await services.Host(pin);
        await host.Post("/api/settings/phone", new { on = true });
        async Task Nothing(HttpClient client, HttpStatusCode status, string code, Action<HttpRequestMessage>? change = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Profiles) { Content = JsonContent.Create(Body(Profiles)) };
            change?.Invoke(request);
            using var response = await client.SendAsync(request);
            Assert.Equal((status, code), (response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonElement>()).Code()));
            Assert.Equal(0, services.Asked[Profiles]);
        }
        await Nothing(host.Http, HttpStatusCode.Forbidden, "origin-refused", r => r.Headers.Add("Origin", "http://evil.example"));
        await Nothing(host.Http, HttpStatusCode.Forbidden, "host-refused", r => r.Headers.Host = $"evil.example:{host.Address.Port}");
        using var phone = host.PhoneClient();
        await Nothing(phone, HttpStatusCode.Unauthorized, "locked");
        Assert.Null((await Press(host, Profiles)).Code);
        Assert.Equal(1, services.Asked[Profiles]);
    }
}
