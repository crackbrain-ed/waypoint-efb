using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>
/// Settings › Phone and tablet, the card "In the sim's tablet": for the PC's window alone. No route reads a body: the folder
/// comes from the sim's own settings or from Windows' folder window, never from a request, and no answer names a path.
/// </summary>
internal static class TabletRoutes
{
    private const string OnThePc = "The app in the sim's tablet is added and removed on the PC.";

    public static void Map(WebApplication app, TabletService tablet)
    {
        IResult Answer(TabletAnswer answer) => answer switch
        {
            TabletAnswer.Ok => Results.Json(tablet.View(), Snapshot.Json),
            TabletAnswer.Changed => WebServer.Refused(409, "tablet-changed", "That no longer applies. Nothing was changed."),
            TabletAnswer.DialogOpen => WebServer.Refused(409, "dialog-open", "The folder window is already open on the PC."),
            TabletAnswer.NoDialog => WebServer.Refused(503, "no-dialog", "wayPoint can't open the folder window."),
            TabletAnswer.NotCommunity => WebServer.Refused(400, "not-community", "Choose the folder that is named Community, not a link to it. Nothing was changed."),
            _ => WebServer.Refused(503, "settings-unavailable", "wayPoint can't save your setup. Nothing was changed."),
        };
        WebServer.PcOnlyRoute(app.MapGet("/api/tablet", () => Answer(TabletAnswer.Ok)), OnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/tablet/add", async () => Answer(await tablet.PressAsync(true))), OnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/tablet/remove", async () => Answer(await tablet.PressAsync(false))), OnThePc);
        WebServer.PcOnlyRoute(app.MapPost("/api/tablet/folder", async () => Answer(await tablet.ChooseAsync())).WithMetadata(new OpensWindow()), OnThePc);
    }
}
