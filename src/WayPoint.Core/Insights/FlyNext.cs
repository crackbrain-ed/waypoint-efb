namespace WayPoint.Core.Insights;

/// <summary>Where the pilot stands.</summary>
/// <param name="Code">Null: <paramref name="Reason"/> says why.</param>
/// <param name="FromSim">The sim was read now. False: it was not, and this is where the last flight ended.</param>
/// <param name="Reason">noFlight, reading, endUnknown, notKnown (the directory has no such airport) or simUnsure (no airport there, or two).</param>
/// <param name="On">The day of the last flight. Null when it is the sim's place.</param>
public sealed record StandView(string? Code, bool FromSim, string? Reason, DateOnly? On)
{
    /// <summary>It as it is said.</summary>
    public string Words => FlyNext.Say(this);
}

/// <summary>One flight to think about from where the pilot stands. It is an idea from the pilot's own flights: nothing is planned or booked by it.</summary>
/// <param name="Kind">way, place or type.</param>
/// <param name="On">The day of the last flight; of the place it was last seen; of the type it was last flown.</param>
/// <param name="AirMinutes">Of the way: whole minutes in the air on the last flight. Null: can't tell.</param>
/// <param name="Landings">Of the place, with wayPoint: the ones that are known.</param>
/// <param name="Type">Of the type.</param>
/// <param name="RouteOn">Of the type: when it was last flown on this route.</param>
/// <param name="Of">The places or the types it was picked from.</param>
/// <param name="AsLong">Others of them last seen or flown on the same day.</param>
/// <param name="Unknown">Flights and sessions since then that may have been there, or on that type, and nobody can say.</param>
/// <param name="Unreadable">Flights that can't be read and are not known to be from before then.</param>
/// <param name="LeftOut">Airports of the flights are not among <paramref name="Of"/>, for the directory does not know them.</param>
/// <param name="BySession">It was last seen in a session brought in, not on a flight with wayPoint.</param>
public sealed record FlyNextOffer(string Kind, string From, string To, DateOnly On, double? AirMinutes = null, int Landings = 0, string? Type = null,
    DateOnly? RouteOn = null, int Of = 0, int AsLong = 0, int Unknown = 0, int Unreadable = 0, bool LeftOut = false, bool BySession = false)
{
    /// <summary>Why it is offered, as it is said.</summary>
    public string Words => FlyNext.Say(this);
}

/// <param name="Offers">Three at most, no place twice. Empty while where the pilot stands can't be told, or flights are still to be read.</param>
/// <param name="ToCome">Flights still to be read.</param>
public sealed record FlyNextView(StandView Stand, IReadOnlyList<FlyNextOffer> Offers, int ToCome);

/// <summary>Where to fly when nothing is planned, from the pilot's own flights alone. No clock and no I/O.</summary>
public static class FlyNext
{
    public const string Way = "way", Place = "place", Type = "type";

    /// <param name="simNow">Where the aircraft stands on the ground in a loaded flight, read from the sim in this moment. Null: not read.</param>
    public static FlyNextView Of(OwnFlights own, PlacesFlown places, (double Lat, double Lon)? simNow)
    {
        var rows = own.Rows;
        var stand = StandOf(own, places, simNow);
        if (stand.Code is not { } at || own.ToCome > 0 || rows.Count == 0) return new(stand, [], own.ToCome);

        List<FlyNextOffer> offers = [];
        bool Taken(string code) => places.Same(code, at) || offers.Any(o => places.Same(o.To, code));
        void Add(FlyNextOffer? offer)
        {
            if (offer is not null && places.Knows(offer.To) && !Taken(offer.To)) offers.Add(offer);
        }

        var last = rows[^1];
        if (CameHere(own, places, at) && places.StartOf(last) is { } back)
            Add(new(Way, at, back, last.Date, AirTime(last)));
        Add(LongestNotSeen(own, places, at));
        Add(LongestNotFlown(own, places, at, Taken));
        return new(stand, offers, own.ToCome);
    }

    /// <summary>The pilot came here on the last flight: it ended here, and nothing else is known to have come after it.</summary>
    internal static bool CameHere(OwnFlights own, PlacesFlown places, string at) => own.Rows is [.., var last]
        && !(last.UnreadableAfter || own.Unfinished.Any(u => u > last.Flight.At) || own.Sessions.Any(s => s.Imported.Session.Start > last.Flight.At))
        && places.EndOf(last) is { } end && places.Same(end, at);

