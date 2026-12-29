using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WayPoint.Core.Plugins;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>
/// The mark of a route whose press makes wayPoint open a window on the PC, or bring one forward: it can cover the sim, so the
/// tablet's version asks first. Its list is in src/web/src/onThePc.ts; a test compares the two.
/// </summary>
internal sealed class OpensWindow;

public sealed record PcOpening(IUrlOpener Opener, Action<string> Log, TimeProvider Clock)
{
    private readonly PcHold _hold = new();

    /// <summary>A page was opened on the PC a moment ago, so this one is not. Else it counts as the last.</summary>
    public bool Early() => _hold.Early(Clock);
}

/// <summary>The time between two pages in the PC's browser, for every route whose press opens one at once.</summary>
internal sealed class PcHold
{
    private readonly Lock _gate = new();
    private long? _last;

    public bool Early(TimeProvider clock)
    {
        lock (_gate)
        {
            if (_last is { } then && clock.GetElapsedTime(then) < OpenRoutes.Every) return true;
            _last = clock.GetTimestamp();
            return false;
        }
    }
}

/// <summary>
/// A link pressed in the tablet's version: its page opens in the PC's browser. The body names it and never holds an address;
/// what it leads to is looked up here and then checked (<see cref="PcLinks"/>).
/// </summary>
internal static class OpenRoutes
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(2);

    /// <summary>Anything more in the body, such as an address, and it is not read at all.</summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record OpenBody(string? Name, string? Id);

    public static void Map(WebApplication app, PcOpening opening, SnapshotHub hub, SetupService? setup, EventsService? events, PluginRegistry? plugins)
    {
        var pages = PcLinks.Pages(plugins);

        async Task<string?> Held(string name, string id)
        {
            var flight = hub.Latest.Flight is { } open && open.Id == id ? open : null;
            return name switch
            {
                PcLinks.Ofp => flight?.Plan?.Ofp,
                PcLinks.Charts => flight?.Plan?.Charts,
                PcLinks.NetworkEvent => events is null ? null : (await events.ViewAsync()).Network.FirstOrDefault(e => $"{e.Id}" == id)?.Link,
                PcLinks.AirlineEvent => events is null ? null : (await events.ViewAsync()).Airline.Events.FirstOrDefault(e => e.Id == id)?.Link,
                _ => null,
            };
        }

        WebServer.PcOnlyRoute(app.MapPost("/api/pc/open", async (HttpRequest request) =>
        {
            var body = await WebServer.Body<OpenBody>(request);
            // A name that is not known is not logged: it could be any text.
            if (body?.Name is not { } name || !(PcLinks.IsKind(name) ? body.Id is not null : pages.ContainsKey(name) && body.Id is null))
            {
                opening.Log("Open on the PC: refused, not a page wayPoint knows.");
                return WebServer.Refused(400, "unknown-page", "wayPoint doesn't know that page. Nothing was opened.");
            }
            var address = PcLinks.IsKind(name) ? await Held(name, body.Id!) : pages[name];
            if (PcLinks.Check(name, address, setup?.Settings.Airline, plugins, plugins?.Scenarios.Of(hub.Latest.Flight?.Start?.Scenario)) is not { } checkedAddress)
            {
                opening.Log($"Open on the PC: {name}, {(address is null ? "not there" : "refused, not one of its hosts")}.");
                return address is null ? WebServer.Refused(404, "no-page", "That page is no longer there. Nothing was opened.")
                    : WebServer.Refused(409, "page-refused", "That link leads somewhere wayPoint doesn't know. Nothing was opened.");
            }
            if (opening.Early())
            {
                opening.Log($"Open on the PC: {name}, refused, too soon after the last.");
                return CommandAnswers.Refusal(CommandResult.OpenedJustNow);
            }
            var opened = opening.Opener.OpenClicked(checkedAddress);
            opening.Log($"Open on the PC: {name}, {(opened ? "opened" : "not opened")}.");
            return opened ? Results.Json(new { opened = true }, Snapshot.Json)
                : WebServer.Refused(503, "not-opened", "The browser on the PC didn't open. Open the page there yourself.");
        }).WithMetadata(new OpensWindow()), "This opens pages on the PC only.");
    }
}
