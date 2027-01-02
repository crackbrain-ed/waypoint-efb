using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Network;

/// <summary>Who has a callsign on the network: nobody, another pilot, this one, or it can't be told.</summary>
public enum CallsignUse { Free, Taken, Own, CantTell }

/// <summary>The network of one flight.</summary>
/// <param name="Id">Its plugin's, which the kinds of the flight's stored rows begin with.</param>
/// <param name="Name">As it is said to the pilot and stored as the source.</param>
/// <param name="ReadEvery">How often its feed is read.</param>
public sealed record FlownNetwork(string Id, string Name, TimeSpan ReadEvery);

/// <summary>
/// What one flight knows of the network, and what follows from it: the badge, the filing, its two checks and what
/// the airports' ATIS say. Pure: no IO, no clock. The asks are <see cref="PlanFlow"/>'s.
/// </summary>
/// <param name="on">The network it is flown on.</param>
/// <param name="planner">What the record calls the plan's own values.</param>
public sealed class NetworkFlow(string flightId, FlownNetwork on, string planner)
{
    /// <summary>A feed or ATIS list older than four rounds says nothing. Placeholder value.</summary>
    public TimeSpan FreshFor { get; } = 4 * on.ReadEvery;

    private DateTimeOffset? _feedAt, _feedStamp, _atisAt;
    private NoAnswerReason? _why;
    private Outside.OutsideHold? _held;
    private NetworkPilot? _pilot;
    private Filing? _prefile;
    private IReadOnlyList<NetworkStation> _controllers = [];
    private IReadOnlyList<NetworkAtis> _atis = [];
    private IReadOnlyList<Filing> _members = [];
    private DateTimeOffset? _seenAt, _connectedAt, _disconnectedAt;
    private bool _corrected;
    private string? _connectedAs;
    private bool _planAttached;
    /// <summary>The airports of the attached plan, as the network told them; null when a file of before did not keep them.</summary>
    private (string? From, string? To)? _attached;
    /// <summary>The network doesn't tell a pilot's filed plans: that none was seen says nothing.</summary>
    private bool _filingsUntold;
    /// <summary>The network gives no ATIS at all: a list that is not there is no failed read.</summary>
    private bool _atisUntold;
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

    /// <summary>When the newest feed was read. One that the network had not made anew does not count.</summary>
    public DateTimeOffset? FeedAt => _feedAt;

    public bool Fresh(DateTimeOffset now) => _feedAt is { } at && now - at <= FreshFor;
    public bool OnlineNow(DateTimeOffset now) => Fresh(now) && _pilot is not null;
    public string? NetworkCallsign => _pilot?.Callsign;
    /// <summary>What the pilot's own connection sends; null where that is not told.</summary>
    public string? Transponder => _pilot?.Transponder;
    /// <summary>The ATC online by the last feed, and whether it is known where they are.</summary>
    public IReadOnlyList<Station> Atc { get; private set; } = [];
    public PlacesTold Places { get; private set; }
    /// <summary>Where it can be told that nobody is online, by the last feed.</summary>
    public IReadOnlyList<Outline> Areas { get; private set; } = [];
    /// <summary>The plan on the pilot's connection, by the last feed.</summary>
    public Filing? OwnPlan => _pilot?.Plan;
    /// <summary>When the pilot's connection began, by the network's clock.</summary>
    public DateTimeOffset? OwnSince => _pilot?.Since;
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

    /// <summary>The newest filing is another flight's, made after this plan. Filing now could replace it, so the pilot is asked.</summary>
    public FilingAt? Another(PlanSummary plan) => Newer(plan) is not { } filed || filed.CanBeOf(plan, Pressed) ? null
        : filed.SameAirports(plan) ? FilingAt.OtherFiling : FilingAt.CantTell;

    /// <summary>
    /// A plan of the pilot's that already stands on the network for this plan's airports and is no filing made after it: a
    /// prefile not newer than the plan, or any plan on their connection. Filing over it could replace it.
    /// </summary>
    public Filing? StandingFor(PlanSummary plan)
    {
        if (FiledFor(plan) is not null) return null;
        if (ForAirportsOf(plan, _prefile) && !(_prefile!.FiledAt > Since(plan))) return _prefile;
        return ForAirportsOf(plan, _pilot?.Plan) ? _pilot!.Plan : null;
    }

