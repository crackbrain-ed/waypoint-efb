using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.App;

/// <summary>
/// The only pipe server of the program: one instance, for this user only, and only while the switch is on. Its name is the one
/// the client's plugin declared. What a line says, that plugin knows; nothing of what comes over it is logged.
/// </summary>
public sealed class ClientPipe : IClientLink, IDisposable
{
    private readonly object _gate = new();
    private const int LongestSent = 200;
    private readonly Func<PluginRegistry> _plugins;
    private readonly string? _name;
    /// <summary>Known at the first listening, when the plugins stand: the client whose pipe this is.</summary>
    private Filled<INetworkClient>? _client;
    private OwnPipe? _pipe;
    private readonly Action<string>? _log;
    private CancellationTokenSource? _listening;
    private NamedPipeServerStream? _attached;
    private ClientState _state = new ClientState.None();
    private int _speaks;
    private readonly Dictionary<int, TaskCompletionSource<ClientAnswer>> _waiting = [];
    private readonly SemaphoreSlim _writing = new(1, 1);
    private readonly SemaphoreSlim _asking = new(1, 1);
    /// <summary>The command under way that waits for its line; null when none does.</summary>
    private Commanded? _commanded;

    /// <param name="Begins">The verb and the number its line begins with, and no other command's does.</param>
    /// <param name="GoesOut">False once it was taken back.</param>
    /// <param name="Over">Cancelled when the command is, and when its call is over.</param>
    private sealed record Commanded(NamedPipeServerStream To, string Begins, Func<bool> GoesOut, CancellationToken Over);

    private int _number;

    /// <param name="plugins">Asked for at the first listening: the pipe stands before the plugins start.</param>
    /// <param name="name">A test's own pipe; else the one the companion looks for.</param>
    public ClientPipe(Func<PluginRegistry> plugins, Action<string>? log = null, string? name = null) => (_plugins, _log, _name) = (plugins, log, name);

    /// <summary>What the companion of this pipe looks for, for this Windows user.</summary>
    public static string NameOf(OwnPipe pipe) => $"{pipe.Name}-{User().Value}";

    public Action Changed { get; set; } = () => { };

    public Action<AtcSaid> Said { get; set; } = _ => { };

    /// <summary>None is, until the worker says how the switches stand.</summary>
    public Func<string, bool> Allowed { get; set; } = _ => false;

    public ClientState State { get { lock (_gate) return _state; } }

