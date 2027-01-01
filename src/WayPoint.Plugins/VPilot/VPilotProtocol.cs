// Also compiled into the vPilot plugin, which is .NET Framework: no records, init or ranges here.
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WayPoint.Plugins.VPilot
{
    /// <summary>One line of the pipe between wayPoint and its plugin, read.</summary>
    public sealed class VPilotMessage
    {
        public VPilotMessage(string kind, int number = 0, string? callsign = null, string? type = null, string? why = null,
            string? selcal = null, int? frequency = null, string? text = null)
        {
            Kind = kind;
            Number = number;
            Callsign = callsign;
            Type = type;
            Why = why;
            Selcal = selcal;
            Frequency = frequency;
            Text = text;
        }

        /// <summary>hello, connected, disconnected, taken, refused, connect or disconnect; from version 2 also listen, pm, radio and selcal; after "listen 3" also pilot.</summary>
        public string Kind { get; }
        /// <summary>The command's number, or the protocol of a hello or listen.</summary>
        public int Number { get; }
        /// <summary>Of a message, its sender.</summary>
        public string? Callsign { get; }
        /// <summary>Null when the plugin names none.</summary>
        public string? Type { get; }
        public string? Why { get; }
        /// <summary>The code to connect with; null for none.</summary>
        public string? Selcal { get; }
        /// <summary>As vPilot gives it, 20805 for 120.805. Null when it gives none.</summary>
        public int? Frequency { get; }
        /// <summary>Somebody else's words: never logged, and in no exception's text.</summary>
        public string? Text { get; }
    }

    /// <summary>
    /// UTF-8 lines of at most 200 characters, a message's of at most <see cref="LongestMessage"/>. Anything else is malformed.
    /// vPilot loads its plugins only as it starts, so wayPoint must go on speaking with a plugin of version 1: its lines never
    /// change, and the plugin sends the new ones only after "listen 2", and another pilot's only after "listen 3".
    /// </summary>
    public static class VPilotProtocol
    {
        public const int Version = 2;
        public const int Oldest = 1;
        /// <summary>The listen that asks for other pilots' messages too. No hello says it: a wayPoint before it takes 3 for an unknown plugin.</summary>
        public const int Pilots = 3;
        public const int Longest = 200;
        public const int LongestText = 280;
        /// <summary>The longest text as three escaped bytes a character, its sender and its frequency.</summary>
        public const int LongestMessage = LongestText * 9 + 80;

        private static readonly Regex CallsignForm = new Regex(@"^[A-Z0-9_-]{2,20}\z");
        private static readonly Regex TypeForm = new Regex(@"^[A-Z0-9]{2,4}\z");
        private static readonly Regex SelcalForm = new Regex(@"^[A-S]{4}\z");
        private static readonly Regex AtcForm = new Regex(@"_(DEL|GND|TWR|APP|DEP|CTR|FSS|SUP)\z");
        // The name the server gives itself isn't known: a pilot's has a digit or an underscore, or is a registration of five letters.
        private static readonly Regex PilotForm = new Regex(@"[0-9_]|^([A-Z]{5}|[A-Z]{1,2}-[A-Z]{3,4})\z");
        private static readonly string[] Refusals = { "alreadyConnected", "simNotReady", "notConnected", "failed" };

        /// <summary>The 1 names the pipe, not the version: both must find it whatever the other speaks.</summary>
        public static string PipeName(string userSid) => "wayPoint-vpilot-1-" + userSid;

        public static bool IsCallsign(string? text) => text != null && CallsignForm.IsMatch(text);
        public static bool IsType(string? text) => text != null && TypeForm.IsMatch(text);

        public static bool IsSelcal(string? text) => text != null && SelcalForm.IsMatch(text);
        /// <summary>A controller or a supervisor, by the callsign's end.</summary>
        public static bool IsAtc(string? callsign) => IsCallsign(callsign) && AtcForm.IsMatch(callsign!);

        /// <summary>Any other callsign than a station's that may call.</summary>
        public static bool IsPilot(string? callsign) => IsCallsign(callsign) && !IsAtc(callsign) && PilotForm.IsMatch(callsign!);

        public static string Hello() => "hello " + Version;
        public static string Listen() => "listen " + Pilots;
        public static string Connected(string callsign, string? type) => "connected " + callsign + " " + (type ?? "-");
        public const string Disconnected = "disconnected";
        public static string Taken(int n) => "taken " + n;
        public static string Refused(int n, string why) => "refused " + n + " " + why;
        /// <param name="selcal">Only for a plugin of version 2.</param>
        public static string Connect(int n, string callsign, string type, string? selcal = null) =>
            "connect " + n + " " + callsign + " " + type + (selcal == null ? "" : " " + selcal);
        public static string Disconnect(int n) => "disconnect " + n;

        // What vPilot received, as the line for wayPoint. Null for what is not wayPoint's to see: it never leaves vPilot.

        public static string? Private(string? from, string? text) =>
            Sender(from) is string sender && IsAtc(sender) && Escaped(text) is string t ? "pm " + sender + " " + t : null;

        /// <summary>Another pilot's private message, for a wayPoint that asked for <see cref="Pilots"/>.</summary>
        public static string? Pilot(string? from, string? text) =>
            Sender(from) is string sender && IsPilot(sender) && Escaped(text) is string t ? "pilot " + sender + " " + t : null;

        /// <param name="connectedAs">Only a text that names this callsign as a whole word is for the pilot.</param>
        public static string? Radio(string? connectedAs, IReadOnlyList<int>? frequencies, string? from, string? text) =>
            Sender(from) is string sender && IsAtc(sender) && connectedAs != null && Names(text, connectedAs) && Escaped(text) is string t
                ? "radio " + sender + " " + First(frequencies) + " " + t : null;

        public static string? Selcal(IReadOnlyList<int>? frequencies, string? from) =>
            Sender(from) is string sender && IsCallsign(sender) ? "selcal " + sender + " " + First(frequencies) : null;

        private static string? Sender(string? from) => from?.Trim().ToUpperInvariant();

        private static string First(IReadOnlyList<int>? frequencies) =>
            frequencies != null && frequencies.Count > 0 && frequencies[0] > 0 ? frequencies[0].ToString(CultureInfo.InvariantCulture) : "-";

        private static bool Names(string? text, string callsign) =>
            text != null && Regex.IsMatch(text, "(?<![A-Za-z0-9])" + Regex.Escape(callsign) + "(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Cut to length, and every byte that is no plain letter or digit as %XX. Null for an empty text.</summary>
        private static string? Escaped(string? text)
        {
            var cut = (text ?? "").Trim();
            if (cut.Length > LongestText) cut = cut.Substring(0, char.IsHighSurrogate(cut[LongestText - 1]) ? LongestText - 1 : LongestText);
            if (cut.Length == 0) return null;
            var escaped = new StringBuilder();
            foreach (var b in Encoding.UTF8.GetBytes(cut))
                if (b >= 'A' && b <= 'Z' || b >= 'a' && b <= 'z' || b >= '0' && b <= '9') escaped.Append((char)b);
                else escaped.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            return escaped.ToString();
        }

        /// <summary>Null when it is not as <see cref="Escaped"/> writes it. What no page or notification can hold becomes a space.</summary>
        private static string? Unescaped(string text)
        {
            var bytes = new List<byte>();
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] > '~') return null;
                if (text[i] != '%')
                {
                    bytes.Add((byte)text[i]);
                    continue;
                }
                if (i + 2 >= text.Length
                    || !byte.TryParse(text.Substring(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var b)) return null;
                bytes.Add(b);
                i += 2;
            }
            var read = new StringBuilder(Encoding.UTF8.GetString(bytes.ToArray()));
            for (var i = 0; i < read.Length; i++)
                if (char.IsControl(read[i]) || read[i] >= '\uFFFE') read[i] = ' ';
            return read.Length == 0 || read.Length > LongestText ? null : read.ToString();
        }

        public static VPilotMessage? FromPlugin(string line)
        {
            var p = Parts(line, line.StartsWith("pm ") || line.StartsWith("pilot ") || line.StartsWith("radio ") ? LongestMessage : Longest);
            if (p == null) return null;
            switch (p[0])
            {
                case "pm" when p.Length == 3 && IsAtc(p[1]) && Unescaped(p[2]) is string text:
                    return new VPilotMessage("pm", callsign: p[1], text: text);
                case "pilot" when p.Length == 3 && IsPilot(p[1]) && Unescaped(p[2]) is string text:
                    return new VPilotMessage("pilot", callsign: p[1], text: text);
                case "radio" when p.Length == 4 && IsAtc(p[1]) && (p[2] == "-" || Number(p[2]) != null) && Unescaped(p[3]) is string text:
                    return new VPilotMessage("radio", callsign: p[1], frequency: Number(p[2]), text: text);
                case "selcal" when p.Length == 3 && IsCallsign(p[1]) && (p[2] == "-" || Number(p[2]) != null):
                    return new VPilotMessage("selcal", callsign: p[1], frequency: Number(p[2]));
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
            var p = Parts(line, Longest);
            if (p == null) return null;
            switch (p[0])
            {
                case "listen" when p.Length == 2 && Number(p[1]) is int v:
                    return new VPilotMessage("listen", v);
                case "connect" when p.Length == 5 && Number(p[1]) is int n && IsCallsign(p[2]) && IsType(p[3]) && IsSelcal(p[4]):
                    return new VPilotMessage("connect", n, p[2], p[3], selcal: p[4]);
                case "connect" when p.Length == 4 && Number(p[1]) is int n && IsCallsign(p[2]) && IsType(p[3]):
                    return new VPilotMessage("connect", n, p[2], p[3]);
                case "disconnect" when p.Length == 2 && Number(p[1]) is int n:
                    return new VPilotMessage("disconnect", n);
                default:
                    return null;
            }
        }

        private static string[]? Parts(string line, int longest) => line.Length == 0 || line.Length > longest ? null : line.Split(' ');

        private static int? Number(string text) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : (int?)null;
    }
}
