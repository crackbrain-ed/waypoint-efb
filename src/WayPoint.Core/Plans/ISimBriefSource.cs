using WayPoint.Core.Outside;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Plans;

public abstract record SimBriefRead
{
    public sealed record Got(PlanSummary Plan, string Raw) : SimBriefRead;
    public sealed record UnknownUser : SimBriefRead
    {
        public const string Message = "SimBrief doesn't know that name or pilot ID.";
    }
    /// <param name="Said">Words of its own, when wayPoint's limit kept it from asking.</param>
    public sealed record NoAnswer(string Why, string? Said = null) : SimBriefRead
    {
        public const string Message = "No answer from SimBrief";
    }

    /// <summary>No plan under the id asked for. Only between the two requests of a read: the reader never returns it.</summary>
    public sealed record NotFound : SimBriefRead;

    /// <summary>The words for a read that got no plan.</summary>
    public string? Problem => this switch { UnknownUser => UnknownUser.Message, NoAnswer { Said: { } said } => said, NoAnswer or NotFound => NoAnswer.Message, _ => null };

    /// <summary>What a SimBrief answer means, whoever fetched it.</summary>
    internal static SimBriefRead From(int status, string body)
    {
        if (IsUnknownUser(status, body)) return new UnknownUser();
        if (status != 200) return new NoAnswer($"status {status}");
        return PlanDocument.Parse(body) switch
        {
            PlanParse.Ok ok => new Got(ok.Plan, body),
            var bad => new NoAnswer(((PlanParse.Bad)bad).Why),
        };
    }

    /// <summary>
    /// What an answer to a request for one id means. SimBrief's answer for an id it does not know is not recorded: a 400 that
    /// is not about the user is taken as not found, and so is a plan that does not carry the id.
    /// </summary>
    internal static SimBriefRead FromId(int status, string body, string staticId)
    {
        if (status == 400 && !IsUnknownUser(status, body)) return new NotFound();
        var read = From(status, body);
        return read is Got got && !string.Equals(got.Plan.StaticId, staticId, StringComparison.Ordinal) ? new NotFound() : read;
    }

    private static bool IsUnknownUser(int status, string body) => status == 400 && body.Contains("Unknown UserID", StringComparison.Ordinal);
}

public interface ISimBriefSource
{
    Task<SimBriefRead> ReadLatestAsync(SimBriefIdentity id, CancellationToken ct);
    Task<SimBriefRead> ReadByIdAsync(SimBriefIdentity id, string staticId, CancellationToken ct);

    /// <summary>The latest plan, looked at on the pilot's press on Fly. A source that plays a script does not move on for it; one that does not offer it says so, and Fly lists no plan.</summary>
    Task<SimBriefRead> PeekLatestAsync(SimBriefIdentity id, CancellationToken ct) => Task.FromResult<SimBriefRead>(new SimBriefRead.NoAnswer("no look"));
}

/// <summary>The real client: one GET per call, no retry.</summary>
public sealed class SimBriefHttpSource(HttpClient http, string version) : ISimBriefSource
{
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);

    public Task<SimBriefRead> ReadLatestAsync(SimBriefIdentity id, CancellationToken ct) =>
        GetAsync(SimBriefAddress.Fetcher(id, version), SimBriefRead.From, ct);

    public Task<SimBriefRead> PeekLatestAsync(SimBriefIdentity id, CancellationToken ct) => ReadLatestAsync(id, ct);

    public Task<SimBriefRead> ReadByIdAsync(SimBriefIdentity id, string staticId, CancellationToken ct) =>
        GetAsync(SimBriefAddress.Fetcher(id, version, staticId), (status, body) => SimBriefRead.FromId(status, body, staticId), ct);

    private async Task<SimBriefRead> GetAsync(Uri address, Func<int, string, SimBriefRead> meaning, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try
        {
            using var response = await http.GetAsync(address, limit.Token);
            return meaning((int)response.StatusCode, await response.Content.ReadAsStringAsync(limit.Token));
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return new SimBriefRead.NoAnswer(e.GetType().Name, (e as OutsideLimitException)?.Message);
        }
    }
}

