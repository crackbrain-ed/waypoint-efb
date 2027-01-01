using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;

namespace WayPoint.Core.Outside;

/// <summary>Why the gate holds a call back: wayPoint's own gap, its own count, the service told it to slow down, no plugin in use declares it, or the site's page has a fault.</summary>
public enum OutsideWhy { Gap, Count, Refused, NotDeclared, Down }

/// <summary>A service is not to be asked now: whose limit that is, from when it may be, and the sentence that says so.</summary>
/// <param name="In">How long that was when it was judged.</param>
public sealed record OutsideHold(OutsideWhy Why, DateTimeOffset At, TimeSpan In, string Words)
{
    /// <param name="inHour">For wayPoint's own count: turns taken this hour; null when it is the day's.</param>
    internal static OutsideHold Of(PluginSite site, OutsideWhy why, DateTimeOffset at, DateTimeOffset now, int? inHour = null, int inDay = 0)
    {
        if (why == OutsideWhy.Refused) return Refused(site.Name, at, now, site.ReadsAgain);
        var clock = OutsideCalls.Clock(at, now);
        return new(why, at, at - now, why == OutsideWhy.Gap ? $"wayPoint {site.Did} a moment ago. It can {site.Again} again at {clock}."
            : $"wayPoint has {site.Did} {inHour ?? inDay} times {(inHour is null ? "today" : "this hour")}, which is its own limit. It can {site.Again} again at {clock}.");
    }

    /// <summary>The service itself said how long.</summary>
    /// <param name="name">The service's, as it is said to the pilot.</param>
    /// <param name="tries">wayPoint asks again by itself; else it waits for a flight or a press.</param>
    public static OutsideHold Refused(string name, DateTimeOffset at, DateTimeOffset now, bool tries = false) => new(OutsideWhy.Refused, at, at - now,
        $"{name} asked wayPoint to wait. It {(tries ? "tries" : "can ask")} again at {OutsideCalls.Clock(at, now)}.");

    /// <summary>The site answered its page with a fault.</summary>
    /// <param name="again">What wayPoint may do again then, on a press; null: it tries again by itself.</param>
    public static OutsideHold Down(string name, DateTimeOffset at, DateTimeOffset now, string? again = null) => new(OutsideWhy.Down, at, at - now,
        $"{name} has a fault. wayPoint {(again is null ? "tries" : $"can {again}")} again at {OutsideCalls.Clock(at, now)}.");

    /// <summary>The same for a job that waits and then tries again by itself.</summary>
    public static OutsideHold Tries(string name, DateTimeOffset? at, DateTimeOffset now) => Down(name, at > now ? at.Value : now + OutsidePages.FirstWait, now);

    /// <summary>No plugin in use declares the site, so there is no limit to keep to. That lasts until wayPoint restarts; the hour is only for those who look again.</summary>
    public static OutsideHold NotDeclared(DateTimeOffset now) => new(OutsideWhy.NotDeclared, now.AddHours(1), TimeSpan.FromHours(1),
        "wayPoint did not ask this service: its plugin is not in use.");

    /// <summary>How long it still is, never too short.</summary>
    public int Seconds(DateTimeOffset now) => Math.Max(0, (int)Math.Ceiling((At - now).TotalSeconds));
}

/// <summary>What the gate says to a call: go after <paramref name="Wait"/>, or not before <paramref name="Hold"/> is over.</summary>
public readonly record struct OutsideTurn(TimeSpan Wait, OutsideHold? Hold)
{
    public DateTimeOffset? Until => Hold?.At;
    public bool No => Hold is not null;
}

/// <summary>
/// The one gate in front of every call and every page wayPoint opens by itself: the shortest gap, an hourly and a daily
/// count, and a hold after 429, 403 or 503. The counts are kept in a file, so a restart starts nothing afresh.
/// </summary>
/// <param name="sites">The only sites there are, with their limits.</param>
public sealed class OutsideCalls(string? file, TimeProvider clock, Action<string> log, OutsideSites sites)
{
    public OutsideSites Sites => sites;

