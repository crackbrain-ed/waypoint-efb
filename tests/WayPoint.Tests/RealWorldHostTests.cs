using WayPoint.Core.Plugins;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;

namespace WayPoint.Tests;

/// <summary>The key, the ceiling, the twin line and the comparison, over the fake run and its fixture sources.</summary>
public sealed class RealWorldHostTests
{
    private const string Token = "tok-abcdefghijklmnop-WXYZ";

    private static async Task<JsonElement> View(Host host) => await host.Http.GetFromJsonAsync<JsonElement>("/api/setup");

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Key(Host host, string token, string? version = null) =>
        await host.Post("/api/setup/fr24", new { token, version = version ?? (await View(host)).GetProperty("version").GetString() });

    private static string Fr24State(JsonElement view) => view.GetProperty("flows").GetProperty("justFly").EnumerateArray()
        .Single(l => l.GetProperty("id").GetString() == "fr24").GetProperty("state").GetString()!;

    [Fact]
    public async Task Saving_a_good_key_stores_it_and_shows_only_the_last_four_and_the_token_is_in_no_log_line()
    {
        await using var host = await Host.Start(new QuietSource());
        var (status, body) = await Key(host, Token);
        Assert.Equal(HttpStatusCode.OK, status);
        var account = body.GetProperty("realWorld");
        Assert.Equal(("WXYZ", true, "account"), (account.GetProperty("last4").GetString(), account.GetProperty("hasKey").GetBoolean(), Fr24State(body)));
        Assert.Equal(SecretKey.Parse(Token), host.Keys.Key);
        Assert.DoesNotContain(Token, body.GetRawText());
        Assert.DoesNotContain(Token, (await View(host)).GetRawText());
        Assert.DoesNotContain(host.Log, line => line.Contains(Token));
    }

    [Fact]
    public async Task A_bad_key_is_refused_and_nothing_is_saved_and_so_is_a_bad_form_and_a_stale_page()
    {
        await using var host = await Host.Start(new QuietSource());
        var (status, body) = await Key(host, "invalid-abcdefghijklmnop");
        Assert.Equal((HttpStatusCode.BadRequest, "fr24-bad-key"), (status, body.Code()));
        Assert.Equal("Flightradar24 did not accept this key. Nothing was saved.", body.GetProperty("error").GetProperty("message").GetString());
        (status, body) = await Key(host, "short");
        Assert.Equal((HttpStatusCode.BadRequest, "fr24-bad-format"), (status, body.Code()));
        (status, body) = await Key(host, Token, "stale");
        Assert.Equal((HttpStatusCode.Conflict, "setup-changed"), (status, body.Code()));
        Assert.Null(host.Keys.Key);
        Assert.Equal("notSetUp", Fr24State(await View(host)));
    }

    [Fact]
    public async Task Removing_the_key_returns_the_line_to_not_added()
    {
        await using var host = await Host.Start(new QuietSource());
        await Key(host, Token);
        var removed = await host.Ok("/api/setup/fr24/remove", new { version = (await View(host)).GetProperty("version").GetString() });
        Assert.Equal("notSetUp", Fr24State(removed));
        Assert.Null(host.Keys.Key);
    }

    [Fact]
    public async Task The_ceiling_outside_zero_to_100000_is_refused_and_one_inside_is_kept()
    {
        await using var host = await Host.Start(new QuietSource());
        async Task<(HttpStatusCode Status, JsonElement Body)> Ceiling(int n) =>
            await host.Post("/api/setup/fr24-ceiling", new { ceiling = n, version = (await View(host)).GetProperty("version").GetString() });
        var (status, body) = await Ceiling(100_001);
        Assert.Equal((HttpStatusCode.BadRequest, "bad-ceiling"), (status, body.Code()));
        Assert.Equal(2000, (await View(host)).GetProperty("realWorld").GetProperty("ceiling").GetInt32());
        (status, body) = await Ceiling(750);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(750, body.GetProperty("realWorld").GetProperty("ceiling").GetInt32());
        (status, body) = await host.Post("/api/setup/fr24-ceiling", new { ceiling = 5, version = "stale" });
        Assert.Equal((HttpStatusCode.Conflict, "setup-changed"), (status, body.Code()));
    }

    [Fact]
    public async Task The_key_routes_are_for_this_PC_only()
    {
        await using var host = await Host.Start(new QuietSource());
        var pc = host.PcOnlyRoutes();
        Assert.Contains("/api/setup/fr24", pc);
        Assert.Contains("/api/setup/fr24/remove", pc);
    }

