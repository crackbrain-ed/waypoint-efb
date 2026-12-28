using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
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
    public async Task A_part_of_the_page_that_fails_leaves_one_line_of_names_and_nothing_else_of_what_was_sent()
    {
        static HttpRequestMessage Told(object body) => new(HttpMethod.Post, "/api/page/fault") { Content = JsonContent.Create(body) };
        var log = new ConcurrentQueue<string>();
        WebServer.WebParts parts = null!;
        await using var host = await Host.Start(new QuietSource(), parted: p => parts = p with { Log = log.Enqueue });
        await using var web = WebServer.Build(new AppOptions { Port = 0 }, parts);
        await web.StartAsync();
        using var http = new HttpClient { BaseAddress = new(web.Urls.Single()) };
        async Task<HttpStatusCode> Send(object body) { using var answer = await http.SendAsync(Told(body)); return answer.StatusCode; }

        object known = new { part = "answer.evening", kind = "TypeError", at = "Answer-Ab1_x.js:1:2345", message = Sent, stack = Sent };
        Assert.Equal(HttpStatusCode.OK, await Send(known));
        Assert.Equal(HttpStatusCode.OK, await Send(known));
        Assert.Equal(HttpStatusCode.OK, await Send(new { part = "flight.score", kind = "TypeError", at = $"C:\\{Sent}.js:1:2" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { part = $"answer {Sent}", kind = "TypeError" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { part = "answer.evening\nPage", kind = "TypeError" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { part = "answer.evening", kind = $"{Sent} was not found" }));
        // A name with a line break behind it is no name either.
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { part = "answer.night\n", kind = "TypeError" }));
        Assert.Equal(HttpStatusCode.BadRequest, await Send(new { part = "answer.night", kind = "TypeError\n" }));
        Assert.Equal(HttpStatusCode.OK, await Send(new { part = "answer.night", kind = "TypeError", at = "Answer-Ab1_x.js:1:2345\n" }));
        Assert.Equal(["Page: answer.evening can't be shown: TypeError at Answer-Ab1_x.js:1:2345.", "Page: flight.score can't be shown: TypeError.", "Page: answer.night can't be shown: TypeError."], log);

        for (var i = 0; i < 2 * PageFaults.Most; i++) await Send(new { part = $"answer.x{i}", kind = "TypeError" });
        Assert.Equal(PageFaults.Most, log.Count);
    }

    /// <summary>A2b.9: the page gave its request up. Nothing failed, so nothing is written.</summary>
    [Fact]
    public async Task A_request_the_page_gave_up_leaves_no_line()
    {
        var log = new ConcurrentQueue<string>();
        TaskCompletionSource came = new(TaskCreationOptions.RunContinuationsAsynchronously), over = new(TaskCreationOptions.RunContinuationsAsynchronously);
        WebServer.WebParts parts = null!;
        await using var host = await Host.Start(new QuietSource(), parted: p => parts = p with { Log = log.Enqueue });
        await using (var web = WebServer.Build(new AppOptions { Port = 0 }, parts))
        {
            web.MapGet("/api/example/{id}", async (HttpContext context) =>
            {
                context.Response.OnCompleted(() => { over.TrySetResult(); return Task.CompletedTask; });
                came.SetResult();
                await Task.Delay(Timeout.Infinite, context.RequestAborted);
            });
            await web.StartAsync();
            using var http = new HttpClient { BaseAddress = new(web.Urls.Single()) };
            using var gone = new CancellationTokenSource();
            var asked = http.GetAsync($"/api/example/{Sent}", gone.Token);
            await came.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await gone.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asked);
            await over.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        Assert.Empty(log);
    }

    /// <summary>A2b.9: a cancel of wayPoint's own, while the page still waits for its answer, is a fault.</summary>
    [Fact]
    public async Task A_cancel_while_the_page_still_waits_is_written_down()
    {
        var (answers, log) = await Asked(web => web.MapGet("/api/example/{id}", async Task<IResult> (string id) =>
        {
            await Task.Yield();
            throw new OperationCanceledException(id);
        }), Request("GET", $"/api/example/{Sent}"));

        Assert.Equal([HttpStatusCode.InternalServerError], answers);
        Assert.Matches("^Route failed: GET /api/example/{id}: OperationCanceledException in \\w+\\.$", Assert.Single(log));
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
