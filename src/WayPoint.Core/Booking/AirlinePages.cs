using WayPoint.Core.Setup;

namespace WayPoint.Core.Booking;

/// <summary>
/// The one gate for what wayPoint does on the airline's pages by itself: reading the flights, the aircraft and the events, and
/// booking. It is the pilot's switch "Book for me". An airline's site may forbid automated access, and the switch says so. With it off the pilot books in wayPoint's window and
/// wayPoint only looks at the page they have open. In both positions a page is opened only for a pilot at the page: by their
/// press, or by Fly open in front of them with an airline chosen. No timer, no wake and no check opens one.
/// </summary>
public static class AirlinePages
{
    public static bool Automatic(SetupSettings settings) => settings is { BookForMe: true, Airline: not null };
}
