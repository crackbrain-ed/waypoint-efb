using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Replay;

/// <summary>
/// An invented logbook for the fake source, so that Insights and the Logbook there have something to show. Each flight
/// is flown from the example fixtures, moved to its airports, so it is read by the same code as a real one.
/// </summary>
public static class ExampleLogbook
{
    public static readonly IReadOnlyList<string> Sets = ["full", "one"];

    private const string Steady = "example-flight-steady.jsonl";
    private const string Approach = "example-flight-approach.jsonl";

    // Where the example flight stands and when, in its own seconds: see the fixture.
    private const int Cut = 1450;
    private const double FixtureLat = -35, FixtureFromLon = -25, FixtureToLon = -20.965, FixtureRateFps = 2.5;
    private const int OffBlocksT = 190, TakeOffT = 470, TouchdownT = 2600, OnBlocksT = 2700, PauseSeconds = 60;
    private const double CruiseKt = 420, TopOfClimbSeconds = 735, TopOfDescentSeconds = 1230, LateSeconds = 240;

    private sealed record Ask(string Id, int From, int Minutes);

    private sealed record Line(
        int DaysBefore, int StartHour, string From, double[] FromAt, string To, double[] ToAt, string Type, string Title,
        string Registration, string Callsign, string? Scenario, string Approach, double? Rate, int CruiseMin, int Lead,
        List<Ask> Asks, List<string> Checks, string? Plan)
    {
        /// <summary>Where the flight really ended, when not at <see cref="To"/>.</summary>
        public double[]? EndsAt { get; init; }
        /// <summary>Minutes from Start at which a newer plan was read.</summary>
        public int? NewPlanAt { get; init; }
        public bool Incomplete { get; init; }
    }

