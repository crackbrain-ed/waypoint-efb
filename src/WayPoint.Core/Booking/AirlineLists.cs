using WayPoint.Core.Airports;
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

/// <summary>A booking is open in vAMSYS. The flights listed then would be additional ones and leave from an airport of that booking.</summary>
/// <param name="From">With <paramref name="To"/> the booking's route, as its own page says it; both or neither.</param>
/// <param name="ListName">What the list calls the airport its flights leave from. Text of the page.</param>
/// <param name="ListCode">Its code, only when that name can mean one airport alone.</param>
public sealed record OpenBooking(string? From, string? To, string? ListName, string? ListCode)
{
    private static readonly string[] Common = ["airport", "international", "intl"];

    public static OpenBooking Of(string? from, string? to, string? listName, AirportDirectory airports)
    {
        // One code known and the other not: one of them was another word of the page.
        if (from is null || to is null || (airports.Find(from) is null) != (airports.Find(to) is null)) (from, to) = (null, null);
        return new(from, to, listName, listName is null ? null : Code(listName, from, to, airports));
    }

    private static string? Code(string name, string? from, string? to, AirportDirectory airports)
    {
        var said = AirportDirectory.Fold(name);
        var words = said.Split(' ', StringSplitOptions.RemoveEmptyEntries).Except(Common).ToList();
        if (words.Count == 0) return null;
        var found = from is not null
            ? new[] { from, to! }.Where(c => airports.Find(c) is { } a
                && words.All(AirportDirectory.Fold($"{a.Name} {a.City}").Split(' ').Contains)).ToList()
            : airports.Search(name, 50).Where(a => AirportDirectory.Fold(a.Name) == said).Select(a => a.Icao).ToList();
        return found is [var only] ? only : null;
    }
}

public sealed record AirlineListsView(string Version, ListsAt At, DateTimeOffset? ReadAt, string? From, bool Cut, IReadOnlyList<FlightRow> Flights,
    FleetView? Fleet)
{
    /// <summary>The airline's name as read; its Name is null when it can't be told.</summary>
    public AirlineIdentity Airline { get; init; } = AirlineIdentity.Unknown;

    /// <summary>Null: the menu showed none when the flights were read.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public OpenBooking? Open { get; init; }

    /// <summary>With <see cref="ListsAt.Limited"/>: what to say, with the time vAMSYS may be read again.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Limit { get; init; }
    /// <summary>How long that still is.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? LimitSeconds { get; init; }
}

