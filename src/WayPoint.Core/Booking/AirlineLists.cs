using WayPoint.Core.Pages;
using System.Globalization;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Booking.Lists;

/// <summary>One flight of the airline's list, as it was shown. A value the list does not have is null.</summary>
/// <param name="Today">Null when the days can't be told.</param>
/// <param name="ScheduledAt">Today's departure in UTC; null without a zone or when the flight does not fly today.</param>
public sealed record FlightRow(string To, string? From, string? Callsign, string? Operator, IReadOnlyList<string> Types,
    string? Departs, string? Arrives, string? Duration, string? Days, bool? Today, DateTimeOffset? ScheduledAt);

public sealed record FleetRow(string Registration, string? TypeName, bool BookedByAnother);

/// <summary>What names one row of the list.</summary>
public sealed record RowKey(string To, string? Callsign, string? Departs);

public enum ListsAt { None, Reading, Ready, SignedOut, ChooseAirline, RobotCheck, Unreadable, NoAnswer, NoWindow, Limited }

public sealed record FormFigures(string? Passengers, string? Level, string? Alternate);

public sealed record FleetView(RowKey Flight, ListsAt At, DateTimeOffset? ReadAt, string? From, IReadOnlyList<FleetRow> Aircraft, FormFigures? Figures);

public sealed record AirlineListsView(string Version, ListsAt At, DateTimeOffset? ReadAt, string? From, bool Cut, IReadOnlyList<FlightRow> Flights,
    FleetView? Fleet)
{
    /// <summary>The airline's name as read; its Name is null when it can't be told.</summary>
    public AirlineIdentity Airline { get; init; } = AirlineIdentity.Unknown;

    /// <summary>With <see cref="ListsAt.Limited"/>: what to say, with the time vAMSYS may be read again.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Limit { get; init; }
    /// <summary>How long that still is.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? LimitSeconds { get; init; }
}

public sealed record RawRow(string To, string? From, string? Flight, string? Operator, string? Types, string? Departs, string? Arrives,
    string? Duration, string? Days, IReadOnlyList<string> Zones);

/// <summary>What one look for the lists said.</summary>
public sealed record ListLook(bool Ready, double Origin, string Path, bool SignIn, bool Robot, bool ListRead, bool More, bool PageSizeOffered,
    string Mark, IReadOnlyList<RawRow> Rows, string? From, string? Passengers, string? Level, string? Alternate, IReadOnlyList<string> Aircraft)
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static ListLook Checking(Uri address) =>
        new(true, 0, address.AbsolutePath, false, true, false, false, false, "", [], null, null, null, null, []);

    /// <summary>The airline the pilot pressed on the choice page, kept by the page in its tab; null when none was seen.</summary>
    public string? Chosen { get; init; }
    /// <summary>How many airlines the choice page offers; null away from it.</summary>
    public int? Choices { get; init; }
    /// <summary>The pilot's username at this airline. Personal: for comparing in memory, never logged, stored or shown.</summary>
    public string? Pilot { get; init; }
    /// <summary>Not the username, also where a look ends up in a text.</summary>
    public override string ToString() => $"{nameof(ListLook)} {Path}";
}

public abstract record ListNext
{
    public sealed record Nothing : ListNext;
    public sealed record Act(string Command, int Document) : ListNext;
    public sealed record Reopen : ListNext;
    /// <summary>All is read: the window goes.</summary>
    public sealed record Done : ListNext;
}

/// <summary>Turns the site's words into values. Pure.</summary>
public static partial class ListText
{
    public const int MostFlights = 1000, MostAircraft = 300;

    [GeneratedRegex(@"\b([01]?\d|2[0-3]):[0-5]\d\b")]
    private static partial Regex Clock();

