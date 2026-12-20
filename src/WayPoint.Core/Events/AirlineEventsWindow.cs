using WayPoint.Core.Booking;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;

namespace WayPoint.Core.Events;

public abstract record EventsNext
{
    public sealed record Wait : EventsNext;
    public sealed record Act(string Command, int Document) : EventsNext;
    public sealed record Go(Uri Address) : EventsNext;
    /// <summary>All is read, or nothing more can be: the window goes.</summary>
    public sealed record Done : EventsNext;
}

/// <summary>
/// Reading the airline's events, as pure looks: the list and its next pages, then each event's page. Nothing but the
/// list's next page is pressed. A sign-in, a robot check or a page it can't read ends the reading: the pilot is never
/// shown this window, and Fly says why.
/// </summary>
/// <param name="pages">The events whose own page was read before, by id: those pages are not opened again. Each page read is added.</param>
public sealed class AirlineEventSteps(BookingLimits limits, Uri origin, Dictionary<string, AirlineEvent>? pages = null)
{
    public const int MostPages = 10;
    private static readonly EventsNext Wait = new EventsNext.Wait();

    private string? _same;
    private DateTimeOffset _sameSince;
    private DateTimeOffset? _loadingSince, _robotSince;
    /// <summary>When the page wanted now was asked for: each has its time, however often it loads itself again.</summary>
    private DateTimeOffset? _since;
    private string? _turnedFrom;
    private DateTimeOffset _turnedAt;
    private int _pages = 1;
    private bool _listDone;
    private readonly List<AirlineEvent> _events = [];
    private readonly Dictionary<string, AirlineEvent> _read = pages ?? [];
    private readonly Dictionary<string, string> _hrefs = [];
    private int _detail = -1;

    public EventsAt At { get; private set; } = EventsAt.Reading;
    public IReadOnlyList<AirlineEvent> Events => _events;
    public bool ListRead => _listDone;

    public Uri ListAddress => new(origin, EventsPageScript.ListPath);

    public EventsNext Look(EventsLook? look, Uri? address, int document, DateTimeOffset now)
    {
        _since ??= now;
        if (now - _since >= limits.Load + limits.Trouble) return _listDone ? NextDetail(now) : End(EventsAt.Unreadable);
        if (look is null || !look.Ready || address is null || look.Path != address.AbsolutePath)
        {
            _loadingSince ??= now;
            _same = null;
            if (now - _loadingSince < limits.Load) return Wait;
            return End(_listDone ? EventsAt.Ready : EventsAt.NoAnswer);
        }
        _loadingSince = null;
        var seen = string.Join('\n', document, look.Path, look.Mark, look.Lines.Count);
        if (seen != _same) (_same, _sameSince) = (seen, now);
        var still = now - _sameSince;
        if (look.SignIn) return End(EventsAt.SignedOut);
        if (look.Robot)
        {
            // Counted over every page the check loads.
            _robotSince ??= now;
            return now - _robotSince >= limits.Robot ? End(EventsAt.Unreadable) : Wait;
        }
        _robotSince = null;
        return _listDone ? Detail(look, still, now) : List(look, document, still, now);
    }

    private EventsNext End(EventsAt at)
    {
        At = at;
        return new EventsNext.Done();
    }

    private EventsNext List(EventsLook look, int document, TimeSpan still, DateTimeOffset now)
    {
        if (look.Path.TrimEnd('/') != EventsPageScript.ListPath) return still >= limits.Trouble ? End(EventsAt.Unreadable) : Wait;
        if (_turnedFrom is not null)
        {
            if (look.Mark == _turnedFrom) return now - _turnedAt >= limits.Load ? NextDetail(now) : Wait;
            _turnedFrom = null;
        }
        // A list still filling decides nothing.
        if (still < limits.Settled) return Wait;
        foreach (var card in look.Cards)
        {
            if (_hrefs.ContainsKey(card.Id)) continue;
            _hrefs[card.Id] = card.Href;
            _events.Add(EventText.Card(card, origin));
        }
        if (look.More && _pages < MostPages && look.Cards.Count > 0)
        {
            (_turnedFrom, _turnedAt, _since, _same) = (look.Mark, now, now, null);
            _pages++;
            return new EventsNext.Act(EventsPageScript.Next, document);
        }
        return NextDetail(now);
    }

    private EventsNext NextDetail(DateTimeOffset now)
    {
        _listDone = true;
        _since = now;
        while (++_detail < _events.Count)
        {
            var card = _events[_detail];
            // The list is newer than the page read before: what the card shows stands.
            if (_read.TryGetValue(card.Id, out var held))
                _events[_detail] = held with { Name = card.Name, Points = card.Points ?? held.Points, Start = card.Start ?? held.Start, End = card.End ?? held.End };
            else if (Uri.TryCreate(origin, _hrefs[card.Id], out var page) && page.Host == origin.Host) return new EventsNext.Go(page);
        }
        return End(EventsAt.Ready);
    }

