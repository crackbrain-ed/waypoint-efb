namespace WayPoint.Core.Pegasus;

/// <summary>The only things wayPoint may ever press in Pegasus. The list is closed.</summary>
public enum PegasusControl { Refresh, Start, CompleteFlight, Submit, Continue, Next, Ok }

/// <summary>Which page of Pegasus's window shows, told by its structure.</summary>
public enum PegasusView { None, Notice, Select, Pilot, Booking, Other }

public enum BookingMatch { Unknown, Same, Differs }

/// <summary>wayPoint's own values for the flight, which the window compares with what it shows. Never read back.</summary>
public sealed record PegasusFlight(string? Callsign, string? From, string? To)
{
    public bool Complete => !string.IsNullOrWhiteSpace(Callsign) && !string.IsNullOrWhiteSpace(From) && !string.IsNullOrWhiteSpace(To);
}

public enum ControlState { Missing, Several, Disabled, Enabled }

public enum WindowReach { Open, NotRunning, TrayOnly, OtherPlace, NoPath, CantRead, Elevated, SeveralPrograms }

/// <summary>One look at Pegasus's window. It holds counts and states, never a text of the window.</summary>
public sealed record PegasusLook(WindowReach Reach)
{
    public IReadOnlyDictionary<PegasusControl, ControlState> Controls { get; init; } = new Dictionary<PegasusControl, ControlState>();

    /// <summary>The two known texts.</summary>
    public bool NoFlight { get; init; }
    public bool NoBookings { get; init; }

    /// <summary>A second visible window, one that asks, or a text that warns.</summary>
    public bool Question { get; init; }

    /// <summary>Named buttons outside the list and "Cancel".</summary>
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
    public BookingMatch UserLine { get; init; }
    public BookingMatch BookingFields { get; init; }
    /// <summary>Whether the one booking that the select page lists is this flight's.</summary>
    public BookingMatch Listed { get; init; }

    /// <summary>Pegasus's own line that the flight may now be ended stands in the window.</summary>
    public bool MayEnd { get; init; }
    /// <summary>Every button outside the header, of any kind, known or not.</summary>
    public int Buttons { get; init; }

    /// <summary>Opaque: the process start and the window.</summary>
    public string? Window { get; init; }

    /// <summary>Opaque: a mark of all the above.</summary>
    public string? Shape { get; init; }

    public ControlState Control(PegasusControl control) => Controls.GetValueOrDefault(control, ControlState.Missing);
}

public enum PressResult { Pressed, NotPressed, CantTell }

/// <param name="Why">A fixed word, never a text of the window.</param>
public sealed record PressAnswer(PressResult Result, string? Why = null);

/// <summary>Neither method throws, except for the cancellation of a look.</summary>
public interface IPegasusWindow
{
    Task<PegasusLook> LookAsync(string? executable, PegasusFlight? flight, CancellationToken ct);

    /// <param name="may">Thread-safe, and asked last, right before the press.</param>
    Task<PressAnswer> PressAsync(PegasusControl control, PegasusLook seen, string? executable, PegasusFlight? flight, Func<bool> may, CancellationToken ct);
}
