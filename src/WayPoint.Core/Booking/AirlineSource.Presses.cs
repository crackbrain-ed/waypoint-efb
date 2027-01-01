using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking.Lists;

/// <summary>
/// The booking's and the jumpseat's pages as the plugin reads them, and the presses it makes there. Whether, when and with which
/// values is the core's, and so is whether something was pressed. What is read is held to <see cref="PressLimits"/>.
/// </summary>
public sealed partial class AirlineSource
{
    internal Filled<IBookingPage>? Booking { get; init; }
    internal Filled<IJumpseatPage>? Jumpseat { get; init; }
    /// <summary>Whom the presses go to: this airline's plugin and no other.</summary>
    internal FlightRoles? Roles { get; init; }

    /// <summary>What the airline's form calls a flight on no network.</summary>
    private string? Offline => airline.Plugin.Manifest!.Airline?.Books?.Offline;

    private static string? JsonOf(PageAnswer? answer) => answer?.Json is { Length: <= PluginPages.LongestAnswer } json ? json : null;

    /// <summary>Null, as for a page that says nothing yet, when a look can't be told.</summary>
    public async Task<BookingLook?> ReadBookingAsync(PageAnswer? answer, CancellationToken ct)
    {
        if (answer is { Check: true }) return BookingLook.Checking(answer.Address);
        if (Booking is null || JsonOf(answer) is not { } json) return null;
        return (await Booking.AskAsync((p, _) => Task.FromResult(p.Read(json)), ct, kept: true)).Is(out var look) ? Held(look) : null;
    }

    public async Task<JumpseatLook?> ReadJumpseatAsync(PageAnswer? answer, CancellationToken ct)
    {
        if (answer is { Check: true }) return JumpseatLook.Checking(answer.Address);
        if (Jumpseat is null || JsonOf(answer) is not { } json) return null;
        return (await Jumpseat.AskAsync((p, _) => Task.FromResult(p.Read(json)), ct, kept: true)).Is(out var look) ? Held(look) : null;
    }

    private static BookingLook? Held(BookingLook look)
    {
        if (!double.IsFinite(look.Origin) || look is not { Path: { } path, PageMark: { } mark, Departures: { } from, Zones: { } zones, Messages: { } messages,
            Matches: >= 0, AircraftOptions: >= 0, Buttons: >= 0 } || from.Concat(zones).Concat(messages).Any(t => t is null)) return null;
        static string Cut(string text) => OutsideText.Cut(text, PressLimits.LongestValue);
        static string? Value(string? text) => text is null ? null : Cut(text);
        return look with
        {
            Notices = Held(look.Notices), Path = OutsideText.Cut(path, AirlineLimits.LongestPath), PageMark = Cut(mark), From = Value(look.From), To = Value(look.To), Aircraft = Value(look.Aircraft),
            Callsign = Value(look.Callsign), Time = Value(look.Time), TimeKind = Value(look.TimeKind), Network = Value(look.Network),
            Departures = [.. from.Take(PressLimits.MostDepartures).Select(Cut)], Zones = [.. zones.Take(PressLimits.MostZones).Select(Cut)],
            Messages = [.. messages.Take(PressLimits.MostMessages).Select(m => OutsideText.Cut(m, PressLimits.LongestMessage))],
        };
    }

    private static JumpseatLook? Held(JumpseatLook look)
    {
        if (!double.IsFinite(look.Origin) || look is not { Host: { } host, Path: { } path, Mark: { } mark, Messages: { } messages, Buttons: >= 0, Options: >= 0, Matches: >= 0 }
            || messages.Contains(null!)) return null;
        // As it stands, with nothing taken out: the script compares the same text once more before the press.
        static string Cut(string text, int longest) => text.Length <= longest ? text : text[..longest];
        static string? Airport(string? text) => text is null ? null : Cut(text, PressLimits.LongestAirport);
        return look with
        {
            Notices = Held(look.Notices), Host = Cut(host, PressLimits.LongestHost), Path = Cut(path, AirlineLimits.LongestPath), Mark = Cut(mark, PressLimits.LongestMark), At = Airport(look.At), Chosen = Airport(look.Chosen),
            Arrived = Airport(look.Arrived), Menu = Airport(look.Menu), Messages = [.. messages.Take(PressLimits.MostMessages).Select(m => Cut(m, PressLimits.LongestMessage))],
        };
    }

    // Each press is asked for once and never again. What came of it is the page's word, which the form holds.

    /// <param name="allowed">Whether the pilot's switch is on now.</param>
    /// <param name="shown">What the form showed, found to agree with the flight.</param>
    internal Task BookAsync(Func<bool> allowed, BookingValues values, BookingLook shown, OnePress form, CancellationToken ct)
    {
        BookingHandOver flight = new(values.From, values.To, values.Registration, shown.Callsign, values.Departure, values.Network == Offline ? null : values.Network);
        return Act<IBooksFlights>(Capability.Book, allowed, (p, stop) => p.BookAsync(flight, form, stop), ct);
    }

    internal Task JumpseatAsync(Func<bool> allowed, string airport, OnePress form, CancellationToken ct) =>
        Act<IJumpseats>(Capability.Jumpseat, allowed, (p, stop) => p.JumpseatAsync(airport, form, stop), ct);

    internal Task SwitchAsync(Func<bool> allowed, string airline, OnePress form, CancellationToken ct) =>
        Act<ISwitchesAirlines>(Capability.SwitchAirline, allowed, (p, stop) => p.SwitchAsync(airline, form, stop), ct);

    private async Task Act<T>(string action, Func<bool> allowed, Func<T, CancellationToken, Task<Answer<ActState>>> call, CancellationToken ct) where T : class, IAct
    {
        try { await new PluginActions(a => a == action && allowed()).DoAsync(Roles, call, ct, onAPage: true); }
        // Given up with its window. Whether the page had the press by then is told by the form.
        catch (OperationCanceledException) { }
    }
}
