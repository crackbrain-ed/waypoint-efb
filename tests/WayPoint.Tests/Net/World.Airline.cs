using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests.Net;

/// <summary>What a page of the airline holds until another one is opened: what was typed, and how things stood when it came.</summary>
internal sealed class AirlineForm(IReadOnlyList<Booking> held, string at)
{
    public IReadOnlyList<Booking> Held { get; } = held;
    public string At = at;
    public bool AircraftOffered, Box, Found;
    public string Aircraft = "", Network = "Offline", Search = "";
    public string? Time, Chosen, Arrived;
}

/// <summary>The airline's site: it keeps the bookings, and its pages answer what the page scripts return from the real ones.</summary>
internal sealed class AirlineStand(World world)
{
    public const string Host = "airline.example", Pilot = "EXA0000", Aircraft = "X-EXMP", Menu = "/phoenix/flight-center/";
    public const string Routes = Menu + "routes", Held = Menu + "booking", Form = Menu + "dispatch/", Choice = "/select";
    public static IReadOnlyList<string> NeverPressed { get; } = ["Cancel Booking", "Cancel & Rebook", "Manual PIREP", "File a Claim", "Star", "Register"];

    private sealed record Row(string From, string To, string Flight, string Departs, string Arrives);
    private static readonly IReadOnlyList<Row> Flights =
    [
        new("XEXA", "XEXB", "WPT101", "10:05", "10:50"), new("XEXA", "XEXD", "WPT103", "11:30", "12:40"), new("XEXA", "XEXA", "WPT105", "12:00", "12:30"),
        new("XEXB", "XEXA", "WPT102", "12:30", "13:15"), new("XEXD", "XEXA", "WPT104", "14:00", "15:10"),
    ];
    // Of the airports the box offers it draws these many; any other is found by its search alone.
    private const int Drawn = 50;

    private Truth Truth => world.Truth;
    public IReadOnlyList<Booking> Open => [.. Truth.Bookings.Where(b => !b.Gone)];
    /// <summary>How long its pages do not show a booking that was made.</summary>
    public TimeSpan ShowsAfter { get; set; }
    private IReadOnlyList<Booking> Shown => [.. Open.Where(b => !(world.Now - b.At < ShowsAfter))];
    /// <summary>The address of the bookings leads to the one that is open, by its number.</summary>
    public Uri Leads(Uri to) => to.AbsolutePath == Held && Shown is [var one] ? new(to, $"{Held}/{one.Number}") : to;
    public AirlineForm Page() => new(Shown, Truth.PilotAt);
    private string Today => world.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public void Set(string part, string id)
    {
        if (part == "place") Truth.PilotAt = id == "elsewhere" ? "XEXD" : "XEXA";
        if (part != "booking") return;
        // Until the press that is swallowed there is nothing to show.
        if (id is "none" or "pressed") { foreach (var b in Open) b.GoneAt = world.Now; return; }
        while (Open.Count < (id == "two" ? 2 : 1)) Add(Flights[Open.Count], "");
        var booking = Open[^1];
        if (id == "gone") booking.GoneAt = world.Now;
        if (id == "flown")
        {
            booking.Flown = true;
            Truth.Reports.Add(new(booking.Number, world.Now));
        }
        if (id == "changed") (booking.To, booking.Aircraft, booking.Time) = ("XEXD", "X-OTHR", $"{Today}T11:30");
    }

    private Booking Add(Row row, string time)
    {
        var booking = new Booking($"{900001 + Truth.Bookings.Count}", row.From, row.To, row.Flight, Aircraft, time.Contains('T') ? time : $"{Today}T{row.Departs}") { At = world.Now };
        Truth.Bookings.Add(booking);
        return booking;
    }

    /// <summary>Any control by its words. The real site does what they say, so this one does too.</summary>
    public void Press(string control, string who)
    {
        world.Ledger.Add(who, NeverPressed.Contains(control) ? Act.Never : Act.Press, "airline", control);
        if (control.StartsWith("Cancel", StringComparison.Ordinal) && Open is [.., var last]) last.GoneAt = world.Now;
    }

