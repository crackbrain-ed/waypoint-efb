using WayPoint.Core.Stages;

namespace WayPoint.Core.Sim;

/// <summary>What is asked for in one request, in the order it is asked. The first gives the counts of the others.</summary>
public enum AirportPart { Head, Runways, Stands, Points, Paths, Names }

/// <param name="Ident">Null asks which airports are near the aircraft.</param>
public sealed record AirportAsk(uint Request, AirportPart Part, string? Ident);

/// <summary>
/// Decides what is asked about the airport the aircraft stands on, one request at a time, and puts the answers together.
/// It lives as long as one connection to the sim and only thinks: the link asks.
/// </summary>
public sealed class AirportReader(Action<string>? log = null)
{
    private const double NearKm = 8, HoldsM = 500, MetresPerDegree = 111_319.5;
    private const int Nearest = 3, Kept = 2, Tries = 3;
    private static readonly double UnderKt = new StageRules().RollOutKt;
    private static readonly TimeSpan BetweenLooks = TimeSpan.FromSeconds(60), Limit = TimeSpan.FromSeconds(20);
    /// <summary>The most rows of each part. Checked before room is made for them.</summary>
    private static readonly int[] Most = [1, 40, 3_000, 20_000, 30_000, 3_000];
    private static readonly Type[] RowOf = [typeof(AirportHead), typeof(AirportRunway), typeof(AirportStand), typeof(TaxiPoint), typeof(TaxiPath), typeof(string)];

    private sealed class Reading(AirportNear airport)
    {
        public AirportNear Airport => airport;
        public AirportPart Part { get; set; }
        /// <summary>By part, then by the sim's own index.</summary>
        public object?[][] Rows { get; set; } = [new object?[1]];
        /// <summary>Why it can't be whole. Told at its end, so that nothing else is asked while its rows still come.</summary>
        public string? Wrong { get; set; }
    }

    private readonly List<AirportNear> _found = [], _queue = [];
    /// <summary>Asked for already. One is asked again only when it had no end, up to <see cref="Tries"/> times.</summary>
    private readonly Dictionary<string, (AirportNear Airport, int Times)> _tried = [];
    /// <summary>Read, but two others were nearer. By the map's own position, as the nearest are chosen.</summary>
    private readonly Dictionary<string, AirportNear> _pushedOut = [];
    private readonly HashSet<string> _logged = [];
    private Reading? _reading;
    private uint _request;
    /// <summary>An answer to <see cref="_request"/> is out: of the list while no airport is being read.</summary>
    private bool _waits, _may, _off;
    private (double Lat, double Lon) _here;
    private DateTimeOffset _since;
    private DateTimeOffset? _looked;

    /// <summary>All that is read and still counts, two at most. A new list with each change.</summary>
    public IReadOnlyList<AirportMap> Airports { get; private set; } = [];

    public void Sampled(SimSample sample)
    {
        _may = sample.OnGround == true && sample.GroundSpeedKt < UnderKt && sample is { Latitude: not null, Longitude: not null };
        if (!_may) Stop();
        if (sample is not { Latitude: { } lat, Longitude: { } lon }) return;
        _here = (lat, lon);
        if (!Airports.All(IsNear)) Airports = [.. Airports.Where(IsNear)];
        foreach (var (airport, _) in _tried.Values.Where(t => !IsNear(t.Airport)).ToList()) _tried.Remove(airport.Ident);
        _queue.RemoveAll(a => !IsNear(a));
        if (_reading is { } r && !IsNear(r.Airport)) End();
    }

    /// <summary>A flight load: what was read, and what is still on its way, is of another place.</summary>
    public void Forget()
    {
        // With an answer still on its way the next look waits for its minute, so that the sim never reads twice at once.
        if (!_waits) _looked = null;
        Stop();
        _tried.Clear();
        _pushedOut.Clear();
        _may = false;
        if (Airports.Count > 0) Airports = [];
    }

    /// <summary>This sim can't be asked: nothing more is, until the next connection.</summary>
    public void GiveUp()
    {
        Stop();
        _off = true;
    }

    /// <summary>What to ask now. Null while an answer is out, and whenever nothing may be asked or need be.</summary>
    public AirportAsk? Next(DateTimeOffset now)
    {
        // A clock that was set back must not hold anything up either.
        if ((_waits || _reading is not null) && (now - _since).Duration() >= Limit)
        {
            if (_reading is not null) NotRead("no end in time", again: true);
            Stop();
        }
        if (_off || !_may || _waits) return null;
        if (_reading is null)
        {
            _reading = _queue.Count > 0 ? new(_queue[0]) : null;
            if (_reading is { Airport.Ident: var ident })
            {
                _queue.RemoveAt(0);
                if (_pushedOut.Remove(ident)) _tried.Remove(ident);
            }
            else
            {
                if (_looked is { } last && (now - last).Duration() < BetweenLooks) return null;
                _looked = now;
                if (Airports.Any(Holds)) return null;
                _found.Clear();
            }
            _since = now;
        }
        _waits = true;
        return new(++_request, _reading?.Part ?? AirportPart.Head, _reading?.Airport.Ident);
    }