    private static StandView StandOf(OwnFlights own, PlacesFlown places, (double Lat, double Lon)? simNow)
    {
        if (simNow is { } sim) return places.At(sim.Lat, sim.Lon) is { } here ? new(here, true, null, null) : new(null, true, "simUnsure", null);
        if (own.ToCome > 0) return new(null, false, "reading", null);
        if (own.Rows.Count == 0) return new(null, false, own.Unreadable + own.Unfinished.Count > 0 ? "endUnknown" : "noFlight", null);
        // Never the flight before it: the pilot is not there any more.
        var last = own.Rows[^1];
        if (last.UnreadableAfter || own.Unfinished.Any(at => at > last.Flight.At) || places.EndOf(last) is not { } end) return new(null, false, "endUnknown", last.Date);
        return places.Knows(end) ? new(end, false, null, last.Date) : new(null, false, "notKnown", last.Date);
    }

    private static double? AirTime(BookRow row) =>
        row.Flight.Metric("flight.airTime") is { } air && air > 0 && FlightWords.Sane(air) ? Math.Round(air, MidpointRounding.AwayFromZero) : null;

    /// <summary>One airport, under each code it has in the flights.</summary>
    private sealed class Seen(string code)
    {
        public List<string> Codes { get; } = [code];
        public int Landings { get; set; }
        public (DateTimeOffset At, bool Landed) Last { get; set; } = (DateTimeOffset.MinValue, false);
        public DateOnly On { get; set; }
        public bool BySession { get; set; }

        public void Look(DateTimeOffset at, bool landed, DateOnly on, bool bySession)
        {
            if ((at, landed).CompareTo(Last) <= 0) return;
            (Last, On, BySession) = ((at, landed), on, bySession);
        }
    }

    /// <summary>Of the airports of the flights that can be flown to, but the one the pilot stands at. To have started there is to have seen it.</summary>
    private static FlyNextOffer? LongestNotSeen(OwnFlights own, PlacesFlown places, string at)
    {
        List<Seen> all = [];
        Dictionary<string, Seen?> byCode = [];
        // The flights come first. A session is none with wayPoint: it can say that a place was seen since, and adds none.
        Seen? Of(string code, bool adds)
        {
            if (byCode.TryGetValue(code, out var held)) return held;
            held = all.Find(s => s.Codes.Any(c => places.Same(c, code)));
            if (held is not null) held.Codes.Add(code);
            else if (adds) all.Add(held = new(code));
            return byCode[code] = held;
        }

        var ends = own.Rows.Select(r => (Row: r, Start: places.StartOf(r), End: places.EndOf(r))).ToList();
        foreach (var (row, start, end) in ends)
        {
            if (start is not null) Of(start, true)!.Look(row.Flight.At, false, row.Date, false);
            if (end is null) continue;
            var place = Of(end, true)!;
            place.Landings++;
            place.Look(row.Flight.At, true, row.Date, false);
        }
        foreach (var session in own.Sessions)
        {
            if (session.From is { } from) Of(from, false)?.Look(session.Imported.Session.Start, false, session.Date, true);
            if (session.To is { } to) Of(to, false)?.Look(session.Imported.Session.Start, true, session.Date, true);
        }

        // The code the file has, of an airport that changed it.
        var elsewhere = all.Where(s => !s.Codes.Any(c => places.Same(c, at))).ToList();
        var others = elsewhere
            .Select(s => (Seen: s, Code: s.Codes.Where(places.Knows).OrderByDescending(places.InFile).ThenByDescending(c => s.Codes.IndexOf(c)).FirstOrDefault()))
            .Where(s => s.Code is not null).ToList();
        if (others.Count == 0) return null;
        var (longest, code) = others.OrderBy(s => s.Seen.Last).ThenBy(s => s.Code, StringComparer.Ordinal).First();
        var since = longest.Last.At;
        return new(Place, at, code!, longest.On, Landings: longest.Landings, Of: others.Count,
            AsLong: others.Count(s => s.Seen != longest && s.Seen.On == longest.On),
            Unknown: ends.Count(e => e.Row.Flight.At > since && (places.MayHaveLandedAt(e.Row, code!) || places.MayHaveStartedAt(e.Row, code!)))
                + own.Unfinished.Count(u => u > since)
                + own.Sessions.Count(s => s.Imported.Session.Start > since && (s.From is null || s.To is null)),
            Unreadable: own.UnreadableSince(since), LeftOut: others.Count < elsewhere.Count, BySession: longest.BySession);
    }

