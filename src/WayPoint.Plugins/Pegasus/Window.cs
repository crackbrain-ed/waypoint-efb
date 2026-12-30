using System.Collections.Immutable;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Pegasus;

/// <summary>
/// Reads the page of Pegasus's window from its elements, for a look and again right before a press. No text of the window goes any
/// further than this class.
/// </summary>
public sealed class PegasusWindow(PegasusNames names, IOwnWindowReader reader, IOwnWindowPresser presser)
{
    private static readonly ImmutableList<string> Warnings = ["warning", "error", "failed", "rejected", "invalid", "could not", "unable", "required"];

    public async Task<Answer<PegasusLook>> LookAsync(TrackedFlight? flight, CancellationToken ct)
    {
        var read = await reader.ReadAsync(ct);
        return read.Is(out var seen) ? Answer.Of(Read(seen, flight)) : Answer.CantTell<PegasusLook>(read.CantTell ?? "no answer");
    }

    /// <summary>Says what the window is right before the press. Whether that is still what the press was decided on, and which button it is, the core knows.</summary>
    public Task<Answer<bool>> PressAsync(TrackerPress press, CancellationToken ct) => presser.PressAsync(press.Number, seen => PegasusShapes.Told(Read(seen, press.Flight)), ct);

    private static readonly Regex UserLine = new(@"^\s*(\S+)\s+[—-]\s+([A-Z0-9]{3,4})-([A-Z0-9]{3,4})\s*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static bool Is(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The user-info line against wayPoint's flight: the text never leaves this method. Before a flight there is no callsign, and the airports decide.</summary>
    public static FlightMatch LineMatch(IEnumerable<string> texts, TrackedFlight? flight)
    {
        if (string.IsNullOrWhiteSpace(flight?.From) || string.IsNullOrWhiteSpace(flight.To)) return FlightMatch.Unknown;
        var lines = texts.Select(t => UserLine.Match(t)).Where(m => m.Success).ToList();
        if (lines.Count != 1) return FlightMatch.Unknown;
        var g = lines[0].Groups;
        return (string.IsNullOrWhiteSpace(flight.Callsign) || Is(g[1].Value, flight.Callsign)) && Is(g[2].Value, flight.From) && Is(g[3].Value, flight.To)
            ? FlightMatch.Same : FlightMatch.Differs;
    }

    /// <summary>
    /// The booking's fields: the layout is not known, so the flight's values are looked for. A piece that is missing can't
    /// be told from another value, so only the user line says "differs".
    /// </summary>
    public static FlightMatch FieldsMatch(IEnumerable<string> texts, TrackedFlight? flight, FlightMatch line)
    {
        if (flight is not { Complete: true }) return FlightMatch.Unknown;
        if (line == FlightMatch.Differs) return FlightMatch.Differs;
        var all = texts.Select(t => t.Trim()).ToList();
        static bool Starts(string text, string icao) => text.StartsWith(icao, StringComparison.OrdinalIgnoreCase)
            && (text.Length == icao.Length || !char.IsLetterOrDigit(text[icao.Length]));
        var from = all.FindIndex(t => Starts(t, flight.From!.Trim()));
        var to = Enumerable.Range(0, all.Count).Where(i => i != from).Select(i => (int?)i).FirstOrDefault(i => Starts(all[i!.Value], flight.To!.Trim()));
        return all.Any(t => Is(t, flight.Callsign)) && from >= 0 && to is not null ? FlightMatch.Same : FlightMatch.Unknown;
    }

    /// <summary>The texts of one booking's card at most: two cards have more.</summary>
    private const int CardTexts = 8;

    /// <summary>The bookings listed, against the flight. Only a single card can be told: each value must stand there once.</summary>
    public static FlightMatch CardMatch(IReadOnlyList<string> texts, TrackedFlight? flight)
    {
        if (flight is not { Complete: true } || Is(flight.From!, flight.To) || texts.Count is 0 or > CardTexts) return FlightMatch.Unknown;
        int Times(string? value) => texts.Count(t => Is(t, value));
        if (Times(flight.Callsign) == 0) return FlightMatch.Differs;
        return Times(flight.Callsign) == 1 && Times(flight.From) == 1 && Times(flight.To) == 1 ? FlightMatch.Same : FlightMatch.Unknown;
    }

    [Flags]
    private enum Within { None = 0, Select = 1, User = 2, Flight = 4, Pilot = 8, Booking = 16, Header = 32, List = 64, News = 128, Scroll = 256, Box = 512 }

    private Within Inside(WindowElement e, Within within)
    {
        var inside = within;
        if (e.Class == names.SelectView) inside |= Within.Select;
        if (e.Class == names.CardList && e.Kind == ElementKind.List && within.HasFlag(Within.Select)) inside |= Within.List;
        if (e.Class == names.CardList && within.HasFlag(Within.Pilot)) inside |= Within.News;
        if (e.Class == names.UserInfo) inside |= Within.User;
        if (e.Class == names.FlightView) inside |= Within.Flight;
        if (e.Class == names.PilotView) inside |= Within.Pilot;
        if (e.Class == names.BookingView) inside |= Within.Booking;
        if (e.Class == names.Header) inside |= Within.Header;
        if (e.Class == names.ScrollBar) inside |= Within.Scroll;
        if (e.Class == names.QuestionBox) inside |= Within.Box;
        return inside;
    }

    // The private use area: one letter of an icon font.
    private static bool IsIcon(string name) => name is [>= '\uE000' and <= '\uF8FF'];

    /// <summary>What the window holds, as counts, states and matches.</summary>
    public PegasusLook Read(WindowSeen window, TrackedFlight? flight)
    {
        if (window.Reach != WindowReach.Open) return new(window.Reach);
        var (other, unnamed, steps, cancels, fields, noFlight, noBookings, warns, loggedOut) = (0, 0, 0, 0, 0, false, false, false, false);
        var (buttons, mayEnd) = (0, false);
        var (icons, airports, scrolls) = (0, 0, 0);
        var seen = Within.None;
        List<string> userTexts = [], bookingTexts = [], cardTexts = [];
        bool? empty = null;
        // The buttons known, and how many views of each class were met.
        Dictionary<PegasusControl, List<bool>> known = [];
        Dictionary<PegasusControl, int> views = [];
        List<Within> places = [];
        foreach (var e in window.Elements)
        {
            var within = e.In >= 0 ? places[e.In] : Within.None;
            places.Add(within);
            // Whatever it asks or offers says nothing of the page behind it.
            if (within.HasFlag(Within.Box)) continue;
            switch (e.Kind)
            {
                case ElementKind.Button:
                    if (!within.HasFlag(Within.Header)) buttons++;
                    if (names.Controls.FirstOrDefault(c => e.Control is not null && PegasusNames.Key(c.Control) == e.Control) is { } button)
                    {
                        if (!known.TryGetValue(button.Control, out var mine)) known[button.Control] = mine = [];
                        // Off the screen it counts, but is never pressed.
                        mine.Add(e is { Enabled: true, Shown: true });
                    }
                    else if (names.StepBar.Contains(e.Name)) steps++;
                    else if (e.Name == names.Cancel) cancels++;
                    else if (e.Name.Length == 0) unnamed++;
                    else if (within.HasFlag(Within.Header) && IsIcon(e.Name)) icons++;
                    else if (within.HasFlag(Within.Booking) && e.Name == names.AirportInfo) airports++;
                    else if (within.HasFlag(Within.Scroll) && names.ScrollButtons.Contains(e.Name)) scrolls++;
                    else other++;
                    continue;
                case ElementKind.Field:
                    fields++;
                    empty = e.Empty;
                    continue;
                case ElementKind.Text:
                    if (e.Name == names.NotLoggedIn) loggedOut = true;
                    // Only Pegasus's own line, whole: the event table's other lines say nothing here.
                    if (e.Name.Trim() == names.MayEnd && e.Shown == true) mayEnd = true;
                    if (within.HasFlag(Within.User)) userTexts.Add(e.Name);
                    if (within.HasFlag(Within.Booking)) bookingTexts.Add(e.Name);
                    if (within.HasFlag(Within.List)) cardTexts.Add(e.Name);
                    noFlight |= e.Shown == true && e.Name == names.NoFlight;
                    noBookings |= e.Shown == true && e.Name.StartsWith(names.NoBookings, StringComparison.Ordinal);
                    // The airline's news titles in the pilot view are no warnings of Pegasus's.
                    warns |= !within.HasFlag(Within.News) && Warnings.Any(w => e.Name.Contains(w, StringComparison.OrdinalIgnoreCase));
                    break;
            }
            places[^1] = Inside(e, within);
            seen |= places[^1] & ~within;
            foreach (var c in names.Controls.Where(c => c.Find == PegasusFind.OnlyButtonIn && c.InClass is { Length: > 0 } && c.InClass == e.Class))
                views[c.Control] = views.GetValueOrDefault(c.Control) + 1;
        }

        var states = new Dictionary<PegasusControl, ControlState>();
        foreach (var control in names.Controls.Select(c => c.Control))
        {
            if (views.GetValueOrDefault(control) > 1) states[control] = ControlState.Several;
            else if (known.GetValueOrDefault(control) is { } mine)
                states[control] = mine.Count > 1 ? ControlState.Several : mine[0] ? ControlState.Enabled : ControlState.Disabled;
        }
        var view = seen.HasFlag(Within.Flight) && seen.HasFlag(Within.Booking) ? PegasusView.Booking
            : seen.HasFlag(Within.Flight) && seen.HasFlag(Within.Pilot) ? PegasusView.Pilot
            : seen.HasFlag(Within.Select) ? PegasusView.Select
            : !seen.HasFlag(Within.Flight) && known.ContainsKey(PegasusControl.Continue) && loggedOut ? PegasusView.Notice
            : PegasusView.Other;
        var line = LineMatch(userTexts, flight);
        return new(WindowReach.Open)
        {
            Window = window.Window, Controls = states, NoFlight = noFlight, NoBookings = noBookings,
            Box = seen.HasFlag(Within.Box), Question = (warns && view != PegasusView.Notice) || window.Asks || seen.HasFlag(Within.Box), OtherButtons = other,
            UnnamedButtons = unnamed, Cancels = cancels, TextFields = fields, FieldEmpty = fields == 1 ? empty : null,
            View = view, NotLoggedIn = loggedOut, StepButtons = steps, UserLine = line, MayEnd = mayEnd, Buttons = buttons,
            HeaderIcons = icons, AirportButtons = airports, ScrollButtons = scrolls,
            BookingFields = seen.HasFlag(Within.Booking) ? FieldsMatch(bookingTexts, flight, line) : FlightMatch.Unknown,
            Listed = view == PegasusView.Select ? CardMatch(cardTexts, flight) : FlightMatch.Unknown,
        };
    }
}