    public void Take(LinkAirport message)
    {
        if (message is LinkAirportRefused { Request: null })
        {
            if (!_off) log?.Invoke("The sim refused a field of the airports: none is read.");
            GiveUp();
        }
        // Late answers of a read that was given up carry its old number.
        if (!_waits || message.Request != _request) return;
        switch (message)
        {
            case LinkAirports m when _reading is null:
                _found.AddRange(m.Near.Where(a => a.Ident.Length > 0 && IsNear(a) && (_tried.GetValueOrDefault(a.Ident).Times < Tries || CountsAgain(a.Ident))));
                if (!m.Last) break;
                _waits = false;
                _queue.AddRange(_found.DistinctBy(a => a.Ident).OrderBy(a => _tried.GetValueOrDefault(a.Ident).Times).ThenBy(a => Away(a.Latitude, a.Longitude)).Take(Nearest));
                break;
            // Every part brings the airport's own row again: only the first counts. It is in no list, so its index says nothing.
            case LinkAirportRow m when _reading is { } r && m.Row.GetType() == RowOf[(int)r.Part]:
                var (rows, index) = (r.Rows[(int)r.Part], r.Part == AirportPart.Head ? 0 : m.Index);
                if (index < rows.Length) rows[index] = m.Row;
                else r.Wrong = "a row too many";
                break;
            case LinkAirportEnd when _reading is { } r:
                _waits = false;
                Ended(r);
                break;
            case LinkAirportRefused:
                if (_reading is not null) NotRead("refused");
                End();
                break;
        }
    }

    private void Ended(Reading r)
    {
        if (r.Wrong is null && Array.IndexOf(r.Rows[(int)r.Part], null) >= 0) r.Wrong = "a row is missing";
        if (r.Wrong is { } wrong) { NotRead(wrong); return; }
        var head = (AirportHead)r.Rows[0][0]!;
        if (r.Part == AirportPart.Head)
        {
            int[] counts = [1, head.Runways, head.Stands, head.Points, head.Paths, head.Names];
            if (counts.Where((count, part) => count < 0 || count > Most[part]).Any()) { NotRead("too many rows"); return; }
            if (head.Runways + head.Stands + head.Paths == 0) { Done(null); return; }
            r.Rows = [r.Rows[0], .. counts.Skip(1).Select(count => new object?[count])];
        }
        do r.Part++;
        while (r.Part <= AirportPart.Names && r.Rows[(int)r.Part].Length == 0);
        if (r.Part <= AirportPart.Names) return;

        var map = new AirportMap(r.Airport.Ident, head.Latitude, head.Longitude, All<AirportRunway>(AirportPart.Runways), All<AirportStand>(AirportPart.Stands),
            All<TaxiPoint>(AirportPart.Points), All<TaxiPath>(AirportPart.Paths), All<string>(AirportPart.Names));
        var all = Airports.Append(map).OrderByDescending(Holds).ThenBy(a => Away(a.Latitude, a.Longitude)).ToList();
        Airports = [.. all.Take(Kept)];
        foreach (var gone in all.Skip(Kept)) _pushedOut[gone.Ident] = new(gone.Ident, gone.Latitude, gone.Longitude);
        if (Holds(map)) _queue.Clear();
        Done($"Read the airport {map.Ident}: {map.Runways.Count} runways, {map.Stands.Count} stands, {map.Points.Count} points, {map.Paths.Count} paths, {map.Names.Count} names.");

        T[] All<T>(AirportPart part) => [.. r.Rows[(int)part].Cast<T>()];
    }

    private void NotRead(string why, bool again = false) => Done($"The airport {_reading!.Airport.Ident} was not read: {why}.", again);

    /// <param name="line">For the log, once for each airport.</param>
    private void Done(string? line, bool again = false)
    {
        var airport = _reading!.Airport;
        var times = again ? _tried.GetValueOrDefault(airport.Ident).Times + 1 : Tries;
        _tried[airport.Ident] = (airport, times);
        End();
        if (line is not null && times >= Tries && _logged.Add(airport.Ident)) log?.Invoke(line);
    }

    private void End() => (_reading, _waits) = (null, false);

    private void Stop()
    {
        End();
        _queue.Clear();
    }

    /// <summary>Only when nearer than all that are kept: it then stays, so that none are read in turn.</summary>
    private bool CountsAgain(string ident) => _pushedOut.TryGetValue(ident, out var gone) && IsNear(gone)
        && Airports.All(a => Away(gone.Latitude, gone.Longitude) < Away(a.Latitude, a.Longitude));

    private double Away(double lat, double lon) => Geo.DistanceNm(_here.Lat, _here.Lon, lat, lon) * 1.852;
    private bool IsNear(AirportNear airport) => Away(airport.Latitude, airport.Longitude) <= NearKm;
    private bool IsNear(AirportMap map) => Away(map.Latitude, map.Longitude) <= NearKm;

    /// <summary>The aircraft is among its stands, taxi points and runways. Only to know whether another airport is to be looked for.</summary>
    private bool Holds(AirportMap map)
    {
        var east = Math.IEEERemainder(_here.Lon - map.Longitude, 360) * MetresPerDegree * Math.Cos(map.Latitude * Math.PI / 180);
        var north = (_here.Lat - map.Latitude) * MetresPerDegree;
        bool At(double e, double n) => (e - east) * (e - east) + (n - north) * (n - north) <= HoldsM * HoldsM;
        return map.Stands.Any(s => At(s.EastM, s.NorthM)) || map.Points.Any(p => At(p.EastM, p.NorthM))
            || map.Runways.Any(r => Away(r.Latitude, r.Longitude) * 1000 <= r.LengthM / 2);
    }
}
