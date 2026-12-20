using System.Globalization;
using System.Text.Json;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>Who has a callsign on VATSIM: nobody, another pilot, this one, or it can't be told.</summary>
public enum CallsignUse { Free, Taken, Own, CantTell }

/// <summary>
/// What one flight knows of the network, and what follows from it: the badge, the filing, its two checks and what
/// the airports' ATIS say. Pure: no IO, no clock. The asks are <see cref="PlanFlow"/>'s.
/// </summary>
public sealed class NetworkFlow(string flightId)
{
    /// <summary>A feed or ATIS list older than this says nothing. Placeholder value.</summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(60);

    private DateTimeOffset? _feedAt, _feedStamp, _atisAt;
    private NoAnswerReason? _why;
    private Outside.OutsideHold? _held;
    private NetworkPilot? _pilot;
    private Filing? _prefile;
    private IReadOnlyList<NetworkController> _controllers = [];
    private IReadOnlyList<NetworkAtis> _atis = [];
    private IReadOnlyList<Filing> _members = [];
    private DateTimeOffset? _seenAt, _connectedAt, _disconnectedAt;
    private string? _connectedAs;
    private bool _planAttached;
    private string? _forId;
    /// <summary>A fresh feed showed the pilot's ID not connected.</summary>
    private bool _absent;
    /// <summary>The plan's callsign at the last feed, and whether another pilot had it: all that is kept of anybody else.</summary>
    private (string? Callsign, bool Taken) _others;

    public string FlightId { get; } = flightId;
    /// <summary>The newest filing made after the plan, once one was seen.</summary>
    public Filing? Filed { get; private set; }
    public bool CheckPending { get; private set; }
    public DateTimeOffset? ParkedSince { get; private set; }

    /// <summary>When the newest feed was read. One that VATSIM had not made anew does not count.</summary>
    public DateTimeOffset? FeedAt => _feedAt;

    public bool Fresh(DateTimeOffset now) => _feedAt is { } at && now - at <= FreshFor;
    public bool OnlineNow(DateTimeOffset now) => Fresh(now) && _pilot is not null;
    public string? NetworkCallsign => _pilot?.Callsign;
    public IReadOnlyList<NetworkController> Controllers => _controllers;
    /// <summary>The plan on the pilot's connection, by the last feed.</summary>
    public Filing? OwnPlan => _pilot?.Plan;
    /// <summary>The squawk last assigned to the pilot; null for none.</summary>
    public string? AssignedSquawk => _pilot?.AssignedTransponder is { Length: 4 } code && code != "0000" ? code : null;
    /// <summary>A plan is filed under the pilot's ID and not attached to a connection.</summary>
    public bool Prefiled => _prefile is not null;

    /// <summary>Who has the plan's callsign, by the last feed. Another callsign than the plan's was not looked for.</summary>
    public CallsignUse Use(string? callsign, DateTimeOffset now)
    {
        if (callsign is null || !Fresh(now)) return CallsignUse.CantTell;
        if (callsign.Equals(_pilot?.Callsign, StringComparison.OrdinalIgnoreCase)) return CallsignUse.Own;
        return !callsign.Equals(_others.Callsign, StringComparison.OrdinalIgnoreCase) ? CallsignUse.CantTell
            : _others.Taken ? CallsignUse.Taken : CallsignUse.Free;
    }

    public static string TakenWords(string callsign) => $"{callsign} is already online, flown by someone else";

    public void CheckAgain() => CheckPending = true;

    /// <summary>A feed received since then, and still fresh.</summary>
    public bool ReadSince(DateTimeOffset since, DateTimeOffset now) => Fresh(now) && _feedAt >= since;

    /// <summary>
    /// A plan of the pilot's that already stands on VATSIM for this plan's airports and is no filing made after it: a
    /// prefile not newer than the plan, or any plan on their connection. Filing over it could replace it.
    /// </summary>
    public Filing? StandingFor(PlanSummary plan)
    {
        if (FiledFor(plan) is not null) return null;
        bool Same(Filing? f) => f is not null
            && string.Equals(f.Departure?.Trim(), plan.Origin.Icao, StringComparison.OrdinalIgnoreCase)
            && string.Equals(f.Arrival?.Trim(), plan.Destination.Icao, StringComparison.OrdinalIgnoreCase);
        if (Same(_prefile) && !(_prefile!.FiledAt > plan.MadeAt)) return _prefile;
        return Same(_pilot?.Plan) ? _pilot!.Plan : null;
    }

