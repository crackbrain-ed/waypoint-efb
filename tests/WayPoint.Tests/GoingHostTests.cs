using System.Net;
using System.Text.Json;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The presses about the way, as a page sends them.</summary>
public sealed class GoingHostTests
{
    [Fact]
    public async Task Each_press_is_taken_once_and_what_is_over_unknown_or_locked_is_refused()
    {
        await using var run = await VPilotHostTests.Run.Start();
        await run.Filed();
        var (lon, feet) = (-25d, 500d);
        await Fly(3, 0.003, 0, ground: true);
        // At sixteen miles a minute, so that few seconds are needed.
        await Fly(45, 0.0055, 300);
        await Fly(230, 0.0055, 0);
        await Fly(225, -0.0055, -6);
        var ask = (await Flight()).GetProperty("goingAsk");
        Assert.Equal(("back", "XEXA", """["yes","no"]"""), (Text(ask, "kind"), Text(ask, "airport"), ask.GetProperty("answers").GetRawText()));
        var at = Text(ask, "at");

        await Refused("yes", new { airport = "XEXA", at = "2026-01-01T00:00:00+00:00" });
        await Refused("yes", new { airport = "XEXB", at });
        await Refused("yes", null);
        await Refused("nothing", new { airport = "XEXA", at });
        await Refused("0", new { airport = "XEXA", at });
        await Refused("undo", new { airport = "XEXA" });
        await Refused("other", new { airport = "XQQQ" }, HttpStatusCode.BadRequest, "bad-code");
        await Refused("other", new { airport = "xexa" }, HttpStatusCode.BadRequest, "bad-code");
        Assert.NotEqual(HttpStatusCode.OK, (await run.Host.Post("/api/flights/another/going/yes", new { airport = "XEXA", at })).Status);
        Assert.False((await Flight()).TryGetProperty("goingTo", out _));

        await run.Host.Ok(Path("yes"), new { airport = "XEXA", at });
        await run.Host.Ok(Path("yes"), new { airport = "XEXA", at });
        var going = (await Flight()).GetProperty("goingTo");
        Assert.Equal(("back", "XEXA", "XEXB", at), (Text(going, "kind"), Text(going, "airport"), Text(going, "booked"), Text(going, "seenAt")));
        await Refused("no", new { airport = "XEXA", at });
        await run.Host.Ok(Path("undo"), new { airport = "XEXA" });
        Assert.False((await Flight()).TryGetProperty("goingTo", out _));
        await run.Host.Ok(Path("other"), new { airport = "XEXA" });

        var read = (await run.Host.State()).GetProperty("sim").GetProperty("lastSampleAt").GetString();
        await Hung("crashed", new { since = read }, HttpStatusCode.Conflict);
        for (var i = 0; i < 125; i++)
        {
            run.Source.Hand.Advance(TimeSpan.FromSeconds(1));
            await run.Host.Worker.Command((s, now) => { s.Tick(now); return true; });
        }
        Assert.Equal(read, Text((await Flight()).GetProperty("hungAsk"), "since"));
        await Hung("crashed", null, HttpStatusCode.Conflict);
        await Hung("1", new { since = read }, HttpStatusCode.Conflict);
        await Hung("wait", new { since = read }, HttpStatusCode.OK);
        Assert.False((await Flight()).TryGetProperty("hungAsk", out _));
        await Hung("crashed", new { since = read }, HttpStatusCode.Conflict);
        Assert.Equal("open", Text(await Flight(), "status"));

        var foreign = new HttpRequestMessage(HttpMethod.Post, Path("undo")) { Content = System.Net.Http.Json.JsonContent.Create(new { airport = "XEXA" }) };
        foreign.Headers.Add("Origin", "http://example.com");
        using (var refused = await run.Host.Http.SendAsync(foreign)) Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        await run.Host.Lock.SetAsync(Pins.NewPin(), null, null);
        run.Host.Lock.LockAll();
        Assert.Equal(HttpStatusCode.Unauthorized, (await run.Host.Post(Path("undo"), new { airport = "XEXA" })).Status);

        string Path(string press) => $"/api/flights/{run.Id}/going/{press}";
        async Task<JsonElement> Flight() => (await run.Host.State()).GetProperty("flight");
        static string? Text(JsonElement of, string name) => of.GetProperty(name).GetString();

        async Task Hung(string press, object? body, HttpStatusCode status) =>
            Assert.Equal(status, (await run.Host.Post($"/api/flights/{run.Id}/hung/{press}", body)).Status);

        async Task Refused(string press, object? body, HttpStatusCode status = HttpStatusCode.Conflict, string code = "going-over")
        {
            var (was, answer) = await run.Host.Post(Path(press), body);
            Assert.Equal((status, code), (was, answer.Code()));
        }

        async Task Fly(int seconds, double east, double up, bool ground = false)
        {
            for (var i = 0; i < seconds; i++)
            {
                (lon, feet) = (lon + east, feet + up);
                var sample = ground ? Ground(60, true, lon: lon) : Air(feet, 0, feet - 500) with { Longitude = lon, GroundSpeedKt = 970 };
                await run.Signal(now => new SimSampled(now, sample));
                await run.Host.Worker.Command((s, now) => { s.Tick(now); return true; });
            }
        }
    }
}
