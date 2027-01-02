using WayPoint.Core.Pages;

namespace WayPoint.Core.Outside;

/// <summary>
/// The gate in front of the windows: every page wayPoint opens takes a turn. What the pilot clicks in a window is the
/// pilot's, and not counted.
/// </summary>
public sealed class OutsidePages(IPageWindowHost inner, OutsideCalls calls, TimeProvider clock) : IPageWindowHost
{
    public IPageWindowHost Inner => inner;
    public Func<bool> MayShow { get => inner.MayShow; set => inner.MayShow = value; }

    /// <summary>A page that is nobody's gets a name no site has, so the gate refuses it.</summary>
    private string SiteOf(Uri address, string? plugin = null) =>
        (plugin is null ? calls.Sites.OfPage(address) : calls.Sites.OfPage(address, plugin))?.Limit.Key ?? "a page";

    internal static readonly TimeSpan FirstWait = TimeSpan.FromMinutes(1), LongestWait = TimeSpan.FromMinutes(15);

    /// <param name="Inner">The page asked for was fine, and Page, opened from it, was not.</param>
    private sealed record Fault(string Page, bool Inner, int Times, DateTimeOffset Until);

    /// <summary>By the page wayPoint asked for, so a page that is down holds back no other one.</summary>
    private readonly Dictionary<string, Fault> _faults = [];

    public OutsideHold? Until(Uri start, int keep = 0)
    {
        if (start.IsLoopback) return null;
        var (site, now) = (SiteOf(start), clock.GetUtcNow());
        var held = calls.Until(site, keep);
        if (held?.Why == OutsideWhy.NotDeclared) return held;
        lock (_faults)
            return _faults.GetValueOrDefault(Key(start)) is { } fault && fault.Until > now
                ? OutsideHold.Down(calls.Sites[site].Limit.Name, held?.At > fault.Until ? held.At : fault.Until, now, calls.Sites[site].Limit.Again) : held;
    }

    private static string Key(Uri page) => page.GetLeftPart(UriPartial.Path);

    /// <summary>What a page answered. Each fault in a row doubles the wait, and the page that had it ends them once it is fine.</summary>
    /// <returns>Until when the page asked for is left alone.</returns>
    private DateTimeOffset? Seen(string site, Uri asked, bool inner, PageAnswer answer)
    {
        lock (_faults)
        {
            var (key, now) = (Key(asked), clock.GetUtcNow());
            var old = _faults.GetValueOrDefault(key);
            if (!answer.Down && (old is { Inner: false } || old?.Page == answer.Address.AbsolutePath)) _faults.Remove(key);
            if (!answer.Down) return null;
            // Another window met the same fault.
            if (old?.Until > now) return old.Until;
            var times = old is null || now - old.Until > TimeSpan.FromHours(1) ? 0 : old.Times;
            var until = now + TimeSpan.FromTicks(Math.Min(LongestWait.Ticks, FirstWait.Ticks << Math.Min(times, 6)));
            if (calls.Until(site) is { } held && held.At > until) until = held.At;
            _faults[key] = new(answer.Address.AbsolutePath, inner, times + 1, until);
            return until;
        }
    }

    public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
    {
        if (request.Start.IsLoopback) return inner.Open(request, ended);
        var site = SiteOf(request.Start, request.Plugin);
        var window = new Gated(calls, clock, site, request.Start, (asked, inner, answer) => Seen(site, asked, inner, answer));
        // No turn is taken for a page of a plugin that is switched off.
        var turn = calls.KeptOut(site) is { } off ? new(default, off) : calls.Take(site);
        if (turn.No)
        {
            // Whoever opens looks at Until first; this is the last check, so nothing gets past it.
            ended(PageEnd.Limited);
            return window;
        }
        var told = request.Answered;
        request = request with
        {
            Answered = status =>
            {
                calls.Answered(site, status);
                told?.Invoke(status);
            },
            Turn = async () =>
            {
                if (calls.KeptOut(site) is not null || Until(request.Start) is { Why: OutsideWhy.Down } || calls.Take(site) is not { No: false } again) return false;
                if (again.Wait > TimeSpan.Zero) await Task.Delay(again.Wait, clock);
                return true;
            },
        };
        window.Begin(turn.Wait, () => inner.Open(request, ended));
        return window;
    }

    public void Dispose() => inner.Dispose();

    /// <summary>The window as its job holds it. Its page comes when the gap is over.</summary>
    private sealed class Gated(OutsideCalls calls, TimeProvider clock, string site, Uri start, Func<Uri, bool, PageAnswer, DateTimeOffset?> seen) : IPageWindow
    {
        private readonly object _gate = new();
        private IPageWindow? _window;
        private bool _front, _behind, _closed;
        private string? _name;
        private Uri _asked = start;
        private int _judged;
        private bool _fine;
        private DateTimeOffset? _again;

        public void Begin(TimeSpan wait, Func<IPageWindow> open)
        {
            if (wait <= TimeSpan.Zero) _window = open();
            else _ = Later(wait, open);
        }

        private async Task Later(TimeSpan wait, Func<IPageWindow> open)
        {
            await Task.Delay(wait, clock);
            lock (_gate) if (_closed) return;
            var window = open();
            lock (_gate)
            {
                _window = window;
                if (_name is not null) window.Name(_name);
                if (_closed) window.Close();
                else if (_front) window.Front();
                else if (_behind) window.ShowBehind();
            }
        }

        private IPageWindow? Window { get { lock (_gate) return _window; } }

        public async Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
        {
            if (Window is not { } window || await window.AskAsync(command, acts, document) is not { } answer) return null;
            lock (_gate)
            {
                // Each page is judged once. One that still loads says nothing.
                if (answer.Document != _judged && (answer.Down || answer.Json is not null))
                    (_judged, _again, _fine) = (answer.Document, seen(_asked, _fine, answer), !answer.Down);
                return answer.Down ? answer with { Again = _again } : answer;
            }
        }

        public void Go(Uri address)
        {
            var turn = calls.Take(site);
            // Not let out: the page stays, and the job stops on its own time limit.
            if (turn.No) return;
            int? error;
            lock (_gate) (_asked, _fine, error) = (address, false, _again is null ? null : _judged);
            if (turn.Wait <= TimeSpan.Zero) Window?.Go(address);
            // An error page the pilot has left meanwhile is not left a second time.
            else _ = Task.Delay(turn.Wait, clock).ContinueWith(_ => { lock (_gate) if (!_closed && (error is null || error == _judged)) _window?.Go(address); },
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        public void Front()
        {
            lock (_gate) _front = true;
            Window?.Front();
        }

        public void Again()
        {
            lock (_gate) _front = true;
            Window?.Again();
        }

        public void ShowBehind()
        {
            lock (_gate) _behind = true;
            Window?.ShowBehind();
        }

        public void Hide()
        {
            lock (_gate) (_front, _behind) = (false, false);
            Window?.Hide();
        }

        public void Name(string? title)
        {
            lock (_gate) _name = title;
            Window?.Name(title);
        }

        public void Close()
        {
            lock (_gate) _closed = true;
            Window?.Close();
        }
    }
}
