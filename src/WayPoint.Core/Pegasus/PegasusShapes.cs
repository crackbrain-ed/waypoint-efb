using System.Security.Cryptography;
using System.Text;

namespace WayPoint.Core.Pegasus;

/// <summary>
/// The pages of Pegasus's window that wayPoint knows, from what was recorded: one named "Complete Flight", one "Cancel"
/// and seven unnamed buttons. A page that is not one of these is never pressed.
/// </summary>
public static class PegasusShapes
{
    private const int Unnamed = 7;

    private static bool Plain(PegasusLook look) => look is { Reach: WindowReach.Open, Question: false };

    private static bool Known(PegasusLook look) => Plain(look) && look.OtherButtons == 0 && look.UnnamedButtons <= Unnamed
        && look.Control(PegasusControl.Ok) == ControlState.Missing;

    /// <summary>The unnamed buttons the end of a flight may hold: the header's icons and the flight view's own.</summary>
    private const int UnnamedAtEnd = 12;

    private static bool AllMissingBut(PegasusLook look, PegasusControl control) =>
        Enum.GetValues<PegasusControl>().All(c => c == control || look.Control(c) == ControlState.Missing);

    /// <summary>
    /// Pegasus's flight view at the end (integrations.md 29): its line that the flight may now be ended, this flight's
    /// user line, Cancel and Complete Flight and no other named button. Cancel is never pressed.
    /// </summary>
    public static bool EndPage(PegasusLook look) => Plain(look)
        && look is { MayEnd: true, UserLine: BookingMatch.Same, Cancels: 1, OtherButtons: 0, StepButtons: <= 4, NoFlight: false, TextFields: 0 }
        && look.UnnamedButtons <= UnnamedAtEnd && look.Control(PegasusControl.CompleteFlight) == ControlState.Enabled
        && AllMissingBut(look, PegasusControl.CompleteFlight);

    /// <summary>The words of a plain forward button, in the order they are looked for.</summary>
    public static readonly PegasusControl[] Forwards = [PegasusControl.Next, PegasusControl.Continue, PegasusControl.Ok];

    /// <summary>
    /// A page wayPoint does not know whose only button, outside the header, is one plain forward button (Next, Continue
    /// or OK), with no field, no Cancel, no question and nothing that names another flight. Null for every other page.
    /// </summary>
    public static PegasusControl? ForwardOf(PegasusLook? look)
    {
        if (look is null || !Plain(look) || look is not { Buttons: 1, Cancels: 0, OtherButtons: 0, StepButtons: 0, TextFields: 0 }
            || look.View == PegasusView.Select
            || look.UserLine == BookingMatch.Differs || look.BookingFields == BookingMatch.Differs || look.Listed == BookingMatch.Differs)
            return null;
        var shown = Forwards.Where(c => look.Control(c) == ControlState.Enabled).ToList();
        return shown is [var one] && AllMissingBut(look, one) ? one : null;
    }

    public static bool CompletePage(PegasusLook look) => Known(look) && look.Control(PegasusControl.CompleteFlight) == ControlState.Enabled
        && look.Control(PegasusControl.Submit) == ControlState.Missing && look.Cancels == 1 && !look.NoFlight;

    /// <summary>Looser than <see cref="SummaryPage"/>: it only ends Complete.</summary>
    public static bool SummaryOpen(PegasusLook look) =>
        look.Reach == WindowReach.Open && look.Control(PegasusControl.Submit) != ControlState.Missing && !look.NoFlight;

    public static bool SummaryPage(PegasusLook look) => Known(look) && look.Control(PegasusControl.Submit) == ControlState.Enabled
        && look is { TextFields: 1, FieldEmpty: true, Cancels: 1 or 2, NoFlight: false }
        && look.Control(PegasusControl.CompleteFlight) != ControlState.Several;

    public static bool EmptyPage(PegasusLook look) => Plain(look) && look is { NoFlight: true, NoBookings: true };

    private static bool Enabled(ControlState s) => s is ControlState.Enabled or ControlState.Disabled;

    /// <summary>The notice shows before the pilot is signed in. Its text, links and other buttons change with every version, so they don't count.</summary>
    public static bool NoticePage(PegasusLook look) => Plain(look) && look is { View: PegasusView.Notice, NotLoggedIn: true, Cancels: 0 }
        && look.Control(PegasusControl.Continue) == ControlState.Enabled;

    public static bool SelectEmptyPage(PegasusLook look) => Known(look) && look is { View: PegasusView.Select, NoFlight: true, NoBookings: true }
        && Enabled(look.Control(PegasusControl.Refresh));

