using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Replay;

/// <summary>
/// Earlier completed flights for the fake source, so that a debrief there has something to compare tonight with. No
/// plan is stored with them: the plans of the last flights count as flown, and tonight's would be refused.
/// </summary>
public static class HistoryFlights
{
    private const string Steady = "example-flight-steady.jsonl";

    /// <summary>
    /// Writes <paramref name="count"/> flights, the newest a day before the fixture's start and each a day earlier than
    /// the next. The newest is flown from the fixture itself, the others from the steady one beside it, where there
    /// is one. A flight already there is left as it is.
    /// </summary>
    /// <param name="declared">As <see cref="FixtureFlight.Parse"/> takes them.</param>
    public static void Seed(IFlightStore store, string fixturePath, int count, IReadOnlyList<DeclaredVariable> declared, Action<string>? log = null)
    {
        if (count <= 0) return;
        try
        {
            var chosen = Parse(fixturePath, declared);
            var steadyPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(fixturePath))!, Steady);
            var steady = File.Exists(steadyPath) ? Parse(steadyPath, declared) : chosen;
            // The oldest first, as flights are flown.
            for (var n = count; n >= 1; n--)
            {
                var id = $"example-history-{n}";
                if (store.Load(id) is null) {
                    var fixture = n == 1 ? chosen : steady;
                    var shift = TimeSpan.FromDays(-n);
                    var moved = fixture.Signals().Select(s => s with { At = s.At + shift });
                    store.Save(Fly(id, moved, fixture.StartUtc + shift));
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FixtureFormatException or StoreException)
        {
            log?.Invoke($"The example history could not be written: {e.Message}");
        }
    }

    internal static FixtureFlight Parse(string path, IReadOnlyList<DeclaredVariable> declared)
    {
        using var reader = File.OpenText(path);
        return FixtureFlight.Parse(reader, declared);
    }

    /// <summary>The signals as one completed flight, up to On stand.</summary>
    /// <param name="begins">When the flight started, should the signals hold no sample.</param>
    internal static FlightBatch Fly(string id, IEnumerable<SimSignal> signals, DateTimeOffset begins)
    {
        var detector = new StageDetector(new StageRules());
        List<TrackRow> rows = [];
        List<StageRow> stages = [];
        List<EventRow> events = [];
        string? title = null;
        var paused = false;
        foreach (var signal in signals)
        {
            var at = signal.At;
            if (signal is SimPaused pause)
            {
                if (paused == (pause.Flags != 0)) continue;
                paused = pause.Flags != 0;
                if (rows.Count > 0) events.Add(new(events.Count, at, paused ? EventKind.PauseOn : EventKind.PauseOff, null, 0));
                continue;
            }
            if (signal is not SimSampled { Sample: var sample }) continue;
            title ??= sample.AircraftTitle;
            var changes = detector.Process(at, sample, paused);
            rows.Add(new(rows.Count, at, paused, 0, sample));
            stages.AddRange(changes.Select((c, i) => new StageRow(stages.Count + i, c.Stage, c.At, c.Basis, at, 0)).ToList());
            if (detector.Stage == FlightStage.OnStand) break;
        }
        var ended = stages.LastOrDefault()?.At ?? rows.LastOrDefault()?.At ?? begins;
        var flight = new StoredFlight
        {
            Id = id, Source = "replay", Status = FlightStatus.Completed, AircraftTitle = title,
            StartedAt = rows.FirstOrDefault()?.At ?? begins, EndedAt = ended, LastSavedAt = ended, Active = true,
            State = new() { Detector = detector.Save() },
        };
        return new(flight, rows, stages, events);
    }
}