    /// <summary>Parked with engines off counts from the first moment it was seen.</summary>
    public void Parked(bool parked, DateTimeOffset at) => ParkedSince = parked ? ParkedSince ?? at : null;

    /// <summary>
    /// The one rule for what happens to held data when the saved ID changes. A finished flight never changes. Otherwise
    /// the binding becomes the ID saved (null when none is known), and the data is dropped only when a known ID is
    /// replaced directly by a different known one. True when something was dropped.
    /// </summary>
    public bool Bind(VatsimId? id, bool finished)
    {
        if (finished) return false;
        var was = _forId;
        _forId = id?.Value;
        if (was is null || id is null || was == id.Value) return false;
        (_pilot, _prefile, _members, Filed) = (null, null, [], null);
        (_feedAt, _feedStamp, _seenAt, _connectedAt, _disconnectedAt, _connectedAs) = (null, null, null, null, null, null);
        (_planAttached, _absent, CheckPending) = (false, false, false);
        return true;
    }

    /// <summary>The held data was read for this ID.</summary>
    public bool BoundTo(VatsimId id) => _forId == id.Value;

    /// <summary>
    /// The connection held is this member's own. Stricter than <see cref="BoundTo"/>: an ID removed and another saved
    /// binds the held data to the new one until the next read.
    /// </summary>
    public bool ConnectionOf(VatsimId id) => _pilot?.Cid == id.Value;

    public void Apply(NetworkAnswer answer, VatsimId id, PlanSummary? plan, DateTimeOffset now)
    {
        switch (answer.Feed)
        {
            case VatsimRead<NetworkFeed>.Got got:
                (_why, _held) = (null, null);
                // A feed whose stamp stands still ages, whatever it holds.
                if (got.Value.UpdatedAt is { } stamp && stamp == _feedStamp) break;
                (_feedAt, _feedStamp) = (got.ReceivedAt, got.Value.UpdatedAt);
                _pilot = got.Value.Pilots.FirstOrDefault(p => p.Cid == id.Value);
                _absent = _pilot is null;
                _prefile = got.Value.Prefiles.FirstOrDefault(p => p.Cid == id.Value)?.Plan;
                _others = (plan?.Callsign, got.Value.Pilots.Any(p => p.Cid != id.Value && p.Callsign.Equals(plan?.Callsign, StringComparison.OrdinalIgnoreCase)));
                _controllers = got.Value.Controllers;
                if (_pilot is not null)
                {
                    (_connectedAt, _disconnectedAt) = (_connectedAt ?? now, null);
                    (_connectedAs, _planAttached) = (_pilot.Callsign, _pilot.Plan is not null);
                }
                else if (_connectedAt is not null) _disconnectedAt ??= now;
                break;
            case VatsimRead<NetworkFeed>.NoAnswer no:
                (_why, _held) = (no.Why, no.Held);
                break;
        }
        if (answer.Atis is VatsimRead<AtisList>.Got atis)
        {
            FollowLetters(atis.Value.Stations, now);
            (_atis, _atisAt) = (atis.Value.Stations, atis.ReceivedAt);
        }
        if (answer.Filings is { } filings)
        {
            CheckPending = false;
            if (filings is VatsimRead<FilingList>.Got list) _members = list.Value.Filings;
        }
        Take(plan, now);
    }

    /// <summary>For so long after a new ATIS letter the one before it is told.</summary>
    private static readonly TimeSpan NewLetter = TimeSpan.FromMinutes(10);
    private readonly Dictionary<string, (string Was, DateTimeOffset At)> _letters = new(StringComparer.OrdinalIgnoreCase);

    private void FollowLetters(IReadOnlyList<NetworkAtis> stations, DateTimeOffset now)
    {
        foreach (var was in _atis)
            if (was.Letter is { } letter && stations.FirstOrDefault(a => a.Callsign.Equals(was.Callsign, StringComparison.OrdinalIgnoreCase)) is { Letter: { } next }
                && next != letter) _letters[was.Callsign] = (letter, now);
    }

    private NetworkAtis? Station(string icao, bool departing)
    {
        NetworkAtis? By(string callsign) => _atis.FirstOrDefault(a => a.Callsign.Equals(callsign, StringComparison.OrdinalIgnoreCase));
        return By($"{icao}_{(departing ? "D" : "A")}_ATIS") ?? By($"{icao}_ATIS");
    }