    [Fact]
    public async Task The_usage_read_costs_nothing_and_answers_the_setup()
    {
        await using var host = await Host.Start(new QuietSource());
        await Key(host, Token);
        var view = await host.Ok("/api/setup/fr24/usage", new { });
        Assert.Equal(23, view.GetProperty("realWorld").GetProperty("fr24Last30Days").GetInt32());
    }

    [Fact]
    public async Task The_twin_line_shows_after_the_plan_is_seen_and_the_comparison_draws_the_real_line()
    {
        // The replay and the worker's rounds on one quick clock: as many seconds of the flight between two rounds as in the program at 60x.
        var clock = new QuickClock();
        var source = new GatedSource(60, real: clock);
        await using var host = await Host.Start(source, rounds: clock);
        await host.SetUp();
        await host.Ok("/api/flights", Calls.Offline);
        var state = await host.Until(Calls.ReadIdle);
        var id = state.GetProperty("flight").GetProperty("id").GetString()!;
        Assert.False(state.GetProperty("flight").TryGetProperty("twin", out _), "nothing is asked before the booking is made: " + state.GetProperty("flight").GetRawText()[..400]);
        await host.Ok($"/api/flights/{id}/plan/read", new { reason = "made" });
        // No key, so the free source answers: the route of the plan's callsign is the booked one.
        state = await host.Until(s => s.GetProperty("flight").TryGetProperty("twin", out _));
        var twin = state.GetProperty("flight").GetProperty("twin");
        Assert.Equal(("adsblol", "route", "XAMPLE1", "Data: adsb.lol (ODbL)"),
            (twin.GetProperty("source").GetString(), twin.GetProperty("outcome").GetString(), twin.GetProperty("number").GetString(), twin.GetProperty("attribution").GetString()));
        source.Release();
        // The line stays through the rest of the flight.
        state = await host.Until(s => s.GetProperty("flight").GetProperty("status").GetString() == "completed"
            && s.GetProperty("recorder").GetProperty("state").GetString() == "idle");
        Assert.True(state.GetProperty("flight").TryGetProperty("twin", out _));

        var debrief = await host.Http.GetFromJsonAsync<JsonElement>($"/api/flights/{id}/debrief");
        var real = debrief.GetProperty("real");
        Assert.Equal(("available", 0), (real.GetProperty("compare").GetProperty("state").GetString(), real.GetProperty("compare").GetProperty("credits").GetInt32()));
        Assert.True(!real.TryGetProperty("profile", out var prof) || prof.ValueKind == JsonValueKind.Null, real.GetRawText());

        await host.Ok($"/api/flights/{id}/real/compare", new { });
        real = (await host.Http.GetFromJsonAsync<JsonElement>($"/api/flights/{id}/debrief")).GetProperty("real");
        Assert.Equal("done", real.GetProperty("compare").GetProperty("state").GetString());
        Assert.Equal(5, real.GetProperty("lines").GetArrayLength());
        var profile = real.GetProperty("profile");
        Assert.All(new[] { "flown", "plan", "real" }, series => Assert.NotEqual(0, profile.GetProperty(series).GetArrayLength()));
        // A second press asks nothing and changes nothing.
        await host.Ok($"/api/flights/{id}/real/compare", new { });
    }

    [Fact]
    public async Task A_comparison_of_an_unknown_flight_is_refused()
    {
        await using var host = await Host.Start(new QuietSource());
        var (status, body) = await host.Post("/api/flights/nope/real/compare", new { });
        Assert.Equal((HttpStatusCode.NotFound, "no-flight"), (status, body.Code()));
    }

    [Fact]
    public async Task A_flights_file_that_cant_be_used_is_told_with_what_was_not_saved()
    {
        await using var host = await Host.Start(new QuietSource(), store: _ => new ReopeningStore(() => throw new StoreException("store-unavailable", "locked")));
        static string? Says(JsonElement body) => body.GetProperty("error").GetProperty("message").GetString();
        var (status, body) = await host.Post("/api/flights/a/real/compare", new { });
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "wayPoint can't use your flights file now. Try again later."), (status, Says(body)));
        (status, body) = await Key(host, Token);
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "wayPoint can't use your flights file now. Nothing was saved. Try again later."), (status, Says(body)));
        Assert.Null(host.Keys.Key);
    }
}