    private static readonly string[] Weekdays = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];

    public static string? Time(string? text) => text is null || Clock().Match(text) is not { Success: true } m ? null : m.Value;

    /// <summary>"Daily", or weekdays by name. Anything else can't be told.</summary>
    public static bool? FliesOn(string? days, DayOfWeek day)
    {
        if (string.IsNullOrWhiteSpace(days)) return null;
        var words = Regex.Split(days.Trim().ToLowerInvariant(), "[^a-z]+").Where(w => w.Length > 0).ToList();
        if (words is ["daily"]) return true;
        if (words.Count == 0 || words.Any(w => w.Length < 3 || !Weekdays.Contains(w[..3]))) return null;
        return words.Any(w => w[..3] == Weekdays[((int)day + 6) % 7]);
    }

    public static FlightRow Flight(RawRow row, DateTimeOffset today)
    {
        var departs = Time(row.Departs);
        var offset = FormTime.Offset(row.Zones);
        var here = offset is { } o ? today.ToOffset(o) : today.ToUniversalTime();
        var flies = FliesOn(row.Days, here.DayOfWeek);
        DateTimeOffset? at = null;
        if (departs is not null && offset is { } zone && flies == true)
            at = new DateTimeOffset(here.Date + TimeSpan.Parse(departs, CultureInfo.InvariantCulture), zone).ToUniversalTime();
        var types = row.Types?.Split([',', '/', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        // Without a zone the time is shown as the site wrote it.
        return new(row.To, row.From, row.Flight, row.Operator, types, offset is null ? row.Departs : departs, row.Arrives, row.Duration,
            row.Days, flies, at);
    }

    /// <summary>"X-EXMP | Example type": registration and type name, split at the bar. "booked" only when the option says so.</summary>
    public static FleetRow? Aircraft(string option)
    {
        var parts = option.Split('|', StringSplitOptions.TrimEntries);
        var booked = Regex.IsMatch(option, @"\bbooked\b", RegexOptions.IgnoreCase);
        var registration = parts[0].Split(' ')[0];
        if (!Regex.IsMatch(registration, @"^[A-Za-z0-9-]{2,10}$")) return null;
        var type = parts.Length > 1 && !Regex.IsMatch(parts[1], @"\bbooked\b", RegexOptions.IgnoreCase) && parts[1].Length > 0 ? parts[1] : null;
        return new(registration.ToUpperInvariant(), type, booked);
    }
}

/// <summary>
/// Reading the lists, as pure looks. For the flights: the route list, fifty rows a page once, then every page. For one
/// flight's aircraft: the pages until its row, its Dispatch link, the form's aircraft list. Nothing else is pressed.
/// </summary>
public sealed class AirlineListSteps(BookingLimits limits, RowKey? flight, string? from = null)
{
    private static readonly ListNext Wait = new ListNext.Nothing();

    private string? _same;
    private DateTimeOffset _sameSince;
    private DateTimeOffset? _loadingSince, _robotSince;
    private bool _signedOut, _chose, _sized, _opened, _dispatched;
    private string? _turnedFrom;
    private DateTimeOffset _turnedAt;

    private readonly List<RawRow> _rows = [];
    private readonly HashSet<string> _seenRows = [];

    public ListsAt At { get; private set; } = ListsAt.Reading;
    public IReadOnlyList<RawRow> Rows => _rows;
    public bool Cut { get; private set; }
    public IReadOnlyList<string> Aircraft { get; private set; } = [];
    public string? From { get; private set; }
    public FormFigures? Figures { get; private set; }

    public ListNext Look(ListLook? look, Uri? address, int document, DateTimeOffset now)
    {
        if (look is null || !look.Ready || address is null || look.Path != address.AbsolutePath)
        {
            _loadingSince ??= now;
            (_same, _robotSince) = (null, null);
            if (now - _loadingSince >= limits.Load) At = ListsAt.NoAnswer;
            return Wait;
        }
        _loadingSince = null;
        var seen = string.Join('\n', document, look.Origin, look.Path, look.Mark, look.ListRead, look.More, look.From,
            string.Join('|', look.Aircraft));
        if (seen != _same) (_same, _sameSince) = (seen, now);
        var still = now - _sameSince;

        if (look.SignIn)
        {
            _signedOut = true;
            At = ListsAt.SignedOut;
            return Wait;
        }
        if (look.Robot)
        {
            _robotSince ??= now;
            if (now - _robotSince >= limits.Robot) (At, _chose) = (ListsAt.RobotCheck, true);
            return Wait;
        }
        _robotSince = null;
        var kind = BookingAddress.Kind(address);
        if (kind == BookingPageKind.AirlineChoice)
        {
            _chose = true;
            At = ListsAt.ChooseAirline;
            return Wait;
        }
        if (kind == BookingPageKind.Routes)
        {
            (_signedOut, _chose) = (false, false);
            At = ListsAt.Reading;
            if (!look.ListRead)
            {
                if (still >= limits.Trouble) At = ListsAt.Unreadable;
                return Wait;
            }
            if (_turnedFrom is not null)
            {
                if (look.Mark == _turnedFrom)
                {
                    if (now - _turnedAt >= limits.Load) At = ListsAt.Unreadable;
                    return Wait;
                }
                _turnedFrom = null;
            }
            // A list still filling decides nothing.
            if (still < limits.Settled) return Wait;
            if (look.PageSizeOffered && !_sized)
            {
                _sized = true;
                _same = null;
                return new ListNext.Act(BookingPageScript.Turn("pageSize", look.Origin, look.Path), document);
            }
            return flight is null ? ReadPage(look, document, now) : FindRow(look, document, now);
        }
        if (kind == BookingPageKind.Dispatch && flight is not null) return Form(look, document, now, still);
        // Signed in, or the airline chosen, and left somewhere else: the route list is opened once more. Never from a step
        // of the sign-in itself.
        if ((_signedOut || _chose) && (SignInPages.Is(look.Path) || look.SignIn)) return Wait;
        if ((_signedOut || _chose) && still >= limits.AfterSignIn)
        {
            (_signedOut, _chose) = (false, false);
            At = ListsAt.Reading;
            return new ListNext.Reopen();
        }
        if (!_signedOut && !_chose && still >= limits.Trouble) At = ListsAt.Unreadable;
        return Wait;
    }

    private ListNext Turn(ListLook look, int document, DateTimeOffset now)
    {
        (_turnedFrom, _turnedAt, _same) = (look.Mark, now, null);
        return new ListNext.Act(BookingPageScript.Turn("next", look.Origin, look.Path), document);
    }

    private ListNext ReadPage(ListLook look, int document, DateTimeOffset now)
    {
        From = look.From;
        foreach (var row in look.Rows)
        {
            if (!_seenRows.Add(string.Join('\n', row.To, row.From, row.Flight, row.Departs, row.Days))) continue;
            if (_rows.Count >= ListText.MostFlights) Cut = true;
            else _rows.Add(row);
        }
        if (look.More && !Cut) return Turn(look, document, now);
        At = ListsAt.Ready;
        return new ListNext.Done();
    }

    private ListNext FindRow(ListLook look, int document, DateTimeOffset now)
    {
        var found = look.Rows.Count(r => r.To == flight!.To && (r.From is null || from is null || r.From == from)
            && (flight.Callsign is null || r.Flight == flight.Callsign) && // A flight without a time is another row than the same callsign with one.
            ListText.Time(r.Departs) == ListText.Time(flight.Departs));
        if (found == 1)
        {
            if (_dispatched)
            {
                if (now - _turnedAt >= limits.Load) At = ListsAt.NoAnswer;
                return Wait;
            }
            (_dispatched, _turnedAt) = (true, now);
            return new ListNext.Act(BookingPageScript.Open(flight!, from, look.Origin, look.Path), document);
        }
        if (found == 0 && look.More) return Turn(look, document, now);
        At = ListsAt.Unreadable;
        return Wait;
    }

    private ListNext Form(ListLook look, int document, DateTimeOffset now, TimeSpan still)
    {
        At = ListsAt.Reading;
        if (!_opened)
        {
            if (still < limits.Settled) return Wait;
            (_opened, _same) = (true, null);
            return new ListNext.Act(BookingPageScript.Turn("openAircraft", look.Origin, look.Path), document);
        }
        if (still < limits.Settled) return Wait;
        if (look.Aircraft.Count == 0)
        {
            if (still >= limits.Trouble) At = ListsAt.Unreadable;
            return Wait;
        }
        Cut = look.Aircraft.Count > ListText.MostAircraft;
        Aircraft = look.Aircraft.Take(ListText.MostAircraft).ToList();
        From = look.From ?? from;
        Figures = look is { Passengers: null, Level: null, Alternate: null } ? null : new(look.Passengers, look.Level, look.Alternate);
        At = ListsAt.Ready;
        return new ListNext.Done();
    }
}