    /// <summary>The ATIS of an airport with its words, for the weather.</summary>
    public Weather.AtisFound AtisText(string icao, bool departing, DateTimeOffset now)
    {
        if (_atisAt is not { } at || now - at > FreshFor) return new(false, null, null, null, _atisAt);
        return Station(icao, departing) is not { } station ? new(true, null, null, null, at)
            : new(true, Short(station.Letter), _letters.TryGetValue(station.Callsign, out var was) && now - was.At <= NewLetter ? was.Was : null, station.Text, at);
    }

    /// <summary>A letter from outside: one or two, as it is drawn.</summary>
    private static string? Short(string? letter) => letter is null ? null : letter.Length <= 2 ? letter : letter[..2];

    private static string Content(Filing f) => string.Join('|', new[] { f.Departure, f.Arrival, f.Alternate, f.Altitude, f.Aircraft, f.Route }
        .Select(x => x?.Trim().ToUpperInvariant() ?? ""));

    /// <summary>
    /// The filing held, unless it is not newer than the plan: that one was filed for the plan this one replaced, so it
    /// counts for nothing.
    /// </summary>
    public Filing? FiledFor(PlanSummary? plan) => plan is null || Filed?.FiledAt > plan.MadeAt ? Filed : null;

    /// <summary>The newest filing made after the plan; the same content filed twice keeps the earlier time.</summary>
    private void Take(PlanSummary? plan, DateTimeOffset now)
    {
        if (plan is null) return;
        var held = FiledFor(plan);
        // The connected entry's plan carries the callsign connected with, which is what the filed one is checked against.
        // Its time is the last position update, not the filing, so it only corrects a filing already taken.
        var connected = held is not null && _pilot?.Plan is { } own ? own with { Callsign = null } : null;
        var after = _members.Append(_prefile).Append(connected)
            .Where(f => f?.FiledAt > plan.MadeAt).Select(f => f!).OrderBy(f => f.FiledAt).ToList();
        if (after.Count == 0) return;
        var newest = after[^1];
        var first = after.Count - 1;
        while (first > 0 && Content(after[first - 1]) == Content(newest)) first--;
        var taken = after[first] with
        {
            Callsign = after.Skip(first).Select(f => f.Callsign).LastOrDefault(c => c is not null) ?? held?.Callsign,
        };
        // An older one read again never replaces what was taken.
        if (held is not null && (taken.FiledAt < held.FiledAt || Content(held) == Content(taken) && taken.Callsign == held.Callsign && taken.FiledAt == held.FiledAt)) return;
        if (held is null || Content(held) != Content(taken)) _seenAt = now;
        else taken = taken with { FiledAt = held.FiledAt };
        Filed = taken;
    }

    private static string Time(DateTimeOffset? at) => at is { } t ? $"{t.UtcDateTime:HH:mm}Z" : "";

    private static string Named(string field) => field == "level" ? "level" : field == "aircraft" ? "aircraft" : field;

    /// <summary>The filing check. Absent once the pilot passed over the filing, and before there is a plan.</summary>
    public CheckView? FilingCheck(PlanSummary? plan, bool skipped)
    {
        if (plan is null || skipped) return null;
        if (FiledFor(plan) is not { } filed) return new("filing", "waiting", "not filed yet");
        var verdict = FilingComparison.Judge(plan, filed);
        return verdict.State switch
        {
            "matches" => new("filing", "matches", $"filed {Time(filed.FiledAt)}"),
            "differs" => new("filing", "differs", string.Join(", ",
                verdict.Differences.Select(d => $"{Named(d.Field)} filed {d.Filed}, plan {d.Planned}"))),
            _ => new("filing", "cantTell", $"Can't tell: the {string.Join(" and ", verdict.CantTell)} can't be compared"),
        };
    }

    private string? Expected(PlanSummary plan) => FiledFor(plan)?.Callsign ?? plan.Callsign;

