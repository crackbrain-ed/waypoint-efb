using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Setup;
using WayPoint.Tests.Plugins;

namespace WayPoint.Tests;

/// <summary>The real client's history reads against a server on loopback. Nothing leaves this PC.</summary>
public sealed class HistoryHttpTests
{
    private static readonly MemberId Id = new("9000001");

    /// <summary>Sends VATSIM's API address to the local server; anything else fails the test.</summary>
    private sealed class ToLoopback(Uri server) : DelegatingHandler(new HttpClientHandler { AllowAutoRedirect = false })
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal("https://api.vatsim.net", request.RequestUri!.GetLeftPart(UriPartial.Authority));
            request.RequestUri = new Uri(server, request.RequestUri.PathAndQuery);
            return base.SendAsync(request, ct);
        }
    }

    private static async Task With(RequestDelegate serve, Func<PluginNetwork, Task> test)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(System.Net.IPAddress.Loopback, 0));
        await using var app = builder.Build();
        app.Run(serve);
        await app.StartAsync();
        var address = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        using var http = new HttpClient(new ToLoopback(address));
        await test(VatsimPlugged.Over(http, sites: VatsimPlugged.Within(TimeSpan.FromSeconds(2))));
    }

    private static NoAnswerReason Why<T>(NetworkRead<T> read) => Assert.IsType<NetworkRead<T>.NoAnswer>(read).Why;

    [Fact]
    public async Task The_three_reads_ask_their_own_paths_without_anything_personal_in_the_agent()
    {
        List<string> asked = [], agents = [];
        await With(context =>
        {
            asked.Add(context.Request.Path + context.Request.QueryString);
            agents.Add(context.Request.Headers.UserAgent.ToString());
            return context.Response.WriteAsync(context.Request.Path.Value!.EndsWith("stats") ? """{"pilot":1}""" : "[]");
        }, async source =>
        {
            Assert.IsType<NetworkRead<HistoryFilings>.Got>(await source.ReadHistoryFilingsAsync(Id, default));
            Assert.IsType<NetworkRead<MemberStats>.Got>(await source.ReadStatsAsync(Id, default));
            Assert.IsType<NetworkRead<HistoryPage>.Got>(await source.ReadHistoryAsync(Id, 200, 100, default));
        });
        Assert.Equal(["/v2/members/9000001/flightplans", "/v2/members/9000001/stats", "/v2/members/9000001/history?limit=100&offset=200"], asked);
        Assert.All(agents, a => Assert.Equal("wayPoint/1.2", a));
    }

    [Theory]
    [InlineData(403, NoAnswerReason.Refused)]
    [InlineData(429, NoAnswerReason.Refused)]
    [InlineData(302, NoAnswerReason.BadAnswer)]
    public async Task A_status_is_no_answer(int status, NoAnswerReason why) => await With(context =>
    {
        context.Response.StatusCode = status;
        context.Response.Headers.Location = "https://api.vatsim.net/elsewhere";
        return Task.CompletedTask;
    }, async source => Assert.Equal(why, Why(await source.ReadHistoryAsync(Id, 0, 100, default))));

    [Fact]
    public async Task An_answer_over_2_MB_is_not_taken() => await With(
        context => context.Response.WriteAsync("[" + new string(' ', 2 * 1024 * 1024) + "]"),
        async source => Assert.Equal(NoAnswerReason.BadAnswer, Why(await source.ReadHistoryAsync(Id, 0, 100, default))));

    [Fact]
    public async Task A_silent_server_times_out() => await With(
        context => Task.Delay(Timeout.Infinite, context.RequestAborted),
        async source => Assert.Equal(NoAnswerReason.Timeout, Why(await source.ReadStatsAsync(Id, default))));

    [Fact]
    public async Task A_broken_body_is_no_answer() => await With(async context =>
    {
        context.Response.ContentLength = 100;
        await context.Response.WriteAsync("[");
        await context.Response.Body.FlushAsync();
        context.Abort();
    }, async source => Assert.Equal(NoAnswerReason.Unreachable, Why(await source.ReadHistoryAsync(Id, 0, 100, default))));
}
