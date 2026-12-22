using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Web;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Plans;

/// <summary>
/// Stands for the planner's site on a fake run: what its plugin asks is answered from a folder, and nothing goes out. The latest
/// plan follows the order of a script (the last one repeats); a read by id finds "matching.json" for the id of the last planning
/// page asked for, and nothing for another. "{static_id}" in a file becomes that id, as if the pilot had generated from the page.
/// The reads go through <see cref="Plans"/>, which knows a look from Fly: the script does not move for it.
/// </summary>
public sealed class FixturePlans(string folder, Func<string?> staticId, string script = "script.json", Func<bool>? airline = null,
    Func<bool>? unmade = null, Func<(string Number, DateTimeOffset At)?>? booked = null, Func<string?>? bookedFlight = null, string? airlineScript = null) : IOutsideClient, IPlanReads
{
    private readonly object _gate = new();
    private readonly AsyncLocal<bool> _peeks = new();
    private int _reads, _airlineReads, _idReads, _looks;

    /// <summary>The planner's plugin, which asks here.</summary>
    public IPlanReads Plans { get; set; } = null!;

    public string Planner => Plans.Planner;
    public string? Site => Plans.Site;
    public IPlanReads By(string? planner) => Plans.By(planner) is var its && its == Plans ? this : its;

    public int Reads { get { lock (_gate) return _reads + _airlineReads + _idReads; } }
    /// <summary>Every request made, the looks from Fly too.</summary>
    public int Requests { get { lock (_gate) return _reads + _airlineReads + _idReads + _looks; } }
    public int IdReads { get { lock (_gate) return _idReads; } }
    public List<string> Log { get; } = [];

    public Task<PlanAnswer> ReadLatestAsync(PlannerId id, CancellationToken ct) => Plans.ReadLatestAsync(id, ct);
    public Task<PlanAnswer> ReadByIdAsync(PlannerId id, string staticId, CancellationToken ct) => Plans.ReadByIdAsync(id, staticId, ct);

    public async Task<PlanAnswer> PeekLatestAsync(PlannerId id, CancellationToken ct)
    {
        _peeks.Value = true;
        return await Plans.PeekLatestAsync(id, ct);
    }

    public async Task<Answer<string>> GetAsync(string address, CancellationToken ct)
    {
        var answer = await ReplyAsync(address, ct);
        return answer.Is(out var reply) && !reply.Refused ? Answer.Of(reply.Text) : answer.Known ? Answer.CantTell<string>("status 400") : answer.As<string>();
    }

    public Task<Answer<OutsideReply>> ReplyAsync(string address, CancellationToken ct, TimeSpan? within = null)
    {
        try { return Task.FromResult(Answer.Of(Serve(new Uri(address)))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return Task.FromResult(Answer.Missed<OutsideReply>("the invented answer", new(e is JsonException ? NoAnswerReason.BadAnswer : NoAnswerReason.Unreachable)));
        }
    }

    private OutsideReply Serve(Uri to)
    {
        if (to.Segments[^1].Contains("airframes")) return new(false, File.ReadAllText(Path.Combine(folder, "airframes.json")));
        lock (_gate)
        {
            if (HttpUtility.ParseQueryString(to.Query)["static_id"] is { } asked)
            {
                // The script does not move: it plays the latest plans only.
                _idReads++;
                return asked == staticId() ? new(false, Body("matching.json")) : new(true, Body("unknown-id.json"));
            }
            var peeks = _peeks.Value;
            if (peeks) _looks++;
            // A booking made on the invented pages: the airline's plan for it, made then.
            if (booked?.Invoke() is { } booking)
            {
                if (!peeks) _airlineReads++;
                return new(false, Booked(booking.Number, booking.At, !peeks));
            }
            // While an airline page is the last one opened, the airline's own script is played, with a read counter of its own.
            var ofAirline = airline?.Invoke() == true;
            // While wayPoint's window has made no plan yet there is none to find: the first file, and the script stays.
            var waiting = !ofAirline && unmade?.Invoke() == true;
            var played = ofAirline ? airlineScript! : script;
            var count = peeks ? Math.Max(ofAirline ? _airlineReads : _reads, 1) : ofAirline ? ++_airlineReads : waiting ? 1 : ++_reads;
            var files = Files(played);
            var body = Body(files[Math.Min(count, files.Length) - 1], !peeks);
            return new(body.Contains("Unknown UserID", StringComparison.Ordinal), body);
        }
    }

    private string[] Files(string of) => JsonSerializer.Deserialize<string[]>(File.ReadAllText(Path.Combine(folder, of)))!;

    private string Booked(string number, DateTimeOffset at, bool log)
    {
        var plan = JsonNode.Parse(Body(Files(airlineScript!)[0], log))!;
        plan["params"]!["static_id"] = plan["params"]!["static_id"]!.GetValue<string>().Split('-')[0] + "-" + number;
        // The plan of the flight booked: its airline and number are the list's, as the airline's own plans carry them.
        if (bookedFlight?.Invoke() is { } flight && Regex.Match(flight, @"^([A-Z]+?)(\d{1,4})\z") is { Success: true } m)
        {
            plan["general"]!["icao_airline"] = m.Groups[1].Value;
            plan["general"]!["flight_number"] = m.Groups[2].Value;
        }
        plan["params"]!["time_generated"] = at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        return plan.ToJsonString();
    }

    private string Body(string file, bool log = true)
    {
        var body = File.ReadAllText(Path.Combine(folder, file)).Replace("{static_id}", staticId() ?? "none");
        if (log) Log.Add(file);
        return body;
    }
}