    public int Speaks { get { lock (_gate) return _speaks; } }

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
                if (_client is null)
                {
                    // A client that is no pair with a network, or has no pipe, is not listened to.
                    if (_plugins().Pairs.Select(p => p.Client).FirstOrDefault(c => c.Plugin.Manifest?.Pipe is not null) is not { } client) return;
                    (_client, _pipe) = (client, client.Plugin.Manifest!.Pipe);
                }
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
        return NamedPipeServerStreamAcl.Create(_name ?? NameOf(_pipe!), PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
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
                if (IsOff)
                {
                    _log?.Invoke($"The {_client!.Plugin.Name} plugin is not used until wayPoint restarts: nothing listens for it.");
                    return;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                if (!said && !ct.IsCancellationRequested) _log?.Invoke($"The {_client!.Plugin.Name} pipe: {e.GetType().Name}");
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
        var longest = _pipe!.FirstLine;
        while (true)
        {
            var read = await pipe.ReadAsync(buffer, ct);
            if (read == 0) return;
            foreach (var b in buffer.AsSpan(0, read).ToArray())
            {
                if (b != (byte)'\n')
                {
                    line.Add(b);
                    if (line.Count > longest) { Malformed(); return; }
                    continue;
                }
                var words = Encoding.UTF8.GetString([.. line]).TrimEnd('\r');
                line.Clear();
                var failed = Failures;
                var answer = await _client!.AskAsync((client, _) => Task.FromResult(client.Hear(words)), ct);
                // Not the companion's doing. What the plugin did is in the log already.
                if (Failures != failed || IsOff) return;
                // The hello comes first and once.
                if (!answer.Is(out var heard) || greeted == heard is ClientHeard.Hello) { Malformed(); return; }
                greeted = true;
                switch (heard)
                {
                    case ClientHeard.Said when Speaks < 2:
                        Malformed();
                        return;
                    case ClientHeard.Said said:
                        Said(said.Message);
                        break;
                    case ClientHeard.Hello hello:
                        longest = Math.Clamp(hello.LongestLine, 1, ManifestCheck.LongestCompanionLine);
                        Take(hello);
                        if (hello.Reply is { } reply && IsLine(reply)) await WriteAsync(pipe, reply, ct);
                        break;
                    default:
                        Take(heard);
                        break;
                }
            }
        }
    }

    private long Failures => _client!.Plugin.Counts.GetValueOrDefault(nameof(INetworkClient))?.Failures ?? 0;

    /// <summary>The plugin is not asked any more: until wayPoint restarts, or while the pilot's switches keep it out.</summary>
    private bool IsOff => !_client!.Plugin.Usable || _client.Plugin.Counts.GetValueOrDefault(nameof(INetworkClient))?.Off == true;

    private void Malformed() => _log?.Invoke($"The {_client!.Plugin.Name} plugin sent a line that can't be read: the link is dropped.");

    private void Take(ClientHeard heard)
    {
        TaskCompletionSource<ClientAnswer>? answered = null;
        lock (_gate)
        {
            switch (heard)
            {
                case ClientHeard.Hello hello:
                    _state = hello.Speaks > 0 ? new ClientState.Disconnected() : new ClientState.Old();
                    _speaks = Math.Max(hello.Speaks, 0);
                    break;
                case ClientHeard.Stands { State: ClientState.Connected or ClientState.Disconnected } stands when _state is not ClientState.Old:
                    _state = stands.State;
                    break;
                case ClientHeard.Answered { Number: var number }:
                    _waiting.Remove(number, out answered);
                    break;
            }
        }
        if (heard is ClientHeard.Answered { Answer: var answer }) answered?.TrySetResult(answer);
        else Changed();
    }

    private void Gone()
    {
        List<TaskCompletionSource<ClientAnswer>> waiting;
        bool changed;
        lock (_gate)
        {
            changed = _state is not ClientState.None;
            (_state, _speaks) = (new ClientState.None(), 0);
            waiting = [.. _waiting.Values];
            _waiting.Clear();
        }
        foreach (var answer in waiting) answer.TrySetResult(ClientAnswer.NoAnswer);
        if (changed) Changed();
    }

    private static bool IsLine(string? line) => line is { Length: >= 1 and <= LongestSent } && line.All(c => c is >= ' ' and <= '~');

    /// <param name="goesOut">Asked once nothing else is being written: false, and the line is not either.</param>
    private async Task<bool> WriteAsync(NamedPipeServerStream pipe, string line, CancellationToken ct, Func<bool>? goesOut = null)
    {
        await _writing.WaitAsync(ct);
        try
        {
            // Before it is said to go out: what ends here has certainly not. A write that has begun and fails may have.
            ct.ThrowIfCancellationRequested();
            if (!pipe.IsConnected) throw new IOException("The companion has gone.");
            if (goesOut?.Invoke() == false) return false;
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), ct);
            return true;
        }
        finally { _writing.Release(); }
    }

    /// <summary>The pipe as its plugin has it; null for every other plugin.</summary>
    public ICompanionPipe? For(PluginManifest plugin) => plugin.Pipe is null ? null : new Own(this, plugin.Id);

    private sealed class Own(ClientPipe of, string plugin) : ICompanionPipe
    {
        public Task<Answer<bool>> SendAsync(string line, CancellationToken ct) => of.SendForAsync(plugin, line, ct);
    }

    /// <summary>One line for each command, while it is under way, and to the companion the command is for.</summary>
    private async Task<Answer<bool>> SendForAsync(string plugin, string line, CancellationToken ct)
    {
        Commanded command;
        lock (_gate)
        {
            if (_client?.Plugin.Id != plugin || !IsLine(line)) return Answer.CantTell<bool>("wayPoint does not send this.");
            // A line that comes late is another command's, and leaves this one its place.
            if (_commanded is not { Over.IsCancellationRequested: false } waits || ct.IsCancellationRequested || !(line + ' ').StartsWith(waits.Begins, StringComparison.Ordinal))
                return Answer.CantTell<bool>("Nothing like it is to be sent now.");
            (command, _commanded) = (waits, null);
        }
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, command.Over);
            return await WriteAsync(command.To, line, stop.Token, command.GoesOut) ? Answer.Of(true) : Answer.CantTell<bool>("It was taken back.");
        }
        catch (OperationCanceledException) { return Answer.CantTell<bool>("It was no longer to be sent."); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
        {
            return Answer.CantTell<bool>("The companion has gone.");
        }
    }

    public async Task<ClientAnswer> SendAsync(ClientCommand command, FlightRoles? flight, Func<bool> goesOut, CancellationToken ct)
    {
        var answer = new TaskCompletionSource<ClientAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        var n = 0;
        try
        {
            // One is asked of the plugin at a time: a line goes out for the command it is for.
            await _asking.WaitAsync(ct);
            using var over = CancellationTokenSource.CreateLinkedTokenSource(ct);
            try
            {
                int speaks;
                lock (_gate)
                {
                    // The pipe is one client's. A flight that chose another has none here.
                    if (_attached is null || _state is ClientState.None or ClientState.Old || flight?.Of<INetworkClient>()?.Plugin != _client!.Plugin)
                        return ClientAnswer.NoAnswer;
                    (n, speaks) = (++_number, _speaks);
                    _commanded = new(_attached, $"{(command.Connect ? "connect" : "disconnect")} {n} ", goesOut, over.Token);
                    _waiting[n] = answer;
                }
                var actions = new PluginActions(action => Allowed(action));
                var done = command.Connect
                    ? await actions.DoAsync<IConnects>(flight,
                        (client, stop) => client.ConnectAsync(new(n, command.Callsign!, command.Type!, speaks >= 2 ? command.Selcal : null), stop), ct)
                    : await actions.DoAsync<IDisconnects>(flight, (client, stop) => client.DisconnectAsync(n, stop), ct);
                if (!done.Is(out var state) || state is not (ActState.Working or ActState.Done)) return ClientAnswer.NoAnswer;
            }
            finally
            {
                lock (_gate) _commanded = null;
                over.Cancel();
                _asking.Release();
            }
            return await answer.Task.WaitAsync(ct);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            return ClientAnswer.NoAnswer;
        }
        finally
        {
            lock (_gate) _waiting.Remove(n);
        }
    }
}