    /// <summary>The one booking listed is this flight's, and it is not open yet.</summary>
    public static bool SelectListedPage(PegasusLook look) => Known(look)
        && look is { View: PegasusView.Select, NoFlight: true, NoBookings: false, Listed: BookingMatch.Same }
        && Enabled(look.Control(PegasusControl.Refresh));

    public static bool PilotPage(PegasusLook look) => Known(look) && look is { View: PegasusView.Pilot, Cancels: 1, StepButtons: <= 4 }
        && Enabled(look.Control(PegasusControl.Next)) && look.Control(PegasusControl.Start) == ControlState.Missing;

    public static bool StartPage(PegasusLook look) => Known(look) && look is { View: PegasusView.Booking, Cancels: 1, StepButtons: <= 4 }
        && Enabled(look.Control(PegasusControl.Start)) && look.Control(PegasusControl.Next) == ControlState.Missing;

    /// <summary>Pegasus's flight view stands, the pilot's or the booking's.</summary>
    public static bool FlightShown(PegasusLook look) =>
        look.Reach == WindowReach.Open && look.View is PegasusView.Pilot or PegasusView.Booking;

    /// <summary>How the log's shape line begins.</summary>
    public const string LookLine = "Pegasus look: ";

    private static readonly string[] Keys =
    [
        "reach", "view", .. Enum.GetValues<PegasusControl>().Select(Camel), "noFlight", "noBookings", "question", "other", "unnamed",
        "cancels", "fields", "empty", "loggedOut", "steps", "line", "booking", "listed", "mayEnd", "buttons",
    ];

    private static readonly HashSet<string> Values =
    [
        "yes", "no", "none", .. Enum.GetNames<WindowReach>().Select(Camel), .. Enum.GetNames<PegasusView>().Select(Camel),
        .. Enum.GetNames<ControlState>().Select(Camel), .. Enum.GetNames<BookingMatch>().Select(Camel),
    ];

    private static string Camel(PegasusControl c) => Camel(c.ToString());
    private static string Camel(string name) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(name);
    private static string YesNo(bool value) => value ? "yes" : "no";

    /// <summary>
    /// The look in words for the log: states, counts and matches, never a text of the window, a callsign or an airport.
    /// </summary>
    public static string Describe(PegasusLook look)
    {
        var values = new List<string>
        {
            Camel(look.Reach.ToString()), Camel(look.View.ToString()),
        };
        values.AddRange(Enum.GetValues<PegasusControl>().Select(c => Camel(look.Control(c).ToString())));
        values.AddRange(
        [
            YesNo(look.NoFlight), YesNo(look.NoBookings), YesNo(look.Question), Count(look.OtherButtons), Count(look.UnnamedButtons),
            Count(look.Cancels), Count(look.TextFields), look.FieldEmpty is { } empty ? YesNo(empty) : "none", YesNo(look.NotLoggedIn),
            Count(look.StepButtons), Camel(look.UserLine.ToString()), Camel(look.BookingFields.ToString()), Camel(look.Listed.ToString()),
            YesNo(look.MayEnd), Count(look.Buttons),
        ]);
        return string.Join(' ', Keys.Zip(values, (k, v) => $"{k}={v}"));
    }

    private static string Count(int n) => Math.Clamp(n, 0, 999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Whether a text is a description <see cref="Describe"/> could have made: its keys in order, each value a known word or a short number.</summary>
    public static bool IsDescription(string text)
    {
        var parts = text.Split(' ');
        if (parts.Length != Keys.Length) return false;
        for (var i = 0; i < parts.Length; i++)
        {
            var pair = parts[i].Split('=');
            if (pair.Length != 2 || pair[0] != Keys[i]) return false;
            var value = pair[1];
            if (!Values.Contains(value) && !(value.Length is > 0 and <= 3 && value.All(char.IsAsciiDigit))) return false;
        }
        return true;
    }

    /// <summary>The look with its mark: a mark of everything seen, so a changed window is known by it.</summary>
    public static PegasusLook Marked(this PegasusLook look)
    {
        var text = string.Join('|', new object?[]
        {
            look.Reach, string.Join(',', Enum.GetValues<PegasusControl>().Select(look.Control)), look.NoFlight, look.NoBookings,
            look.Question, look.OtherButtons, look.UnnamedButtons, look.Cancels, look.TextFields, look.FieldEmpty,
            look.View, look.NotLoggedIn, look.StepButtons, look.UserLine, look.BookingFields, look.Listed, look.MayEnd, look.Buttons,
        });
        return look with { Shape = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))) };
    }
}
