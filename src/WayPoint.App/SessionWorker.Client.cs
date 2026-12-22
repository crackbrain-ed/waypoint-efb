using Microsoft.AspNetCore.Http;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.NetworkClient;
using static WayPoint.App.CommandAnswers;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

/// <summary>What connecting and disconnecting the client needs. Without it nothing is ever sent.</summary>
/// <param name="Clock">Real time, never the replay's: the countdown is the pilot's.</param>
public sealed record ClientParts(IClientLink Link, TimeProvider Clock)
{
    /// <summary>What the log calls the client.</summary>
    public string Name { get; init; } = "the client";
    /// <summary>Installs the plugin; null where nothing may be written beside the client.</summary>
    public CompanionFolder? Folder { get; init; }
}

public sealed partial class SessionWorker
{
    private Task _clientLoop = Task.CompletedTask;
    /// <summary>One turn at a time, so a command still waiting is never overtaken.</summary>
    private readonly SemaphoreSlim _clientTurn = new(1, 1);
    private readonly long _clientFrom;
    private long? _installedAt;
    /// <summary>How often the plugin's file is looked at.</summary>
    private static readonly TimeSpan InstallPace = TimeSpan.FromSeconds(5);

    private async Task PollToConnect()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do await PollClientAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One turn: decided on the session's channel, the command sent off it.</summary>
    public async Task PollClientAsync()
    {
        if (_plans is not { Client: { } parts }) return;
        try
        {
            await _clientTurn.WaitAsync(_stop.Token);
            try { await ClientTurn(parts); }
            finally { _clientTurn.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Connecting {parts.Name} failed: {e.GetType().Name}"); }
    }

    /// <summary>
    /// The plugin is there while the switch is on, setup is stored and the client is ticked. The client itself is asked whether it
    /// runs, as the tools' poll looks at ticked tools only.
    /// </summary>
    private async Task InstallPlugin(ClientParts parts)
    {
        if (parts.Folder is not { } folder || _plans is not { } plans) return;
        if (_installedAt is { } at && parts.Clock.GetElapsedTime(at) < InstallPace) return;
        _installedAt = parts.Clock.GetTimestamp();
        var settings = plans.Setup.Settings;
        var on = settings.ConnectForMe && settings.Stored && settings.Tools.GetValueOrDefault(folder.Tool);
        plans.Setup.Plugin = await Task.Run(() => folder.Apply(on), _stop.Token);
    }

    private async Task ClientTurn(ClientParts parts)
    {
        await InstallPlugin(parts);
        var due = await Command((s, now) =>
        {
            // The pipe is there only while the switch is on.
            parts.Link.Listen(s.ConnectsForMe);
            return s.ClientTurn(now, parts.Clock.GetElapsedTime(_clientFrom), ScreenSeen(), parts.Link.State);
        });
        if (due is var (flightId, command)) await SendToClient(parts, flightId, command);
    }

    private async Task SendToClient(ClientParts parts, string flightId, ClientCommand command)
    {
        // The tick or the switch may have gone since it was decided.
        FlightRoles? flight = null;
        if (!await Command((s, now) =>
        {
            flight = s.RolesOf(flightId);
            return s.StillSends(flightId, command.Connect, now);
        })) return;
        var name = command.Connect ? "connect" : "disconnect";
        _log?.Invoke($"Asking {parts.Name} to {name}.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        limit.CancelAfter(ClientHandling.AnswerLimit);
        var answer = await parts.Link.SendAsync(command, flight, limit.Token);
        if (_stop.IsCancellationRequested) return;
        _log?.Invoke($"{parts.Name}: {answer}");
        await Command((s, _) =>
        {
            s.ClientAnswered(flightId, command.Connect, answer);
            return true;
        });
    }

    /// <summary>"Fly on from here". The page goes on at once: it does not wait for the client.</summary>
    /// <param name="disconnect">The page said that this press also disconnects.</param>
    public async Task<(CommandResult Result, Snapshot Snapshot)> FlyOnAsync(string id, bool disconnect)
    {
        var parts = _plans?.Client;
        ClientCommand? command = null;
        var answer = await Command((s, now) =>
        {
            (var result, command) = s.FlyOn(id, disconnect && parts is not null, now,
                parts?.Clock.GetElapsedTime(_clientFrom) ?? default, parts?.Link.State ?? new ClientState.None());
            return result;
        });
        if (command is not null) _ = DisconnectNow(parts!, id, command);
        return answer;
    }

    private async Task DisconnectNow(ClientParts parts, string id, ClientCommand command)
    {
        try
        {
            await _clientTurn.WaitAsync(_stop.Token);
            try { await SendToClient(parts, id, command); }
            finally { _clientTurn.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Disconnecting {parts.Name} failed: {e.GetType().Name}"); }
    }

    /// <summary>"Connect anyway", while another pilot is online with the callsign.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> ConnectAnywayAsync(string id) =>
        Command((s, _) => s.ConnectAnyway(id));

    /// <summary>"Try again", after the client refused to connect.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> ConnectAgainAsync(string id) => Command((s, _) => s.ConnectAgain(id));

    /// <summary>A press in the bar of a time away. What it asks of the client goes at once, in a turn of its own.</summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> AwayAsync(string id, AwayPress press)
    {
        var answer = await Command((s, now) => s.PressAway(id, press, now));
        _ = PollClientAsync();
        return answer;
    }

    /// <summary>The log names the kind and nothing else of a message.</summary>
    private void WireMessages(ClientParts parts) => parts.Link.Said = said => _work.Writer.TryWrite((s, now) =>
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
    public Task<(CommandResult Result, Snapshot Snapshot)> StopClientAsync(string id, int round) =>
        Command((s, now) => s.StopClient(id, round, now));
}

/// <summary>Behind the paths a client's plugin declares.</summary>
internal static class ClientRoutes
{
    public static IEnumerable<CoreRoute> Of(WebServer.WebParts parts)
    {
        foreach (var client in parts.Plugins?.Filling<INetworkClient>() ?? [])
            foreach (var route in Of(parts, client.Plugin.Id, client.Plugin.Name)) yield return route;
    }

    private static IEnumerable<CoreRoute> Of(WebServer.WebParts parts, string plugin, string name)
    {
        var worker = parts.Worker;
        IResult Said((CommandResult Result, Snapshot Snapshot) done) => done.Result == CommandResult.ClientOver ? Over() : Answer(done);
        IResult Over() => Failure(409, $"{plugin}-over", $"That countdown is over. Look in {name}.");
        yield return new(plugin, "stop", RouteMethod.Post, async (string id, HttpRequest request) =>
            (await Body<KeepBody>(request))?.Round is { } round
                ? Said(await worker.StopClientAsync(id, round)) : Over());
        yield return new(plugin, "anyway", RouteMethod.Post, async (string id) => Said(await worker.ConnectAnywayAsync(id)));
        yield return new(plugin, "again", RouteMethod.Post, async (string id) => Said(await worker.ConnectAgainAsync(id)));
        if (parts.Setup is { } setup) yield return new(plugin, "connectForMe", RouteMethod.Post, SetupAnswers.Switch(parts, setup, setup.ConnectForMeAsync, waits: false));
    }
}
