using System.Text.Json;
using WayPoint.Core.RealWorld;

namespace WayPoint.Core.Outside;

/// <summary>The services wayPoint asks by itself. Each has its own limit and its own count.</summary>
public enum OutsideSite
{
    SimBrief, SimBriefPage, VatsimStatus, VatsimFeed, VatsimAtis, VatsimMember, VatsimEvents, VatsimPage, VamsysPage, VamsysBooking, VamsysJumpseat,
    Flightradar24, AdsbLol,
    /// <summary>Which wayPoint is the latest; GitHub sends each read on to the file itself.</summary>
    WayPoint, WayPointFile,
    /// <summary>aviationweather.gov: the forecast and the warnings.</summary>
    RealWeather,
}

/// <param name="Gap">The shortest time between two calls.</param>
public sealed record OutsideLimit(string Name, TimeSpan Gap, int PerHour, int PerDay);

/// <summary>
/// wayPoint's limits. None of the services publishes one; VATSIM says its feed is made anew every 15 seconds, and adsb.lol
/// 500 calls a day. Everything else here is wayPoint's own, modest choice (integrations.md 26).
/// </summary>
public static class OutsideLimits
{
    public static OutsideLimit Of(OutsideSite site) => site switch
    {
        OutsideSite.SimBrief => new("SimBrief", TimeSpan.FromSeconds(2), 30, 120),
        OutsideSite.SimBriefPage => new("SimBrief", TimeSpan.FromSeconds(2), 20, 80),
        OutsideSite.VatsimStatus => new("VATSIM", TimeSpan.FromSeconds(1), 12, 48),
        OutsideSite.VatsimFeed => new("VATSIM", TimeSpan.FromSeconds(15), 260, 4000),
        OutsideSite.VatsimAtis => new("VATSIM", TimeSpan.FromSeconds(15), 260, 4000),
        OutsideSite.VatsimMember => new("VATSIM", TimeSpan.FromSeconds(1), 300, 1500),
        OutsideSite.VatsimEvents => new("VATSIM", TimeSpan.FromSeconds(1), 4, 24),
        OutsideSite.VatsimPage => new("myVATSIM", TimeSpan.FromSeconds(2), 20, 80),
        OutsideSite.VamsysPage => new("vAMSYS", TimeSpan.FromSeconds(2), 60, 200),
        OutsideSite.VamsysBooking => new("vAMSYS", TimeSpan.FromMinutes(2), 6, 12),
        // Its own line: a booking right after a jumpseat is not held back.
        OutsideSite.VamsysJumpseat => new("vAMSYS", TimeSpan.FromMinutes(2), 6, 12),
        // Their credits and daily limit are counted in RealWorldBudget; this keeps the calls apart.
        OutsideSite.Flightradar24 => new("Flightradar24", TimeSpan.FromSeconds(1), 600, 4000),
        OutsideSite.WayPoint => new("GitHub", TimeSpan.FromMinutes(1), 6, 24),
        OutsideSite.WayPointFile => new("GitHub", TimeSpan.FromSeconds(1), 24, 96),
        // Three reads a flight at its plan, and three at the top of descent.
        OutsideSite.RealWeather => new("aviationweather.gov", TimeSpan.FromSeconds(1), 24, 96),
        _ => new("adsb.lol", TimeSpan.FromSeconds(1), 500, RealWorldBudget.AdsbLolPerDay),
    };

    /// <summary>What wayPoint did there, and what it does again, for <see cref="OutsideHold.Words"/>.</summary>
    internal static (string Did, string Again) Does(OutsideSite site) => site switch
    {
        OutsideSite.SimBrief => ("read SimBrief", "read"),
        OutsideSite.SimBriefPage => ("opened SimBrief", "open it"),
        OutsideSite.VatsimEvents => ("read VATSIM's events", "read"),
        OutsideSite.VatsimPage => ("opened myVATSIM", "open it"),
        OutsideSite.VamsysPage => ("read vAMSYS", "read"),
        OutsideSite.VamsysBooking => ("pressed Book", "press"),
        OutsideSite.VamsysJumpseat => ("pressed Jumpseat", "press"),
        OutsideSite.Flightradar24 => ("asked Flightradar24", "ask"),
        OutsideSite.AdsbLol => ("asked adsb.lol", "ask"),
        OutsideSite.RealWeather => ("read the forecast", "read"),
        OutsideSite.WayPoint or OutsideSite.WayPointFile => ("checked for a new version", "check"),
        _ => ("read VATSIM", "read"),
    };