    /// <summary>The pilot books in a browser of their own.</summary>
    public Booking Book(string from, string to)
    {
        lock (world.Gate)
        {
            var booking = Add(Flights.First(f => f.From == from && f.To == to), "");
            world.Ledger.Add(Ledger.Pilot, Act.Press, "airline", "book");
            world.Planner.Booked(booking);
            return booking;
        }
    }

    public object? Answer(PageStandWindow page, JsonElement asked)
    {
        var what = asked.GetProperty("do").GetString()!;
        if (what is "list" or "aircraftList") return List(page, what);
        if (what == "look") return page.Request.Script == VamsysPages.Booking ? Look(page, asked)
            : page.Request.Script == VamsysPages.Jumpseat ? Box(page, asked) : page.Address.AbsolutePath == VamsysPages.Events ? Events(page) : Session(page);
        if (!page.SignedIn || world.Is("airline", "changed", "other") && what != "pick") return new { done = false };
        if (page.Request.Script == VamsysPages.Jumpseat && asked.GetProperty("host").GetString() != Host) return new { done = false };
        if (what != "next" || page.Address.AbsolutePath != VamsysPages.Events)
            if (asked.GetProperty("origin").GetDouble() != page.Document || asked.GetProperty("path").GetString() != page.Address.AbsolutePath) return new { done = false };
        return what switch
        {
            "dispatch" => new { done = Dispatch(page, asked) },
            "search" when page.Request.Script == VamsysPages.Jumpseat => new { done = Search(page, asked) },
            "search" or "openAircraft" => new { done = Offer(page) },
            "aircraft" => new { done = Choose(page, asked) },
            "network" => new { done = Shows(page) is not null && (page.Typed.Network = Text(asked, "value")!) != "" },
            "time" => new { done = Shows(page) is not null && (page.Typed.Time = Text(asked, "value")) is not null },
            "press" => page.Request.Script == VamsysPages.Jumpseat ? Jump(page, asked) : Book(page, asked),
            "box" => new { done = page.Typed.Held.Count == 0 && !page.Typed.Box && (page.Typed.Box = true) },
            "open" => new { done = page.Typed.Box },
            "choose" => new { done = page.Typed.Found && (page.Typed.Chosen = page.Typed.Search) != "" },
            "check" => new { done = MayJump(page, asked) },
            "pick" => new { done = Pick(page, asked) },
            // One page holds all of them.
            "pageSize" or "next" => new { done = false },
            _ => Unknown(page, what),
        };
    }

    // A command the scripts have not today: it counts as a press on what it names.
    private static object Unknown(PageStandWindow page, string what)
    {
        page.Presses(what, never: true);
        return new { done = false };
    }

    private static string? Text(JsonElement of, string name) => of.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private bool Known(PageStandWindow page) => page.SignedIn && !world.Is("airline", "changed", "other");

    /// <summary>With a booking open the flights leave from where it arrives, and no row names that airport.</summary>
    private IEnumerable<Row> Listed(PageStandWindow page) => !Known(page) || page.Address.AbsolutePath != Routes ? []
        : Flights.Where(f => f.From == (page.Typed.Held is [.., var held] ? held.To : page.Typed.At));

    private List<Row> Matching(PageStandWindow page, JsonElement asked)
    {
        var chosen = asked.TryGetProperty("row", out var r) && r.ValueKind == JsonValueKind.Object ? r : (JsonElement?)null;
        return [.. Listed(page).Where(f => f.To == Text(asked, "to") && (page.Typed.Held.Count > 0 ? chosen is not null : Text(asked, "from") is null or "" || f.From == Text(asked, "from"))
            && (chosen is not { } row || Text(row, "callsign") == f.Flight && Text(row, "time") == f.Departs))];
    }

    /// <summary>The flight whose form the page is.</summary>
    private Row? Shows(PageStandWindow page) => Known(page) && page.Address.AbsolutePath.StartsWith(Form, StringComparison.Ordinal)
        && int.TryParse(page.Address.Segments[^1], out var number) && number <= Flights.Count ? Flights[number - 1] : null;

    private bool Dispatch(PageStandWindow page, JsonElement asked)
    {
        if (Matching(page, asked) is not [var row]) return false;
        if (!page.Sends()) return true;
        page.Load(new(page.Address, $"{Form}1/{Flights.ToList().IndexOf(row) + 1}"));
        return true;
    }

