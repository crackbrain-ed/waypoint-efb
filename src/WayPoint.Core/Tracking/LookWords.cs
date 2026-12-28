using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Tracking;

/// <summary>
/// The words in which a look at a tracker's window may stand in wayPoint's log: these keys in this order, each with a word of
/// the list or a short number. So no text of the window, no callsign and no airport can be written there.
/// </summary>
public static class LookWords
{
    private static readonly string[] Keys =
    [
        "reach", "view", "refresh", "start", "completeFlight", "submit", "continue", "next", "ok", "noFlight", "noBookings", "question", "other", "unnamed",
        "cancels", "fields", "empty", "loggedOut", "steps", "line", "booking", "listed", "mayEnd", "buttons",
        "icons", "airports", "scrolls",
    ];

    private static readonly HashSet<string> Values =
    [
        "yes", "no", "none", "notice", "select", "pilot", "booking", "other", .. Enum.GetNames<WindowReach>().Select(Camel),
        .. Enum.GetNames<ControlState>().Select(Camel), .. Enum.GetNames<FlightMatch>().Select(Camel),
    ];

    private static string Camel(string name) => JsonNamingPolicy.CamelCase.ConvertName(name);

    /// <summary>How the log's line of a look begins.</summary>
    public static string Line(string tracker) => tracker + Mark;

    /// <summary>What stands before the words in such a line.</summary>
    public const string Mark = " look: ";

    /// <summary>Whether a text is in these words and no other.</summary>
    public static bool Are(string? text)
    {
        if (text?.Split(' ') is not { } parts || parts.Length != Keys.Length) return false;
        for (var i = 0; i < parts.Length; i++)
        {
            var pair = parts[i].Split('=');
            if (pair.Length != 2 || pair[0] != Keys[i]) return false;
            var value = pair[1];
            if (!Values.Contains(value) && !(value.Length is > 0 and <= 3 && value.All(char.IsAsciiDigit))) return false;
        }
        return true;
    }
}
