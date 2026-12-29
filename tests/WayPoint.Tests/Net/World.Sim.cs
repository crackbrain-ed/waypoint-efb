using System.Threading.Channels;
using WayPoint.Core.Replay;
using WayPoint.Core.Sim;

namespace WayPoint.Tests.Net;

/// <summary>The sim and the ground handling in it. It goes on while no core listens, and one that comes hears it from then on.</summary>
internal sealed class SimStand(World world) : ISimSource
{
    private bool? _running;
    private bool _menu;
    private readonly List<ChannelWriter<SimSignal>> _heardBy = [];
    private readonly Queue<SimSignal> _ahead = [];
    private SimSample _stands = Support.Ground();
    private bool _paused, _flies, _moved, _left;
    private TimeSpan _handledSince;
    private DateTimeOffset? _startedAt;

    public SimSourceKind Kind => SimSourceKind.Replay;
    public TimeProvider Clock => world.Clock;
    /// <summary>Its program runs.</summary>
    public bool Up { get; private set; }
    /// <summary>An aircraft stands or flies in it.</summary>
    public bool Loaded => Up && !world.Is("msfs", "menu", "loading", "hung");
    public SimSampled? Last => world.Truth.Readings.LastOrDefault();

    private static SimSample At(double lat, double lon) => Support.Ground(lat: lat, lon: lon);

    /// <summary>The flight of the path that is set, from now on.</summary>
    /// <param name="name">Of the fixture; null for the one that stands for the path.</param>
    public IReadOnlyList<SimSignal> Path(string? name = null)
    {
        var flight = (name ?? (world.Is("path", "planned") ? Example : "returned-flight")) is var its && its == Example ? Support.Example() : Flown.Fixture(its + ".jsonl");
        var by = world.Now.AddSeconds(1) - flight.StartUtc;
        return [.. flight.Signals().Select(s => s with { At = s.At + by })];
    }

    public const string Example = "example-flight";

    /// <param name="from">The second of it the pilot loads into, as with engines that run already.</param>
    public void Fly(string? name = null, int from = 0)
    {
        Up = _flies = true;
        world.Became("msfs", "gate");
        _ahead.Clear();
        (_moved, _left) = (false, false);
        var (skip, now) = (TimeSpan.FromSeconds(from == 0 ? 0 : from + 1), world.Now);
        foreach (var signal in Path(name).Select(s => s with { At = s.At - skip }))
            if (signal.At >= now) _ahead.Enqueue(signal);
            else if (signal is not SimSampled) _ahead.Enqueue(signal with { At = now });
        // The load is over: the sim is there at once with its first reading.
        if (from > 0) Second();
    }

    public async Task RunAsync(ChannelWriter<SimSignal> sink, CancellationToken ct)
    {
        lock (world.Gate)
        {
            _heardBy.Add(sink);
            if (Up)
            {
                // What a new connection asks for. One that hangs answers none of it.
                sink.TryWrite(new SimConnected(world.Now, "Example sim") { StartedAt = _startedAt });
                if (_running is { } running && !world.Is("msfs", "hung"))
                {
                    sink.TryWrite(new SimFlightLoaded(world.Now, _menu, Initial: true));
                    sink.TryWrite(new SimRunning(world.Now, running));
                }
                if (_paused) sink.TryWrite(new SimPaused(world.Now, 8));
            }
        }
        var ended = new TaskCompletionSource();
        await using var stop = ct.Register(ended.SetResult);
        await ended.Task;
        lock (world.Gate) _heardBy.Remove(sink);
        ct.ThrowIfCancellationRequested();
    }

    public void Give(SimSignal signal)
    {
        lock (world.Gate)
        {
            if (signal is SimSampled reading)
            {
                signal = reading = reading with { Sample = Handled(reading.Sample) };
                world.Truth.Readings.Add(reading);
                _stands = reading.Sample;
                // Before the aircraft is loaded there is none to follow.
                if (!world.Is("msfs", "menu", "loading")) world.Tracker.Hear(reading.Sample);
            }
            else if (signal is SimConnected connected) world.Truth.Happened.Add(signal = connected with { StartedAt = _startedAt ??= world.Now });
            else world.Truth.Happened.Add(signal);
            if (signal is SimRunning { Running: var runs }) _running = runs;
            if (signal is SimFlightLoaded { IsMainMenu: var menu }) _menu = menu;
            if (signal is SimClosed) (Up, _running, _startedAt) = (false, null, null);
            foreach (var sink in _heardBy) sink.TryWrite(signal);
        }
    }

