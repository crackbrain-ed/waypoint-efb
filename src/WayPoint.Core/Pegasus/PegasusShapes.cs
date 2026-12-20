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

    private static bool Known(PegasusLook look) => Plain(look) && look.OtherButtons == 0 && look.UnnamedButtons <= Unnamed;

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

    /// <summary>The look with its mark: a mark of everything seen, so a changed window is known by it.</summary>
    public static PegasusLook Marked(this PegasusLook look)
    {
        var text = string.Join('|', new object?[]
        {
            look.Reach, string.Join(',', Enum.GetValues<PegasusControl>().Select(look.Control)), look.NoFlight, look.NoBookings,
            look.Question, look.OtherButtons, look.UnnamedButtons, look.Cancels, look.TextFields, look.FieldEmpty,
            look.View, look.NotLoggedIn, look.StepButtons, look.UserLine, look.BookingFields, look.Listed,
        });
        return look with { Shape = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))) };
    }
}
