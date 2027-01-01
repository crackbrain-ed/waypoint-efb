using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking;

/// <summary>The commands for the booking's page script: the core's own values, each handed over as data and never a part of the script.</summary>
public static class BookingCommand
{
    /// <summary>A look that asks for no flight: for whether the pilot is signed in.</summary>
    public static string LookOnly { get; } = JsonSerializer.Serialize(new { @do = "look", from = "", to = "", reg = "", network = "" });

    public static string Look(BookingValues v) =>
        JsonSerializer.Serialize(new { @do = "look", from = v.From, to = v.To, reg = v.Registration, network = v.Network, row = Row(v) });

    private static object? Row(BookingValues v) => v.Row is { } row ? Lists.AirlineCommand.Of(row) : null;

    /// <summary>An act: it does nothing once the document or the path is another one.</summary>
    public static string Act(string what, BookingValues v, BookingLook seen, string? value = null) =>
        JsonSerializer.Serialize(new { @do = what, origin = seen.Origin, path = seen.Path, from = v.From, to = v.To, reg = v.Registration, value, row = Row(v) });

    /// <summary>The click: only while every compared field is as it was last looked at.</summary>
    /// <param name="pilot">The pilot's username at the airline the flight was picked from; null: not known, and not compared.</param>
    public static string Press(BookingValues v, BookingLook seen, string? pilot = null) => JsonSerializer.Serialize(new
    {
        @do = "press", origin = seen.Origin, path = seen.Path, from = v.From, to = v.To, reg = v.Registration, pilot,
        seen = new { from = seen.From, to = seen.To, aircraft = seen.Aircraft, callsign = seen.Callsign, time = seen.Time, network = seen.Network,
            timeKind = seen.TimeKind, zones = seen.Zones },
    });
}

/// <summary>
/// What a page script said to an act or a press. The core reads it itself: whether something was pressed is not left to the plugin.
/// </summary>
public static class PageSaid
{
    /// <summary>Whether it was done. Null, "can't tell", for anything but its own plain yes or no.</summary>
    public static bool? Done(string? json) => Of(json, r => r.Bool("done") is { } done ? done.ToString() : null) is { } said ? said == bool.TrueString : null;

    /// <summary>What a press said of the airline: "same", "other" or "unread"; null when it said nothing.</summary>
    public static string? Airline(string? json) => Of(json, r => r.Text("airline") is "same" or "other" or "unread" ? r.Text("airline") : null);

    /// <summary>It was not done because notices stand there, which are the pilot's to read.</summary>
    public static bool Notices(string? json) => Of(json, r => r.Bool("notices") == true ? "stand" : null) is not null;

    /// <summary>Why a jumpseat was not pressed: another airline or another airport than asked for, else a page that is not the known one.</summary>
    public static JumpseatNext.Stop WhyNot(string? json, JumpseatAsk ask) =>
        Of(json, r => r.Bool("same") == false ? "other" : null) is not null ? new(JumpseatAt.OtherAirline)
        : Of(json, r => r.Text("at")) is { Length: 4 } found && found.All(char.IsAsciiLetterOrDigit) && found != ask.From ? new(JumpseatAt.Elsewhere) { Found = found }
        : new(JumpseatAt.UnknownPage, Show: true);

    private static string? Of(string? json, Func<JsonElement, string?> read) => json is null ? null : PageJson.Read(json, read);
}
