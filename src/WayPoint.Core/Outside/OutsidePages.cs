using WayPoint.Core.Network;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Outside;

/// <summary>
/// The gate in front of the windows: every page wayPoint opens takes a turn. What the pilot clicks in a window is the
/// pilot's, and not counted.
/// </summary>
public sealed class OutsidePages(IPageWindowHost inner, OutsideCalls calls, TimeProvider clock) : IPageWindowHost
{
    public IPageWindowHost Inner => inner;
    public Func<bool> MayShow { get => inner.MayShow; set => inner.MayShow = value; }

    /// <summary>The windows open SimBrief, myVATSIM and the airline's own site, which may have any name.</summary>
    private static OutsideSite? SiteOf(Uri address) => address.IsLoopback ? null
        : OutsideLimits.Of(address) is OutsideSite.SimBrief ? OutsideSite.SimBriefPage
        : address.Host == FilingAddress.Host ? OutsideSite.VatsimPage : OutsideSite.VamsysPage;

    public (string Words, DateTimeOffset At)? Until(Uri start, int keep = 0) =>
        SiteOf(start) is { } site && calls.Until(site, keep) is { } at ? (OutsideCalls.Words(site, at), at) : null;

    public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
    {
        if (SiteOf(request.Start) is not { } site) return inner.Open(request, ended);
        var turn = calls.Take(site);
        var window = new Gated(calls, clock, site);
        if (turn.No)
        {
            // Whoever opens looks at Until first; this is the last check, so nothing gets past it.
            ended(PageEnd.Crashed);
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
        };
        window.Begin(turn.Wait, () => inner.Open(request, ended));
        return window;
    }

    public void Dispose() => inner.Dispose();

    /// <summary>The window as its job holds it. Its page comes when the gap is over.</summary>
    private sealed class Gated(OutsideCalls calls, TimeProvider clock, OutsideSite site) : IPageWindow
    {
        private readonly object _gate = new();
        private IPageWindow? _window;
        private bool _front, _closed;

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
                if (_closed) window.Close();
                else if (_front) window.Front();
            }
        }

        private IPageWindow? Window { get { lock (_gate) return _window; } }

        public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null) =>
            Window?.AskAsync(command, acts, document) ?? Task.FromResult<PageAnswer?>(null);

        public void Go(Uri address)
        {
            var turn = calls.Take(site);
            // Not let out: the page stays, and the job stops on its own time limit.
            if (turn.No) return;
            if (turn.Wait <= TimeSpan.Zero) Window?.Go(address);
            else _ = Task.Delay(turn.Wait, clock).ContinueWith(_ => { lock (_gate) if (!_closed) _window?.Go(address); }, TaskScheduler.Default);
        }

        public void Front()
        {
            lock (_gate) _front = true;
            Window?.Front();
        }

        public void Hide()
        {
            lock (_gate) _front = false;
            Window?.Hide();
        }

        public void Close()
        {
            lock (_gate) _closed = true;
            Window?.Close();
        }
    }
}
