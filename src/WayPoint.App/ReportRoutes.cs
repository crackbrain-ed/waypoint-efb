using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WayPoint.Core.Report;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <param name="Installed">By the installer, not run from a folder.</param>
/// <param name="Before">The run before this one.</param>
/// <param name="Log">The end of the log, read anew for each report.</param>
public sealed record ReportSource(string Version, bool Installed, LastRun Before, Func<string> Log);

/// <summary>
/// What wayPoint adds to a report, and the answer to the line about a crash. Open to a phone: a report is written there
/// too. Nothing here goes to GitHub: the page makes a link, and the pilot opens it.
/// </summary>
internal static class ReportRoutes
{
    public static void Map(WebApplication app, ReportSource source, SnapshotHub hub, WayPoint.Core.Setup.ProgramList programs)
    {
        app.MapGet("/api/report/facts", (HttpContext context, string? kind, string? last) => kind switch
        {
            "problem" => Results.Json(ReportFacts.From(hub.Latest, source.Version, source.Installed, Environment.OSVersion.Version,
                WebServer.FromThisPc(context), (last == "1" ? source.Before : LastRun.Parse(source.Log())).Entries, programs, Services.ReportWords), Snapshot.Json),
            "idea" => Results.Json(new[] { ReportFacts.Version(source.Version, source.Installed) }, Snapshot.Json),
            _ => WebServer.Refused(400, "unknown-kind", "wayPoint didn't understand that."),
        });
        app.MapPost("/api/report/crash/seen", () =>
        {
            hub.CrashedLastTime = false;
            return Results.Json(new { seen = true }, Snapshot.Json);
        });
    }
}