    /// <summary>The newest feed has this flight's own plan: filed ahead, or on the pilot's connection.</summary>
    public bool Shows(PlanSummary plan) => new[] { _prefile, _pilot?.Plan }.Any(f => ForAirportsOf(plan, f) && f!.CanBeOf(plan, Pressed));
    /// <summary>The newest list has this plan waiting under this callsign. One that reads otherwise is not it.</summary>
    public bool Holds(PlanSummary plan, string callsign) => ForAirportsOf(plan, _prefile) && _prefile!.CanBeOf(plan, Pressed)
        && callsign.Equals(_prefile.Callsign?.Trim(), StringComparison.OrdinalIgnoreCase) && FilingComparison.Judge(plan, _prefile).State != "differs";

    /// <summary>A plan of the pilot's that waits there and that no filing in flight may replace.</summary>
    public FilingAt? InTheWay(PlanSummary plan) => Another(plan) ?? (ForAirportsOf(plan, _prefile) ? FilingAt.OtherFiling : null);

    public bool WasOnline => _connectedAt is not null;

    private bool _missed;
    /// <summary>The stamp of the second fresh feed in a row with no plan and no connection of the pilot's; null otherwise.</summary>
    public DateTimeOffset? MissingAt { get; private set; }
    public void MissesAnew() => (_missed, MissingAt) = (false, null);

    private void LookForPlan(NetworkRead<NetworkFeed> read, DateTimeOffset? before, DateTimeOffset now)
    {
        // Another plan of theirs there is the check's to tell: this one may have been changed.
        if (read is NetworkRead<NetworkFeed>.Got { Value: { PlansWhole: true, UpdatedAt: { } stamp } } && !(stamp <= before)
            && (now - stamp).Duration() <= FreshFor && _pilot is null && _prefile is null) (_missed, MissingAt) = (true, _missed ? stamp : null);
        else MissesAnew();
    }

    /// <summary>When the flight's filing was gone from the network: none made before counts, until the network shows it again.</summary>
    public DateTimeOffset? GoneAt { get; set; }
    private bool Gone(Filing? f) => f?.FiledAt <= GoneAt;

    private static bool ForAirportsOf(PlanSummary plan, Filing? f) => f is not null
        && string.Equals(f.Departure?.Trim(), plan.Origin.Icao, StringComparison.OrdinalIgnoreCase)
        && string.Equals(f.Arrival?.Trim(), plan.Destination.Icao, StringComparison.OrdinalIgnoreCase);

    /// <summary>The pilot is connected with a plan that is not known to be for this plan's airports: controllers work with it, so none is filed over it.</summary>
    public bool OnAnotherPlan(PlanSummary plan) => _pilot?.Plan is { } held && !ForAirportsOf(plan, held);

    /// <summary>Parked with engines off counts from the first moment it was seen.</summary>
    public void Parked(bool parked, DateTimeOffset at) => ParkedSince = parked ? ParkedSince ?? at : null;

    /// <summary>
    /// The one rule for what happens to held data when the saved ID changes. A finished flight never changes. Otherwise
    /// the binding becomes the ID saved (null when none is known), and the data is dropped only when a known ID is
    /// replaced directly by a different known one. True when something was dropped.
    /// </summary>
    public bool Bind(MemberId? id, bool finished)
    {
        if (finished) return false;
        var was = _forId;
        _forId = id?.Value;
        if (was is null || id is null || was == id.Value) return false;
        (_pilot, _prefile, _members, Filed) = (null, null, [], null);
        (_feedAt, _feedStamp, _seenAt, _connectedAt, _disconnectedAt, _connectedAs) = (null, null, null, null, null, null);
        (_planAttached, _attached, _absent, CheckPending) = (false, default, false, false);
        MissesAnew();
        return true;
    }

    /// <summary>The held data was read for this ID.</summary>
    public bool BoundTo(MemberId id) => _forId == id.Value;

