using System.Collections.Immutable;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Pegasus;

/// <summary>
/// The pages of Pegasus's window that wayPoint knows, from what was recorded. A page that is not one of these, or that shows
/// another flight's line, is never pressed.
/// </summary>
public static class PegasusShapes
{
    private const int Unnamed = 7;

    private static bool Plain(PegasusLook look) => look is { Reach: WindowReach.Open, Question: false };

    private static bool Known(PegasusLook look, bool airports = false) => Plain(look) && look.OtherButtons == 0 && look.UnnamedButtons <= Unnamed
        && look.Control(PegasusControl.Ok) == ControlState.Missing && look.UserLine != FlightMatch.Differs
        // An older Pegasus has none, 2.0.19 Beta 12 one at each airport.
        && (look.AirportButtons == 0 || (airports && look.AirportButtons == 2));

    /// <summary>The unnamed buttons the end of a flight may hold: the header's icons and the flight view's own.</summary>
    private const int UnnamedAtEnd = 12;

    private static bool AllMissingBut(PegasusLook look, PegasusControl control) =>
        Enum.GetValues<PegasusControl>().All(c => c == control || look.Control(c) == ControlState.Missing);

    /// <summary>
    /// Pegasus's flight view at the end (integrations.md 29): its line that the flight may now be ended, this flight's
    /// user line, Cancel and Complete Flight and no other named button. Cancel is never pressed.
    /// </summary>
    public static bool EndPage(PegasusLook look) => Plain(look)
        && look is { MayEnd: true, UserLine: FlightMatch.Same, Cancels: 1, OtherButtons: 0, AirportButtons: 0, StepButtons: <= 4, NoFlight: false, TextFields: 0 }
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
            || look.UserLine == FlightMatch.Differs || look.BookingFields == FlightMatch.Differs || look.Listed == FlightMatch.Differs)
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

    private static bool Enabled(ControlState s) => s is ControlState.Enabled or ControlState.Disabled;

    /// <summary>The notice shows before the pilot is signed in. Its text, links and other buttons change with every version, so they don't count.</summary>
    public static bool NoticePage(PegasusLook look) => Plain(look) && look is { View: PegasusView.Notice, NotLoggedIn: true, Cancels: 0 }
        && look.Control(PegasusControl.Continue) == ControlState.Enabled;

    public static bool SelectEmptyPage(PegasusLook look) => Known(look) && look is { View: PegasusView.Select, NoFlight: true, NoBookings: true }
        && Enabled(look.Control(PegasusControl.Refresh));

    /// <summary>The one booking listed is this flight's, and it is not open yet.</summary>
    public static bool SelectListedPage(PegasusLook look) => Known(look)
        && look is { View: PegasusView.Select, NoFlight: true, NoBookings: false, Listed: FlightMatch.Same }
        && Enabled(look.Control(PegasusControl.Refresh));

    public static bool PilotPage(PegasusLook look) => Known(look) && look is { View: PegasusView.Pilot, Cancels: 1, StepButtons: <= 4 }
        && Enabled(look.Control(PegasusControl.Next)) && look.Control(PegasusControl.Start) == ControlState.Missing;

    public static bool StartPage(PegasusLook look) => Known(look, airports: true) && look is { View: PegasusView.Booking, Cancels: 1, StepButtons: <= 4 }
        && Enabled(look.Control(PegasusControl.Start)) && look.Control(PegasusControl.Next) == ControlState.Missing;

    private static readonly string[] Keys =
    [
        "reach", "view", .. Enum.GetValues<PegasusControl>().Select(PegasusNames.Key), "noFlight", "noBookings", "question", "other", "unnamed",
        "cancels", "fields", "empty", "loggedOut", "steps", "line", "booking", "listed", "mayEnd", "buttons",
        "icons", "airports", "scrolls",
    ];

    private static string Camel(Enum name) => name.ToString() is var s ? char.ToLowerInvariant(s[0]) + s[1..] : "";
    private static string YesNo(bool value) => value ? "yes" : "no";

    /// <summary>
    /// The look in words for the log, in the core's own list of them: states, counts and matches, never a text of the window, a
    /// callsign or an airport. It holds all that was seen but the window itself, so a page that changed is known by it.
    /// </summary>
    public static string Describe(PegasusLook look)
    {
        var values = new List<string>
        {
            Camel(look.Reach), Camel(look.View),
        };
        values.AddRange(Enum.GetValues<PegasusControl>().Select(c => Camel(look.Control(c))));
        values.AddRange(
        [
            YesNo(look.NoFlight), YesNo(look.NoBookings), YesNo(look.Question), Count(look.OtherButtons), Count(look.UnnamedButtons),
            Count(look.Cancels), Count(look.TextFields), look.FieldEmpty is { } empty ? YesNo(empty) : "none", YesNo(look.NotLoggedIn),
            Count(look.StepButtons), Camel(look.UserLine), Camel(look.BookingFields), Camel(look.Listed),
            YesNo(look.MayEnd), Count(look.Buttons),
            Count(look.HeaderIcons), Count(look.AirportButtons), Count(look.ScrollButtons),
        ]);
        return string.Join(' ', Keys.Zip(values, (k, v) => $"{k}={v}"));
    }

    private static string Count(int n) => Math.Clamp(n, 0, 999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The step of Prepare whose button stands on the page that shows; null for a page that is not known.</summary>
    private static TrackerStep? PageOf(PegasusLook look) =>
        NoticePage(look) ? TrackerStep.Continue
        : SelectEmptyPage(look) || SelectListedPage(look) ? TrackerStep.Refresh
        : PilotPage(look) ? TrackerStep.Next
        : StartPage(look) ? TrackerStep.Start
        : ForwardOf(look) is not null ? TrackerStep.Forward : null;

    /// <summary>The button a step is pressed with. No step falls back to another's; Forward's is the one on the page seen, or none.</summary>
    public static PegasusControl? ControlOf(TrackerStep step, PegasusLook look) => step switch
    {
        TrackerStep.Forward => ForwardOf(look),
        TrackerStep.Continue => PegasusControl.Continue,
        TrackerStep.Refresh => PegasusControl.Refresh,
        TrackerStep.Next => PegasusControl.Next,
        TrackerStep.Start => PegasusControl.Start,
        TrackerStep.Complete => PegasusControl.CompleteFlight,
        TrackerStep.Submit => PegasusControl.Submit,
        _ => null,
    };

    private static readonly ImmutableList<TrackerStep> Steps =
        [TrackerStep.Refresh, TrackerStep.Start, TrackerStep.Complete, TrackerStep.Submit, TrackerStep.Continue, TrackerStep.Next, TrackerStep.Forward];

    /// <summary>What the core is told of the look: what it needs to decide, and nothing of what the window says.</summary>
    public static TrackerLook Told(PegasusLook look)
    {
        // A button that is only disabled leaves the page known.
        var enabled = look.Control(PegasusControl.CompleteFlight) == ControlState.Disabled
            ? look with { Controls = look.Controls.ToImmutableDictionary().SetItem(PegasusControl.CompleteFlight, ControlState.Enabled) }
            : look;
        // Without a window there is nothing more to tell; one in the tray is an answer too.
        var words = look.Reach is WindowReach.Open or WindowReach.TrayOnly ? Describe(look) : null;
        return new(look.Reach)
        {
            Page = look.View switch
            {
                PegasusView.None => TrackerPage.None, PegasusView.Notice => TrackerPage.Notice, PegasusView.Select => TrackerPage.Flights,
                PegasusView.Pilot => TrackerPage.Opened, PegasusView.Booking => TrackerPage.Start, _ => TrackerPage.Other,
            },
            Step = PageOf(look),
            Buttons = Steps.Where(s => ControlOf(s, look) is not null).ToImmutableDictionary(s => s, s => look.Control(ControlOf(s, look)!.Value)),
            Forward = ForwardOf(look) is { } forward ? PegasusNames.Key(forward) : null,
            Question = look.Question, SignedOut = look.NotLoggedIn, NoFlight = look.NoFlight, NoneListed = look.NoBookings,
            Line = look.UserLine, Booking = look.BookingFields,
            // The page recorded first, or Pegasus's flight view at its end with this flight's line.
            Completes = CompletePage(enabled) || EndPage(enabled),
            ReportOpen = SummaryOpen(look), ReportReady = SummaryPage(look),
            Comment = look.Control(PegasusControl.Submit) != ControlState.Missing && look is { FieldEmpty: not true, TextFields: 1 },
            Window = look.Window, Shape = words, Words = words,
        };
    }
}