/// <summary>
/// One of the pilot's airlines on vAMSYS's choice page. <paramref name="Pilot"/> is the pilot's username there: personal, held in
/// memory to compare and never in a view, log or file, nor in <see cref="ToString"/>.
/// </summary>
public sealed partial record AirlineCard(string Id, string Name, string Prefix, string Pilot)
{
    [GeneratedRegex(@"^[A-Za-z0-9-]{1,32}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^[A-Za-z]+[0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex UsernamePattern();

    public static bool IsId(string id) => IdPattern().IsMatch(id);
    public static bool IsUsername(string name) => name.Length <= 20 && UsernamePattern().IsMatch(name);

    public override string ToString() => nameof(AirlineCard);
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

    /// <summary>The pilot's airlines on the choice page, whole; null away from it or when they can't be read.</summary>
    public IReadOnlyList<AirlineCard>? Airlines { get; init; }
    /// <summary>Why the choice page's airlines can't be read: one of <see cref="BookingPageScript.AirlineWhys"/>.</summary>
    public string? AirlinesWhy { get; init; }
    /// <summary>vAMSYS's "Virtual Airline Changed" page: the airline was switched elsewhere.</summary>
    public bool Changed { get; init; }
    /// <summary>The pilot's username at this airline. Personal: for comparing in memory, never logged, stored or shown.</summary>
    public string? Pilot { get; init; }
    /// <summary>The menu says that a booking is open; then also the list's name of its airport.</summary>
    public bool BookingOpen { get; init; }
    public string? ListName { get; init; }
    /// <summary>The airports of the booking page; null away from it.</summary>
    public string? BookedFrom { get; init; }
    public string? BookedTo { get; init; }
    /// <summary>Not the username, also where a look ends up in a text.</summary>
    public override string ToString() => $"{nameof(ListLook)} {Path}";
}

public abstract record ListNext
{
    public sealed record Nothing : ListNext;
    public sealed record Act(string Command, int Document) : ListNext;
    public sealed record Reopen : ListNext;
    /// <summary>The list is read and a booking is open: its page is looked at once, for the route.</summary>
    public sealed record OpenBooking : ListNext;
    /// <summary>The flights are read: the choice page is looked at once, for the pilot's airlines.</summary>
    public sealed record OpenChoice : ListNext;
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
/// <param name="cardsWanted">Asked once the flights are read: whether the choice page is looked at for the pilot's airlines.</param>
public sealed class AirlineListSteps(BookingLimits limits, RowKey? flight, string? from = null, Func<bool>? cardsWanted = null)
{
    private static readonly ListNext Wait = new ListNext.Nothing();

    /// <summary>The "Virtual Airline Changed" page is left for the route list this often in one reading; the next time it is unreadable.</summary>
    public const int MostChanges = 2;

    private int _changes;
    /// <summary>Since the choice page was asked for, and the document that asked.</summary>
    private DateTimeOffset? _choiceSince;
    private int _choiceDocument;

    /// <summary>The pilot's airlines as the choice page showed them in this reading; null: not looked at, or <see cref="CardsWhy"/>.</summary>
    public IReadOnlyList<AirlineCard>? Cards { get; private set; }
    /// <summary>Why the choice page was looked at and its airlines can't be told.</summary>
    public string? CardsWhy { get; private set; }
    /// <summary>vAMSYS showed that the airline was switched elsewhere during this reading.</summary>
    public bool ChangedElsewhere { get; private set; }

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
    public bool BookingOpen { get; private set; }
    public string? ListName { get; private set; }
    public string? BookedFrom { get; private set; }
    public string? BookedTo { get; private set; }
    /// <summary>The flights are all read; only the open booking's page is still looked at, since then.</summary>
    private DateTimeOffset? _bookingSince;
    private bool _choiceAsked;
    private int? _changedDocument;
    public bool Listed => _bookingSince is not null || _choiceSince is not null;

    public ListNext Look(ListLook? look, Uri? address, int document, DateTimeOffset now)
    {
        // Wherever it stands: the rows read so far may be the other airline's. Never taken for a sign-in or a page wayPoint can't read.
        if (look is { Ready: true, Changed: true, SignIn: false } && address is not null && look.Path == address.AbsolutePath) return Changed(document);
        if (_choiceSince is { } asked) return Choice(look, address, document, now, asked);
        if (_bookingSince is { } since)
        {
            if (look is { Ready: true, SignIn: false, Robot: false } && look.Path == address?.AbsolutePath) (BookedFrom, BookedTo) = (look.BookedFrom, look.BookedTo);
            // Without the route the open booking is said all the same.
            return BookedFrom is not null && BookedTo is not null || now - since >= limits.Trouble ? Then(now, document) : Wait;
        }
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
        (BookingOpen, ListName) = (look.BookingOpen, look.ListName);
        foreach (var row in look.Rows)
        {
            if (!_seenRows.Add(string.Join('\n', row.To, row.From, row.Flight, row.Departs, row.Days))) continue;
            if (_rows.Count >= ListText.MostFlights) Cut = true;
            else _rows.Add(row);
        }
        if (look.More && !Cut) return Turn(look, document, now);
        if (BookingOpen)
        {
            _bookingSince = now;
            return new ListNext.OpenBooking();
        }
        return Then(now, document);
    }

    /// <summary>The flights are read: the choice page once when the airlines are wanted, else all is done.</summary>
    private ListNext Then(DateTimeOffset now, int document)
    {
        if (flight is null && !_choiceAsked && (ChangedElsewhere || cardsWanted?.Invoke() == true))
        {
            (_choiceAsked, _choiceSince, _choiceDocument) = (true, now, document);
            return new ListNext.OpenChoice();
        }
        At = ListsAt.Ready;
        return new ListNext.Done();
    }

    /// <summary>One look at the choice page asked for: its airlines whole, or why not. Nothing is pressed there.</summary>
    private ListNext Choice(ListLook? look, Uri? address, int document, DateTimeOffset now, DateTimeOffset asked)
    {
        var late = now - asked >= limits.Trouble;
        if (look is null || !look.Ready || address is null || look.Path != address.AbsolutePath || document == _choiceDocument)
            return late ? Chosen(null, "notShown") : Wait;
        if (BookingAddress.Kind(address) == BookingPageKind.AirlineChoice)
            return look.Airlines is { } cards ? Chosen(cards, null) : Chosen(null, look.AirlinesWhy ?? "notShown");
        // Another page than the choice: vAMSYS went on without showing it.
        return look.SignIn || look.Robot ? late ? Chosen(null, "notShown") : Wait : Chosen(null, "notShown");
    }

    private ListNext Chosen(IReadOnlyList<AirlineCard>? cards, string? why)
    {
        (Cards, CardsWhy, At) = (cards, why, ListsAt.Ready);
        return new ListNext.Done();
    }

    /// <summary>The "Virtual Airline Changed" page: what was read goes, and the route list is opened again, twice at most.</summary>
    private ListNext Changed(int document)
    {
        // The route list asked for is still on its way.
        if (document == _changedDocument) return Wait;
        _changedDocument = document;
        if (++_changes > MostChanges)
        {
            At = ListsAt.Unreadable;
            return Wait;
        }
        _rows.Clear();
        _seenRows.Clear();
        (Cut, From, BookingOpen, ListName, BookedFrom, BookedTo) = (false, null, false, null, null, null);
        (_bookingSince, _choiceSince, _choiceAsked, _turnedFrom, _same, _sized, _signedOut, _chose) = (null, null, false, null, null, false, false, false);
        (_opened, _dispatched, Aircraft, Figures) = (false, false, [], null);
        (Cards, CardsWhy, ChangedElsewhere, At) = (null, null, true, ListsAt.Reading);
        return new ListNext.Reopen();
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