    /// <summary>The service an address belongs to; null for one wayPoint has no business with.</summary>
    public static OutsideSite? Of(Uri address) => address.Host switch
    {
        "www.simbrief.com" or "dispatch.simbrief.com" => OutsideSite.SimBrief,
        "status.vatsim.net" => OutsideSite.VatsimStatus,
        "data.vatsim.net" => address.AbsolutePath.Contains("atis", StringComparison.Ordinal) ? OutsideSite.VatsimAtis : OutsideSite.VatsimFeed,
        "api.vatsim.net" => OutsideSite.VatsimMember,
        Network.FilingAddress.Host => OutsideSite.VatsimEvents,
        "fr24api.flightradar24.com" => OutsideSite.Flightradar24,
        "api.adsb.lol" => OutsideSite.AdsbLol,
        Weather.HttpRealWeather.Host => OutsideSite.RealWeather,
        _ when address == Updates.LatestFile.Address => OutsideSite.WayPoint,
        _ when Updates.LatestFile.Allowed(address) => OutsideSite.WayPointFile,
        _ => null,
    };
}

/// <summary>Why the gate holds a call back: wayPoint's own gap, its own count, or the service told it to slow down.</summary>
public enum OutsideWhy { Gap, Count, Refused }

/// <summary>A service is not to be asked now: whose limit that is, from when it may be, and the sentence that says so.</summary>
/// <param name="In">How long that was when it was judged.</param>
public sealed record OutsideHold(OutsideWhy Why, DateTimeOffset At, TimeSpan In, string Words)
{
    /// <param name="inHour">For wayPoint's own count: turns taken this hour; null when it is the day's.</param>
    internal static OutsideHold Of(OutsideSite site, OutsideWhy why, DateTimeOffset at, DateTimeOffset now, int? inHour = null, int inDay = 0)
    {
        var ((did, again), clock) = (OutsideLimits.Does(site), OutsideCalls.Clock(at, now));
        return new(why, at, at - now, why switch
        {
            OutsideWhy.Gap => $"wayPoint {did} a moment ago. It can {again} again at {clock}.",
            OutsideWhy.Count => $"wayPoint has {did} {inHour ?? inDay} times {(inHour is null ? "today" : "this hour")}, which is its own limit. It can {again} again at {clock}.",
            // Only VATSIM's data is read again by itself; the others wait for a flight or a press.
            _ => $"{OutsideLimits.Of(site).Name} asked wayPoint to wait. It {(site is OutsideSite.VatsimStatus or OutsideSite.VatsimFeed or OutsideSite.VatsimAtis ? "tries" : "can ask")} again at {clock}.",
        });
    }

    /// <summary>The service itself said how long.</summary>
    public static OutsideHold Refused(OutsideSite site, DateTimeOffset at, DateTimeOffset now) => Of(site, OutsideWhy.Refused, at, now);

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
public sealed class OutsideCalls(string? file, TimeProvider clock, Action<string> log)
{
    public const string FileName = "outside-calls.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan FirstHold = TimeSpan.FromMinutes(1), LongestHold = TimeSpan.FromHours(1);
    /// <summary>A gap up to this long is waited out; a longer one is said.</summary>
    private static readonly TimeSpan WaitedOut = TimeSpan.FromSeconds(5);

    /// <param name="Hour">The start of the hour <paramref name="InHour"/> counts; the same for the day.</param>
    /// <param name="Refused">Refusals in a row: each doubles the next hold.</param>
    private sealed record Count(DateTimeOffset Last, DateTimeOffset Hour, int InHour, DateTimeOffset Day, int InDay, DateTimeOffset? Held = null, int Refused = 0);

    private readonly object _gate = new();
    private Dictionary<OutsideSite, Count>? _counts;

    private static DateTimeOffset HourOf(DateTimeOffset now) => new(now.UtcDateTime.Date.AddHours(now.UtcDateTime.Hour), TimeSpan.Zero);

