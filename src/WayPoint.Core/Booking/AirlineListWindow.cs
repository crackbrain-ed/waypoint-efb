using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking.Lists;

/// <summary>
/// Reads the airline's flights, and one flight's aircraft, in one hidden window of wayPoint's own. While the pilot has to
/// sign in, choose the airline or pass a robot check it stays open and goes on by itself. Everything read is kept in
/// memory only, but for the flights of <see cref="ToKeep"/>, and nothing but step names is logged.
/// </summary>
/// <param name="source">The airline at this address; null when no plugin in use can read it there.</param>
/// <param name="today">The flight's own day, which a replay has apart from the PC's clock.</param>
public sealed class AirlineListWindow(IPageWindowHost host, TimeProvider clock, Func<BookingSite, AirlineSource?> source, Action<string>? log = null,
    Func<DateTimeOffset>? today = null, Action<SessionState>? session = null)
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);
    /// <summary>A list younger than this is not read again unasked, while nothing happened that may have changed it.</summary>
    public static readonly TimeSpan Young = TimeSpan.FromMinutes(60);
    /// <summary>The same for the look before a flight, for all that is said of a booking, and for a flight's aircraft.</summary>
    public static readonly TimeSpan Kept = TimeSpan.FromMinutes(10);

    private sealed class Running(AirlineListSteps steps, AirlineSource source, RowKey? flight, DateTimeOffset began)
    {
        public readonly DateTimeOffset Began = began;
        public readonly AirlineListSteps Steps = steps;
        public readonly AirlineSource Source = source;
        /// <summary>For a reading in a window.</summary>
        public AirlinePlace To => Source.Place!;
        public readonly RowKey? Flight = flight;
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        public bool Shown;
        public bool Quiet;
        public ListsAt Told = ListsAt.Reading;
        public SessionState? Session;
        /// <summary>The usernames the pages of the list showed: one, or it can't be told whose list it is.</summary>
        public readonly HashSet<string> Pilots = [];
        /// <summary>A switch of the airline instead of a reading, the airline as asked for, and who is told how it ended.</summary>
        public AirlineSwitchSteps? Switching;
        public BookingSite? Asked;
        public Action<AirlineSwitchAt>? Over;
        /// <summary>Asks the session for the one press, and the press, from before it is asked.</summary>
        public Func<Task<bool>>? MayPress;
        public OnePress? Press;
        public Func<bool>? SwitchedOn;
        /// <summary>The airline a switch leaves.</summary>
        public string? Left;
        /// <summary>The pilot pressed for the notices: once they put the window away, the flights are read once more, unseen.</summary>
        public bool ForNotices;
        /// <summary>The page has the press, and it has not said itself that it did not make it.</summary>
        public bool Pressed => Press is { } press ? press.WentToThePage : Switching?.Pressed == true;
        /// <summary>The reading that follows a switch: it keeps what the switch said.</summary>
        public bool AfterSwitch;
        /// <summary>Something happened while it read, so what it read may be from before.</summary>
        public bool Past;
    }

    private readonly object _gate = new();
    private Running? _running;
    private int _version;
    private readonly string _process = Guid.NewGuid().ToString("N")[..8];

    private ListsAt _at;
    // Its age is counted by the PC's clock; the time shown is the flight's day, as the page's own clock is.
    private DateTimeOffset? _readAt, _readShown, _readBegan;
    private string? _from;
    private bool _cut;
    /// <summary>The rows as the site wrote them, or as the airline's plugin gave them: the day they are for is no part of them.</summary>
    private IReadOnlyList<AirlineRow> _rows = [];
    private CalledFlights? _called;
    private IReadOnlyList<FlightRow> _flights = [];
    private DateTimeOffset _dated;
    /// <summary>Something happened since the list was read that may have changed it.</summary>
    private bool _past;
    /// <summary>The list held comes from the file: it only offers. It is never Ready, always past, and says nothing of a booking or of where the pilot is.</summary>
    private bool _kept;
    /// <summary>With it: nothing is known to have happened since it was read, so while it is young Fly needs no reading.</summary>
    private bool _serves;
    /// <summary>The username a page showed last, whatever is held: another one is another airline, or another pilot.</summary>
    private string? _seenPilot;
    private FleetView? _fleet;
    /// <summary>Each flight's aircraft as read, with when by the PC's clock: kept for the evening.</summary>
    private readonly Dictionary<RowKey, (FleetView Fleet, DateTimeOffset At)> _fleets = [];
    private OutsideHold? _limit;
    /// <summary>The wait began with a fault of the site, so the lists are read again by themselves after it, also where wayPoint's own limit came on top.</summary>
    private bool _afterFault;
    private int? _notices;
    private ListsAt _ended;
    private AirlineIdentity _airline = AirlineIdentity.Unknown;
    private string? _pilot;
    /// <summary>The pilot's airlines as the choice page showed them last, with their usernames: in memory only.</summary>
    private IReadOnlyList<AirlineCard>? _cards;
    private string? _cardsWhy;

    private OpenBooking? _open;
    private OutsideHold? _noTurn;
    private BookingMark? _mark;

    /// <summary>For the code of an airport the list gives by name only.</summary>
    public Airports.AirportDirectory Airports { get; set; } = Core.Airports.AirportDirectory.Empty;

    /// <summary>Told when what <see cref="View"/> says has changed.</summary>
    public Action Changed { get; set; } = () => { };

    /// <summary>Told when a page shows another airline or pilot than before, also under the gate: it may only queue.</summary>
    public Action Another { get; set; } = () => { };

    /// <summary>Where the flights are kept over a restart; null: nowhere.</summary>
    public AirlineListsFile? File { get; init; }

    public bool Busy
    {
        get { lock (_gate) return _running is not null; }
    }

    /// <summary>What the reading under way, of the flights or of one's aircraft, waits for; Reading while it goes on.</summary>
    public ListsAt Told
    {
        get { lock (_gate) return _running?.Told ?? ListsAt.Reading; }
    }

    /// <summary>Both in one: asked one by one, a reading that ends in between would be lost.</summary>
    public (bool Busy, ListsAt At) Stands
    {
        get { lock (_gate) return _running is { } running ? (true, running.Told) : (false, _ended); }
    }

    /// <summary>The latest reading saw an open booking, and the site's limit had no page left for it.</summary>
    public bool NoTurn
    {
        get { lock (_gate) return _noTurn is not null; }
    }

    /// <summary>With <see cref="NoTurn"/>: that page has a fault.</summary>
    public bool BookingDown
    {
        get { lock (_gate) return _noTurn is { Why: OutsideWhy.Down }; }
    }

    /// <summary>A switch of the airline is under way.</summary>
    public bool Switching
    {
        get { lock (_gate) return _running is { Switching: not null }; }
    }

    /// <summary>The window of the reading under way is shown to the pilot.</summary>
    public bool Shown
    {
        get { lock (_gate) return _running is { Shown: true }; }
    }

    /// <summary>How the latest reading ended, of the flights or of one's aircraft: Ready, why it failed, or None when it was cut short.</summary>
    public ListsAt Ended
    {
        get { lock (_gate) return _ended; }
    }

    /// <summary>When, by the PC's clock, the reading of the flights that <see cref="View"/> holds was begun.</summary>
    public DateTimeOffset? Began
    {
        get { lock (_gate) return _readBegan; }
    }

    /// <summary>
    /// The pilot's username at the airline of the reading <see cref="View"/> holds; null: not readable. Personal: compared in
    /// memory only, so it is no part of the view, of a log or of a file.
    /// </summary>
    public string? Pilot
    {
        get { lock (_gate) return _pilot; }
    }

    /// <summary>Of the open booking <see cref="View"/> holds; null without one. In memory only, as <see cref="Pilot"/>.</summary>
    public BookingMark? Mark
    {
        get { lock (_gate) return _mark; }
    }

    /// <summary>When, by the PC's clock, the flights <see cref="View"/> holds were read.</summary>
    public DateTimeOffset? ReadAt
    {
        get { lock (_gate) return _readAt; }
    }

    /// <summary>None is held, or something happened since it was read that may have changed it.</summary>
    public bool Old
    {
        get { lock (_gate) return _past || _readAt is null; }
    }

    /// <summary>It can say whether a booking is open.</summary>
    public bool Trusted
    {
        get { lock (_gate) return !_past && _readAt is { } at && clock.GetUtcNow() - at < Kept; }
    }

    /// <summary>A flight, the pilot at the airline, a jumpseat: what was read before it stays, and no longer serves in place of a reading.</summary>
    public void Happened()
    {
        lock (_gate)
        {
            (_past, _serves) = (true, false);
            if (_running is { } running) running.Past = true;
        }
    }

    /// <summary>The flights held where they may be kept over a restart, and what the airline is called: a whole list read live, from one airport, with no booking open and nothing happened since.</summary>
    public (KeptList List, string? Airline)? ToKeep
    {
        get
        {
            lock (_gate) return _at == ListsAt.Ready && !_kept && !_past && !_cut && _called is null && _open is null && _readAt is { } at && Aircraft.KnownAirports.IsCode(_from)
                    ? (new(_from!, at, false, _rows), _airline.Name) : null;
        }
    }

    /// <summary>The list kept for where the pilot is takes the place of none, of another kept one and of one from before something happened.</summary>
    /// <param name="nothingSince">No flight or jumpseat is known since it was read.</param>
    /// <returns>True: what is held changed, and Fly needs a reading behind it.</returns>
    public bool ShowKept(KeptList? list, bool nothingSince)
    {
        lock (_gate)
        {
            if (!_kept && _readAt is not null && !_past) return false;
            var now = clock.GetUtcNow();
            // A time still to come can't be believed.
            if (list is null || list.ReadAt > now) return DropKept();
            var day = today?.Invoke() ?? now;
            (_rows, _called, _cut, _open, _mark, _noTurn, _pilot, _fleet) = (list.Rows, null, false, null, null, null, null, null);
            (_kept, _past, _serves, _from, _readBegan, _readAt, _readShown, _dated) = (true, true, nothingSince, list.Icao, null, list.ReadAt, day - (now - list.ReadAt), day);
            _flights = On(day);
            if (_at == ListsAt.Ready) _at = ListsAt.None;
            Bump();
            return !nothingSince || now - list.ReadAt >= Young;
        }
    }

    /// <summary>The kept flights are no more this pilot's airline's. What was read live stays.</summary>
    public void LeaveKept()
    {
        lock (_gate)
            if (!DropKept()) return;
        Changed();
    }

    // Callers hold _gate.
    private bool DropKept()
    {
        if (!_kept) return false;
        (_kept, _serves, _rows, _flights, _from, _readAt, _readShown, _fleet) = (false, false, [], [], null, null, null, null);
        Bump();
        return true;
    }

    // Callers hold _gate.
    private void SeenAs(string? pilot)
    {
        if (pilot is null) return;
        if (_seenPilot is { } was && !string.Equals(was, pilot, StringComparison.OrdinalIgnoreCase))
        {
            DropKept();
            Another();
        }
        _seenPilot = pilot;
    }

    public AirlineListsView View
    {
        get
        {
            lock (_gate)
            {
                Date();
                var limit = _at == ListsAt.Limited || _fleet?.At == ListsAt.Limited ? _limit : null;
                return new($"{_process}-{_version}", _at, _readShown, _from, _cut, _flights, _fleet)
                    { Airline = _airline, Kept = _kept, Open = _open, Notices = _at == ListsAt.NoticesFirst || _fleet?.At == ListsAt.NoticesFirst ? _notices : null, Limit = limit?.Words, LimitSeconds = limit?.Seconds(clock.GetUtcNow()) };
            }
        }
    }

    /// <summary>The airline has a page of its own for an open booking.</summary>
    public bool ShowsBookings(BookingSite airline) => source(airline)?.Place?.Booking is not null;

    /// <summary>With Limited: why the flights could not be read.</summary>
    public OutsideHold? Held { get { lock (_gate) return _at == ListsAt.Limited ? _limit : null; } }

    /// <summary>A fault of the site kept the flights, or one flight's aircraft, from being read, and its wait is over. No flight: the flights.</summary>
    public bool FaultOver(out RowKey? flight)
    {
        lock (_gate)
        {
            flight = _at == ListsAt.Limited ? null : _fleet?.Flight;
            return _running is null && _afterFault && _limit is { } hold && clock.GetUtcNow() >= hold.At && (_at == ListsAt.Limited || _fleet?.At == ListsAt.Limited);
        }
    }

    /// <summary>As the host says it, and after a fault of the site that the lists are read again by themselves.</summary>
    private OutsideHold? Until(AirlineSource from, Uri page) => host.Until(page) is { Why: OutsideWhy.Down } down ? OutsideHold.Tries(from.Name, down.At, clock.GetUtcNow()) : host.Until(page);

    // Callers hold _gate, for both.
    private void Bump()
    {
        _version++;
        if (_at is not (ListsAt.Limited or ListsAt.Reading) && _fleet?.At is not (ListsAt.Limited or ListsAt.Reading)) _afterFault = false;
    }

    // Callers hold _gate. What flies today, and when, is of the day the list is served.
    private void Date()
    {
        var day = today?.Invoke() ?? clock.GetUtcNow();
        if (_dated.UtcTicks / TimeSpan.TicksPerMinute == day.UtcTicks / TimeSpan.TicksPerMinute) return;
        _dated = day;
        var flights = On(day);
        if (flights.Select(f => (f.Today, f.ScheduledAt)).SequenceEqual(_flights.Select(f => (f.Today, f.ScheduledAt)))) return;
        _flights = flights;
        Bump();
    }

    private IReadOnlyList<FlightRow> On(DateTimeOffset day) => _called?.On(day) ?? [.. _rows.Select(r => ListText.Flight(r, day))];

    private void Hold(OutsideHold? hold)
    {
        if (hold is not null) (_limit, _afterFault) = (hold, _afterFault || hold.Why == OutsideWhy.Down);
    }

    /// <summary>Reads the flights. Without <paramref name="again"/> a held reading serves, as does one under way.</summary>
    /// <param name="opening">Told before a window is opened, and not when what is held serves or none may be opened.</param>
    /// <param name="needed">The pilot can't go on without it, as with the first one: it may take the turns kept for a booking.</param>
    /// <param name="quiet">Never brought before the pilot, and never on the turns kept for a booking.</param>
    /// <returns>Why nothing was read, while what is held stays. With nothing held the view says it.</returns>
    public OutsideHold? Read(BookingSite airline, bool again, Action? opening = null, bool needed = false, bool quiet = false, TimeSpan? within = null)
    {
        lock (_gate)
        {
            // One under way serves, unless it stopped on a page it can't read: then it starts again.
            if (_running is { Flight: null, Told: not ListsAt.Unreadable }) return null;
            // What is said of an open booking is never older than Kept, and after a failed reading the next comes as soon.
            // A kept list serves Fly alone: a look before a flight names its own time.
            if (!again && (!_past || (_serves && within is null)) && _readAt is { } at && clock.GetUtcNow() - at < (within ?? (_at == (_kept ? ListsAt.None : ListsAt.Ready) && _open is null ? Young : Kept))) return null;
            needed |= _readAt is null && !quiet;
        }
        if (!needed && source(airline)?.Place is { } to && host.Until(to.Flights, Events.AirlineEventsWindow.KeptForBooking) is { } limited)
        {
            lock (_gate)
            {
                // No longer the time that was said before: another window of the page may have moved it.
                var next = limited.Why == OutsideWhy.Down ? OutsideHold.Tries(source(airline)!.Name, limited.At, clock.GetUtcNow()) : limited;
                if (_at != ListsAt.Limited || (next.Why, next.At) == (_limit?.Why, _limit?.At)) return limited;
                Hold(next);
                Bump();
            }
            Changed();
            return limited;
        }
        Open(airline, null, null, opening, quiet: quiet);
        return null;
    }

    public void ReadAircraft(BookingSite airline, RowKey flight, Action? opening = null)
    {
        string? from;
        var served = false;
        lock (_gate)
        {
            // A switch under way is never cut short for aircraft.
            if (_running is { Switching: not null }) return;
            if (_running is { Told: not ListsAt.Unreadable } same && same.Flight == flight) return;
            // Read this evening already: served as it was, and no window opens.
            if (_fleets.TryGetValue(flight, out var held) && clock.GetUtcNow() - held.At < Kept)
            {
                if (_running is { Flight: not null } other)
                {
                    CutShort(other);
                    (_running, _ended) = (null, ListsAt.Ready);
                }
                _fleet = held.Fleet;
                Bump();
                served = true;
            }
            // The flights come first after a switch: none of these are read meanwhile, and they are offered again after it.
            else if (_running is { AfterSwitch: true, Window: null })
            {
                _fleet = new(flight, ListsAt.None, null, null, [], null);
                Bump();
                served = true;
            }
            from = _flights.FirstOrDefault(f => Key(f) == flight)?.From;
        }
        if (served)
        {
            Changed();
            return;
        }
        Open(airline, flight, from, opening);
    }

    /// <summary>
    /// Shows the window on the airline choice page, for the pilot to choose (or change) the airline. Once chosen, the
    /// flights are read again in the same window, which goes away again.
    /// </summary>
    public void Choose(BookingSite airline, Action? opening = null) => Open(airline, null, null, opening, choose: true);

    /// <summary>
    /// Shows the window on the notices the pilot must read, for the pilot: the page that lists the flights leads to them. Nothing is done
    /// on them. Once the flights are there they are read, and the window goes.
    /// </summary>
    public void ShowNotices(BookingSite airline, Action? opening = null)
    {
        lock (_gate) if (_running is { Shown: true } or { Told: ListsAt.NoticesFirst } && Show()) return;
        Open(airline, null, null, opening, notices: true);
    }

    private static RowKey Key(FlightRow row) => new(row.To, row.Callsign, row.Departs);

    /// <summary>The row the key names, if the list still has it.</summary>
    public FlightRow? Find(RowKey key)
    {
        lock (_gate) return _flights.FirstOrDefault(f => Key(f) == key);
    }

    /// <summary>The airline with this id is held as the pilot was shown it.</summary>
    public bool Holds(string id, string name)
    {
        lock (_gate) return _cards?.Count(c => c.Id == id && c.Name == name) == 1;
    }

    /// <summary>
    /// Switches the site to another of the pilot's airlines, in the hidden window: the route list for an open booking, the choice
    /// page read again, one press on that airline's card and the header after it. Then the flights are read again.
    /// </summary>
    /// <param name="over">Told how it ended, once.</param>
    /// <param name="mayPress">Asked right before the press: a no ends the switch with nothing pressed. Null: nobody stands against it.</param>
    /// <param name="switchedOn">The pilot's switch for it is on: asked once more as the press goes out, on any thread.</param>
    public void Switch(BookingSite airline, string id, Action? opening = null, Action<AirlineSwitchAt>? over = null, Func<Task<bool>>? mayPress = null, Func<bool>? switchedOn = null)
    {
        var from = source(airline);
        AirlineCard? card;
        lock (_gate)
        {
            if (_running is { Switching: not null }) return;
            card = _cards?.FirstOrDefault(c => c.Id == id);
        }
        if (card is null || from?.Place is not { Choice: { } choice, Switches: { } switches } to)
        {
            over?.Invoke(AirlineSwitchAt.NotListed);
            return;
        }
        // The turns kept for a booking are not a switch's. Held back, the flights read stay as they are, and the switch says it.
        if (host.Until(to.Flights, Events.AirlineEventsWindow.KeptForBooking) is not null)
        {
            lock (_gate)
            {
                _airline = _airline with { Switch = new(AirlineSwitchAt.NoAnswer, card.Name) };
                Bump();
                // The caller's answer only queues: it may be told under the gate.
                over?.Invoke(AirlineSwitchAt.NoAnswer);
            }
            log?.Invoke("airline switch: held back");
            Changed();
            return;
        }
        opening?.Invoke();
        Running running;
        lock (_gate)
        {
            if (_running is { } old) CutShort(old);
            running = _running = new(new AirlineListSteps(new BookingLimits(), null), from, null, clock.GetUtcNow())
            {
                Switching = new(card, to.Flights, choice, new BookingLimits()), Asked = airline, Over = over, MayPress = mayPress, SwitchedOn = switchedOn, Left = _airline.Name,
            };
            _airline = _airline with { Switch = new(AirlineSwitchAt.Working, card.Name) };
            Bump();
        }
        log?.Invoke("airline switch: working");
        Changed();
        var window = host.Open(new(switches.Title, to.Flights, to.Rules, switches.Script, () =>
        {
            lock (_gate) running.Shown = false;
        }) { Plugin = from.Plugin, Account = to.Account }, end => WindowEnded(running, end));
        lock (_gate)
        {
            if (_running != running)
            {
                window.Close();
                return;
            }
            running.Window = window;
        }
        _ = Watch(running);
    }

    /// <summary>
    /// Takes back the press of a switch that was asked for. True: it is certain never to be made, and the switch ends with nothing
    /// pressed. False: no press was asked for, or the page has it.
    /// </summary>
    public bool TakeBackSwitch()
    {
        lock (_gate) return _running?.Press?.TakeBack() == true;
    }

    private void Open(BookingSite airline, RowKey? flight, string? from, Action? opening, bool choose = false, bool notices = false, bool quiet = false)
    {
        var to = source(airline);
        Running running;
        if (to is null)
        {
            // What was read before stays, as after any reading that failed.
            lock (_gate)
            {
                _ended = ListsAt.NoWindow;
                if (flight is null) _at = ListsAt.NoWindow;
                else _fleet = new(flight, ListsAt.NoWindow, null, null, [], null);
                Bump();
            }
            Changed();
            return;
        }
        if (to.Place is { } place && Until(to, place.Flights) is { } limited)
        {
            lock (_gate)
            {
                Hold(limited);
                _ended = ListsAt.Limited;
                if (flight is null) _at = ListsAt.Limited;
                else _fleet = new(flight, ListsAt.Limited, null, null, [], null);
                Bump();
            }
            Changed();
            return;
        }
        opening?.Invoke();
        lock (_gate)
        {
            if (_running is { } old) CutShort(old);
            running = Begin(airline, to, flight, from);
            running.Quiet = quiet;
            if (notices) running.ForNotices = running.Shown = true;
        }
        Changed();
        if (to.Place is not null) OpenWindow(running, choose);
        else _ = Call(running, flight is null ? null : Find(flight));
    }

    // Callers hold _gate. From here on the reading is the one under way; its window is still to be opened.
    private Running Begin(BookingSite airline, AirlineSource to, RowKey? flight, string? from, bool afterSwitch = false)
    {
        Running? made = null;
        // Only for the flights: when no airlines are held, after a switch, or when the header names none of them.
        Func<bool>? wanted = flight is null && to.Place is { Choice: not null } ? () => afterSwitch || CardsWanted(made!) : null;
        Func<bool>? none = wanted is null ? null : () => { lock (_gate) return _cards is null && !made!.Shown; };
        _running = made = new(new AirlineListSteps(new BookingLimits(), flight, from, wanted, none), to, flight, clock.GetUtcNow())
        {
            Asked = airline, AfterSwitch = afterSwitch,
        };
        if (flight is null) _at = ListsAt.Reading;
        else _fleet = new(flight, ListsAt.Reading, null, null, [], null);
        Bump();
        return made;
    }

    private void OpenWindow(Running running, bool choose = false)
    {
        var to = running.To;
        // Only an account with several airlines has a page to choose one on.
        choose &= to.Choice is not null;
        // Outside the gate: it may report the end at once.
        var window = host.Open(new(choose ? PageTitles.ChooseAirline : running.ForNotices ? PageTitles.Notices(to.Name) : to.Title, choose ? to.Choice! : to.Flights, to.Rules, to.Script, () =>
        {
            bool again;
            lock (_gate) (running.Shown, again) = (false, running.ForNotices && _running == running);
            if (again) Open(running.Asked!, null, null, null);
        }) { Plugin = running.Source.Plugin, Account = to.Account, OnlyTurnsPages = true }, end => WindowEnded(running, end));
        lock (_gate)
        {
            if (_running != running)
            {
                window.Close();
                return;
            }
            running.Window = window;
            // The pilot asked to choose the airline: the window is for them.
            if (choose) running.Shown = true;
            // Or they asked to see it before it was open.
            if (running.Shown) window.Front();
        }
        _ = Watch(running);
    }

    private bool CardsWanted(Running running)
    {
        lock (_gate) return _cards is null || running.Pilots.Count != 1 || !_cards.Any(c => string.Equals(c.Pilot, running.Pilots.Single(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Brings the window of a reading to the front.</summary>
    public bool Show()
    {
        lock (_gate)
        {
            if (_running is not { Source.Place: not null } running) return false;
            running.Shown = true;
            running.Steps.Again();
            running.Window?.Again();
            return true;
        }
    }

    public void Stop()
    {
        var changed = false;
        lock (_gate)
        {
            if (_running is { } running)
            {
                CutShort(running);
                _running = null;
                changed = true;
            }
        }
        if (changed) Changed();
    }

    /// <summary>Another airline: nothing read before is its.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            End(_running);
            (_running, _ended) = (null, ListsAt.None);
            (_at, _readBegan, _readAt, _readShown, _from, _cut, _flights, _fleet) = (ListsAt.None, null, null, null, null, false, [], null);
            (_rows, _called, _kept, _serves, _seenPilot) = ([], null, false, false, null);
            _fleets.Clear();
            (_airline, _pilot, _open, _mark, _cards, _cardsWhy) = (AirlineIdentity.Unknown, null, null, null, null, null);
            Bump();
        }
        Changed();
    }

    // Callers hold _gate.
    private static void End(Running? running)
    {
        if (running is null) return;
        _ = running.Stop.CancelAsync();
        running.Window?.Close();
    }

    // Callers hold _gate. What was read before stays; a reading cut short says nothing of its own.
    private void CutShort(Running running)
    {
        if (running.Switching is { } switching)
        {
            // Once pressed, nobody can tell which airline is active. Before its press was asked for, none was tried.
            var at = running.Pressed ? AirlineSwitchAt.NotConfirmed : running.Press is not null ? AirlineSwitchAt.NotPressed : AirlineSwitchAt.NoAnswer;
            _airline = _airline with { Switch = Said(at, switching, running.Left) };
            Bump();
            End(running);
            // The caller's answer only queues: it may be told under the gate.
            running.Over?.Invoke(at);
            return;
        }
        Settle(running, running.Flight is null && _readAt is not null && !_kept ? ListsAt.Ready : ListsAt.None);
        _ended = ListsAt.None;
        End(running);
    }

    private static AirlineSwitch Said(AirlineSwitchAt at, AirlineSwitchSteps switching, string? left) => new(at, switching.Name) { BookingNotLooked = switching.BookingNotLooked, Left = switching.BookingNotLooked ? left : null };

    // Callers hold _gate.
    private void Settle(Running running, ListsAt at)
    {
        if (running.Flight is null) _at = at;
        else if (_fleet is { } fleet) _fleet = fleet with { At = at };
        Bump();
    }

    private void WindowEnded(Running running, PageEnd end)
    {
        if (running.Switching is not null)
        {
            SwitchOver(running, null);
            if (end == PageEnd.Crashed) running.Window?.Close();
            return;
        }
        // Only the open booking's route or the choice page was still to come: the flights stand.
        if (running.Steps.Listed)
        {
            Finish(running);
            return;
        }
        lock (_gate)
        {
            if (_running != running) return;
            _running = null;
            _ = running.Stop.CancelAsync();
            if (end == PageEnd.Limited) Hold(Until(running.Source, running.To.Flights));
            _ended = end switch { PageEnd.NotAvailable => ListsAt.NoWindow, PageEnd.Limited => ListsAt.Limited, _ => ListsAt.NoAnswer };
            Settle(running, _ended);
        }
        if (end == PageEnd.Crashed) running.Window?.Close();
        log?.Invoke("airline lists: window closed");
        Changed();
    }

    private async Task Watch(Running running)
    {
        var stop = running.Stop.Token;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(Every, clock, stop);
                await LookAsync();
            }
        }
        catch (OperationCanceledException) { }
    }

    private bool Current(Running running)
    {
        lock (_gate) return _running == running;
    }

    /// <summary>One look at the page, and what follows from it.</summary>
    public async Task LookAsync()
    {
        Running? running;
        lock (_gate) running = _running;
        if (running?.Window is not { } window) return;
        await running.One.WaitAsync();
        try
        {
            if (!Current(running)) return;
            // The form is asked for its aircraft; every other page for the list.
            var first = await window.AskAsync(AirlineCommand.List, acts: false);
            var now = clock.GetUtcNow();
            if (first is { Down: true } down)
            {
                if (running.Switching is not null) SwitchOver(running, null);
                else if (running.Steps.Listed) Finish(running);
                else if (NotOpened(running, ListsAt.Limited, OutsideHold.Tries(running.Source.Name, down.Again, now))) Changed();
                return;
            }
            var look = await running.Source.ReadAsync(first);
            if (running.Flight is not null && look?.Page == AirlinePage.Aircraft)
            {
                first = await window.AskAsync(AirlineCommand.Aircraft, acts: false);
                now = clock.GetUtcNow();
                look = await running.Source.ReadAsync(first);
            }
            if (!Current(running)) return;
            if (look is not null && first?.Address is { } address && SessionOf(look, address) is { } state && state != running.Session)
            {
                running.Session = state;
                // Nobody knows who signs in next, also where this reading is given up.
                if (state == SessionState.SignedOut) lock (_gate) _past = true;
                session?.Invoke(state);
            }
            if (running.Switching is { } switching)
            {
                await SwitchLook(running, window, switching, look, first, now);
                return;
            }
            // The airline was switched elsewhere: the usernames seen so far may be the other airline's, and none is current now.
            if (look is { Changed: true }) ChangedElsewhere(running);
            else if (look is { Pilot: { } pilot } && (look.ListRead || look.Notices is not null)) running.Pilots.Add(pilot);
            var next = running.Steps.Look(look, first?.Address, first?.Document ?? 0, now);
            switch (next)
            {
                case ListNext.Act act:
                    await window.AskAsync(act.Command, acts: true, act.Document);
                    break;
                case ListNext.Reopen:
                    window.Go(running.To.Flights);
                    break;
                // The choice page counts against the same turns as the booking's.
                case ListNext.OpenChoice when running.To.Choice is { } choice && host.Until(choice, Events.AirlineEventsWindow.KeptForBooking) is null:
                    window.Go(choice);
                    break;
                case ListNext.OpenChoice when running.Steps.Blocked:
                    running.Steps.NoChoice();
                    break;
                case ListNext.OpenChoice:
                    Finish(running);
                    return;
                // The pilot opened the window meanwhile: what they are to read is there again.
                case ListNext.ChoiceSeen when running.Shown:
                    window.Go(running.To.Flights);
                    break;
                // The turns left are the booking's: then it is said without its route.
                case ListNext.OpenBooking when running.To.Booking is { } booking && host.Until(booking, Events.AirlineEventsWindow.KeptForBooking) is null:
                    window.Go(booking);
                    break;
                case ListNext.OpenBooking or ListNext.Done:
                    Finish(running);
                    return;
            }
            Tell(running);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { log?.Invoke($"airline lists: a look failed ({e.GetType().Name})"); }
        finally { running.One.Release(); }
    }

    private static SessionState? SessionOf(AirlineLook look, Uri address) =>
        !look.Ready || look.Path != address.AbsolutePath ? null
        // The site shows the choice page only to a pilot who is signed in: whatever its look says, it never says signed out.
        : look.Page == AirlinePage.Choice ? null
        : look.SignIn ? SessionState.SignedOut
        : look.Notices is not null ? SessionState.SignedIn
        : look.ListRead && look.Page == AirlinePage.Flights ? SessionState.SignedIn : null;

    /// <summary>The "Virtual Airline Changed" page: what was seen of the pilot goes, and no airline is marked current until read again.</summary>
    private void ChangedElsewhere(Running running)
    {
        lock (_gate)
        {
            if (_running != running) return;
            running.Pilots.Clear();
            _past = true;
            DropKept();
            Another();
            var said = NoneCurrent() with { Changed = true };
            if (said == _airline) return;
            _airline = said;
            Bump();
        }
        log?.Invoke("airline lists: changed elsewhere");
        Changed();
    }

    // Callers hold _gate. The pilot's airlines stay, and which of them the site is at is not known.
    private AirlineIdentity NoneCurrent() => _airline with { Name = null, From = null, List = _airline.List?.Select(c => c with { Current = false }).ToList() };

    // Callers hold _gate. What was read belongs to another airline than the one the site is at.
    private void DropRead()
    {
        (_flights, _fleet, _open, _mark, _from, _cut, _readAt, _readShown, _pilot) = ([], null, null, null, null, false, null, null, null);
        (_rows, _called, _kept, _serves) = ([], null, false, false);
        _fleets.Clear();
        _airline = NoneCurrent();
    }

    // Callers hold _gate. No flights were read, but the header still says whose page it is.
    private void NoticesSeen(Running running)
    {
        _notices = running.Steps.Notices;
        if (_cards is null && running.Steps is { Blocked: true } steps) (_cards, _cardsWhy) = (steps.Cards, steps.CardsWhy);
        if (running.Pilots.Count != 1)
        {
            if (running.Steps.Cards is not null) _airline = AirlineIdentity.Judge(_cards, _cardsWhy, null, _flights) with { Switch = _airline.Switch };
            return;
        }
        var header = running.Pilots.Single();
        SeenAs(header);
        if (_pilot is not null && !string.Equals(_pilot, header, StringComparison.OrdinalIgnoreCase))
        {
            DropRead();
            _at = ListsAt.NoticesFirst;
        }
        else if (running.Flight is not null) return;
        _airline = AirlineIdentity.Judge(_cards, _cardsWhy, header, _pilot is null ? null : _flights) with { Switch = running.AfterSwitch ? _airline.Switch : null };
    }

    /// <summary>One look in a switch, and what follows from it. At most one press, never a second.</summary>
    private async Task SwitchLook(Running running, IPageWindow window, AirlineSwitchSteps switching, AirlineLook? look, PageAnswer? first, DateTimeOffset now)
    {
        var next = switching.Look(look, first?.Address, first?.Document ?? 0, now);
        if (next is SwitchNext.Act act) next = await SwitchPress(running, window, switching, act);
        switch (next)
        {
            case SwitchNext.Go go:
                window.Go(go.To);
                break;
            case SwitchNext.Done done:
                SwitchOver(running, done.At);
                break;
        }
    }

    private async Task<SwitchNext> SwitchPress(Running running, IPageWindow window, AirlineSwitchSteps switching, SwitchNext.Act act)
    {
        OnePress form = new(_gate, clock, () => _running == running, () => running.SwitchedOn?.Invoke() != false, () =>
        {
            log?.Invoke("airline switch: pressed");
            return window.AskAsync(act.Command, acts: true, act.Document);
        });
        lock (_gate) running.Press = form;
        if (!form.Yes(running.MayPress is null || await running.MayPress())) return switching.NotMade();
        await running.Source.SwitchAsync(() => running.SwitchedOn?.Invoke() != false, act.Name, form, running.Stop.Token);
        if (form.Over() != Went.ToThePage)
        {
            // Taken back, or the plugin asked for no press: nothing was pressed, and that is certain.
            log?.Invoke("airline switch: no press was made");
            return switching.NotMade();
        }
        var clicked = PageSaid.Done(await form.SaidAsync(running.Stop.Token));
        lock (_gate)
        {
            // From here on the steps say whether it was.
            running.Press = null;
            return switching.Acted(clicked);
        }
    }

    /// <summary>
    /// The end of a switch. Pressed, the old airline's flights, aircraft and booking go, and the flights are read again, as they
    /// are when it was the airline already. That reading is the one under way from the moment the switch is over, before anybody
    /// is told: nothing else at the site starts between the two.
    /// </summary>
    /// <param name="how">Null: its window went, and whether the page had the press by then says how it ended.</param>
    private void SwitchOver(Running running, AirlineSwitchAt? how)
    {
        Running? next = null;
        AirlineSwitchAt at;
        lock (_gate)
        {
            if (_running != running) return;
            at = how ?? (running.Pressed ? AirlineSwitchAt.NotConfirmed : AirlineSwitchAt.NoAnswer);
            var again = at is AirlineSwitchAt.Done or AirlineSwitchAt.NotConfirmed or AirlineSwitchAt.Already;
            _running = null;
            End(running);
            _airline = _airline with { Switch = Said(at, running.Switching!, running.Left) };
            if (at is AirlineSwitchAt.Done or AirlineSwitchAt.NotConfirmed) DropRead();
            Bump();
            if (again) next = Begin(running.Asked!, running.Source, null, null, afterSwitch: true);
            // Told before the view says it: the caller's answer only queues.
            running.Over?.Invoke(at);
        }
        log?.Invoke($"airline switch: {at}");
        try
        {
            Changed();
            if (next is not null) OpenNext(next);
        }
        catch when (next is not null)
        {
            // Its window never came: it must not stay the one under way.
            if (NotOpened(next, ListsAt.NoAnswer)) Changed();
            throw;
        }
    }

    /// <summary>Opens the window of the reading that follows a switch, unless it was stopped or another took its place meanwhile.</summary>
    private void OpenNext(Running next)
    {
        if (!Current(next)) return;
        if (Until(next.Source, next.To.Flights) is not { } limited) OpenWindow(next);
        else if (NotOpened(next, ListsAt.Limited, limited)) Changed();
    }

    /// <returns>False: it was over already.</returns>
    private bool NotOpened(Running next, ListsAt at, OutsideHold? limit = null)
    {
        lock (_gate)
        {
            if (_running != next) return false;
            (_running, _ended) = (null, at);
            Hold(limit);
            End(next);
            Settle(next, at);
            return true;
        }
    }

    private void Finish(Running running)
    {
        var now = clock.GetUtcNow();
        var day = today?.Invoke() ?? now;
        lock (_gate)
        {
            if (_running != running) return;
            var steps = running.Steps;
            if (running.Flight is { } flight)
            {
                _fleet = new(flight, ListsAt.Ready, day, steps.From, [.. steps.Aircraft.Select(a => new FleetRow(a.Registration, a.AircraftType, a.Taken))], steps.Figures);
                _fleets[flight] = (_fleet, now);
            }
            else
            {
                (_rows, _called, _past, _dated, _kept, _serves) = ([.. steps.Rows], null, running.Past, day, false, false);
                _flights = On(day);
                _noTurn = steps.BookingOpen && steps.BookedAt is null && running.To.Booking is { } its ? host.Until(its, Events.AirlineEventsWindow.KeptForBooking) : null;
                _open = steps.BookingOpen ? OpenBooking.Of(steps.BookedFrom, steps.BookedTo, steps.ListName, Airports) : null;
                _mark = steps.BookingOpen ? new(steps.BookedAt is { } page ? running.To.Paths.Number(page) : null, steps.BookedPlan) : null;
                _pilot = running.Pilots.Count == 1 ? running.Pilots.Single() : null;
                SeenAs(_pilot);
                // The choice page looked at in this reading replaces what was held, whole or not at all.
                if (steps.Cards is not null || steps.CardsWhy is not null) (_cards, _cardsWhy) = (steps.Cards, steps.CardsWhy);
                _airline = AirlineIdentity.Judge(_cards, _cardsWhy, _pilot, _flights) with { Switch = running.AfterSwitch ? _airline.Switch : null };
                var froms = _flights.Select(f => f.From).Distinct().ToList();
                (_at, _readBegan, _readAt, _readShown, _from, _cut, _fleet) = (ListsAt.Ready, running.Began, now, day, froms is [var only] && only is not null ? only : froms.Count == 0 ? steps.From : null, steps.Cut,
                    // The aircraft read from the old list are gone; the flight chosen then is offered them again.
                    _fleet is { } old ? new FleetView(old.Flight, ListsAt.None, null, null, [], null) : null);
            }
            (_running, _ended) = (null, ListsAt.Ready);
            End(running);
            Bump();
        }
        log?.Invoke($"airline lists: {(running.Flight is null ? "flights" : "aircraft")} read");
        Changed();
    }

    /// <summary>A reading of an airline that is asked by calls: no window, and nothing for the pilot to do meanwhile.</summary>
    private async Task Call(Running running, FlightRow? row)
    {
        var day = today?.Invoke() ?? clock.GetUtcNow();
        var (at, held) = (ListsAt.NoAnswer, (OutsideHold?)null);
        CalledFlights? flights = null;
        try
        {
            if (running.Flight is null) (at, flights, held) = await running.Source.FlightsAsync(running.Stop.Token);
            else if (row is not null)
            {
                (at, var aircraft, held) = await running.Source.AircraftAsync(row, running.Stop.Token);
                if (aircraft is not null) lock (_gate) if (_running == running)
                {
                    _fleet = new(running.Flight, at, day, row.From, [.. aircraft.Select(a => new FleetRow(a.Registration, a.AircraftType, a.Taken))], null);
                    _fleets[running.Flight] = (_fleet, clock.GetUtcNow());
                }
            }
        }
        catch (OperationCanceledException) { return; }
        lock (_gate)
        {
            if (_running != running) return;
            (_running, _ended) = (null, at);
            Hold(held);
            if (flights is not null)
            {
                (_rows, _called, _past, _dated, _kept, _serves) = ([], flights, running.Past, day, false, false);
                (_flights, _open, _mark, _airline, _readBegan, _readAt, _readShown, _from, _cut, _fleet) = (On(day), null, null, AirlineIdentity.Unknown, running.Began, clock.GetUtcNow(), day,
                    flights.From, flights.Cut, _fleet is { } old ? new FleetView(old.Flight, ListsAt.None, null, null, [], null) : null);
            }
            End(running);
            Settle(running, at);
        }
        log?.Invoke($"airline lists: {at}");
        Changed();
    }

    /// <summary>A change of where the reading stands. A failure other than the pilot's part closes the window.</summary>
    private void Tell(Running running)
    {
        var at = running.Steps.At;
        lock (_gate)
        {
            // A window the pilot sees stays with them on the notices; put away by them, the reading is over.
            var (notices, over) = (at == ListsAt.NoticesFirst, at == ListsAt.NoticesFirst && !running.Shown);
            if (_running != running || (at == running.Told && !over && !(notices && _notices != running.Steps.Notices))) return;
            // Put away again once reading goes on.
            if (at == ListsAt.Reading && running.Shown)
            {
                running.Shown = false;
                running.Window?.Hide();
            }
            // A window opened for the notices is the sign-in's once the site asks for that.
            if (notices || running.Told == ListsAt.NoticesFirst || (running.ForNotices && at != ListsAt.Reading))
                running.Window?.Name(notices ? PageTitles.Notices(running.To.Name) : running.ForNotices ? running.To.Title : null);
            running.Told = at;
            if (notices) NoticesSeen(running);
            // A failed "Check again" keeps the old list, with its time; the reason is what is said.
            Settle(running, at);
            // A page wayPoint can't read is shown as it is, with the reason said on Fly: the pilot sees what wayPoint saw. Nothing waits there.
            if (at == ListsAt.Unreadable && !running.Quiet && running.Window is { } shown)
            {
                running.Shown = true;
                shown.ShowBehind();
            }
            else if (over || at is ListsAt.Unreadable or ListsAt.NoAnswer)
            {
                (_running, _ended) = (null, at);
                End(running);
            }
        }
        log?.Invoke($"airline lists: {at}");
        Changed();
    }
}