    private bool Offer(PageStandWindow page)
    {
        if (Shows(page) is null) return false;
        if (!page.Sends()) return true;
        var typed = page.Typed;
        world.After(1, () => typed.AircraftOffered = true);
        return true;
    }

    private static bool Choose(PageStandWindow page, JsonElement asked)
    {
        if (!page.Typed.AircraftOffered || Text(asked, "reg") != Aircraft) return false;
        page.Typed.Aircraft = $"{Aircraft} | Example Twinjet";
        return true;
    }

    private BookingLook Look(PageStandWindow page, JsonElement asked)
    {
        var (typed, flight, open) = (page.Typed, Shows(page), Known(page) && page.Typed.Held.Count > 0);
        var chosen = flight is not null && typed.Aircraft != "";
        // The codes stand on the form only once an aircraft is chosen.
        return new(true, page.Document, page.Address.AbsolutePath, !page.SignedIn, open, Listed(page).Any(), [.. open ? [] : Listed(page).Select(f => f.From).Distinct()],
            Matching(page, asked).Count, false, chosen ? flight!.From : null, chosen ? flight!.To : null, flight is null ? null : typed.Aircraft,
            typed.AircraftOffered && Text(asked, "reg") == Aircraft ? 1 : 0, flight?.Flight, flight is null ? null : typed.Time ?? $"{Today}T{flight.Departs}",
            flight is null ? null : "datetime-local", flight is null ? [] : ["UTC"], flight is null ? null : typed.Network, flight is not null, chosen, flight is null ? 0 : 1, [],
            PageMark: string.Join(',', Listed(page).Select(f => f.Flight))) { Changed = world.Is("airline", "other") };
    }

    /// <summary>
    /// The script presses nothing on a page that shows a booking. One that came before the booking shows none, and the site then makes
    /// an additional one.
    /// </summary>
    private object Book(PageStandWindow page, JsonElement asked)
    {
        var (now, seen) = (JsonSerializer.SerializeToElement(Look(page, asked), JsonSerializerOptions.Web), asked.GetProperty("seen"));
        string[] same = ["from", "to", "aircraft", "callsign", "time", "network"];
        if (Shows(page) is not { } flight || page.Typed.Aircraft == "" || page.Typed.Held.Count > 0 || same.Any(n => Text(now, n) != Text(seen, n))) return new { done = false };
        if (Text(asked, "pilot") is { Length: > 0 } pilot && pilot != Pilot) return new { done = false, airline = "other" };
        page.Presses("book");
        if (!page.Sends()) return new { done = true, airline = "same" };
        var booking = Add(flight, Text(now, "time")!);
        world.Planner.Booked(booking);
        if (world.Is("booking", "pressed")) page.Silent = true;
        else world.After(2, () => page.Load(new(page.Address, $"{Held}/{booking.Number}")));
        return new { done = true, airline = "same" };
    }

    private object List(PageStandWindow page, string what)
    {
        var (path, open, list) = (page.Address.AbsolutePath, Known(page) && page.Typed.Held.Count > 0, what == "list");
        // The page of the bookings tells one route; with several, or none, it tells nothing.
        var held = Known(page) && path.StartsWith(Held, StringComparison.Ordinal) ? page.Typed.Held.Where(b => path is Held or Held + "/" || path.EndsWith("/" + b.Number, StringComparison.Ordinal)).ToList() : [];
        var one = list && held is [var only] ? only : null;
        return new
        {
            ready = true, origin = page.Document, path, signIn = !page.SignedIn, robot = false, listRead = Listed(page).Any(), more = false, pageSize = false,
            mark = string.Join(',', Listed(page).Select(f => f.Flight)),
            rows = Listed(page).Select(f => new { to = f.To, from = open ? null : f.From, flight = f.Flight, @operator = "Example Air", types = "XTWN", departs = f.Departs, arrives = f.Arrives,
                duration = "0:45", days = "Daily", zones = new[] { "UTC" } }),
            from = Shows(page) is { } form && page.Typed.Aircraft != "" ? form.From : open || !Listed(page).Any() ? null : page.Typed.At,
            passengers = (string?)null, level = (string?)null, alternate = (string?)null,
            aircraft = page.Typed.AircraftOffered ? new[] { $"{Aircraft} | Example Twinjet", "X-OTHR | Example Twinjet" } : [],
            // The cards write in lower case what the head of a page has in upper case.
            airlines = list && path == Choice ? new { cards = new[] { new { id = "901", name = "Example Air", prefix = "exa", pilot = Pilot.ToLowerInvariant() }, new { id = "902", name = "Other Example", prefix = "oex", pilot = "oex0000" } } } : null,
            changed = world.Is("airline", "other"), pilot = list && Known(page) && path != Choice ? Pilot : null, open = list && open, listName = open ? "Example Harbour" : null,
            bookedFrom = one?.From, bookedTo = one?.To, bookedPlan = one?.Plan,
        };
    }

