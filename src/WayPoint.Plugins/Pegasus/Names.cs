using System.Collections.Immutable;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Pegasus;

/// <summary>How a button is found: by its name, or as the only button inside the element of one class.</summary>
public enum PegasusFind { ByName, OnlyButtonIn }

/// <param name="Proven">The locator was seen on the real window.</param>
/// <param name="InClass">For <see cref="PegasusFind.OnlyButtonIn"/>: the class of the element that holds the button.</param>
public sealed record PegasusName(PegasusControl Control, string? Name, bool Proven,
    PegasusFind Find = PegasusFind.ByName, string? InClass = null);

/// <summary>The one list of the names in Pegasus's window.</summary>
public sealed record PegasusNames(IReadOnlyList<PegasusName> Controls, string Cancel, string NoFlight, string NoBookings)
{
    public string NotLoggedIn { get; init; } = "Not Logged In";
    /// <summary>The last line of the flight view's events once the flight can be ended (integrations.md 29).</summary>
    public string MayEnd { get; init; } = "The flight may now be ended";
    public IReadOnlyList<string> StepBar { get; init; } = ["Pilot", "Booking", "Flight", "PIREP"];
    /// <summary>The two of the booking page, each beside an airport. They are counted and never pressed.</summary>
    public string AirportInfo { get; init; } = "Airport Info";
    public string ScrollBar { get; init; } = "ScrollBar";
    /// <summary>What Windows calls the buttons of a <see cref="ScrollBar"/>: they come and go with the length of a table.</summary>
    public IReadOnlyList<string> ScrollButtons { get; init; } = ["Line up", "Page up", "Page down", "Line down"];
    public string Header { get; init; } = "HeaderControl";
    public string UserInfo { get; init; } = "UserInfoControl";
    public string FlightView { get; init; } = "FlightView";
    public string PilotView { get; init; } = "FlightPilotView";
    public string BookingView { get; init; } = "FlightBookingView";
    public string SelectView { get; init; } = "BookingSelectView";
    /// <summary>The list of bookings in <see cref="SelectView"/>.</summary>
    public string CardList { get; init; } = "ItemsControl";

    public static PegasusNames Shipped { get; } = new(
        [
            new(PegasusControl.Refresh, null, true, PegasusFind.OnlyButtonIn, "BookingSelectView"),
            new(PegasusControl.Start, "Start Flight", true),
            new(PegasusControl.CompleteFlight, "Complete Flight", true), new(PegasusControl.Submit, "Submit", true),
            new(PegasusControl.Continue, "Continue", true), new(PegasusControl.Next, "Next", true),
            // A plain forward word: pressed only where it is the one button of a page wayPoint does not know.
            new(PegasusControl.Ok, "OK", true),
        ],
        "Cancel", "No Flight", "No bookings found");

    public PegasusName? Of(PegasusControl control) => Controls.FirstOrDefault(c => c.Control == control);

    /// <summary>False for a control without a complete locator, whatever the mark says.</summary>
    public bool Proven(PegasusControl control) => Of(control) is { Proven: true } c && Complete(c);

    /// <summary>What the core is told of the window: it presses none of the plugin's buttons but these, each only for what stands beside it.</summary>
    public OwnWindow Window => new(Controls.Where(Complete).Select(c => new OwnControl(Key(c.Control), c.Proven ? For(c.Control) : [])
    {
        Name = c.Find == PegasusFind.ByName ? c.Name : null, OnlyIn = c.Find == PegasusFind.OnlyButtonIn ? c.InClass : null,
        // A comment in the report is the pilot's: it is not sent with one half written.
        FieldEmpty = c.Control == PegasusControl.Submit,
    }).ToImmutableList()) { Header = Header, Texts = [new(NoFlight), new(NoBookings, Begins: true), new(MayEnd)] };

    public static string Key(PegasusControl control) => control switch
    {
        PegasusControl.Refresh => "refresh", PegasusControl.Start => "start", PegasusControl.CompleteFlight => "completeFlight",
        PegasusControl.Submit => "submit", PegasusControl.Continue => "continue", PegasusControl.Next => "next", _ => "ok",
    };

    private static ImmutableList<TrackerStep> For(PegasusControl control) => control switch
    {
        PegasusControl.Refresh => [TrackerStep.Refresh],
        PegasusControl.Start => [TrackerStep.Start],
        PegasusControl.CompleteFlight => [TrackerStep.Complete],
        PegasusControl.Submit => [TrackerStep.Submit],
        PegasusControl.Continue => [TrackerStep.Continue, TrackerStep.Forward],
        PegasusControl.Next => [TrackerStep.Next, TrackerStep.Forward],
        PegasusControl.Ok => [TrackerStep.Forward],
        _ => [],
    };

    private static bool Complete(PegasusName c) =>
        c.Find == PegasusFind.OnlyButtonIn ? c.InClass is { Length: > 0 } : c.Name is { Length: > 0 };
}