    /// <summary>
    /// The connection held is this member's own. Stricter than <see cref="BoundTo"/>: an ID removed and another saved
    /// binds the held data to the new one until the next read.
    /// </summary>
    public bool ConnectionOf(MemberId id) => _pilot?.Cid == id.Value;

    public void Apply(NetworkAnswer answer, MemberId id, PlanSummary? plan, DateTimeOffset now)
    {
        var before = _feedStamp;
        switch (answer.Feed)
        {
            case NetworkRead<NetworkFeed>.Got got:
                (_why, _held) = (null, null);
                // A feed whose stamp stands still ages, whatever it holds.
                if (got.Value.UpdatedAt is { } stamp && stamp == _feedStamp) break;
                (_feedAt, _feedStamp) = (got.ReceivedAt, got.Value.UpdatedAt);
                _pilot = got.Value.Pilots.FirstOrDefault(p => p.Cid == id.Value);
                _absent = _pilot is null;
                _prefile = got.Value.Prefiles.FirstOrDefault(p => p.Cid == id.Value)?.Plan;
                _others = (plan?.Callsign, got.Value.Pilots.Any(p => p.Cid != id.Value && p.Callsign.Equals(plan?.Callsign, StringComparison.OrdinalIgnoreCase)));
                (_controllers, Atc, Places, Areas) = (got.Value.Controllers, got.Value.Atc, got.Value.Places, got.Value.Areas);
                if (_pilot is not null)
                {
                    (_connectedAt, _disconnectedAt) = (_connectedAt ?? now, null);
                    (_connectedAs, _planAttached, _attached) = (_pilot.Callsign, _pilot.Plan is not null, (_pilot.Plan?.Departure, _pilot.Plan?.Arrival));
                }
                else if (_connectedAt is not null) _disconnectedAt ??= now;
                break;
            case NetworkRead<NetworkFeed>.NoAnswer no:
                (_why, _held) = (no.Why, no.Held);
                break;
        }
        if (answer.Feed is { } feed) LookForPlan(feed, before, now);
        if (answer.Atis is { } read) _atisUntold = read is NetworkRead<AtisList>.NoAnswer { Why: NoAnswerReason.NotGiven };
        if (answer.Atis is NetworkRead<AtisList>.Got atis)
        {
            FollowLetters(atis.Value.Stations, now);
            (_atis, _atisAt) = (atis.Value.Stations, atis.ReceivedAt);
        }
        if (answer.Filings is { } filings)
        {
            CheckPending = false;
            if (filings is NetworkRead<FilingList>.Got list) _members = list.Value.Filings;
            _filingsUntold = filings is NetworkRead<FilingList>.NoAnswer { Why: NoAnswerReason.NotGiven };
        }
        Take(plan, now);
    }

    /// <summary>For so long after a new ATIS letter the one before it is told.</summary>
    private static readonly TimeSpan NewLetter = TimeSpan.FromMinutes(10);
    private readonly Dictionary<string, (string Was, DateTimeOffset At)> _letters = new(StringComparer.OrdinalIgnoreCase);

    private void FollowLetters(IReadOnlyList<NetworkAtis> stations, DateTimeOffset now)
    {
        foreach (var was in _atis)
            if (was.Letter is { } letter && stations.FirstOrDefault(a => a.Station.Equals(was.Station, StringComparison.OrdinalIgnoreCase)) is { Letter: { } next }
                && next != letter) _letters[was.Station] = (letter, now);
    }

    private NetworkAtis? Station(string icao, bool departing)
    {
        NetworkAtis? By(AtisFor who) => _atis.FirstOrDefault(a => a.For == who && a.Airport.Equals(icao, StringComparison.OrdinalIgnoreCase));
        return By(departing ? AtisFor.Departure : AtisFor.Arrival) ?? By(AtisFor.Both);
    }

