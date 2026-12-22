using Microsoft.AspNetCore.Http;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.VPilot;
using static WayPoint.App.CommandAnswers;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

/// <summary>What connecting and disconnecting vPilot needs. Without it nothing is ever sent.</summary>
/// <param name="Clock">Real time, never the replay's: the countdown is the pilot's.</param>
public sealed record VPilotParts(IVPilotLink Link, TimeProvider Clock)
{
    /// <summary>Installs the plugin; null where nothing may be written beside vPilot.</summary>
    public VPilotPluginFolder? Folder { get; init; }
}

public sealed partial class SessionWorker
{
    private Task _vpilotLoop = Task.CompletedTask;
    /// <summary>One turn at a time, so a command still waiting is never overtaken.</summary>
    private readonly SemaphoreSlim _vpilotTurn = new(1, 1);
    private readonly long _vpilotFrom;
    private long? _installedAt;
    /// <summary>How often the plugin's file is looked at.</summary>
    private static readonly TimeSpan InstallPace = TimeSpan.FromSeconds(5);

    private async Task PollToConnect()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do await PollVPilotAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One turn: decided on the session's channel, the command sent off it.</summary>
    public async Task PollVPilotAsync()
    {
        if (_plans is not { VPilot: { } parts }) return;
        try
        {
            await _vpilotTurn.WaitAsync(_stop.Token);
            try { await VPilotTurn(parts); }
            finally { _vpilotTurn.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Connecting vPilot failed: {e.GetType().Name}"); }
    }

    /// <summary>
    /// The plugin is there while the switch is on, setup is stored and vPilot is ticked. vPilot itself is asked whether it
    /// runs, as the tools' poll looks at ticked tools only.
    /// </summary>
    private async Task InstallPlugin(VPilotParts parts)
    {
        if (parts.Folder is not { } folder || _plans is not { } plans) return;
        if (_installedAt is { } at && parts.Clock.GetElapsedTime(at) < InstallPace) return;
        _installedAt = parts.Clock.GetTimestamp();
        var settings = plans.Setup.Settings;
        var on = settings.ConnectForMe && settings.Stored && settings.Tools.GetValueOrDefault(Tools.VPilot);
        plans.Setup.Plugin = await Task.Run(() => folder.Apply(on), _stop.Token);
    }

    private async Task VPilotTurn(VPilotParts parts)
    {
        await InstallPlugin(parts);
        var due = await Command((s, now) =>
        {
            // The pipe is there only while the switch is on.
            parts.Link.Listen(s.ConnectsForMe);
            return s.VPilotTurn(now, parts.Clock.GetElapsedTime(_vpilotFrom), ScreenSeen(), parts.Link.State);
        });
        if (due is var (flightId, command)) await SendVPilot(parts, flightId, command);
    }

    private async Task SendVPilot(VPilotParts parts, string flightId, VPilotCommand command)
    {
        // The tick or the switch may have gone since it was decided.
        if (!await Command((s, now) => s.StillSends(flightId, command.Connect, now))) return;
        var name = command.Connect ? "connect" : "disconnect";
        _log?.Invoke($"Asking vPilot to {name}.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        limit.CancelAfter(VPilotHandling.AnswerLimit);
        var answer = await parts.Link.SendAsync(command, limit.Token);
        if (_stop.IsCancellationRequested) return;
        _log?.Invoke($"vPilot: {answer}");
        await Command((s, _) =>
        {
            s.VPilotAnswered(flightId, command.Connect, answer);
            return true;
        });
    }

    /// <summary>"Fly on from here". The page goes on at once: it does not wait for vPilot.</summary>
    /// <param name="disconnect">The page said that this press also disconnects.</param>
    public async Task<(CommandResult Result, Snapshot Snapshot)> FlyOnAsync(string id, bool disconnect)
    {
        var parts = _plans?.VPilot;
        VPilotCommand? command = null;
        var answer = await Command((s, now) =>
        {
            (var result, command) = s.FlyOn(id, disconnect && parts is not null, now,
                parts?.Clock.GetElapsedTime(_vpilotFrom) ?? default, parts?.Link.State ?? new VPilotState.None());
            return result;
        });
        if (command is not null) _ = DisconnectNow(parts!, id, command);
        return answer;
    }

    private async Task DisconnectNow(VPilotParts parts, string id, VPilotCommand command)
    {
        try
        {
            await _vpilotTurn.WaitAsync(_stop.Token);
            try { await SendVPilot(parts, id, command); }
            finally { _vpilotTurn.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Disconnecting vPilot failed: {e.GetType().Name}"); }
    }

    /// <summary>"Connect anyway", while another pilot is online with the callsign.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> ConnectAnywayAsync(string id) =>
        Command((s, _) => s.ConnectAnyway(id));

    /// <summary>"Try again", after vPilot refused to connect.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> ConnectAgainAsync(string id) => Command((s, _) => s.ConnectAgain(id));

    /// <summary>A press in the bar of a time away. What it asks of vPilot goes at once, in a turn of its own.</summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> AwayAsync(string id, AwayPress press)
    {
        var answer = await Command((s, now) => s.PressAway(id, press, now));
        _ = PollVPilotAsync();
        return answer;
    }

    /// <summary>The log names the kind and nothing else of a message.</summary>
    private void WireMessages(VPilotParts parts) => parts.Link.Said = said => _work.Writer.TryWrite((s, now) =>
    {
        if (s.MessageArrived(said, now)) _log?.Invoke(said.Kind switch
        {
            MessageKind.Private => "An ATC message arrived (private).",
            MessageKind.Radio => "An ATC message arrived (on frequency).",
            _ => "An ATC message arrived (SELCAL).",
        });
    });

    public Task<(CommandResult Result, Snapshot Snapshot)> ClearMessagesAsync(string id) => Command((s, _) => s.ClearMessages(id));

    /// <summary>"Stop", for the countdown the page showed.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> StopVPilotAsync(string id, int round) =>
        Command((s, now) => s.StopVPilot(id, round, now));
}

/// <summary>Behind the paths the pilot client's plugin declares.</summary>
internal static class ClientRoutes
{
    private const string Id = "vpilot";

    public static IEnumerable<CoreRoute> Of(WebServer.WebParts parts)
    {
        var worker = parts.Worker;
        yield return new(Id, "stop", RouteMethod.Post, async (string id, HttpRequest request) =>
            (await Body<KeepBody>(request))?.Round is { } round
                ? Answer(await worker.StopVPilotAsync(id, round)) : Refusal(CommandResult.VPilotOver));
        yield return new(Id, "anyway", RouteMethod.Post, async (string id) => Answer(await worker.ConnectAnywayAsync(id)));
        yield return new(Id, "again", RouteMethod.Post, async (string id) => Answer(await worker.ConnectAgainAsync(id)));
        if (parts.Setup is { } setup) yield return new(Id, "connectForMe", RouteMethod.Post, SetupAnswers.Switch(parts, setup, setup.ConnectForMeAsync, waits: false));
    }
}
