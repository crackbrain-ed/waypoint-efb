using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Pegasus;

/// <summary>The buttons known in Pegasus's window. The list is closed.</summary>
public enum PegasusControl { Refresh, Start, CompleteFlight, Submit, Continue, Next, Ok }

/// <summary>Which page of Pegasus's window shows, told by its structure.</summary>
public enum PegasusView { None, Notice, Select, Pilot, Booking, Other }

/// <summary>One look at Pegasus's window. It holds counts and states, never a text of the window.</summary>
public sealed record PegasusLook(WindowReach Reach)
{
    public IReadOnlyDictionary<PegasusControl, ControlState> Controls { get; init; } = new Dictionary<PegasusControl, ControlState>();

    /// <summary>The two known texts.</summary>
    public bool NoFlight { get; init; }
    public bool NoBookings { get; init; }

    /// <summary>A second visible window, one that asks, or a text that warns.</summary>
    public bool Question { get; init; }

    /// <summary>The header's own buttons, whose name is an icon of its font.</summary>
    public int HeaderIcons { get; init; }
    /// <summary>The booking page's "Airport Info".</summary>
    public int AirportButtons { get; init; }
    /// <summary>The buttons of a table's scroll bar.</summary>
    public int ScrollButtons { get; init; }

    /// <summary>Every other named button but "Cancel" and the step bar's.</summary>
    public int OtherButtons { get; init; }
    public int UnnamedButtons { get; init; }
    public int Cancels { get; init; }
    public int TextFields { get; init; }

    /// <summary>Whether the one text field is empty; null when it can't be told.</summary>
    public bool? FieldEmpty { get; init; }

    public PegasusView View { get; init; }
    public bool NotLoggedIn { get; init; }
    /// <summary>The named step-bar buttons, counted and never pressed.</summary>
    public int StepButtons { get; init; }
    /// <summary>Whether the user-info line, and the booking's fields, are this flight's.</summary>
    public FlightMatch UserLine { get; init; }
    public FlightMatch BookingFields { get; init; }
    /// <summary>Whether the one booking that the select page lists is this flight's.</summary>
    public FlightMatch Listed { get; init; }

    /// <summary>Pegasus's own line that the flight may now be ended stands in the window.</summary>
    public bool MayEnd { get; init; }
    /// <summary>Every button outside the header, of any kind, known or not.</summary>
    public int Buttons { get; init; }

    /// <summary>Opaque: the process start and the window.</summary>
    public string? Window { get; init; }

    public ControlState Control(PegasusControl control) => Controls.GetValueOrDefault(control, ControlState.Missing);
}