/// <summary>
/// Serves invented responses from a folder. The latest plan follows the order of a script (the last one repeats); a read
/// by id finds "matching.json" for the id of the last planning page asked for, and nothing for another. "{static_id}" in a
/// file becomes that id, as if the pilot had generated from the page.
/// </summary>
public sealed class FixtureSimBriefSource(string folder, Func<string?> staticId, string script = "script.json", Func<bool>? airline = null,
    Func<bool>? unmade = null, Func<(string Number, DateTimeOffset At)?>? booked = null, Func<string?>? bookedFlight = null) : ISimBriefSource
{
    private readonly object _gate = new();
    private int _reads, _airlineReads, _idReads, _looks;

    public int Reads { get { lock (_gate) return _reads + _airlineReads + _idReads; } }
    /// <summary>Every request made, the looks from Fly too.</summary>
    public int Requests { get { lock (_gate) return _reads + _airlineReads + _idReads + _looks; } }
    public int IdReads { get { lock (_gate) return _idReads; } }
    public List<string> Log { get; } = [];

    public Task<SimBriefRead> ReadLatestAsync(SimBriefIdentity id, CancellationToken ct)
    {
        lock (_gate)
        {
            // A booking made on the invented pages: vAMSYS's plan for it, made then.
            if (booked?.Invoke() is { } booking)
            {
                _airlineReads++;
                return Served(() => SimBriefRead.From(200, Booked(booking.Number, booking.At)));
            }
            // While an airline page is the last one opened, the airline's own script is played, with a read counter of its own.
            var vamsys = airline?.Invoke() == true;
            // While wayPoint's window has made no plan yet there is none to find: the first file, and the script stays.
            var waiting = !vamsys && unmade?.Invoke() == true;
            var count = vamsys ? ++_airlineReads : waiting ? 1 : ++_reads;
            return Served(() =>
            {
                var files = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(folder, vamsys ? "script-vamsys.json" : script)))!;
                var body = Body(files[Math.Min(count, files.Length) - 1]);
                return SimBriefRead.From(body.Contains("Unknown UserID", StringComparison.Ordinal) ? 400 : 200, body);
            });
        }
    }

    public Task<SimBriefRead> PeekLatestAsync(SimBriefIdentity id, CancellationToken ct)
    {
        lock (_gate)
        {
            _looks++;
            if (booked?.Invoke() is { } booking) return Served(() => SimBriefRead.From(200, Booked(booking.Number, booking.At, log: false)));
            var vamsys = airline?.Invoke() == true;
            var at = Math.Max(vamsys ? _airlineReads : _reads, 1);
            return Served(() =>
            {
                var files = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(folder, vamsys ? "script-vamsys.json" : script)))!;
                var body = Body(files[Math.Min(at, files.Length) - 1], log: false);
                return SimBriefRead.From(body.Contains("Unknown UserID", StringComparison.Ordinal) ? 400 : 200, body);
            });
        }
    }

    public Task<SimBriefRead> ReadByIdAsync(SimBriefIdentity id, string asked, CancellationToken ct)
    {
        lock (_gate)
        {
            // The script does not move: it plays the latest plans only.
            _idReads++;
            return Served(() => asked == staticId()
                ? SimBriefRead.FromId(200, Body("matching.json"), asked)
                : SimBriefRead.FromId(400, Body("unknown-id.json"), asked));
        }
    }

    private string Booked(string number, DateTimeOffset at, bool log = true)
    {
        var plan = JsonNode.Parse(Body("vamsys.json", log))!;
        plan["params"]!["static_id"] = "vamsys-" + number;
        // The plan of the flight booked: its airline and number are the list's, as vAMSYS's own plans carry them.
        if (bookedFlight?.Invoke() is { } flight && System.Text.RegularExpressions.Regex.Match(flight, @"^([A-Z]+?)(\d{1,4})\z") is { Success: true } m)
        {
            plan["general"]!["icao_airline"] = m.Groups[1].Value;
            plan["general"]!["flight_number"] = m.Groups[2].Value;
        }
        plan["params"]!["time_generated"] = at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        return plan.ToJsonString();
    }

    private string Body(string file, bool log = true)
    {
        var body = File.ReadAllText(Path.Combine(folder, file)).Replace("{static_id}", staticId() ?? "none");
        if (log) Log.Add(file);
        return body;
    }

    private static Task<SimBriefRead> Served(Func<SimBriefRead> read)
    {
        try { return Task.FromResult(read()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return Task.FromResult<SimBriefRead>(new SimBriefRead.NoAnswer(e.GetType().Name));
        }
    }
}