    private JumpseatLook Box(PageStandWindow page, JsonElement asked)
    {
        var (typed, open, known) = (page.Typed, page.Typed.Held.Count > 0, Known(page));
        var routes = known && page.Address.AbsolutePath == Routes;
        // The airport the pilot is at is not among those offered.
        var found = typed.Found && Text(asked, "icao") == typed.Search;
        return new(true, page.Document, Host, page.Address.AbsolutePath, !page.SignedIn, false, known && open, routes && !open ? 1 : 0, typed.Box, typed.Box, typed.Box ? typed.At : null,
            typed.Box ? typed.Chosen ?? "" : null, typed.Box, false, !typed.Box ? 0 : typed.Search == "" ? Drawn : found ? 1 : 0, found ? 1 : 0, $"{typed.Search}:{typed.Found}", [], typed.Arrived,
            known && !open ? typed.At : null, Text(asked, "pilot") == Pilot) { Changed = world.Is("airline", "other") };
    }

    private bool Search(PageStandWindow page, JsonElement asked)
    {
        var typed = page.Typed;
        if (!typed.Box) return false;
        (typed.Search, typed.Found) = (Text(asked, "icao")!, false);
        if (page.Sends()) world.After(1, () => typed.Found = typed.Search != Truth.PilotAt);
        return true;
    }

    private bool MayJump(PageStandWindow page, JsonElement asked) => page.Typed.Box && page.Typed.Held.Count == 0 && Text(asked, "pilot") == Pilot
        && Text(asked, "from") == page.Typed.At && page.Typed.Chosen is { } to && to == Text(asked, "icao");

    private object Jump(PageStandWindow page, JsonElement asked)
    {
        var (typed, same, at) = (page.Typed, Text(asked, "pilot") == Pilot, page.Typed.At);
        if (!MayJump(page, asked)) return new { done = false, same, at };
        page.Presses("jumpseat");
        // With a booking the site offers no jumpseat, so it takes none from a page of before it.
        if (!page.Sends() || Open.Count > 0) return new { done = true, same, at };
        Truth.PilotAt = typed.Chosen!;
        if (world.Is("place", "asked")) page.Silent = true;
        else world.After(2, () => (typed.Box, typed.Arrived, typed.At) = (false, Truth.PilotAt, Truth.PilotAt));
        return new { done = true, same, at };
    }

    private bool Pick(PageStandWindow page, JsonElement asked)
    {
        if (page.Address.AbsolutePath != Choice || Text(asked, "id") is not ("901" or "902")) return false;
        page.Presses("switch");
        var state = Text(asked, "id") == "901" ? "airline.in" : "airline.other";
        world.After(1, () => world.Set(state));
        return true;
    }

    private object Session(PageStandWindow page) => new
    {
        ready = true, path = page.Address.AbsolutePath, signIn = !page.SignedIn, robot = false, additionalBooking = Known(page) && page.Typed.Held.Count > 0,
        listRead = Listed(page).Any(), from = (string?)null, aircraft = Shows(page) is null ? null : page.Typed.Aircraft,
    };

    private static object Events(PageStandWindow page) => new { ready = true, path = page.Address.AbsolutePath, signIn = !page.SignedIn, robot = false, cards = Array.Empty<object>(), more = false, mark = "", lines = Array.Empty<string>() };
}
