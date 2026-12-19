using WayPoint.Core.Setup;

namespace WayPoint.Core.Booking;

/// <summary>
/// The one gate for what wayPoint does on vAMSYS's pages by itself: reading the flights, the aircraft and the events, and
/// booking. It is the pilot's switch "Book for me in vAMSYS". Section 8 of vAMSYS's Acceptable Use Policy forbids unauthorised
/// automated access and wayPoint has no approval, so the switch says so. With it off the pilot books in wayPoint's window and
/// wayPoint only looks at the page they have open. In both positions a page is opened only for a pilot at the page: by their
/// press, or by Fly open in front of them with vAMSYS chosen. No timer, no wake and no check opens one.
/// </summary>
public static class AirlinePages
{
    public const string Policy = "https://vamsys.co.uk/legal/acceptable-use";

    public static bool Automatic(SetupSettings settings) => settings is { BookForMe: true, Airline: not null };
}
