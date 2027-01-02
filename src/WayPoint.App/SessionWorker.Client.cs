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
    /// <summary>The client's plugin; null: the pilot's.</summary>
    public string? Of { get; init; }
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

    /// <summary>The command under way to the client, from the flight's last yes to its answer. Used on the session's channel only.</summary>
    private Sending? _sending;

    /// <summary>One command from its decision on. Taking it back and its going out exclude each other.</summary>
    /// <param name="plan">What it was decided on.</param>
    private sealed class Sending(string flightId, ClientCommand command, (string? Id, string? Callsign, string? Type) plan)
    {
        public string FlightId => flightId;
        public ClientCommand Command => command;
        public (string? Id, string? Callsign, string? Type) Plan => plan;
        private const int Out = 1, Back = 2;
        private int _at;
        /// <summary>No longer wanted, and it can't be taken back: who said so is answered once it is over.</summary>
        public bool Unwanted { get; set; }
        /// <summary>Cancelled when it was taken back: what still runs of it is not waited for.</summary>
        public CancellationTokenSource TakenBack { get; } = new();
        /// <summary>Its answer is in, or none comes.</summary>
        public TaskCompletionSource Over { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        /// <summary>Asked right before it is written: from true on it can't be taken back.</summary>
        public bool GoesOut() => Interlocked.CompareExchange(ref _at, Out, 0) == 0;
        /// <summary>False when it went out already.</summary>
        public bool TakeBack() => Interlocked.CompareExchange(ref _at, Back, 0) != Out;
    }

    /// <summary>
    /// Before a command answers and after each work item: a connect no longer wanted is taken back before it goes out. A
    /// disconnect is only where its time after parking gave it: another may be the pilot's own press. It goes out, and the answer comes after it.
    /// </summary>
    private void EndSending()
    {
        if (_sending is not { Unwanted: false } sending || _session.StillWants(sending.FlightId, sending.Command.Connect, sending.Plan)) return;
        if ((sending.Command.Connect || _session.EmergencyOn || _session.IsTimed(sending.FlightId)) && sending.TakeBack())
        {
            _sending = null;
            // What waits for it goes on elsewhere, not here on the channel.
            _ = sending.TakenBack.CancelAsync();
            _log?.Invoke($"The {(sending.Command.Connect ? "connect" : "disconnect")} was taken back before it was sent.");
            _session.NotSent(sending.FlightId, sending.Command.Connect, _source.Clock.GetUtcNow());
        }
        else sending.Unwanted = true;
    }

    /// <summary>Off the channel, and never longer than a command may take.</summary>
    private async Task AnswerAfter<T>(Task over, T answer, Func<FlightSession, DateTimeOffset, T, T> later, TaskCompletionSource<T> done)
    {
        try
        {
            try { await over.WaitAsync(ClientHandling.AnswerLimit, _plans?.Client?.Clock ?? TimeProvider.System); }
            catch (TimeoutException) { }
            var now = answer;
            answer = await Command((s, at) => later(s, at, now));
        }
        // Stopping: the answer is the one there was.
        catch (Exception) { }
        finally { done.SetResult(answer); }
    }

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
        if (_plans is not { Client: { } parts } || !_hasHand) return;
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
        // Kept out by a switch: nothing is written beside the client, and nothing taken away there.
        if (KeptOut(folder.Tool)) return;
        var settings = plans.Setup.Settings;
        var on = plans.Setup.Of(folder.Tool).On(SettingUse.Connect) && settings.Stored && settings.Tools.GetValueOrDefault(folder.Tool);
        plans.Setup.Plugin = await Task.Run(() => folder.Apply(on), _stop.Token);
    }

    private async Task ClientTurn(ClientParts parts)
    {
        await InstallPlugin(parts);
        var due = await Command((s, now) =>
        {
            if (!_hasHand) return null;
            // The pipe is there only while the switch is on, and not for a flight with a client of its own.
            var its = parts.Of is null || parts.Of == s.ClientId;
            parts.Link.Listen(its && s.ConnectsForMe);
            return s.ClientTurn(now, parts.Clock.GetElapsedTime(_clientFrom), ScreenSeen(), its ? parts.Link.State : new ClientState.None()) is var (flightId, command)
                ? new Sending(flightId, command, s.PlanNow) : null;
        });
        if (due is null) return;
        try { await SendToClient(parts, due); }
        finally { due.Over.TrySetResult(); }
    }

    private async Task SendToClient(ClientParts parts, Sending sending)
    {
        var (flightId, command) = (sending.FlightId, sending.Command);
        // The tick, the switch, the flight or its plan may have gone since it was decided.
        FlightRoles? flight = null;
        if (!await Command((s, now) =>
        {
            flight = s.RolesOf(flightId);
            if (!_hasHand || !s.StillSends(flightId, command.Connect, sending.Plan, now)) return false;
            _sending = sending;
            return true;
        })) return;
        var name = command.Connect ? "connect" : "disconnect";
        _log?.Invoke($"Asking {parts.Name} to {name}.");
        using var late = new CancellationTokenSource(ClientHandling.AnswerLimit, parts.Clock);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, sending.TakenBack.Token, late.Token);
        ClientAnswer answer;
        try { answer = await parts.Link.SendAsync(command, flight, sending.GoesOut, limit.Token); }
        // Whatever of it still runs sends nothing from here on.
        finally { sending.TakeBack(); }
        if (_stop.IsCancellationRequested) return;
        await Command((s, _) =>
        {
            // Taken back: nobody was asked, so there is no answer.
            if (_sending != sending) return true;
            _sending = null;
            _log?.Invoke($"{parts.Name}: {answer}");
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
            if (disconnect && NoAct is { } not) return not;
            (var result, command) = s.FlyOn(id, disconnect && parts is not null, now,
                parts?.Clock.GetElapsedTime(_clientFrom) ?? default, parts?.Link.State ?? new ClientState.None());
            return result;
        });
        if (command is not null) _ = DisconnectNow(parts!, id, command);
        return answer;
    }

    /// <summary>"Disconnect now" beside the question of the end, which stays as it is, or beside the warning.</summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> DisconnectAtEndAsync(string id)
    {
        var parts = _plans?.Client;
        ClientCommand? command = null;
        var answer = await HandCommand((s, now) =>
        {
            (var result, command) = s.DisconnectAtEnd(id, now, parts?.Clock.GetElapsedTime(_clientFrom) ?? default, parts?.Link.State ?? new ClientState.None());
            return result;
        });
        if (command is not null) _ = DisconnectNow(parts!, id, command);
        return answer;
    }

    public Task<(CommandResult Result, Snapshot Snapshot)> StayConnectedAsync(string id) => Command((s, now) => s.StayConnected(id, now));

    private async Task DisconnectNow(ClientParts parts, string id, ClientCommand command)
    {
        try
        {
            await _clientTurn.WaitAsync(_stop.Token);
            // A disconnect is about what is connected, not about a plan.
            var sending = new Sending(id, command, default);
            try { await SendToClient(parts, sending); }
            finally
            {
                sending.Over.TrySetResult();
                _clientTurn.Release();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { _log?.Invoke($"Disconnecting {parts.Name} failed: {e.GetType().Name}"); }
    }

    /// <summary>The pilot's word that it is an emergency, or that it is over. Taken only where the acts are held by it.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> EmergencyAsync(string id, bool on) =>
        Command((s, now) => _hasHand ? s.Emergency(id, on, now) : CommandResult.OtherHasHand);

    /// <summary>"Connect anyway", while another pilot is online with the callsign.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> ConnectAnywayAsync(string id) =>
        HandCommand((s, _) => s.ConnectAnyway(id));

    /// <summary>"Try again", after the client refused to connect.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> ConnectAgainAsync(string id) => HandCommand((s, _) => s.ConnectAgain(id));

    /// <summary>A press in the bar of a time away. What it asks of the client goes at once, in a turn of its own.</summary>
    public async Task<(CommandResult Result, Snapshot Snapshot)> AwayAsync(string id, AwayPress press)
    {
        // These only stop something.
        var stops = press is AwayPress.Stay or AwayPress.Cancel or AwayPress.End;
        var answer = await Command((s, now) => (stops && _hasHand ? null : NoAct) ?? s.PressAway(id, press, now));
        _ = PollClientAsync();
        return answer;
    }

    public Task<(CommandResult Result, Snapshot Snapshot)> GoingAsync(string id, GoingPress press, string? airport, DateTimeOffset? at) =>
        Command((s, now) => s.PressGoing(id, press, airport, at, now));

    public Task<(CommandResult Result, Snapshot Snapshot)> HungAsync(string id, HungPress press, DateTimeOffset? since) =>
        Command((s, now) => s.PressHung(id, press, since, now));

    /// <summary>The log names the kind and nothing else of a message.</summary>
    private void WireMessages(ClientParts parts) => parts.Link.Said = said => _work.Writer.TryWrite((s, now) =>
    {
        if (s.MessageArrived(said, now)) _log?.Invoke(said.Kind switch
        {
            MessageKind.Private => "An ATC message arrived (private).",
            MessageKind.Pilot => "A message of another pilot arrived.",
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
            foreach (var route in Of(parts, client.Plugin.Manifest!, client.Plugin.Id, client.Plugin.Name)) yield return route;
    }

    private static IEnumerable<CoreRoute> Of(WebServer.WebParts parts, PluginManifest declared, string plugin, string name)
    {
        var worker = parts.Worker;
        IResult Said((CommandResult Result, Snapshot Snapshot) done) => done.Result == CommandResult.ClientOver ? Over() : Answer(done);
        IResult Over() => Failure(409, $"{plugin}-over", $"That wait is over. Look in {name}.");
        yield return new(plugin, "stop", RouteMethod.Post, async (string id, HttpRequest request) =>
            (await Body<KeepBody>(request))?.Round is { } round
                ? Said(await worker.StopClientAsync(id, round)) : Over());
        yield return new(plugin, "anyway", RouteMethod.Post, async (string id) => Said(await worker.ConnectAnywayAsync(id)));
        yield return new(plugin, "again", RouteMethod.Post, async (string id) => Said(await worker.ConnectAgainAsync(id)));
        yield return new(plugin, "stay", RouteMethod.Post, async (string id) => Said(await worker.StayConnectedAsync(id)));
        if (parts.Setup is not { } setup) yield break;
        yield return new(plugin, "disconnectAfter", RouteMethod.Post, async (HttpRequest request) =>
        {
            var body = await Body<ValueBody>(request);
            return await SetupAnswers.Applied(parts, setup, await setup.SaveAsync(declared, declared.Settings.Find(s => s.Use == SettingUse.DisconnectAfter), body?.Value, body?.Version));
        }) { Field = "value" };
        yield return new(plugin, "connectForMe", RouteMethod.Post, SetupAnswers.Switch(parts, setup, (on, shown) => setup.SwitchAsync(declared, SettingUse.Connect, on, shown))) { Field = "on" };
    }
}