    /// <summary>The ATIS of an airport with its words, for the weather.</summary>
    public Weather.AtisFound AtisText(string icao, bool departing, DateTimeOffset now)
    {
        if (_atisAt is not { } at || now - at > FreshFor) return new(false, null, null, null, _atisAt) { NoneFrom = _atisUntold ? on.Name : null };
        return Station(icao, departing) is not { } station ? new(true, null, null, null, at)
            : new(true, Short(station.Letter), _letters.TryGetValue(station.Station, out var was) && now - was.At <= NewLetter ? was.Was : null, station.Text, at);
    }

    /// <summary>A letter from outside: one or two, as it is drawn.</summary>
    private static string? Short(string? letter) => letter is null ? null : letter.Length <= 2 ? letter : letter[..2];

    private static string Content(Filing f) => string.Join('|', new[] { f.Departure, f.Arrival, f.Alternate, f.Altitude, f.Aircraft, f.Route }
        .Select(x => x?.Trim().ToUpperInvariant() ?? ""));

    /// <summary>
    /// The filing held, unless it is not newer than the plan: that one was filed for the plan this one replaced, so it
    /// counts for nothing. Nor does one that can only be another flight's, until this flight's own was seen: from then on it is compared.
    /// </summary>
    public Filing? FiledFor(PlanSummary? plan) => plan is null || (Newer(plan) is { } filed && (Seen || filed.CanBeOf(plan, Pressed))) ? Filed : null;
    private Filing? Newer(PlanSummary plan) => Filed?.CountsFor(plan, Since(plan)) == true && !Gone(Filed) ? Filed : null;

    /// <summary>
    /// A filing of before the plan that the last feed shows and that is this plan's. Never after wayPoint's own press: that one is waited for.
    /// </summary>
    private Filing? Standing(PlanSummary plan, DateTimeOffset now)
    {
        if (Pressed || !Fresh(now)) return null;
        if (!Gone(_prefile) && _prefile?.Stands(plan, now) == true) return _prefile;
        // A connection doesn't tell when its plan was filed: the list does.
        return _pilot is not { Plan: { } own } ? null : _members.Where(f => !Gone(f) && f.Stands(plan, now))
            .Select(f => own with { Callsign = _pilot.Callsign, FiledAt = f.FiledAt }).Where(f => f.Stands(plan, now)).MaxBy(f => f.FiledAt);
    }

    /// <summary>wayPoint pressed for this flight's filing.</summary>
    public bool Pressed { get; set; }

    /// <summary>This flight's filing was seen on the network.</summary>
    public bool Seen { get; set; }

    /// <summary>A filing after this is the flight's, also when its plan was made later.</summary>
    public DateTimeOffset? FiledSince { get; set; }
    private DateTimeOffset Since(PlanSummary plan) => FiledSince is { } since && since < plan.MadeAt ? since : plan.MadeAt;

    /// <summary>The newest filing made after the plan; the same content filed twice keeps the earlier time.</summary>
    private void Take(PlanSummary? plan, DateTimeOffset now)
    {
        if (plan is null) return;
        var held = Newer(plan);
        // The connected entry's plan carries the callsign connected with, which is what the filed one is checked against.
        // Its time is the last position update, not the filing, so it only corrects a filing already taken.
        var connected = held is not null && _pilot?.Plan is { } own ? own with { Callsign = null } : null;
        var after = _members.Append(_prefile).Append(connected)
            .Where(f => f?.FiledAt > Since(plan) && !Gone(f)).Select(f => f!).OrderBy(f => f.FiledAt).ToList();
        if (after.Count == 0)
        {
            if (held is null && Standing(plan, now) is { } stands) (Filed, _seenAt, _corrected) = (stands with { StoodFor = plan.RequestId }, now, false);
            return;
        }
        var newest = after[^1];
        var first = after.Count - 1;
        while (first > 0 && Content(after[first - 1]) == Content(newest)) first--;
        var taken = after[first] with
        {
            Callsign = after.Skip(first).Select(f => f.Callsign).LastOrDefault(c => c is not null) ?? held?.Callsign,
            OffBlock = after.Skip(first).Select(f => f.OffBlock).LastOrDefault(o => o is not null) ?? (held is not null && Content(held) == Content(newest) ? held.OffBlock : null),
            // One place may tell that there is none where another says nothing of it.
            Alternate = after.Skip(first).Select(f => f.Alternate).LastOrDefault(a => a is not null)
                ?? (held is not null && Content(held) == Content(newest) ? held.Alternate : null),
        };
        var corrects = ReferenceEquals(after[first], connected);
        var told = connected is not null && Content(connected) == Content(taken);
        // An older one read again never replaces what was taken, nor does the filing itself what the connection corrected in it.
        if (held is not null && (taken.FiledAt < held.FiledAt || _corrected && !told && taken.FiledAt == held.FiledAt
            || Content(held) == Content(taken) && taken.Callsign == held.Callsign && taken.FiledAt == held.FiledAt
            && taken.Alternate == held.Alternate && taken.OffBlock == held.OffBlock)) return;
        var other = held is null || Content(held) != Content(taken);
        if (other) (_seenAt, _corrected) = (now, corrects);
        if (held is not null && (corrects || !other)) taken = taken with { FiledAt = held.FiledAt, StoodFor = held.StoodFor };
        Filed = taken;
    }

