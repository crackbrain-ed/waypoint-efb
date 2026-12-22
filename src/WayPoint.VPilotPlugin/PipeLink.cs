// The pipe client of the plugin, with no vendor type: the tests compile it too.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Threading;
using WayPoint.Plugins.VPilot;

namespace WayPoint.VPilotPlugin
{
    /// <summary>
    /// Looks for wayPoint every 5 s on a thread of its own. It writes nothing to a pipe another user owns, and swallows
    /// every error: vPilot never fails because of it, and losing the pipe changes nothing there.
    /// </summary>
    public sealed class PipeLink : IDisposable
    {
        private readonly string _name;
        private readonly SecurityIdentifier _user;
        private readonly Action<VPilotMessage, Action<string>> _command;
        private readonly TimeSpan _every;
        private readonly object _gate = new object();
        private readonly ManualResetEventSlim _gone = new ManualResetEventSlim();
        private const int MostSaid = 50;
        private readonly Queue<string> _said = new Queue<string>();
        private NamedPipeClientStream? _pipe;
        /// <summary>The wayPoint attached asked for messages: one before 1.0.6 would drop the link at the first.</summary>
        private volatile bool _listens;
        /// <summary>Told again to each wayPoint that attaches. Not connected when vPilot loads the plugin.</summary>
        private string _state = VPilotProtocol.Disconnected;

        /// <param name="user">Who must own the pipe.</param>
        /// <param name="command">A connect or disconnect, and how to answer it.</param>
        public PipeLink(string name, SecurityIdentifier user, Action<VPilotMessage, Action<string>> command, TimeSpan? every = null)
        {
            _name = name;
            _user = user;
            _command = command;
            _every = every ?? TimeSpan.FromSeconds(5);
            new Thread(Run) { IsBackground = true, Name = "wayPoint" }.Start();
            new Thread(Tell) { IsBackground = true, Name = "wayPoint messages" }.Start();
        }

        /// <summary>The last connected or disconnected line.</summary>
        public void State(string line)
        {
            lock (_gate)
            {
                _state = line;
                Write(line);
            }
        }

        /// <summary>
        /// A message line, for the wayPoint attached now and only if it asked. Written by a thread of its own: vPilot's never
        /// waits for a wayPoint that does not read. Where too many wait, the oldest goes.
        /// </summary>
        public void Say(string? line)
        {
            if (line == null || !_listens) return;
            lock (_said)
            {
                if (_said.Count >= MostSaid) _said.Dequeue();
                _said.Enqueue(line);
                Monitor.Pulse(_said);
            }
        }

        private void Tell()
        {
            while (true)
            {
                string line;
                lock (_said)
                {
                    while (_said.Count == 0)
                    {
                        if (_gone.IsSet) return;
                        Monitor.Wait(_said);
                    }
                    line = _said.Dequeue();
                }
                bool written;
                lock (_gate) written = !_listens || Write(line);
                // It does not read: what else waits would only hold the gate against the state.
                if (!written)
                    lock (_said) _said.Clear();
            }
        }

        public void Dispose()
        {
            _gone.Set();
            lock (_said)
            {
                _said.Clear();
                Monitor.Pulse(_said);
            }
            lock (_gate) _pipe?.Dispose();
        }

        private void Run()
        {
            while (!_gone.IsSet)
            {
                try { Attach(); }
                catch (Exception) { }
                lock (_gate)
                {
                    _pipe = null;
                    _listens = false;
                }
                // Meant for the wayPoint that is gone.
                lock (_said) _said.Clear();
                _gone.Wait(_every);
            }
        }

        private void Attach()
        {
            using (var pipe = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous,
                TokenImpersonationLevel.Identification))
            {
                pipe.Connect(500);
                var owner = pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
                if (!_user.Equals(owner)) return;
                lock (_gate)
                {
                    _pipe = pipe;
                    Write(VPilotProtocol.Hello());
                    Write(_state);
                }
                var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 256, true);
                var line = new StringBuilder();
                int read;
                while (!_gone.IsSet && (read = reader.Read()) >= 0)
                {
                    if (read != '\n')
                    {
                        if (line.Length > VPilotProtocol.Longest) return;
                        line.Append((char)read);
                        continue;
                    }
                    var message = VPilotProtocol.FromCore(line.ToString().TrimEnd('\r'));
                    line.Clear();
                    if (message == null) return;
                    if (message.Kind == "listen") lock (_gate) _listens = message.Number >= 2;
                    else _command(message, Answer);
                }
            }
        }

        private void Answer(string line)
        {
            lock (_gate) Write(line);
        }

        // Callers hold _gate.
        private bool Write(string line)
        {
            try
            {
                if (_pipe == null) return false;
                var bytes = Encoding.UTF8.GetBytes(line + "\n");
                return _pipe.WriteAsync(bytes, 0, bytes.Length).Wait(2000);
            }
            catch (Exception) { return false; }
        }
    }
}
