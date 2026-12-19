using WayPoint.Core.Booking;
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
/// shown this window, and what can't be read stays unsaid.
/// </summary>
public sealed class AirlineEventSteps(BookingLimits limits, Uri origin)
{
    public const int MostPages = 10;
    private static readonly EventsNext Wait = new EventsNext.Wait();

    private string? _same;
    private DateTimeOffset _sameSince;
    private DateTimeOffset? _loadingSince;
    private string? _turnedFrom;
    private DateTimeOffset _turnedAt;
    private int _pages = 1;
    private bool _listDone;
    private readonly List<AirlineEvent> _events = [];
    private readonly Dictionary<string, string> _hrefs = [];
    private int _detail = -1;
    private DateTimeOffset _detailSince;

    public EventsAt At { get; private set; } = EventsAt.Reading;
    public IReadOnlyList<AirlineEvent> Events => _events;

    public Uri ListAddress => new(origin, EventsPageScript.ListPath);

    public EventsNext Look(EventsLook? look, Uri? address, int document, DateTimeOffset now)
    {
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
        if (look.Robot) return still >= limits.Robot ? End(EventsAt.Unreadable) : Wait;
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
            (_turnedFrom, _turnedAt, _same) = (look.Mark, now, null);
            _pages++;
            return new EventsNext.Act(EventsPageScript.Next, document);
        }
        return NextDetail(now);
    }

    private EventsNext NextDetail(DateTimeOffset now)
    {
        _listDone = true;
        _detail++;
        _detailSince = now;
        if (_detail >= _events.Count) return End(EventsAt.Ready);
        return Uri.TryCreate(origin, _hrefs[_events[_detail].Id], out var page) && page.Host == origin.Host
            ? new EventsNext.Go(page) : NextDetail(now);
    }

    private EventsNext Detail(EventsLook look, TimeSpan still, DateTimeOffset now)
    {
        var want = _hrefs[_events[_detail].Id].TrimEnd('/');
        if (look.Path.TrimEnd('/') != want)
            // The page never came: the card's own values stay.
            return now - _detailSince >= limits.Load ? NextDetail(now) : Wait;
        if (still < limits.Settled) return Wait;
        if (look.Lines.Count == 0) return still >= limits.Trouble ? NextDetail(now) : Wait;
        _events[_detail] = EventText.Detail(_events[_detail], look.Lines);
        return NextDetail(now);
    }
}

/// <summary>
/// Reads the airline's events and focus airports in one hidden window of wayPoint's own, signed in the same way as the
/// lists. Once an evening: what was read is kept in memory, and nothing but step names is logged.
/// </summary>
public sealed class AirlineEventsWindow(IPageWindowHost host, TimeProvider clock, Func<BookingSite, BookingSite> site, Action<string>? log = null,
    Func<DateTimeOffset>? today = null)
{
    public static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);
    /// <summary>A reading younger than this is not made again.</summary>
    public static readonly TimeSpan Kept = TimeSpan.FromHours(1);

    private sealed class Running(AirlineEventSteps steps)
    {
        public readonly AirlineEventSteps Steps = steps;
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
    }

    private readonly object _gate = new();
    private Running? _running;
    private EventsAt _at = EventsAt.None;
    private DateTimeOffset? _readAt, _readShown, _tried;
    private IReadOnlyList<AirlineEvent> _events = [];

    /// <summary>Told when <see cref="View"/> has changed.</summary>
    public Action Changed { get; set; } = () => { };

    public bool Busy
    {
        get { lock (_gate) return _running is not null; }
    }

    public AirlineEventsView View
    {
        get { lock (_gate) return new(_at, _readShown, _events); }
    }

    /// <summary>Reads the events, unless a reading is under way or one was tried within <see cref="Kept"/>.</summary>
    public bool Read(BookingSite airline)
    {
        var to = site(airline);
        Running running;
        lock (_gate)
        {
            if (_running is not null) return false;
            if (_tried is { } at && clock.GetUtcNow() - at < Kept) return false;
            _tried = clock.GetUtcNow();
            running = _running = new(new AirlineEventSteps(new BookingLimits(), to.Start));
            if (_readAt is null) _at = EventsAt.Reading;
        }
        Changed();
        var window = host.Open(new(PageTitles.SignInVamsys, running.Steps.ListAddress, to.Rules, EventsPageScript.Source), end => Ended(running, end));
        lock (_gate)
        {
            if (_running != running)
            {
                window.Close();
                return true;
            }
            running.Window = window;
        }
        _ = Watch(running);
        return true;
    }

    /// <summary>Another airline: nothing read before is its.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            End(_running);
            _running = null;
            (_at, _readAt, _readShown, _tried, _events) = (EventsAt.None, null, null, null, []);
        }
        Changed();
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_running is null) return;
            End(_running);
            // Cut short for something the pilot pressed: it may be read again.
            (_running, _tried) = (null, null);
            if (_readAt is null) _at = EventsAt.None;
        }
        Changed();
    }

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
            if (_readAt is null) _at = end == PageEnd.NotAvailable ? EventsAt.NoWindow : EventsAt.NoAnswer;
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
            var answer = await window.AskAsync(EventsPageScript.Look, acts: false);
            var look = answer?.Json is { } json ? EventsPageScript.Parse(json) : answer is { Check: true } ? EventsLook.Checking(answer.Address) : null;
            switch (running.Steps.Look(look, answer?.Address, answer?.Document ?? 0, clock.GetUtcNow()))
            {
                case EventsNext.Act act:
                    await window.AskAsync(act.Command, acts: true, act.Document);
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

    private void Finish(Running running)
    {
        var steps = running.Steps;
        lock (_gate)
        {
            if (_running != running) return;
            _running = null;
            End(running);
            if (steps.At == EventsAt.Ready)
                (_at, _readAt, _readShown, _events) = (EventsAt.Ready, clock.GetUtcNow(), today?.Invoke() ?? clock.GetUtcNow(), steps.Events.ToList());
            // A failed reading keeps what was read before, with its time.
            else if (_readAt is null) _at = steps.At;
        }
        log?.Invoke($"airline events: {steps.At}");
        Changed();
    }
}