    /// <summary>The callsign on the network against the filed one, and that a plan is attached.</summary>
    /// <param name="now">Given, another pilot's use of the callsign is told before this one connects. Never for a check that is stored.</param>
    public CheckView? CallsignCheck(PlanSummary? plan, bool connectSkipped, DateTimeOffset? now = null)
    {
        if (plan is null) return null;
        CheckView? Before() => connectSkipped ? null
            : now is { } at && Use(plan.Callsign, at) == CallsignUse.Taken ? new("callsign", "differs", TakenWords(plan.Callsign!))
            : new("callsign", "waiting", "once connected");
        // A fresh feed without the pilot says they are not connected, whatever was seen earlier. The checks are frozen at
        // off blocks, so this answer is the one stored.
        if (_absent || _connectedAs is null) return Before();
        if (Expected(plan) is not { } expected) return new("callsign", "cantTell", "Can't tell: no callsign to compare with");
        if (!_connectedAs.Equals(expected, StringComparison.OrdinalIgnoreCase))
            return new("callsign", "differs", $"{_connectedAs} on VATSIM, {(FiledFor(plan)?.Callsign is null ? "planned" : "filed")} {expected}");
        return _planAttached ? new("callsign", "matches", _connectedAs) : new("callsign", "differs", $"{_connectedAs} on VATSIM with no flight plan");
    }

    private sealed record Compared(
        string Field, string? A, string SourceA, DateTimeOffset? ReadAtA, string? B, string SourceB, DateTimeOffset? ReadAtB);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>What a network check set side by side, for the record; null for another check.</summary>
    public string? ComparedFor(string check, PlanSummary plan, DateTimeOffset planReadAt)
    {
        Compared Pair(string field, string? a, string? b, DateTimeOffset? readAtA) =>
            new(field, a, "VATSIM", readAtA, b, "SimBrief", planReadAt);
        var filed = FiledFor(plan);
        Compared[]? pairs = check switch
        {
            "filing" =>
            [
                Pair("departure", filed?.Departure, plan.Origin.Icao, _seenAt), Pair("arrival", filed?.Arrival, plan.Destination.Icao, _seenAt),
                Pair("alternate", filed?.Alternate, plan.Alternate, _seenAt),
                Pair("level", filed?.Altitude, plan.InitialAltitudeFt?.ToString(CultureInfo.InvariantCulture), _seenAt),
                Pair("aircraft", filed?.Aircraft, plan.AircraftIcao, _seenAt), Pair("route", filed?.Route, plan.Route, _seenAt),
            ],
            "callsign" => [new("callsign", _connectedAs, "VATSIM", _feedAt, Expected(plan),
                filed?.Callsign is null ? "SimBrief" : "VATSIM filing", filed?.Callsign is null ? planReadAt : _seenAt)],
            _ => null,
        };
        return pairs is null ? null : JsonSerializer.Serialize(pairs, Json);
    }

    private sealed record FilingDetail(
        string? Callsign, string? Departure, string? Arrival, string? Alternate, string? Level, string? Aircraft, string? Route);
    private sealed record CallsignDetail(string? Callsign, bool PlanAttached);

    /// <summary>The callsign a flight's records say it was connected with, or null.</summary>
    public static string? ConnectedAs(IReadOnlyList<ExternalRecord> records)
    {
        foreach (var record in records.Where(r => r.Kind == "vatsimConnected"))
            try
            {
                if (JsonSerializer.Deserialize<CallsignDetail>(record.Detail, Json)?.Callsign is { } callsign) return callsign;
            }
            catch (JsonException) { }
        return null;
    }

    /// <summary>The times the record keeps. The pilot's ID and the remarks are in none.</summary>
    public IReadOnlyList<ExternalRecord> Records()
    {
        List<ExternalRecord> records = [];
        if (Filed is { FiledAt: { } filed } f)
            records.Add(new("vatsimFiling", filed, "VATSIM", _seenAt ?? filed, false, JsonSerializer.Serialize(
                new FilingDetail(f.Callsign, f.Departure, f.Arrival, f.Alternate, f.Altitude, f.Aircraft, f.Route), Json)));
        var callsign = JsonSerializer.Serialize(new CallsignDetail(_connectedAs, _planAttached), Json);
        if (_connectedAt is { } connected) records.Add(new("vatsimConnected", connected, "VATSIM", connected, false, callsign));
        if (_disconnectedAt is { } gone) records.Add(new("vatsimDisconnected", gone, "VATSIM", gone, false, callsign));
        return records;
    }

