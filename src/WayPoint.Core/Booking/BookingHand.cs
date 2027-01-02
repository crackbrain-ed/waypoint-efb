using System.Text.Json;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Booking;

/// <summary>
/// The pilot books in wayPoint's window: each look only says where they are. It has no act to give, so wayPoint clicks, types
/// and opens nothing. A booking counts when its page follows a booking form opened in this window; an older one looked at
/// on the way does not.
/// </summary>
public sealed class BookingHand(AirlinePaths paths)
{
    private static readonly TimeSpan Robot = new BookingLimits().Robot;

    private readonly HashSet<string> _old = [];
    private (string From, string? To, string? Callsign)? _form;
    private DateTimeOffset? _robotSince;

    public BookingStep Step { get; private set; } = new(BookingAt.Yours);

    /// <summary>The booking's number once its page is there, else null.</summary>
    public string? Look(BookingLook? look, Uri? address, DateTimeOffset now)
    {
        if (look is null || !look.Ready || address is null || look.Path != address.AbsolutePath) return null;
        if (look.Robot)
        {
            _robotSince ??= now;
            if (now - _robotSince >= Robot) Step = new(BookingAt.RobotCheck);
            return null;
        }
        _robotSince = null;
        Step = look.SignIn ? new(BookingAt.SignedOut) : look.Notices is { Stand: true } ? new(BookingAt.NoticesFirst) { Notices = look.Notices.Unread } : new(BookingAt.Yours);
        if (look.SignIn) return null;
        if (paths.Kind(address) == BookingPageKind.Dispatch && look.From is { } from) _form = (from, look.To, look.Callsign);
        if (paths.Number(address) is not { } number) return null;
        if (_form is not { } form || _old.Contains(number) || (look.From is { } f && f != form.From) || (look.To is { } t && form.To is { } to && t != to))
        {
            _old.Add(number);
            return null;
        }
        var route = form.To is null ? null : $"{form.From} to {form.To}";
        Step = new(BookingAt.Booked, Flight: string.IsNullOrEmpty(form.Callsign) || route is null ? route : $"{route}, {form.Callsign}");
        return number;
    }

    /// <summary>Where the airline has the pilot: the one airport its list departs from, else null.</summary>
    public static string? Airport(BookingLook look, Uri address, AirlinePaths paths) =>
        look is { Ready: true, SignIn: false, Robot: false, ListRead: true, Departures: [{ Length: 4 } only] } && look.Path == address.AbsolutePath
            && paths.Kind(address) == BookingPageKind.Routes && only.All(char.IsAsciiLetterUpper) ? only : null;
}

/// <summary>Where the airline has the pilot, and when its page said so.</summary>
public sealed record AirlineAirport(string Icao, DateTimeOffset At);

/// <summary>The airport read last, kept for the airline it was read at.</summary>
/// <param name="airline">The airline's plugin: the file goes by its id.</param>
public sealed class AirlineAirportFile(string folder, string airline, Action<string> log)
{
    public const string FileEnd = "-airport.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="Moved">The last jumpseat. An earlier version passes it over.</param>
    private sealed record Stored(string Host, string Icao, DateTimeOffset At, Insights.Moved? Moved = null);

    private string Path_ => Path.Combine(folder, airline + FileEnd);

    /// <summary>Nothing for another airline's.</summary>
    public (AirlineAirport Airport, Insights.Moved? Moved)? Load(AirlineSite? airline)
    {
        try
        {
            return JsonSerializer.Deserialize<Stored>(File.ReadAllText(Path_), Json) is { Icao: { Length: 4 } icao } kept
                && icao.All(char.IsAsciiLetterUpper) && airline is not null && string.Equals(kept.Host, airline.Host, StringComparison.OrdinalIgnoreCase)
                ? (new(icao, kept.At), kept.Moved is { } moved && (moved.To is null || Aircraft.KnownAirports.IsCode(moved.To)) ? moved : null) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public void Save(AirlineSite? airline, AirlineAirport? airport, Insights.Moved? moved = null)
    {
        try
        {
            if (airline is null || airport is null)
            {
                File.Delete(Path_);
                return;
            }
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(new Stored(airline.Host, airport.Icao, airport.At, moved), Json));
            File.Move(Path_ + ".tmp", Path_, true);
        }
        catch (DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"Your airport at the airline was not kept: {e.GetType().Name}"); }
    }
}
