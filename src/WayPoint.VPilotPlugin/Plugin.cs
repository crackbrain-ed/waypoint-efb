// The only file that names vPilot's types. Left out of the build where vPilot's DLL is not there.
using System;
using System.Security.Principal;
using System.Threading;
using RossCarlson.Vatsim.Vpilot.Plugins;
using RossCarlson.Vatsim.Vpilot.Plugins.Exceptions;
using WayPoint.Plugins.VPilot;

namespace WayPoint.VPilotPlugin
{
    /// <summary>What wayPoint may ask of vPilot: nothing else is called.</summary>
    internal interface IVPilotActions
    {
        void Connect(string callsign, string type, string? selcal);
        void Disconnect();
    }

    public sealed class Plugin : IPlugin
    {
        private PipeLink? _link;
        private volatile string? _connectedAs;

        public string Name => "wayPoint";

        private sealed class Actions : IVPilotActions
        {
            private readonly IBroker _broker;

            public Actions(IBroker broker) => _broker = broker;

            // An empty SELCAL means none.
            public void Connect(string callsign, string type, string? selcal) => _broker.RequestConnect(callsign, type, selcal ?? "");

            public void Disconnect() => _broker.RequestDisconnect();
        }

        public void Initialize(IBroker broker)
        {
            try
            {
                // Which thread the broker wants is undocumented: calls go back to the one that initialised.
                var context = SynchronizationContext.Current;
                IVPilotActions actions = new Actions(broker);
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    var user = identity.User!;
                    var link = _link = new PipeLink(VPilotProtocol.PipeName(user.Value), user, (message, answer) =>
                    {
                        if (context == null) answer(Do(actions, message));
                        else context.Post(_ => answer(Do(actions, message)), null);
                    });
                    broker.NetworkConnected += (_, e) =>
                    {
                        var callsign = (e.Callsign ?? "").Trim().ToUpperInvariant();
                        var type = (e.TypeCode ?? "").Trim().ToUpperInvariant();
                        _connectedAs = VPilotProtocol.IsCallsign(callsign) ? callsign : null;
                        if (VPilotProtocol.IsCallsign(callsign))
                            link.State(VPilotProtocol.Connected(callsign, !e.ObserverMode && VPilotProtocol.IsType(type) ? type : null));
                    };
                    broker.NetworkDisconnected += (_, __) =>
                    {
                        _connectedAs = null;
                        link.State(VPilotProtocol.Disconnected);
                    };
                    // Only what is sent to this pilot. Everything else is dropped here and never leaves vPilot.
                    broker.PrivateMessageReceived += (_, e) =>
                    {
                        link.Say(VPilotProtocol.Private(e.From, e.Message));
                        link.Say(VPilotProtocol.Pilot(e.From, e.Message), VPilotProtocol.Pilots);
                    };
                    broker.RadioMessageReceived += (_, e) => link.Say(VPilotProtocol.Radio(_connectedAs, e.Frequencies, e.From, e.Message));
                    broker.SelcalAlertReceived += (_, e) => link.Say(VPilotProtocol.Selcal(e.Frequencies, e.From));
                    broker.SessionEnded += (_, __) => link.Dispose();
                }
            }
            // vPilot never fails because of wayPoint.
            catch (Exception) { }
        }

        private static string Do(IVPilotActions actions, VPilotMessage message)
        {
            try
            {
                if (message.Kind == "connect") actions.Connect(message.Callsign!, message.Type!, message.Selcal);
                else actions.Disconnect();
                return VPilotProtocol.Taken(message.Number);
            }
            catch (AlreadyConnectedException) { return VPilotProtocol.Refused(message.Number, "alreadyConnected"); }
            catch (SimNotReadyException) { return VPilotProtocol.Refused(message.Number, "simNotReady"); }
            catch (NotConnectedException) { return VPilotProtocol.Refused(message.Number, "notConnected"); }
            catch (Exception) { return VPilotProtocol.Refused(message.Number, "failed"); }
        }
    }
}