    private static string Time(DateTimeOffset? at) => at is { } t ? $"{t.UtcDateTime:HH:mm}Z" : "";

    private static string Named(string field) => field == "arrival" ? "destination" : field;

    /// <summary>The filing check. Absent once the pilot passed over the filing, and before there is a plan.</summary>
    /// <param name="ownWord">The pilot said it is filed: nothing is told until the network shows a filing to compare.</param>
    public CheckView? FilingCheck(PlanSummary? plan, bool skipped, bool ownWord = false)
    {
        if (plan is null || skipped) return null;
        if (FiledFor(plan) is not { } filed)
            return ownWord ? null : _filingsUntold ? new("filing", "cantTell", $"Not known: {on.Name} doesn't show what is filed") : new("filing", "waiting", "not filed yet");
        var verdict = FilingComparison.Judge(plan, filed);
        return verdict.State switch
        {
            "matches" => new("filing", "matches", $"filed {Time(filed.FiledAt)}"),
            "differs" => Differs("filing", verdict.Differences),
            _ => Untold("filing", verdict.CantTell),
        };
    }

    private static CheckView Differs(string check, IEnumerable<Difference> differences) =>
        new(check, "differs", string.Join(", ", differences.Select(d => $"{Named(d.Field)} filed {d.Filed}, plan {d.Planned}")));

    private static CheckView Untold(string check, IEnumerable<string> fields) => new(check, "cantTell", $"Not known: the {string.Join(" and ", fields.Select(Named))} can't be compared");

    private string? Expected(PlanSummary plan) => FiledFor(plan)?.Callsign ?? plan.Callsign;

