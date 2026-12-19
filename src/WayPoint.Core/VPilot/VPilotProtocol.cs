// Also compiled into the vPilot plugin, which is .NET Framework: no records, init or ranges here.
using System.Globalization;
using System.Text.RegularExpressions;

namespace WayPoint.Core.VPilot
{
    /// <summary>One line of the pipe between wayPoint and its plugin, read.</summary>
    public sealed class VPilotMessage
    {
        public VPilotMessage(string kind, int number = 0, string? callsign = null, string? type = null, string? why = null)
        {
            Kind = kind;
            Number = number;
            Callsign = callsign;
            Type = type;
            Why = why;
        }

        /// <summary>hello, connected, disconnected, taken, refused, connect or disconnect.</summary>
        public string Kind { get; }
        /// <summary>The command's number, or the protocol of a hello.</summary>
        public int Number { get; }
        public string? Callsign { get; }
        /// <summary>Null when the plugin names none.</summary>
        public string? Type { get; }
        public string? Why { get; }
    }

    /// <summary>UTF-8 lines of at most 200 characters. Anything else is malformed.</summary>
    public static class VPilotProtocol
    {
        public const int Version = 1;
        public const int Longest = 200;

        private static readonly Regex CallsignForm = new Regex(@"^[A-Z0-9_-]{2,20}\z");
        private static readonly Regex TypeForm = new Regex(@"^[A-Z0-9]{2,4}\z");
        private static readonly string[] Refusals = { "alreadyConnected", "simNotReady", "notConnected", "failed" };

        public static string PipeName(string userSid) => "wayPoint-vpilot-1-" + userSid;

        public static bool IsCallsign(string? text) => text != null && CallsignForm.IsMatch(text);
        public static bool IsType(string? text) => text != null && TypeForm.IsMatch(text);

        public static string Hello() => "hello " + Version;
        public static string Connected(string callsign, string? type) => "connected " + callsign + " " + (type ?? "-");
        public const string Disconnected = "disconnected";
        public static string Taken(int n) => "taken " + n;
        public static string Refused(int n, string why) => "refused " + n + " " + why;
        public static string Connect(int n, string callsign, string type) => "connect " + n + " " + callsign + " " + type;
        public static string Disconnect(int n) => "disconnect " + n;

        public static VPilotMessage? FromPlugin(string line)
        {
            var p = Parts(line);
            if (p == null) return null;
            switch (p[0])
            {
                case "hello" when p.Length == 2 && Number(p[1]) is int v:
                    return new VPilotMessage("hello", v);
                case "connected" when p.Length == 3 && IsCallsign(p[1]) && (p[2] == "-" || IsType(p[2])):
                    return new VPilotMessage("connected", callsign: p[1], type: p[2] == "-" ? null : p[2]);
                case "disconnected" when p.Length == 1:
                    return new VPilotMessage("disconnected");
                case "taken" when p.Length == 2 && Number(p[1]) is int n:
                    return new VPilotMessage("taken", n);
                case "refused" when p.Length == 3 && Number(p[1]) is int n && System.Array.IndexOf(Refusals, p[2]) >= 0:
                    return new VPilotMessage("refused", n, why: p[2]);
                default:
                    return null;
            }
        }

        public static VPilotMessage? FromCore(string line)
        {
            var p = Parts(line);
            if (p == null) return null;
            switch (p[0])
            {
                case "connect" when p.Length == 4 && Number(p[1]) is int n && IsCallsign(p[2]) && IsType(p[3]):
                    return new VPilotMessage("connect", n, p[2], p[3]);
                case "disconnect" when p.Length == 2 && Number(p[1]) is int n:
                    return new VPilotMessage("disconnect", n);
                default:
                    return null;
            }
        }

        private static string[]? Parts(string line) => line.Length == 0 || line.Length > Longest ? null : line.Split(' ');

        private static int? Number(string text) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : (int?)null;
    }
}
