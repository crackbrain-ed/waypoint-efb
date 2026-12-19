using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using WayPoint.Core.VPilot;

namespace WayPoint.App;

/// <summary>
/// The only pipe server of the program: one instance, for this user only, and only while the switch is on. Nothing of
/// what comes over it is logged.
/// </summary>
public sealed class VPilotPipe : IVPilotLink, IDisposable
{
    private readonly object _gate = new();
    private readonly string _name;
    private readonly Action<string>? _log;
    private CancellationTokenSource? _listening;
    private NamedPipeServerStream? _attached;
    private VPilotState _state = new VPilotState.None();
    private readonly Dictionary<int, TaskCompletionSource<VPilotAnswer>> _waiting = [];
    private readonly SemaphoreSlim _writing = new(1, 1);
    private int _number;

    /// <param name="name">A test's own pipe; else the one the plugin looks for.</param>
    public VPilotPipe(Action<string>? log = null, string? name = null) =>
        (_log, _name) = (log, name ?? VPilotProtocol.PipeName(User().Value));

    public Action Changed { get; set; } = () => { };

    public VPilotState State { get { lock (_gate) return _state; } }

    private static SecurityIdentifier User()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User!;
    }

    public void Listen(bool on)
    {
        CancellationTokenSource? stop = null;
        lock (_gate)
        {
            if (on == (_listening is not null)) return;
            if (on)
            {
                var token = (_listening = new()).Token;
                _ = Task.Run(() => Accept(token));
            }
            else (stop, _listening) = (_listening, null);
        }
        if (stop is null) return;
        stop.Cancel();
        lock (_gate) _attached?.Dispose();
    }

    public void Dispose() => Listen(false);

    private NamedPipeServerStream Create()
    {
        var user = User();
        var security = new PipeSecurity();
        // An elevated program would else own it as Administrators, and the plugin would refuse it.
        security.SetOwner(user);
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        return NamedPipeServerStreamAcl.Create(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 4096, 4096, security);
    }

    private async Task Accept(CancellationToken ct)
    {
        var said = false;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var pipe = Create();
                lock (_gate) _attached = pipe;
                await pipe.WaitForConnectionAsync(ct);
                await Serve(pipe, ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                if (!said && !ct.IsCancellationRequested) _log?.Invoke($"The vPilot pipe: {e.GetType().Name}");
                said = true;
                try { await Task.Delay(1000, ct); }
                catch (OperationCanceledException) { }
            }
            finally
            {
                lock (_gate) _attached = null;
                Gone();
            }
        }
    }

    private async Task Serve(NamedPipeServerStream pipe, CancellationToken ct)
    {
        var buffer = new byte[256];
        var line = new List<byte>();
        var greeted = false;
        while (true)
        {
            var read = await pipe.ReadAsync(buffer, ct);
            if (read == 0) return;
            foreach (var b in buffer.AsSpan(0, read).ToArray())
            {
                if (b != (byte)'\n')
                {
                    line.Add(b);
                    // UTF-8 takes four bytes a character at most.
                    if (line.Count > VPilotProtocol.Longest * 4) { Malformed(); return; }
                    continue;
                }
                var message = VPilotProtocol.FromPlugin(Encoding.UTF8.GetString([.. line]).TrimEnd('\r'));
                line.Clear();
                // The hello comes first and once.
                if (message is null || greeted == (message.Kind == "hello")) { Malformed(); return; }
                greeted = true;
                Take(message);
            }
        }
    }

    private void Malformed() => _log?.Invoke("The vPilot plugin sent a line that can't be read: the link is dropped.");

    private void Take(VPilotMessage message)
    {
        TaskCompletionSource<VPilotAnswer>? answered = null;
        lock (_gate)
        {
            switch (message.Kind)
            {
                case "hello":
                    _state = message.Number == VPilotProtocol.Version ? new VPilotState.Disconnected() : new VPilotState.Old();
                    break;
                case "connected" when _state is not VPilotState.Old:
                    _state = new VPilotState.Connected(message.Callsign!, message.Type);
                    break;
                case "disconnected" when _state is not VPilotState.Old:
                    _state = new VPilotState.Disconnected();
                    break;
                case "taken" or "refused" when _waiting.Remove(message.Number, out answered):
                    break;
            }
        }
        answered?.TrySetResult(message.Why switch
        {
            null => VPilotAnswer.Taken,
            "alreadyConnected" => VPilotAnswer.AlreadyConnected,
            "simNotReady" => VPilotAnswer.SimNotReady,
            "notConnected" => VPilotAnswer.NotConnected,
            _ => VPilotAnswer.Failed,
        });
        if (message.Kind is "hello" or "connected" or "disconnected") Changed();
    }

    private void Gone()
    {
        List<TaskCompletionSource<VPilotAnswer>> waiting;
        bool changed;
        lock (_gate)
        {
            changed = _state is not VPilotState.None;
            _state = new VPilotState.None();
            waiting = [.. _waiting.Values];
            _waiting.Clear();
        }
        foreach (var answer in waiting) answer.TrySetResult(VPilotAnswer.NoAnswer);
        if (changed) Changed();
    }

    public async Task<VPilotAnswer> SendAsync(VPilotCommand command, CancellationToken ct)
    {
        var answer = new TaskCompletionSource<VPilotAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        NamedPipeServerStream pipe;
        int n;
        lock (_gate)
        {
            if (_attached is null || _state is VPilotState.None or VPilotState.Old) return VPilotAnswer.NoAnswer;
            (pipe, n) = (_attached, ++_number);
            _waiting[n] = answer;
        }
        var line = command.Connect ? VPilotProtocol.Connect(n, command.Callsign!, command.Type!) : VPilotProtocol.Disconnect(n);
        try
        {
            await _writing.WaitAsync(ct);
            try { await pipe.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct); }
            finally { _writing.Release(); }
            return await answer.Task.WaitAsync(ct);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            lock (_gate) _waiting.Remove(n);
            return VPilotAnswer.NoAnswer;
        }
    }
}
