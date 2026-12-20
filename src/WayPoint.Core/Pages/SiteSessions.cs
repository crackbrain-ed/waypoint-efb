namespace WayPoint.Core.Pages;

public enum SessionSite { SimBrief, Vamsys, Vatsim }

/// <summary>Where one site's session is looked at.</summary>
/// <param name="Look">The one command ever sent: a look, which does nothing on the page.</param>
/// <param name="Judge">What a look says about the session; null when it says nothing.</param>
public sealed record SessionPage(string Title, Uri Start, PageRules Rules, string Script, string Look,
    Func<PageAnswer, SessionState?> Judge)
{
    /// <summary>A signed-in page that has not yet shown all it can: the window stays a few seconds for it.</summary>
    public Func<PageAnswer, bool>? Lacks { get; init; }
}

/// <summary>checking, signedIn, signedOut or cantTell; a site nothing is known of is left out.</summary>
public sealed record SessionsView(
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Simbrief,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Vamsys,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Vatsim = null);

/// <summary>
/// Whether the pilot is signed in, per site, and the window in which to sign in. A check is hidden and looks only; the
/// sign-in shows its window and closes it once the site knows the pilot. In memory only.
/// </summary>
public sealed class SiteSessions(IPageWindowHost host, TimeProvider clock, Func<SessionSite, SessionPage?> page, Action<string>? log = null)
{
    private static readonly TimeSpan Every = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan CheckLimit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan CheckAgainAfter = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan LostAfterSignIn = TimeSpan.FromSeconds(5);

    /// <summary>The pilot signed in, and the sign-in window has closed: wayPoint's own window comes to the front.</summary>
    public event Action<SessionSite>? SignedInByPilot;
    private static readonly TimeSpan MoreWithin = TimeSpan.FromSeconds(5);

    private sealed class Running(SessionSite site, SessionPage page, DateTimeOffset started)
    {
        public readonly SessionSite Site = site;
        public readonly SessionPage Page = page;
        public readonly DateTimeOffset Started = started;
        public readonly CancellationTokenSource Stop = new();
        public readonly SemaphoreSlim One = new(1, 1);
        public IPageWindow? Window;
        /// <summary>The pilot is signing in: shown, and with no time limit.</summary>
        public bool Signing;
        /// <summary>A sign-in page was seen, and the start page was not opened for leaving it yet.</summary>
        public bool SignInSeen;
        public DateTimeOffset? LostSince;
        public DateTimeOffset? SignedInSince;
    }

    private sealed class Known
    {
        public SessionState? Last;
        public DateTimeOffset? At;
        public Running? Job;
    }

    private readonly object _gate = new();
    private readonly Known _simBrief = new(), _vamsys = new(), _vatsim = new();
    private IReadOnlyList<Plans.RawAirframe> _airframes = [];

    /// <summary>The pilot's saved airframes as SimBrief's page listed them last. In memory only.</summary>
    public IReadOnlyList<Plans.RawAirframe> Airframes
    {
        get { lock (_gate) return _airframes; }
    }

    /// <summary>What a look at the planning page listed. A page that lists none takes nothing back.</summary>
    public void SeenAirframes(IReadOnlyList<Plans.RawAirframe> seen)
    {
        lock (_gate)
        {
            if (seen.Count == 0 || seen.SequenceEqual(_airframes)) return;
            _airframes = seen;
        }
        Changed();
    }

    public void ForgetAirframes()
    {
        lock (_gate)
        {
            if (_airframes.Count == 0) return;
            _airframes = [];
        }
        Changed();
    }

    /// <summary>Told when what <see cref="View"/> says may have changed.</summary>
    public Action Changed { get; set; } = () => { };

    /// <summary>The saved airline, for the vAMSYS page.</summary>
    public Func<Setup.AirlineSite?> Airline { get; set; } = () => null;

    /// <summary>A window is open on the site: a check, or the pilot signing in.</summary>
    public bool Busy(SessionSite site)
    {
        lock (_gate) return Of(site).Job is not null;
    }

    private Known Of(SessionSite site) => site switch
    {
        SessionSite.SimBrief => _simBrief,
        SessionSite.Vamsys => _vamsys,
        SessionSite.Vatsim => _vatsim,
        _ => throw new ArgumentOutOfRangeException(nameof(site)),
    };

    public SessionsView? View()
    {
        lock (_gate)
        {
            static string? Word(Known k) => k.Job is { Signing: false } ? Name(SessionState.Checking) : k.Last is { } s ? Name(s) : null;
            var (simBrief, vamsys, vatsim) = (Word(_simBrief), Word(_vamsys), Word(_vatsim));
            return simBrief is null && vamsys is null && vatsim is null ? null : new(simBrief, vamsys, vatsim);
        }
    }

    private static string Name(SessionState state) => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(state.ToString());

    /// <param name="now">The switch was turned on; else at most once in 10 minutes.</param>
    public void Check(SessionSite site, bool now)
    {
        lock (_gate)
        {
            var known = Of(site);
            if (known.Job is not null || (!now && known.At is { } at && clock.GetUtcNow() - at < CheckAgainAfter)) return;
        }
        Open(site, signing: false);
    }

