using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WayPoint.App;

namespace WayPoint.Tests;

/// <summary>A route that fails leaves one line in the log, with nothing in it that was sent or read.</summary>
public sealed class FailedRouteLogTests
{
    private const string Sent = "XAMPLE1";

    /// <summary>The program's own server with a few routes more: what each request was answered, and the log.</summary>
    private static async Task<(IReadOnlyList<HttpStatusCode> Answers, IReadOnlyList<string> Log)> Asked(Action<WebApplication> map, params HttpRequestMessage[] requests)
    {
        var log = new ConcurrentQueue<string>();
        WebServer.WebParts parts = null!;
        await using var host = await Host.Start(new QuietSource(), parted: p => parts = p with { Log = log.Enqueue });
        await using var web = WebServer.Build(new AppOptions { Port = 0 }, parts);
        map(web);
        await web.StartAsync();
        using var http = new HttpClient { BaseAddress = new(web.Urls.Single()), Timeout = TimeSpan.FromSeconds(10) };
        var answers = new List<HttpStatusCode>();
        foreach (var request in requests)
        {
            using var answer = await http.SendAsync(request);
            Assert.Empty(await answer.Content.ReadAsByteArrayAsync());
            answers.Add(answer.StatusCode);
        }
        return (answers, [.. log]);
    }

    private static HttpRequestMessage Request(string method, string path)
    {
        var request = new HttpRequestMessage(new(method), path);
        request.Headers.Add("X-Example", Sent);
        if (method == "POST") request.Content = new StringContent(Sent);
        return request;
    }

    private static async Task<IResult> Fails(string value)
    {
        await Task.Yield();
        throw new InvalidOperationException($"{value} was not found");
    }

    [Fact]
    public async Task B4_R1_a_route_that_throws_leaves_one_line_without_the_value_in_its_path_or_message()
    {
        var (answers, log) = await Asked(web =>
        {
            web.MapGet("/api/example/{id}", (string id) => Fails(id));
            web.MapPost("/api/example/{id}/lambda", IResult (string id) => throw new ArgumentException(id, id, new FormatException(id)));
        }, Request("GET", $"/api/example/{Sent}?key={Sent}"), Request("POST", $"/api/example/{Sent}/lambda?key={Sent}"));

        Assert.Equal([HttpStatusCode.InternalServerError, HttpStatusCode.InternalServerError], answers);
        Assert.Equal(
        [
            "Route failed: GET /api/example/{id}: InvalidOperationException in Fails.",
            $"Route failed: POST /api/example/{{id}}/lambda: ArgumentException in {nameof(B4_R1_a_route_that_throws_leaves_one_line_without_the_value_in_its_path_or_message)}.",
        ], log);
        Assert.All(log, line => Assert.DoesNotContain(Sent, line, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task B4_R1_what_was_sent_as_the_method_is_not_written_down()
    {
        var (answers, log) = await Asked(web => web.Map("/api/example/{id}", (string id) => Fails(id)), Request(Sent, $"/api/example/{Sent}"));

        Assert.Equal([HttpStatusCode.InternalServerError], answers);
        Assert.Equal(["Route failed: other /api/example/{id}: InvalidOperationException in Fails."], log);
    }

    [Fact]
    public async Task B4_R1_a_request_the_server_refuses_leaves_its_type_and_status_only()
    {
        var (answers, log) = await Asked(web => web.MapGet("/api/example/{id}", IResult (string id) => throw new BadHttpRequestException(id, 413)),
            Request("GET", $"/api/example/{Sent}"));

        Assert.Equal([HttpStatusCode.RequestEntityTooLarge], answers);
        Assert.Equal(["Route failed: BadHttpRequestException 413."], log);
    }
}
