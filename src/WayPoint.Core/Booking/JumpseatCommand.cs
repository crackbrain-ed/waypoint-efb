using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking;

/// <summary>The commands for the jumpseat's page script, as <see cref="BookingCommand"/> has those of the booking.</summary>
public static class JumpseatCommand
{
    public static string Look(JumpseatAsk ask) => JsonSerializer.Serialize(new { @do = "look", icao = ask.Icao, pilot = ask.Pilot });

    /// <summary>An act: it does nothing once the document, the host or the path is another one than was looked at.</summary>
    public static string Act(string what, JumpseatAsk ask, JumpseatLook seen) =>
        JsonSerializer.Serialize(new { @do = what, icao = ask.Icao, from = ask.From, pilot = ask.Pilot, origin = seen.Origin, host = seen.Host, path = seen.Path });
}