    /// <summary>On a route the pilot has flown it on from here. Null: there is one type, or none such route.</summary>
    private static FlyNextOffer? LongestNotFlown(OwnFlights own, PlacesFlown places, string at, Func<string, bool> taken)
    {
        var types = own.Rows.Where(r => r.Aircraft is not null).GroupBy(r => r.Aircraft!, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Type: g.Key, Flights: g.ToList())).OrderBy(t => t.Flights[^1].Flight.At).ToList();
        if (types.Count < 2) return null;
        var (type, flights) = types[0];
        var last = flights[^1];
        var route = Enumerable.Reverse(flights).Select(r => (Row: r, From: places.StartOf(r), To: places.EndOf(r)))
            .FirstOrDefault(r => r.From is { } from && places.Same(from, at) && r.To is { } to && places.Knows(to) && !taken(to));
        return route.Row is null ? null : new(Type, at, route.To!, last.Date, Type: type, RouteOn: route.Row.Date, Of: types.Count,
            AsLong: types.Skip(1).Count(t => t.Flights[^1].Date == last.Date),
            Unknown: own.Rows.Count(r => r.Aircraft is null && r.Flight.At > last.Flight.At) + own.Unfinished.Count(u => u > last.Flight.At),
            Unreadable: own.UnreadableSince(last.Flight.At));
    }

    /// <summary>Where the offers begin, and whether the sim or the last flight says so.</summary>
    public static string Say(StandView stand) => stand switch
    {
        { Code: { } code, FromSim: true } => $"From {code}, where the sim stands now.",
        { Code: { } code } => $"From {code}, where your last flight with wayPoint ended. The sim is not read now.",
        { FromSim: true } => "Not known at which airport the sim stands.",
        { Reason: "noFlight" } => "No flight with wayPoint yet.",
        { Reason: "reading" } => "Your flights are still being read.",
        { Reason: "notKnown" } => "Your last flight ended at an airport wayPoint does not know. The sim is not read now.",
        _ => "wayPoint doesn't know where your last flight ended. The sim is not read now.",
    };

    /// <summary>Why it is offered, with what it counts. The page puts the route and the day before it.</summary>
    public static string Say(FlyNextOffer offer)
    {
        static string Since(FlyNextOffer o, string where) =>
            (o.Unknown == 0 ? "" : BeforeYouGo.Text($" {o.Unknown} since then may have been {where}: wayPoint doesn't know."))
            + (o.Unreadable == 0 ? "" : BeforeYouGo.Text($" {BeforeYouGo.Of(o.Unreadable, "flight")} not read; {(o.Unreadable == 1 ? "it" : "they")} may have been {where} since."));
        static string Same(FlyNextOffer o, string what) => o.AsLong == 0 ? "" : BeforeYouGo.Text($" {o.AsLong} more {what} that day.");
        return offer.Kind switch
        {
            Way => offer.AirMinutes is { } air ? $"The way you came, {BeforeYouGo.Hours(air)} in the air." : "The way you came. wayPoint doesn't know the air time.",
            Place => (offer.Of == 1 ? "The one other airport" : BeforeYouGo.Text($"Longest not seen of {offer.Of} airports"))
                + (offer.LeftOut ? " wayPoint knows from your flights" : " from your flights with wayPoint")
                // Without a known landing there is no number: one that was cut off may have landed there.
                + (offer.Landings == 0 ? "." : BeforeYouGo.Text($", {BeforeYouGo.Of(offer.Landings, "landing")} there."))
                + (offer.BySession ? " Last seen in a session brought in." : "") + Same(offer, "last seen") + Since(offer, "there"),
            _ => BeforeYouGo.Text($"{offer.Type}, longest not flown of {offer.Of} types with wayPoint.") + Same(offer, "last flown") + Since(offer, "on it"),
        };
    }
}