    private EventsNext Detail(EventsLook look, TimeSpan still, DateTimeOffset now)
    {
        var want = _hrefs[_events[_detail].Id].TrimEnd('/');
        if (look.Path.TrimEnd('/') != want)
            // The page never came: the card's own values stay.
            return now - _since >= limits.Load ? NextDetail(now) : Wait;
        if (still < limits.Settled) return Wait;
        if (look.Lines.Count == 0) return still >= limits.Trouble ? NextDetail(now) : Wait;
        _read[_events[_detail].Id] = _events[_detail] = EventText.Detail(_events[_detail], look.Lines);
        return NextDetail(now);
    }
}

/// <summary>
/// Reads the airline's events and focus airports in one hidden window of wayPoint's own, signed in the same way as the
/// lists. What was read is kept in memory, and nothing but step names is logged. The rules of when it may read are here, whoever
/// asks: one reading at a time, a minute after a failed one, and never with the turns at vAMSYS that a booking needs.
/// </summary>
public sealed class AirlineEventsWindow(IPageWindowHost host, TimeProvider clock, Func<BookingSite, BookingSite> site, Action<string>? log = null,
    Func<DateTimeOffset>? today = null, Action<SessionState>? session = null)
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);
    /// <summary>A reading younger than this is not made again unasked.</summary>
    public static readonly TimeSpan Kept = TimeSpan.FromHours(1);
    /// <summary>The shortest time from a failed reading to the next.</summary>
    public static readonly TimeSpan AfterFailure = TimeSpan.FromMinutes(1);
    /// <summary>Turns at vAMSYS a reading leaves over.</summary>
    public const int KeptForBooking = 10;

    private sealed class Running(AirlineEventSteps steps, bool again)
    {
        public readonly bool Again = again;
        public readonly AirlineEventSteps Steps = steps;
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        /// <summary>What the site answered the latest page with: an error page says nothing of events.</summary>
        public volatile int Status;
    }

    private readonly object _gate = new();
    private Running? _running;
    private EventsAt _at = EventsAt.None;
    private DateTimeOffset? _readAt, _readShown;
    /// <summary>Until when what is held serves, and until when nothing is read after a failure.</summary>
    private DateTimeOffset? _serves, _failed;
    private IReadOnlyList<AirlineEvent> _events = [];
    private Dictionary<string, AirlineEvent> _pages = [];
    private OutsideHold? _limit;

    /// <summary>Told when <see cref="View"/> has changed.</summary>
    public Action Changed { get; set; } = () => { };

    public bool Busy
    {
        get { lock (_gate) return _running is not null; }
    }

    public AirlineEventsView View
    {
        get { lock (_gate) return new(_at, _readShown, _events) { Limit = _limit?.Words, LimitSeconds = _limit?.Seconds(clock.GetUtcNow()) }; }
    }

    /// <summary>What is held was read in the last hour, and all of it.</summary>
    public bool Fresh
    {
        get { lock (_gate) return clock.GetUtcNow() < _serves; }
    }

    /// <summary>Reads the events. One under way serves, as does what is <see cref="Fresh"/> without <paramref name="again"/>.</summary>
    /// <returns>Null, or why it can't be read now and from when it can.</returns>
    public OutsideHold? Read(BookingSite airline, bool again = false)
    {
        var to = site(airline);
        Running running;
        OutsideHold? refused = null;
        lock (_gate)
        {
            if (_running is not null || (!again && Fresh)) return null;
            var now = clock.GetUtcNow();
            if (_failed is { } wait && now < wait)
                return new(OutsideWhy.Gap, wait, wait - now, $"wayPoint tried vAMSYS a moment ago. It can read again at {OutsideCalls.Clock(wait, now)}.");
            var steps = new AirlineEventSteps(new BookingLimits(), to.Start, _pages);
            if (host.Until(steps.ListAddress, KeptForBooking) is { } limited)
            {
                refused = limited;
                if (!Fresh) (_at, _limit) = (EventsAt.Limited, refused);
            }
            else (_running, _at, _limit) = (new(steps, again), EventsAt.Reading, null);
            running = _running!;
        }
        Changed();
        if (refused is not null) return refused;
        var window = host.Open(new(PageTitles.SignInVamsys, running.Steps.ListAddress, to.Rules, EventsPageScript.Source)
        {
            Answered = status => running.Status = status,
        }, end => Ended(running, end));
        lock (_gate)
        {
            if (_running != running)
            {
                window.Close();
                return null;
            }
            running.Window = window;
        }
        _ = Watch(running);
        return null;
    }

    /// <summary>Another airline: nothing read before is its.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            End(_running);
            _running = null;
            (_at, _readAt, _readShown, _serves, _failed, _events, _pages, _limit) = (EventsAt.None, null, null, null, null, [], [], null);
        }
        Changed();
    }

    /// <returns>The reading cut short was one the pilot pressed for.</returns>
    public bool Stop()
    {
        bool again;
        lock (_gate)
        {
            if (_running is null) return false;
            again = _running.Again;
            End(_running);
            // Cut short for something the pilot pressed: it may be read again.
            (_running, _at) = (null, _readAt is null ? EventsAt.None : EventsAt.Ready);
        }
        Changed();
        return again;
    }

    /// <summary>The reading of the flights that this one was to follow failed: so did this.</summary>
    public void NotRead(EventsAt at, OutsideHold? limit)
    {
        lock (_gate)
        {
            if (_running is not null) return;
            if (at == EventsAt.Limited) (_at, _limit) = (at, limit);
            else Failed(at);
        }
        Changed();
    }

    /// <summary>The pilot signed in: a reading that found them signed out is not waited for any more.</summary>
    public void SignedIn()
    {
        lock (_gate) if (_at == EventsAt.SignedOut) _failed = null;
    }

    // Callers hold _gate. What was read before stays, with its time.
    private void Failed(EventsAt at) => (_at, _failed) = (at, clock.GetUtcNow() + AfterFailure);

    private static void End(Running? running)
    {
        if (running is null) return;
        running.Stop.Cancel();
        running.Window?.Close();
    }

    private void Ended(Running running, PageEnd end)
    {
        lock (_gate)
        {
            if (_running != running) return;
            _running = null;
            running.Stop.Cancel();
            if (end == PageEnd.Limited) (_at, _limit) = (EventsAt.Limited, host.Until(running.Steps.ListAddress, KeptForBooking));
            else Failed(end == PageEnd.NotAvailable ? EventsAt.NoWindow : EventsAt.NoAnswer);
        }
        if (end == PageEnd.Crashed) running.Window?.Close();
        log?.Invoke("airline events: window closed");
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

    /// <summary>One look at the page, and what follows from it.</summary>
    public async Task LookAsync()
    {
        Running? running;
        lock (_gate) running = _running;
        if (running?.Window is not { } window) return;
        await running.One.WaitAsync();
        try
        {
            lock (_gate) if (_running != running) return;
            PageAnswer? answer = null;
            try { answer = await window.AskAsync(EventsPageScript.Look, acts: false); }
            // A page that can't be asked has its time too, as one that does not load.
            catch (Exception e) when (e is not OperationCanceledException) { log?.Invoke($"airline events: a look failed ({e.GetType().Name})"); }
            var look = answer?.Json is { } json ? EventsPageScript.Parse(json) : answer is { Check: true } ? EventsLook.Checking(answer.Address) : null;
            if (running.Status >= 400 && look is { SignIn: false, Robot: false }) look = running.Steps.ListRead ? look with { Lines = [] } : null;
            switch (running.Steps.Look(look, answer?.Address, answer?.Document ?? 0, clock.GetUtcNow()))
            {
                case EventsNext.Act act:
                    await window.AskAsync(act.Command, acts: true, act.Document);
                    break;
                // The rest waits: the turns left are the booking's.
                case EventsNext.Go go when host.Until(go.Address, KeptForBooking) is { } limited:
                    Finish(running, host.Until(go.Address) ?? OutsideCalls.Stopped(OutsideSite.VamsysPage, limited));
                    break;
                case EventsNext.Go go:
                    window.Go(go.Address);
                    break;
                case EventsNext.Done:
                    Finish(running);
                    break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { log?.Invoke($"airline events: a look failed ({e.GetType().Name})"); }
        finally { running.One.Release(); }
    }

    /// <param name="stopped">The reading ended before every event's page was read: what is said of it, and when the rest can be.</param>
    private void Finish(Running running, OutsideHold? stopped = null)
    {
        var steps = running.Steps;
        var at = stopped is null ? steps.At : EventsAt.Ready;
        lock (_gate) if (_running != running) return;
        // Before the failure is held: an older "signed in" must not take its wait away.
        if (at is EventsAt.Ready or EventsAt.SignedOut) session?.Invoke(at == EventsAt.Ready ? SessionState.SignedIn : SessionState.SignedOut);
        lock (_gate)
        {
            if (_running != running) return;
            _running = null;
            End(running);
            if (at == EventsAt.Ready)
            {
                var now = clock.GetUtcNow();
                (_at, _readAt, _readShown, _events) = (at, now, today?.Invoke() ?? now, steps.Events.ToList());
                (_serves, _failed, _limit) = (stopped?.At ?? now + Kept, null, stopped);
            }
            else Failed(at);
        }
        log?.Invoke($"airline events: {at}{(stopped is null ? "" : ", stopped at the limit")}");
        Changed();
    }
}
