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

    public OutsideHold? Until(Uri start, int keep = 0) => start.IsLoopback ? null : calls.Until(SiteOf(start), keep);

    public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
    {
        if (request.Start.IsLoopback) return inner.Open(request, ended);
        var site = SiteOf(request.Start, request.Plugin);
        var window = new Gated(calls, clock, site);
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
                if (calls.KeptOut(site) is not null || calls.Take(site) is not { No: false } again) return false;
                if (again.Wait > TimeSpan.Zero) await Task.Delay(again.Wait, clock);
                return true;
            },
        };
        window.Begin(turn.Wait, () => inner.Open(request, ended));
        return window;
    }

    public void Dispose() => inner.Dispose();

    /// <summary>The window as its job holds it. Its page comes when the gap is over.</summary>
    private sealed class Gated(OutsideCalls calls, TimeProvider clock, string site) : IPageWindow
    {
        private readonly object _gate = new();
        private IPageWindow? _window;
        private bool _front, _behind, _closed;
        private string? _name;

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