    /// <summary>
    /// Whether the plugin with this id may be used at all, asked before each call and each page of a site of its own. This gate's own
    /// limits come after it, and hold as ever.
    /// </summary>
    public Func<string, bool> MayUse { get; set; } = _ => true;

    /// <summary>The plugin of this site is not to be used: nothing is asked there, and no turn is taken. Null while it may be.</summary>
    internal OutsideHold? KeptOut(string site) => sites.Find(site)?.Plugin is { } plugin && !MayUse(plugin) ? OutsideHold.NotDeclared(clock.GetUtcNow()) : null;

    public const string FileName = "outside-calls.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan FirstHold = TimeSpan.FromMinutes(1), LongestHold = TimeSpan.FromHours(1);
    /// <summary>A gap up to this long is waited out; a longer one is said.</summary>
    private static readonly TimeSpan WaitedOut = TimeSpan.FromSeconds(5);

    /// <param name="Hour">The start of the hour <paramref name="InHour"/> counts; the same for the day.</param>
    /// <param name="Refused">Refusals in a row: each doubles the next hold.</param>
    private sealed record Count(DateTimeOffset Last, DateTimeOffset Hour, int InHour, DateTimeOffset Day, int InDay, DateTimeOffset? Held = null, int Refused = 0);

    private readonly object _gate = new();
    private Dictionary<string, Count>? _counts;
    private readonly HashSet<string> _notDeclared = [];
    /// <summary>The latest turn at each site, and when the one before it was: for <see cref="GiveBack"/>.</summary>
    private readonly Dictionary<string, (int Turn, DateTimeOffset Before)> _latest = [];
    private int _turns;

    private static DateTimeOffset HourOf(DateTimeOffset now) => new(now.UtcDateTime.Date.AddHours(now.UtcDateTime.Hour), TimeSpan.Zero);

    // Callers hold _gate.
    private Dictionary<string, Count> Counts()
    {
        if (_counts is not null) return _counts;
        try
        {
            if (file is not null && File.Exists(file))
                _counts = JsonSerializer.Deserialize<Dictionary<string, Count>>(File.ReadAllText(file), Json);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { log($"The count of outside calls could not be read: {e.GetType().Name}"); }
        return _counts ??= [];
    }

    private void Keep(string site, Count count)
    {
        Counts()[site] = count;
        if (file is null) return;
        try
        {
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(_counts, Json));
            File.Move(file + ".tmp", file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"The count of outside calls was not kept: {e.GetType().Name}"); }
    }

    private Count Now(string site, DateTimeOffset now)
    {
        var (hour, day) = (HourOf(now), RealWorldBudget.Day(now));
        if (!Counts().TryGetValue(site, out var c) || c is null) return new(DateTimeOffset.MinValue, hour, 0, day, 0);
        // A clock that was set back must not hold a service for hours.
        if (c.Last > now + LongestHold) c = c with { Last = DateTimeOffset.MinValue, Held = null };
        if (c.Hour != hour) c = c with { Hour = hour, InHour = 0 };
        return c.Day != day ? c with { Day = day, InDay = 0 } : c;
    }

    /// <summary>The refusal of a site nobody declares, logged once; null for one that is. Its count is left as it is.</summary>
    private OutsideHold? NotDeclared(string site, DateTimeOffset now)
    {
        if (sites.Find(site) is not null) return null;
        if (_notDeclared.Add(site)) log($"{site}: not asked, no plugin in use declares it");
        return OutsideHold.NotDeclared(now);
    }