    /// <summary>The callsign on the network against the filed one, and that a plan for this plan's airports is attached.</summary>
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
        if (Expected(plan) is not { } expected) return new("callsign", "cantTell", "Not known: no callsign to compare with");
        if (!_connectedAs.Equals(expected, StringComparison.OrdinalIgnoreCase))
            return new("callsign", "differs", $"{_connectedAs} on {on.Name}, {(FiledFor(plan)?.Callsign is null ? "planned" : "filed")} {expected}");
        if (!_planAttached) return new("callsign", "differs", $"{_connectedAs} on {on.Name} with no flight plan");
        if (_attached is not { } airports) return new("callsign", "matches", _connectedAs);
        var (differences, untold) = FilingComparison.Airports(plan, airports.From, airports.To);
        return differences.Count > 0 ? Differs("callsign", differences) : untold.Count > 0 ? Untold("callsign", untold) : new("callsign", "matches", _connectedAs);
    }

    private sealed record Compared(
        string Field, string? A, string SourceA, DateTimeOffset? ReadAtA, string? B, string SourceB, DateTimeOffset? ReadAtB);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>What a network check set side by side, for the record; null for another check.</summary>
    public string? ComparedFor(string check, PlanSummary plan, DateTimeOffset planReadAt)
    {
        Compared Pair(string field, string? a, string? b, DateTimeOffset? readAtA) =>
            new(field, a, on.Name, readAtA, b, planner, planReadAt);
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
            "callsign" => [new("callsign", _connectedAs, on.Name, _feedAt, Expected(plan),
                filed?.Callsign is null ? planner : $"{on.Name} flight plan", filed?.Callsign is null ? planReadAt : _seenAt)],
            _ => null,
        };
        return pairs is null ? null : JsonSerializer.Serialize(pairs, Json);
    }

    /// <summary>What the kinds of the rows end with, after the network's id, in the order they are kept in.</summary>
    internal static IReadOnlyList<string> RowEnds { get; } = [FilingRow, ConnectedRow, DisconnectedRow];

    /// <summary>The place of a row by what its kind ends with; -1 for a kind there is not.</summary>
    internal static int PlaceOf(string kind) => RowEnds.ToList().FindIndex(end => kind.EndsWith(end, StringComparison.Ordinal));

    /// <summary>The row says that the flight was connected, on whatever network it was flown.</summary>
    public static bool IsConnection(ExternalRecord row) => PlaceOf(row.Kind) == 1;

    /// <summary>What the kind of a row ends with, after the network's id.</summary>
    private const string FilingRow = "Filing", ConnectedRow = "Connected", DisconnectedRow = "Disconnected";

    /// <summary>The flight's records say that a connection to its network ended.</summary>
    public static bool Ended(IReadOnlyList<ExternalRecord> records) => records.Any(r => r.Kind.EndsWith(DisconnectedRow, StringComparison.Ordinal));

    private sealed record FilingDetail(
        string? Callsign, string? Departure, string? Arrival, string? Alternate, string? Level, string? Aircraft, string? Route)
    {
        /// <summary>The network did not tell it. A null without this, as wayPoint 1.0.12 and before wrote it, says that there is none.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool AlternateUntold { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? OffBlock { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? StoodFor { get; init; }
    }
    private sealed record CallsignDetail(string? Callsign, bool PlanAttached)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? From { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? To { get; init; }
        /// <summary>The network told neither. Both null without this: they were not kept, as wayPoint 1.0.21 and before wrote it.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool AirportsUntold { get; init; }
    }

    /// <summary>The callsign a flight's records say it was connected with, or null.</summary>
    public static string? ConnectedAs(IReadOnlyList<ExternalRecord> records)
    {
        foreach (var record in records.Where(r => r.Kind.EndsWith(ConnectedRow, StringComparison.Ordinal)))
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
            records.Add(new(on.Id + FilingRow, filed, on.Name, _seenAt ?? filed, false, JsonSerializer.Serialize(
                new FilingDetail(f.Callsign, f.Departure, f.Arrival, f.Alternate, f.Altitude, f.Aircraft, f.Route) { AlternateUntold = f.Alternate is null, OffBlock = f.OffBlock, StoodFor = f.StoodFor }, Json)));
        var callsign = JsonSerializer.Serialize(new CallsignDetail(_connectedAs, _planAttached) { From = _attached?.From, To = _attached?.To, AirportsUntold = _planAttached && _attached is (null, null) }, Json);
        if (_connectedAt is { } connected) records.Add(new(on.Id + ConnectedRow, connected, on.Name, connected, false, callsign));
        if (_disconnectedAt is { } gone) records.Add(new(on.Id + DisconnectedRow, gone, on.Name, gone, false, callsign));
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
                switch (record.Kind.StartsWith(on.Id, StringComparison.Ordinal) ? record.Kind[on.Id.Length..] : "")
                {
                    case FilingRow when JsonSerializer.Deserialize<FilingDetail>(record.Detail, Json) is { } f:
                        // This run may have read since (a read-back tried again): the file fills only what is missing.
                        if (Filed is not null) break;
                        Filed = new(f.Callsign, f.Departure, f.Arrival, f.Alternate ?? (f.AlternateUntold ? null : ""), f.Level, f.Aircraft, f.Route, record.At) { OffBlock = f.OffBlock, StoodFor = f.StoodFor };
                        _seenAt = record.FetchedAt;
                        break;
                    case ConnectedRow when JsonSerializer.Deserialize<CallsignDetail>(record.Detail, Json) is { } c:
                        // The file's connect time is the earlier one; its callsign only when this run saw no connection.
                        if (_connectedAt is null) (_connectedAs, _planAttached, _attached) = (c.Callsign, c.PlanAttached, c is { From: null, To: null, AirportsUntold: false } ? null : (c.From, c.To));
                        _connectedAt = record.At;
                        break;
                    case DisconnectedRow when _disconnectedAt is null && !seenConnection:
                        _disconnectedAt = record.At;
                        break;
                }
            }
            catch (JsonException) { }
        }
    }

    /// <summary>What a position at an airport is called; null for one that is not at an airport, and for a kind the network can't tell.</summary>
    private static string? Position(NetworkStationKind kind) => kind switch
    {
        NetworkStationKind.Tower => "Tower", NetworkStationKind.Approach => "Approach", NetworkStationKind.Ground => "Ground",
        NetworkStationKind.Delivery => "Delivery", NetworkStationKind.Departure => "Departure", _ => null,
    };

    private IReadOnlyList<OnlineView> Online(string icao) => _controllers
        .Where(c => icao.Equals(c.Airport, StringComparison.OrdinalIgnoreCase) && c.Kind != NetworkStationKind.Atis)
        .Select(c => new OnlineView(Position(c.Kind) is { } name ? $"{icao} {name}" : c.Name, c.Frequency))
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

    private (string Text, IReadOnlyList<string> Runways)? _departing;

    /// <summary>Those an ATIS online names for take-off; none where there is no such ATIS or no fresh answer. Asked every second, so a text is read once.</summary>
    public IReadOnlyList<string> DepartureRunways(string icao, DateTimeOffset now)
    {
        if (_atisAt is not { } at || now - at > FreshFor || Station(icao, true) is not { } station) return [];
        if (_departing is not { } read || read.Text != station.Text) _departing = read = (station.Text, AtisRunway.Read(station.Text).Departure);
        return read.Runways;
    }

    private string Why() => _why switch
    {
        NoAnswerReason.Timeout => $"{ClientNames.First(on.Name)} didn't answer.",
        NoAnswerReason.Refused => _held?.Words ?? $"{ClientNames.First(on.Name)} refused the read.",
        NoAnswerReason.BadAnswer => $"{ClientNames.First(on.Name)}'s answer was not read.",
        NoAnswerReason.Unreachable => $"No connection to {on.Name}.",
        _ => $"No fresh answer from {on.Name}.",
    };

    /// <param name="closed">Done was pressed: nothing is read any more, so nothing is said about now.</param>
    /// <param name="flown">The plan with the airport flown to, for the arrival alone: the filing is compared with the plan itself. Null: the plan.</param>
    public NetworkView View(
        PlanSummary? plan, StartInfo start, string? filingAsk, bool briefing, bool closed, ConnectOffer offer, DateTimeOffset now, PlanSummary? flown = null)
    {
        var fresh = !closed && Fresh(now);
        var filed = FiledFor(plan);
        var verdict = plan is null || filed is null ? null : FilingComparison.Judge(plan, filed);
        var filing = new FilingView(
            filingAsk == "skipped" ? "skipped" : filed is null ? "none" : "seen", false,
            CheckPending, filed?.FiledAt, filed is null ? null : _seenAt, filed?.Callsign, verdict?.Differences ?? [],
            verdict is not null && verdict.CantTell.Count == 0 && verdict.Differences.All(d => d.Field == "level"));
        flown ??= plan;
        var destination = flown?.Destination.Icao ?? start.To;
        return new(
            !fresh ? "unknown" : _pilot is null ? "notConnected" : "online", fresh ? null : Why(), _feedAt, fresh ? _pilot?.Callsign : null,
            filing, offer,
            fresh && _pilot is { } p
                ? new(p.AssignedTransponder is { } code && code.Trim('0').Length > 0 ? code : null, p.Transponder) : null,
            Airport(plan?.Origin.Icao ?? start.From, true, plan?.OriginRunway, closed ? DateTimeOffset.MaxValue : now),
            destination is null ? null : Airport(destination, false, flown?.DestinationRunway, closed ? DateTimeOffset.MaxValue : now),
            briefing);
    }
}