    /// <summary>Takes up what the file kept. The feed is not kept: the badge waits for a fresh one.</summary>
    public void Restore(IReadOnlyList<ExternalRecord> records)
    {
        // Taken before the loop: the connected row sets _connectedAt itself.
        var seenConnection = _connectedAt is not null;
        foreach (var record in records)
        {
            try
            {
                switch (record.Kind)
                {
                    case "vatsimFiling" when JsonSerializer.Deserialize<FilingDetail>(record.Detail, Json) is { } f:
                        // This run may have read since (a read-back tried again): the file fills only what is missing.
                        if (Filed is not null) break;
                        Filed = new(f.Callsign, f.Departure, f.Arrival, f.Alternate, f.Level, f.Aircraft, f.Route, record.At);
                        _seenAt = record.FetchedAt;
                        break;
                    case "vatsimConnected" when JsonSerializer.Deserialize<CallsignDetail>(record.Detail, Json) is { } c:
                        // The file's connect time is the earlier one; its callsign only when this run saw no connection.
                        if (_connectedAt is null) (_connectedAs, _planAttached) = (c.Callsign, c.PlanAttached);
                        _connectedAt = record.At;
                        break;
                    case "vatsimDisconnected" when _disconnectedAt is null && !seenConnection:
                        _disconnectedAt = record.At;
                        break;
                }
            }
            catch (JsonException) { }
        }
    }

    private static readonly (string Suffix, string Name)[] Positions =
        [("_TWR", "Tower"), ("_APP", "Approach"), ("_GND", "Ground"), ("_DEL", "Delivery"), ("_DEP", "Departure")];

    private IReadOnlyList<OnlineView> Online(string icao) => _controllers
        .Where(c => c.Callsign.StartsWith(icao + "_", StringComparison.OrdinalIgnoreCase)
            && !c.Callsign.EndsWith("_ATIS", StringComparison.OrdinalIgnoreCase))
        .Select(c => new OnlineView(
            Positions.FirstOrDefault(p => c.Callsign.EndsWith(p.Suffix, StringComparison.OrdinalIgnoreCase)) is { Name: { } name }
                ? $"{icao} {name}" : c.Callsign, c.Frequency))
        .ToList();

    private AtisView Atis(string icao, bool departing, DateTimeOffset now)
    {
        if (_atisAt is not { } at || now - at > FreshFor) return new("cantTell", null, [], [], _atisAt);
        if (Station(icao, departing) is not { } station) return new("none", null, [], [], at);
        var runways = AtisRunway.Read(station.Text);
        return new("online", station.Letter, runways.Landing, runways.Departure, at);
    }

    private AirportNetworkView Airport(string icao, bool departing, string? planned, DateTimeOffset now)
    {
        var atis = Atis(icao, departing, now);
        var runways = departing ? atis.Departure : atis.Landing;
        return new(icao, atis, Fresh(now) ? Online(icao) : null, planned,
            planned is null || runways.Count == 0 ? null : runways.Contains(planned));
    }

    private string Why() => _why switch
    {
        NoAnswerReason.Timeout => "VATSIM didn't answer in time.",
        NoAnswerReason.Refused => _held?.Words ?? "VATSIM refused the read.",
        NoAnswerReason.BadAnswer => "VATSIM answered with something wayPoint can't read.",
        NoAnswerReason.Unreachable => "VATSIM can't be reached.",
        _ => "No fresh answer from VATSIM.",
    };

    /// <param name="closed">Done was pressed: nothing is read any more, so nothing is said about now.</param>
    public NetworkView View(
        PlanSummary? plan, StartInfo start, string? filingAsk, bool briefing, bool closed, ConnectOffer offer, DateTimeOffset now)
    {
        var fresh = !closed && Fresh(now);
        var filed = FiledFor(plan);
        var verdict = plan is null || filed is null ? null : FilingComparison.Judge(plan, filed);
        var filing = new FilingView(
            filingAsk == "skipped" ? "skipped" : filed is null ? "none" : "seen", FilingAddress.Parse(plan?.FilingLink) is not null,
            CheckPending, filed?.FiledAt, filed is null ? null : _seenAt, filed?.Callsign, verdict?.Differences ?? [],
            verdict is not null && verdict.CantTell.Count == 0 && verdict.Differences.All(d => d.Field == "level"));
        var destination = plan?.Destination.Icao ?? start.To;
        return new(
            !fresh ? "unknown" : _pilot is null ? "notConnected" : "online", fresh ? null : Why(), _feedAt, fresh ? _pilot?.Callsign : null,
            filing, offer,
            fresh && _pilot is { } p
                ? new(p.AssignedTransponder is { } code && code.Trim('0').Length > 0 ? code : null, p.Transponder) : null,
            Airport(plan?.Origin.Icao ?? start.From, true, plan?.OriginRunway, closed ? DateTimeOffset.MaxValue : now),
            destination is null ? null : Airport(destination, false, plan?.DestinationRunway, closed ? DateTimeOffset.MaxValue : now),
            briefing);
    }
}
