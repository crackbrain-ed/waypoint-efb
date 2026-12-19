using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.VPilot;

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
        var on = settings.ConnectForMe && settings.Stored && settings.Tools.GetValueOrDefault(Tools.Id(ToolId.VPilot));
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
        if (due is not var (flightId, command)) return;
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

    /// <summary>"Stop", for the countdown the page showed.</summary>
    public Task<(CommandResult Result, Snapshot Snapshot)> StopVPilotAsync(string id, int round) =>
        Command((s, now) => s.StopVPilot(id, round, now));
}
