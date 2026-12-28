using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace WayPoint.App;

/// <summary>A part of the page that can't be drawn, as the page tells it: one line in wayPoint's log for each fault.</summary>
/// <remarks>Only names out of wayPoint's own code are written. Words the page sends are not: they can name what is in a flight.</remarks>
internal static partial class PageFaults
{
    /// <summary>For one run: a page that fails again and again can't fill the log.</summary>
    internal const int Most = 40;

    private sealed record Body(string? Part, string? Kind, string? At);

    [GeneratedRegex(@"^[a-z][A-Za-z0-9-]{0,30}(\.[A-Za-z0-9-]{1,40})?\z")] private static partial Regex Part();
    [GeneratedRegex(@"^[A-Z][A-Za-z]{2,30}\z")] private static partial Regex Kind();
    [GeneratedRegex(@"^[\w-]{1,60}\.js:[0-9]{1,8}:[0-9]{1,8}\z", RegexOptions.ECMAScript)] private static partial Regex At();

    internal static void Map(WebApplication app, Action<string>? log)
    {
        ConcurrentDictionary<string, bool> told = new();
        app.MapPost("/api/page/fault", async (HttpRequest request) =>
        {
            if (await WebServer.Body<Body>(request) is not { Part: { } part, Kind: { } kind } body || !Part().IsMatch(part) || !Kind().IsMatch(kind)) return WebServer.BadRequest();
            var line = $"Page: {part} can't be shown: {kind}{(body.At is { } at && At().IsMatch(at) ? $" at {at}" : "")}.";
            if (told.Count < Most && told.TryAdd(line, true)) log?.Invoke(line);
            return Results.Json(new { });
        });
    }
}