    // Callers hold _gate.
    private Dictionary<OutsideSite, Count> Counts()
    {
        if (_counts is not null) return _counts;
        try
        {
            if (file is not null && File.Exists(file))
                _counts = JsonSerializer.Deserialize<Dictionary<OutsideSite, Count>>(File.ReadAllText(file), Json);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { log($"The count of outside calls could not be read: {e.GetType().Name}"); }
        return _counts ??= [];
    }

    private void Keep(OutsideSite site, Count count)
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

    private Count Now(OutsideSite site, DateTimeOffset now)
    {
        var (hour, day) = (HourOf(now), RealWorldBudget.Day(now));
        if (!Counts().TryGetValue(site, out var c) || c is null) return new(DateTimeOffset.MinValue, hour, 0, day, 0);
        // A clock that was set back must not hold a service for hours.
        if (c.Last > now + LongestHold) c = c with { Last = DateTimeOffset.MinValue, Held = null };
        if (c.Hour != hour) c = c with { Hour = hour, InHour = 0 };
        return c.Day != day ? c with { Day = day, InDay = 0 } : c;
    }

    private static OutsideTurn Judge(OutsideSite site, Count c, DateTimeOffset now, int keep = 0, bool pressed = false)
    {
        var limit = OutsideLimits.Of(site);
        OutsideTurn No(OutsideWhy why, DateTimeOffset at, int? inHour = null) => new(default, OutsideHold.Of(site, why, at, now, inHour, c.InDay));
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
    public OutsideHold? Until(OutsideSite site, int keep = 0, bool pressed = false)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            return Judge(site, Now(site, now), now, keep, pressed).Hold;
        }
    }

    /// <summary>Takes a turn. It counts from now on, whatever the answer.</summary>
    public OutsideTurn Take(OutsideSite site)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            var c = Now(site, now);
            var turn = Judge(site, c, now);
            if (turn.No) log($"{site}: not asked, the next turn is at {turn.Until:HH:mm}Z");
            else Keep(site, c with { Last = now + turn.Wait, InHour = c.InHour + 1, InDay = c.InDay + 1 });
            return turn;
        }
    }

    /// <summary>What the service answered. Told to slow down, wayPoint stays away: for as long as it says, else 1, 2, 4 ... 60 minutes.</summary>
    /// <returns>Until when it stays away, if the service told it to.</returns>
    public OutsideHold? Answered(OutsideSite site, int status, TimeSpan? retryAfter = null)
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            var c = Now(site, now);
            if (status is 429 or 403 or 503)
            {
                var hold = retryAfter ?? TimeSpan.FromTicks(Math.Min(LongestHold.Ticks, FirstHold.Ticks << Math.Min(c.Refused, 6)));
                Keep(site, c with { Held = now + hold, Refused = c.Refused + 1 });
                log($"{site}: answered {status}, held until {now + hold:HH:mm}Z");
                return OutsideHold.Refused(site, now + hold, now);
            }
            else if (status is >= 200 and < 400 && (c.Held is not null || c.Refused > 0)) Keep(site, c with { Held = null, Refused = 0 });
            return null;
        }
    }

    /// <summary>How often each service was asked today.</summary>
    public IReadOnlyDictionary<OutsideSite, int> Today()
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            return Counts().Keys.ToDictionary(s => s, s => Now(s, now).InDay);
        }
    }

    /// <summary>A reading that ended part way, so that turns are left over.</summary>
    public static OutsideHold Stopped(OutsideSite site, OutsideHold hold) =>
        hold with { Words = $"wayPoint stopped at its own limit for {OutsideLimits.Of(site).Name}. It can read the rest at {Clock(hold.At, hold.At - hold.In)}." };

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
    private readonly Dictionary<OutsideSite, SemaphoreSlim> _one = Enum.GetValues<OutsideSite>().ToDictionary(s => s, _ => new SemaphoreSlim(1, 1));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var address = request.RequestUri!;
        if (address.IsLoopback) return await base.SendAsync(request, ct);
        if (OutsideLimits.Of(address) is not { } site) throw new OutsideLimitException(null);
        await _one[site].WaitAsync(ct);
        try
        {
            var turn = calls.Take(site);
            if (turn.Hold is { } no) throw new OutsideLimitException(no);
            if (turn.Wait > TimeSpan.Zero) await Task.Delay(turn.Wait, clock, ct);
            var response = await base.SendAsync(request, ct);
            var after = response.Headers.RetryAfter;
            var asked = after?.Delta ?? (after?.Date is { } at && at > clock.GetUtcNow() ? at - clock.GetUtcNow() : null);
            if (calls.Answered(site, (int)response.StatusCode, asked) is { } hold) OutsideCalls.Hold(request, hold);
            return response;
        }
        finally { _one[site].Release(); }
    }
}