    private static OutsideTurn Judge(PluginSite limit, Count c, DateTimeOffset now, int keep = 0, bool pressed = false)
    {
        OutsideTurn No(OutsideWhy why, DateTimeOffset at, int? inHour = null) => new(default, OutsideHold.Of(limit, why, at, now, inHour, c.InDay));
        if (c.Held is { } held && now < held) return No(OutsideWhy.Refused, held);
        if (c.InDay >= limit.PerDay - keep) return No(OutsideWhy.Count, c.Day.AddDays(1));
        if (c.InHour >= limit.PerHour - keep) return No(OutsideWhy.Count, c.Hour.AddHours(1), c.InHour);
        if (c.Last == DateTimeOffset.MinValue) return default;
        var wait = c.Last + limit.Gap - now;
        return wait <= TimeSpan.Zero ? default : wait <= WaitedOut && !pressed ? new(wait, null) : No(OutsideWhy.Gap, now + wait);
    }

    /// <summary>Why the service may not be asked now, with whose limit that is and from when it may; null: now. Counts nothing.</summary>
    /// <param name="keep">Turns that must be left over after it, in the hour and in the day.</param>
    /// <param name="pressed">For a press that reads again: even a short gap is not waited out, so presses never queue up.</param>
    public OutsideHold? Until(string site, int keep = 0, bool pressed = false)
    {
        if (KeptOut(site) is { } off) return off;
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            return NotDeclared(site, now) ?? Judge(sites[site].Limit, Now(site, now), now, keep, pressed).Hold;
        }
    }

    /// <summary>Takes a turn. It counts from now on, whatever the answer.</summary>
    public OutsideTurn Take(string site) => Take(site, out _);

    /// <param name="taken">Which turn it is, for <see cref="GiveBack"/>.</param>
    internal OutsideTurn Take(string site, out int taken)
    {
        lock (_gate)
        {
            taken = 0;
            var now = clock.GetUtcNow();
            if (NotDeclared(site, now) is { } no) return new(default, no);
            var c = Now(site, now);
            var turn = Judge(sites[site].Limit, c, now);
            if (turn.No) log($"{site}: not asked, the next turn is at {turn.Until:HH:mm}Z");
            else
            {
                Keep(site, c with { Last = now + turn.Wait, InHour = c.InHour + 1, InDay = c.InDay + 1 });
                _latest[site] = (taken = ++_turns, c.Last);
            }
            return turn;
        }
    }

    /// <summary>A turn was not used: nothing was sent. Only for a caller that knows it for certain. Nothing happens a second time.</summary>
    /// <param name="taken">The caller's turn: nothing happens once another was taken. Null: the latest one.</param>
    public void GiveBack(string site, int? taken = null)
    {
        lock (_gate)
        {
            if (!_latest.TryGetValue(site, out var latest) || (taken is { } mine && mine != latest.Turn)) return;
            _latest.Remove(site);
            var c = Now(site, clock.GetUtcNow());
            Keep(site, c with { Last = latest.Before, InHour = Math.Max(0, c.InHour - 1), InDay = Math.Max(0, c.InDay - 1) });
        }
    }

    /// <summary>What the service answered. Told to slow down, wayPoint stays away: for as long as it says, else 1, 2, 4 ... 60 minutes.</summary>
    /// <returns>Until when it stays away, if the service told it to.</returns>
    public OutsideHold? Answered(string site, int status, TimeSpan? retryAfter = null)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            if (NotDeclared(site, now) is not null) return null;
            var c = Now(site, now);
            if (status is 429 or 403 or 503)
            {
                var hold = retryAfter ?? TimeSpan.FromTicks(Math.Min(LongestHold.Ticks, FirstHold.Ticks << Math.Min(c.Refused, 6)));
                Keep(site, c with { Held = now + hold, Refused = c.Refused + 1 });
                log($"{site}: answered {status}, held until {now + hold:HH:mm}Z");
                return OutsideHold.Of(sites[site].Limit, OutsideWhy.Refused, now + hold, now);
            }
            else if (status is >= 200 and < 400 && (c.Held is not null || c.Refused > 0)) Keep(site, c with { Held = null, Refused = 0 });
            return null;
        }
    }

    /// <summary>How often each service was asked today.</summary>
    public IReadOnlyDictionary<string, int> Today()
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            return Counts().Keys.ToDictionary(s => s, s => Now(s, now).InDay);
        }
    }

    /// <summary>A reading that ended part way, so that turns are left over.</summary>
    /// <param name="name">The service's, as it is said to the pilot.</param>
    public static OutsideHold Stopped(string name, OutsideHold hold) =>
        hold with { Words = $"wayPoint stopped at its own limit for {name}. It can read the rest at {Clock(hold.At, hold.At - hold.In)}." };

    /// <summary>The minute from which it may, never one too early, with the date when that is another day than today.</summary>
    public static string Clock(DateTimeOffset until, DateTimeOffset now)
    {
        var at = until.AddSeconds(59).UtcDateTime;
        return at.ToString(at.Date == now.UtcDateTime.Date ? "HH:mm'Z'" : "d MMM HH:mm'Z'", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static readonly HttpRequestOptionsKey<OutsideHold> Told = new("wayPoint.hold");

    /// <summary>How long the answer to this request keeps wayPoint away from the service; null: not at all.</summary>
    internal static OutsideHold? HeldBy(HttpRequestMessage request) => request.Options.TryGetValue(Told, out var hold) ? hold : null;
    internal static void Hold(HttpRequestMessage request, OutsideHold hold) => request.Options.Set(Told, hold);

    /// <summary>The only way to a client: every request goes through the gate. Requests to this PC itself are not counted.</summary>
    public HttpClient Client(bool redirects = false, bool cookies = true, bool proxy = true) =>
        new(new OutsideHandler(this, clock, new HttpClientHandler { AllowAutoRedirect = redirects, UseCookies = cookies, UseProxy = proxy }));
}

/// <summary>A call the gate did not let out.</summary>
public sealed class OutsideLimitException(OutsideHold? hold) : HttpRequestException(hold?.Words ?? "not an address of wayPoint's services")
{
    public OutsideHold? Hold => hold;
}

/// <summary>One call at a time to each service, when its turn comes.</summary>
public sealed class OutsideHandler(OutsideCalls calls, TimeProvider clock, HttpMessageHandler inner) : DelegatingHandler(inner)
{
    private readonly Dictionary<string, SemaphoreSlim> _one = calls.Sites.All.ToDictionary(s => s.Limit.Key, _ => new SemaphoreSlim(1, 1));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var address = request.RequestUri!;
        if (address.IsLoopback) return await base.SendAsync(request, ct);
        if (calls.Sites.Of(address)?.Limit.Key is not { } site) throw new OutsideLimitException(null);
        await _one[site].WaitAsync(ct);
        try
        {
            if (calls.KeptOut(site) is { } off) throw new OutsideLimitException(off);
            var turn = calls.Take(site, out var taken);
            if (turn.Hold is { } no) throw new OutsideLimitException(no);
            if (turn.Wait > TimeSpan.Zero)
            {
                try { await Task.Delay(turn.Wait, clock, ct); }
                catch (OperationCanceledException)
                {
                    calls.GiveBack(site, taken);
                    throw;
                }
                // Switched off while it waited: it does not go out, and was no turn.
                if (calls.KeptOut(site) is { } meanwhile)
                {
                    calls.GiveBack(site, taken);
                    throw new OutsideLimitException(meanwhile);
                }
            }
            var response = await base.SendAsync(request, ct);
            var after = response.Headers.RetryAfter;
            var asked = after?.Delta ?? (after?.Date is { } at && at > clock.GetUtcNow() ? at - clock.GetUtcNow() : null);
            if (calls.Answered(site, (int)response.StatusCode, asked) is { } hold) OutsideCalls.Hold(request, hold);
            return response;
        }
        finally { _one[site].Release(); }
    }
}
