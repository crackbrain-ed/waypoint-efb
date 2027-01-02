using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WayPoint.Core;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>
/// Settings › Logbook, and the answers to the lines about a backup. Every press is the PC's alone; a phone sees only how it
/// stands. No route gives out a backup or its path.
/// </summary>
internal static class BackupRoutes
{
    private const string OnThePc = "Backups are handled on the PC.";

    private sealed record SwitchBody(bool? On);
    private sealed record UseBody(DateTimeOffset? At);

    public static void Map(WebApplication app, BackupService backups, Func<string> notSaved)
    {
        IResult Now() => Results.Json(backups.View(), Snapshot.Json);
        app.MapGet("/api/backup", Now);
        WebServer.PcOnlyRoute(app.MapPost("/api/backup/switch", async (HttpRequest request) =>
            await WebServer.Body<SwitchBody>(request) is not { On: { } on } ? WebServer.Refused(400, "bad-request", Words.NotUnderstood)
                : await backups.SwitchAsync(on) ? Now()
                : WebServer.Refused(503, "settings-unavailable", notSaved())), OnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/backup/again", async () => Answer(await backups.AgainAsync(), Now)), OnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/backup/leave", () =>
        {
            backups.PutAway();
            return Now();
        }), OnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/backup/use", async (HttpRequest request) =>
            Answer(await backups.UseAsync((await WebServer.Body<UseBody>(request))?.At), Now)), OnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/backup/folder", () => backups.OpenFolder() ? Now()
            : WebServer.Refused(503, "folder-not-opened", $"Windows didn't open the folder. It is in wayPoint's data folder as {StoreBackup.FolderName}.")).WithMetadata(new OpensWindow()), OnThePc);
    }

    private static IResult Answer(BackupAnswer answer, Func<IResult> now) => answer switch
    {
        BackupAnswer.Ok => now(),
        BackupAnswer.Changed => WebServer.Refused(409, "backup-changed", "That no longer applies. Nothing was changed."),
        BackupAnswer.NoRoom => WebServer.Refused(409, "backup-no-room", "The disk has too little free space to put the backup in place. Nothing was changed."),
        BackupAnswer.NotWhole => WebServer.Refused(409, "backup-not-whole", "That backup did not pass its check. Nothing was changed."),
        BackupAnswer.PutBack => WebServer.Refused(503, "backup-put-back", "The backup did not open. Your flights file is back as it was."),
        BackupAnswer.Stuck => WebServer.Refused(503, "backup-stuck", "The backup did not open, and your flights file could not be put back. Nothing was deleted: rename it back to waypoint.sqlite while wayPoint is closed."),
        BackupAnswer.InPlace => WebServer.Refused(503, "backup-failed", "The backup is in place, and the damaged file is kept. Restart wayPoint to use the backup."),
        _ => WebServer.Refused(503, "backup-failed", "The backup was not put in place. Nothing was changed. Try again."),
    };
}
