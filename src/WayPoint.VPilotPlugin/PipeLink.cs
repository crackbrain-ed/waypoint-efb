// The pipe client of the plugin, with no vendor type: the tests compile it too.
using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Threading;
using WayPoint.Core.VPilot;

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
        private NamedPipeClientStream? _pipe;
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

        public void Dispose()
        {
            _gone.Set();
            lock (_gate) _pipe?.Dispose();
        }

        private void Run()
        {
            while (!_gone.IsSet)
            {
                try { Attach(); }
                catch (Exception) { }
                lock (_gate) _pipe = null;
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
                    _command(message, Answer);
                }
            }
        }

        private void Answer(string line)
        {
            lock (_gate) Write(line);
        }

        // Callers hold _gate.
        private void Write(string line)
        {
            try
            {
                if (_pipe == null) return;
                var bytes = Encoding.UTF8.GetBytes(line + "\n");
                _pipe.WriteAsync(bytes, 0, bytes.Length).Wait(2000);
            }
            catch (Exception) { }
        }
    }
}