    public void SignIn(SessionSite site)
    {
        lock (_gate)
        {
            if (Of(site).Job is { } job)
            {
                job.Signing = true;
                job.Window?.Front();
                return;
            }
        }
        Open(site, signing: true);
        Changed();
    }

    /// <summary>What a step's look saw.</summary>
    public void Seen(SessionSite site, SessionState state)
    {
        lock (_gate) (Of(site).Last, Of(site).At) = (state, clock.GetUtcNow());
        Changed();
    }

    /// <summary>Closes the site's window and keeps the last verdict.</summary>
    public void Stop(SessionSite site)
    {
        lock (_gate)
        {
            if (Of(site).Job is null) return;
            End(Of(site));
        }
        Changed();
    }

    public void Forget(SessionSite site)
    {
        lock (_gate)
        {
            var known = Of(site);
            if (known is { Job: null, Last: null }) return;
            End(known);
            (known.Last, known.At) = (null, null);
        }
        Changed();
    }

    // Callers hold _gate.
    private static void End(Known known)
    {
        if (known.Job is not { } job) return;
        known.Job = null;
        job.Stop.Cancel();
        job.Window?.Close();
    }

    private void Open(SessionSite site, bool signing)
    {
        if (page(site) is not { } to) return;
        Running running;
        lock (_gate)
        {
            if (Of(site).Job is not null) return;
            running = Of(site).Job = new(site, to, clock.GetUtcNow()) { Signing = signing };
        }
        // Outside the gate: it may report the end at once.
        var window = host.Open(new(to.Title, to.Start, to.Rules, to.Script, () => PilotClosed(running)), _ => Ended(running));
        lock (_gate)
        {
            if (Of(site).Job != running)
            {
                window.Close();
                return;
            }
            running.Window = window;
            if (running.Signing) window.Front();
        }
        _ = Watch(running);
        Changed();
    }

    /// <summary>The window is gone: nothing can be told.</summary>
    private void Ended(Running running)
    {
        log?.Invoke($"Session window of {running.Site}: not available or gone");
        Result(running, SessionState.CantTell);
    }

    private void PilotClosed(Running running)
    {
        lock (_gate)
        {
            if (Of(running.Site).Job != running || !running.Signing) return;
            End(Of(running.Site));
        }
        Changed();
    }

    /// <summary>The last word of this window.</summary>
    private void Result(Running running, SessionState state)
    {
        lock (_gate)
        {
            var known = Of(running.Site);
            if (known.Job != running) return;
            (known.Last, known.At) = (state, clock.GetUtcNow());
            End(known);
        }
        log?.Invoke($"Session of {running.Site}: {state}");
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
                await LookAsync(running.Site);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>One look at the site's page, and what follows from it.</summary>
    public async Task LookAsync(SessionSite site)
    {
        Running? running;
        lock (_gate) running = Of(site).Job;
        if (running?.Window is not { } window) return;
        await running.One.WaitAsync();
        try
        {
            if (!Current(running)) return;
            var answer = await window.AskAsync(running.Page.Look, acts: false);
            if (!Current(running)) return;
            var now = clock.GetUtcNow();
            // A security check mostly passes by itself: a hidden look waits for it, and only then says the pilot is needed.
            if (answer is { Check: true } && !running.Signing && now - running.Started < CheckLimit) return;
            var state = answer is null ? null : answer.Check ? SessionState.SignedOut : running.Page.Judge(answer);
            if (state == SessionState.SignedIn && running.Page.Lacks?.Invoke(answer!) == true)
            {
                running.SignedInSince ??= now;
                if (now - running.SignedInSince < MoreWithin) return;
            }
            if (!running.Signing)
            {
                if (state is { } verdict) Result(running, verdict);
                else if (now - running.Started >= CheckLimit) Result(running, SessionState.CantTell);
                return;
            }
            switch (state)
            {
                case SessionState.SignedIn:
                    Result(running, SessionState.SignedIn);
                    SignedInByPilot?.Invoke(running.Site);
                    break;
                case SessionState.SignedOut:
                    (running.SignInSeen, running.LostSince) = (true, null);
                    if (Said(running.Site, SessionState.SignedOut)) Changed();
                    break;
                // Signed in and left somewhere else: the start page is opened once.
                // A step of the sign-in with no password on it (a code, a forgotten password, a choice of account): the pilot finishes it.
                case null when answer is not null && SignInPages.Is(answer.Address):
                    running.LostSince = null;
                    break;
                case null when answer?.Json is not null && running.SignInSeen:
                    running.LostSince ??= now;
                    if (now - running.LostSince < LostAfterSignIn) break;
                    (running.SignInSeen, running.LostSince) = (false, null);
                    window.Go(running.Page.Start);
                    break;
                default:
                    running.LostSince = null;
                    break;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException) { log?.Invoke($"Session window: a look failed ({e.GetType().Name})"); }
        finally { running.One.Release(); }
    }

    private bool Said(SessionSite site, SessionState state)
    {
        lock (_gate)
        {
            var known = Of(site);
            var changed = known.Last != state;
            (known.Last, known.At) = (state, clock.GetUtcNow());
            return changed;
        }
    }

    private bool Current(Running running)
    {
        lock (_gate) return Of(running.Site).Job == running;
    }
}