    public void Set(string part, string id)
    {
        if (part == "handling") _handledSince = world.Ran;
        if (part != "msfs") return;
        _flies = false;
        _ahead.Clear();
        var now = world.Now;
        if (id == "closed")
        {
            if (Up) Give(new SimClosed(now));
            return;
        }
        if (!Up && id != "loading")
        {
            Give(new SimConnected(now, "Example sim"));
            Give(new SimFlightLoaded(now, id == "menu", Initial: true));
            if (id != "hung") Give(new SimRunning(now, true));
        }
        else if (id == "menu") Give(new SimFlightLoaded(now, true, Initial: false));
        Up = true;
        if (_paused != (id == "paused")) Give(new SimPaused(now, (_paused = !_paused) ? 8u : 0u));
        switch (id)
        {
            case "loading" or "reloaded":
                // Another load comes over the same connection.
                foreach (var signal in Support.MsfsLoads(now, At(-35, -25), running: id == "loading" ? false : null, menuFirst: id == "loading")
                    .Where(s => id == "loading" || s is not (SimConnected or SimFlightLoaded { Initial: true }))) _ahead.Enqueue(signal);
                break;
            case "menu": _stands = At(-0.0000002, 90.0003); break;
            case "gate" or "moving" or "otherType" or "slew" or "fast": _stands = At(-35, -25); break;
            case "setBack":
                Give(new SimFlightLoaded(now, false, Initial: false));
                _stands = At(-35, -25);
                break;
            // The destination, and an airport that is neither end of the flight.
            case "parked": _stands = At(-35, -20.965); break;
            case "otherAirport": _stands = At(-34, -23); break;
        }
        if (id == "otherType") _stands = _stands with { AircraftTitle = "Example Heavy" };
    }

    /// <summary>One reading, or none, as it is every second.</summary>
    public void Second()
    {
        lock (world.Gate)
        {
            if (_ahead.Count > 0)
            {
                while (_ahead.TryPeek(out var next) && next.At <= world.Now) Give(_ahead.Dequeue());
                if (_flies && Last?.Sample is { } now)
                {
                    (_moved, _left) = (_moved || now.GroundSpeedKt >= 1, _left || now.OnGround == false);
                    var stands = now.GroundSpeedKt < 1 && (!_moved || (_left && now.EnginesRunning.All(e => e != true)));
                    world.Became("msfs", !Up ? "closed" : now.OnGround == false ? "flight" : !stands ? "moving" : _left ? "parked" : "gate");
                }
                // The load is over, and the aircraft stands there.
                if (_ahead.Count == 0 && world.Is("msfs", "loading")) world.Set("msfs.gate");
                return;
            }
            if (!Up || world.Is("msfs", "hung")) return;
            var t = world.Ran.TotalSeconds;
            // The sim's own clock goes on beside an aircraft that stands.
            if (!_paused && _stands.SimTimeUtc is { } told && Last?.At is { } then) _stands = _stands with { SimTimeUtc = told + (world.Now - then) };
            Give(new SimSampled(world.Now, world.At("msfs") switch
            {
                "moving" => Support.Ground(15, true, lon: -25 + t * 1e-4),
                "flight" => Support.Air(25000, t),
                "slew" => _stands with { Slew = true, Longitude = _stands.Longitude + 1e-3 },
                "fast" => _stands with { SimRate = 4 },
                _ => _stands,
            }));
        }
    }

    /// <summary>The services as they stand on the aircraft: 1 can be called, 3 passed over, 4 called, 5 under way, 6 done.</summary>
    private SimSample Handled(SimSample sample)
    {
        var t = (int)(world.Ran - _handledSince).TotalSeconds;
        var mode = world.At("handling");
        if (mode == "called" && t >= 70) (mode, t) = ("boarding", t - 70);
        var (refuel, boarding, boarded, pushback) = mode switch
        {
            "called" => (1, 4, 0, 1),
            "boarding" => t < 60 ? (1, 5, 2 * t, 1) : (1, t < 100 ? 6 : 1, 120, 1),
            "refuelling" => (t < 60 ? 5 : t < 70 ? 6 : 1, 1, 0, 1),
            "done" => (t < 10 ? 6 : 1, t < 40 ? 6 : 1, 120, 1),
            // It never says "done", and the others are passed over while it goes on.
            "pushback" when t < 264 => (3, 3, 120, t < 102 ? 4 : 5),
            "pushback" => (1, 1, 120, 1),
            _ => (1, 1, 0, 1),
        };
        if (mode == "refuelling") sample = sample with { FuelKg = 3000 + 50 * Math.Min(t, 60) };
        return sample.Own("gsx.refuel", refuel).Own("gsx.boarding", boarding).Own("gsx.boarded", boarded).Own("gsx.pushback", pushback);
    }
}