    /// <summary>
    /// Writes the flights of <paramref name="set"/>, read from <c>logbook</c> beside the fixture. A flight already
    /// there is left as it is.
    /// </summary>
    /// <param name="declared">As <see cref="FixtureFlight.Parse"/> takes them.</param>
    public static void Seed(IFlightStore store, string fixturePath, string set, IReadOnlyList<DeclaredVariable> declared, Action<string>? log = null)
    {
        try
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(fixturePath))!;
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            var lines = File.ReadLines(Path.Combine(folder, "logbook", set + ".jsonl"))
                .Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => JsonSerializer.Deserialize<Line>(l, options)!).ToList();
            var plan = File.ReadAllText(Path.Combine(folder, "logbook", "plan.json"));
            var approach = HistoryFlights.Parse(Path.Combine(folder, Approach), declared);
            var steady = HistoryFlights.Parse(Path.Combine(folder, Steady), declared);
            for (var i = 0; i < lines.Count; i++)
            {
                var id = $"example-logbook-{i + 1:00}";
                if (store.Load(id) is null)
                    store.Save(Fly(id, i + 1, lines[i], lines[i].Approach == "steady" ? steady : approach, plan));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FixtureFormatException or StoreException)
        {
            log?.Invoke($"The example logbook could not be written: {e.Message}");
        }
    }

    private static FlightBatch Fly(string id, int number, Line line, FixtureFlight fixture, string planJson)
    {
        var day = fixture.StartUtc.UtcDateTime.Date.AddDays(-line.DaysBefore);
        var shift = new DateTimeOffset(day.AddHours(line.StartHour), TimeSpan.Zero) - fixture.StartUtc;
        var cut = fixture.StartUtc.AddSeconds(Cut);
        var departure = (Lat: line.FromAt[0] - FixtureLat, Lon: line.FromAt[1] - FixtureFromLon);
        var ends = line.EndsAt ?? line.ToAt;
        var arrival = (Lat: ends[0] - FixtureLat, Lon: ends[1] - FixtureToLon);

        var signals = fixture.Signals().ToList();
        var held = signals.OfType<SimSampled>().First().Sample;
        var there = signals.OfType<SimSampled>().Last(s => s.At <= cut).Sample;
        var (lat0, lon0) = (there.Latitude!.Value + departure.Lat, there.Longitude!.Value + departure.Lon);
        var (lat1, lon1) = (there.Latitude!.Value + arrival.Lat, there.Longitude!.Value + arrival.Lon);
        // Long enough that the cruise is never faster than an airliner: a jump would spoil the flight.
        var extra = Math.Ceiling(Math.Max(line.CruiseMin * 60, Geo.DistanceNm(lat0, lon0, lat1, lon1) / CruiseKt * 3600));

        IEnumerable<SimSignal> Moved()
        {
            var cruised = false;
            foreach (var signal in signals)
            {
                var late = signal.At > cut;
                if (late && !cruised)
                {
                    cruised = true;
                    // Under the 10 s that counts as a gap: the file keeps milliseconds, so exactly 10 can read as more.
                    var steps = (int)Math.Ceiling(extra / 9);
                    for (var i = 1; i <= steps; i++)
                    {
                        var f = (double)i / steps;
                        yield return new SimSampled(cut.AddSeconds(extra * f) + shift, Named(there) with
                        {
                            Latitude = lat0 + (lat1 - lat0) * f, Longitude = lon0 + (lon1 - lon0) * f,
                        });
                    }
                }
                var at = signal.At + shift + TimeSpan.FromSeconds(late ? extra : 0);
                if (signal is not SimSampled { Sample: var sample })
                {
                    yield return signal with { At = at };
                    continue;
                }
                var move = late ? arrival : departure;
                sample = Named(sample) with { Latitude = sample.Latitude + move.Lat, Longitude = sample.Longitude + move.Lon };
                // The sim's values unchanged by the landing say nothing of it: a rate that can't be told.
                if (late && sample.TouchdownVelocityFps == FixtureRateFps)
                    sample = line.Rate is { } rate ? sample with { TouchdownVelocityFps = rate / 60 } : sample with
                    {
                        TouchdownVelocityFps = held.TouchdownVelocityFps, TouchdownPitchDeg = held.TouchdownPitchDeg,
                        TouchdownBankDeg = held.TouchdownBankDeg,
                    };
                yield return new SimSampled(at, sample);
            }
        }

        SimSample Named(SimSample s) => s with { AircraftTitle = line.Title, AtcModel = null, AtcId = line.Registration };

        DateTimeOffset At(double t) => fixture.StartUtc.AddSeconds(t) + shift;
        var offBlocks = At(OffBlocksT);
        var batch = HistoryFlights.Fly(id, Moved(), At(0));
        var flight = batch.Flight;
        if (line.Incomplete) flight.Status = FlightStatus.Incomplete;
        var events = batch.Events.ToList();
        var departAt = offBlocks;
        flight.State.Pick = new FlightPick(line.Registration, line.Type, line.Callsign, departAt);

        if (line.Scenario is not { } scenario) return batch with { Events = events };

        var start = offBlocks.AddMinutes(-line.Lead);
        flight.Start = new(scenario, line.From, line.To, start);
        DateTimeOffset After(double minutes) => start.AddMinutes(minutes);
        flight.State.Starts = new([new StartMark("msfs2024", "running", null, After(1), After(1), null, null, null)]);
        var asks = line.Asks.Select(a => new AskRow(a.Id, "seen", After(a.From), After(a.From + a.Minutes), "done", null)).ToList();
        var checks = line.Checks.Select(c => new CheckRow(c, "differs", $"Example: the {c} differs", null, null, offBlocks)).ToList();
        if (line.Plan is null) return batch with { Events = events, Network = new([], checks, asks) };

        void Event(EventKind kind, DateTimeOffset at) => events.Add(new(events.Count, at, kind, null, 0));
        Event(EventKind.PlanPressed, After(2));
        Event(EventKind.PlanPicked, After(5));
        if (line.NewPlanAt is { } newer) Event(EventKind.PlanPicked, After(newer));

        var record = Plan(planJson, number, line, start, departure, arrival, extra,
            (offBlocks, At(TakeOffT), At(TouchdownT + PauseSeconds) + TimeSpan.FromSeconds(extra),
                At(OnBlocksT + PauseSeconds) + TimeSpan.FromSeconds(extra)));
        return batch with { Events = events, Network = new([], checks, asks), Plan = record };
    }

    private static PlanRecord Plan(string json, int number, Line line, DateTimeOffset start, (double Lat, double Lon) departure,
        (double Lat, double Lon) arrival, double extra, (DateTimeOffset Out, DateTimeOffset Off, DateTimeOffset On, DateTimeOffset In) times)
    {
        static string ExampleName(string code) => code[^1] switch
        {
            'A' => "Example Bay", 'B' => "Example Ridge", 'C' => "Example Lakes", 'D' => "Example Downs",
            'E' => "Example Valley", 'F' => "Example Point", _ => $"Example {code}",
        };
        static string Number(double v) => v.ToString("F6", CultureInfo.InvariantCulture);
        static string Utc(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        static string Clock(double s) => TimeSpan.FromSeconds(s).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);

        var root = JsonNode.Parse(json)!;
        var id = $"ex-log-{number:00}";
        var made = start.AddMinutes(4);
        root["params"]!["request_id"] = id;
        root["params"]!["time_generated"] = Utc(made);
        foreach (var (node, code, at) in new[] { ("origin", line.From, line.FromAt), ("destination", line.To, line.ToAt) })
        {
            root[node]!["icao_code"] = code;
            // An invented name for each invented code; the template's own name belongs to another code.
            root[node]!["name"] = ExampleName(code);
            root[node]!["pos_lat"] = Number(at[0]);
            root[node]!["pos_long"] = Number(at[1]);
        }
        root["aircraft"]!["icaocode"] = line.Type;
        root["aircraft"]!["reg"] = line.Registration;
        root["atc"]!["callsign"] = line.Callsign;
        var planned = root["times"]!;
        planned["est_out"] = Utc(times.Out);
        planned["sched_out"] = Utc(times.Out);
        planned["est_off"] = Utc(times.Off);
        planned["est_on"] = Utc(times.On);
        planned["est_in"] = Utc(times.In);
        planned["sched_in"] = Utc(times.In);
        planned["est_time_enroute"] = Clock((times.On - times.Off).TotalSeconds);

        foreach (var fix in root["navlog"]!.AsArray())
        {
            var seconds = TimeSpan.Parse((string)fix!["time_total"]!, CultureInfo.InvariantCulture).TotalSeconds;
            var share = Math.Clamp((seconds - TopOfClimbSeconds) / (TopOfDescentSeconds - TopOfClimbSeconds), 0, 1);
            fix["pos_lat"] = Number(double.Parse((string)fix["pos_lat"]!, CultureInfo.InvariantCulture)
                + departure.Lat + (arrival.Lat - departure.Lat) * share);
            fix["pos_long"] = Number(double.Parse((string)fix["pos_long"]!, CultureInfo.InvariantCulture)
                + departure.Lon + (arrival.Lon - departure.Lon) * share);
            var late = line.Plan == "late" && (string)fix["ident"]! == "TOD" ? LateSeconds : 0;
            fix["time_total"] = Clock(seconds + extra * share - late);
        }
        return new(id, null, made, made, root.ToJsonString());
    }
}
