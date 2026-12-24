using System.Globalization;
using System.Text.Json;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Replay;

public sealed class FixtureFormatException(int line, string reason) : Exception($"Fixture line {line}: {reason}")
{
    public int Line { get; } = line;
}

/// <summary>A flight written as JSON Lines: a header, then events and keyframes in seconds of flight time.</summary>
public sealed class FixtureFlight
{
    private static readonly string[] Numbers =
    [
        "lat", "lon", "altitudeFt", "pressureAltitudeFt", "heightAboveGroundFt", "indicatedSpeedKt", "groundSpeedKt",
        "verticalSpeedFpm", "headingMagneticDeg", "windFromDeg", "windSpeedKt", "fuelKg", "touchdownVelocityFps", "touchdownPitchDeg", "touchdownBankDeg",
        "temperatureC", "visibilityM", "seaLevelPressureHpa", "altimeterHpa", "pitchDeg",
        "peakG", "flapsIndex", "simRate", "localiser", "glideSlope", "mach", "flapPositions",
    ];

    private static readonly string[] Booleans = ["onGround", "parkingBrake", "gearDown", "slew", "hasGlideSlope", "autopilot"];

    /// <summary>The sim's own time at that second; it runs on with the flight from there.</summary>
    private const string SimTime = "simTimeUtc";

    /// <summary>The fields that are taken already, those every line has among them: no plugin's variable can have one.</summary>
    internal static IReadOnlySet<string> Taken { get; } = new HashSet<string>(
        [.. Numbers, .. Booleans, "aircraft", "engines", "atcModel", "atcType", "atcId", "atcAirline", "atcFlightNumber", SimTime, "t", "type"], StringComparer.OrdinalIgnoreCase);

    private readonly List<Line> _lines;
    /// <summary>The plugins' variables a flight can hold: the field, and the key of the variable it is.</summary>
    private readonly IReadOnlyDictionary<string, string> _own;
    private readonly Dictionary<string, List<(int T, object? Value)>> _fields = [];

    private FixtureFlight(string name, DateTimeOffset startUtc, string sim, List<Line> lines, IReadOnlyDictionary<string, string> own)
    {
        (Name, StartUtc, SimName, _lines, _own) = (name, startUtc, sim, lines, own);
        foreach (var line in lines.Where(l => l.Type == "state"))
        foreach (var (key, value) in line.State!)
        {
            if (!_fields.TryGetValue(key, out var list)) _fields[key] = list = [];
            list.Add((line.T, value));
        }
    }

    public string Name { get; }
    public DateTimeOffset StartUtc { get; }
    public string SimName { get; }
    public bool EndsClosed => _lines.Count > 0 && _lines[^1].Type == "closed";

    private sealed record Line(int T, string Type, bool Flag = false, uint Flags = 0, int Seconds = 0, Dictionary<string, object?>? State = null);

    /// <param name="declared">The plugins' variables: each says which field of the file is its own.</param>
    public static FixtureFlight Parse(TextReader reader, IReadOnlyList<DeclaredVariable> declared)
    {
        var own = declared.Where(v => v.Variable.FixtureField is not null).ToDictionary(v => v.Variable.FixtureField!, v => v.Key);
        (string Name, DateTimeOffset Start, string Sim)? header = null;
        var lines = new List<Line>();
        var number = 0;
        var previous = 0;
        while (reader.ReadLine() is { } text)
        {
            number++;
            if (string.IsNullOrWhiteSpace(text)) continue;
            try
            {
                using var doc = JsonDocument.Parse(text);
                var fields = doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
                var type = Take(fields, "type").GetString();
                if (header is null)
                {
                    if (type != "header") throw new FormatException("the first line must be the header");
                    if (Take(fields, "version").GetInt32() != 1) throw new FormatException("unknown version");
                    header = (Take(fields, "name").GetString()!,
                        DateTimeOffset.Parse(Take(fields, "startUtc").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                        Take(fields, "sim").GetString()!);
                    NoneLeft(fields);
                    continue;
                }
                var t = Take(fields, "t").GetInt32();
                if (t < previous) throw new FormatException("t goes backwards");
                previous = t;
                Line line;
                switch (type)
                {
                    case "connected":
                    case "closed":
                        line = new(t, type);
                        break;
                    case "flightLoaded":
                        line = new(t, type, Flag: fields.Remove("mainMenu", out var menu) && menu.GetBoolean());
                        break;
                    case "running":
                        line = new(t, type, Flag: Take(fields, "value").GetBoolean());
                        break;
                    case "pause":
                        line = new(t, type, Flags: Take(fields, "flags").GetUInt32(), Seconds: Take(fields, "seconds").GetInt32());
                        break;
                    case "silence":
                        line = new(t, type, Seconds: Take(fields, "seconds").GetInt32());
                        break;
                    case "state":
                        line = new(t, type, State: fields.ToDictionary(f => f.Key, f => Value(f.Key, f.Value, own)));
                        fields.Clear();
                        break;
                    default:
                        throw new FormatException($"unknown type '{type}'");
                }
                NoneLeft(fields);
                lines.Add(line);
            }
            catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException or ArgumentException or KeyNotFoundException)
            {
                throw new FixtureFormatException(number, e.Message);
            }
        }
        if (header is not { } h) throw new FixtureFormatException(number, "no header");
        return new FixtureFlight(h.Name, h.Start, h.Sim, lines, own);
    }

    private static JsonElement Take(Dictionary<string, JsonElement> fields, string name) =>
        fields.Remove(name, out var value) ? value : throw new FormatException($"'{name}' is missing");

    private static void NoneLeft(Dictionary<string, JsonElement> fields)
    {
        if (fields.Count > 0) throw new FormatException($"unknown field '{fields.Keys.First()}'");
    }

    private static object? Value(string key, JsonElement value, IReadOnlyDictionary<string, string> own)
    {
        if (!Numbers.Contains(key) && !own.ContainsKey(key) && !Booleans.Contains(key) && key is not (SimTime or "aircraft" or "engines" or "atcModel" or "atcType" or "atcId" or "atcAirline" or "atcFlightNumber"))
            throw new FormatException($"unknown field '{key}'");
        if (value.ValueKind == JsonValueKind.Null) return null;
        if (key == SimTime) return DateTimeOffset.Parse(value.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        if (key is "aircraft" or "atcModel" or "atcType" or "atcId" or "atcAirline" or "atcFlightNumber") return value.GetString();
        if (Booleans.Contains(key)) return value.GetBoolean();
        if (key == "engines")
        {
            var engines = value.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.Null ? (bool?)null : e.GetBoolean()).ToArray();
            if (engines.Length > 4) throw new FormatException("at most four engines");
            return engines;
        }
        return value.GetDouble();
    }

    private object? Step(string key, int t) =>
        _fields.TryGetValue(key, out var list) ? list.LastOrDefault(k => k.T <= t).Value : null;

    private double? Interpolate(string key, int t)
    {
        if (!_fields.TryGetValue(key, out var list)) return null;
        var i = list.FindLastIndex(k => k.T <= t);
        if (i < 0 || list[i].Value is not double a) return null;
        if (i + 1 >= list.Count || list[i + 1].Value is not double b) return a;
        return a + (b - a) * (t - list[i].T) / (list[i + 1].T - list[i].T);
    }

    private DateTimeOffset? SimTimeAt(int t) =>
        _fields.TryGetValue(SimTime, out var list) && list.LastOrDefault(k => k.T <= t) is (var from, DateTimeOffset at) ? at.AddSeconds(t - from) : null;

    private SimSample SampleAt(int t)
    {
        var engines = Step("engines", t) as bool?[] ?? [];
        return new SimSample
        {
            AircraftTitle = Step("aircraft", t) as string,
            AtcModel = Step("atcModel", t) as string,
            AtcType = Step("atcType", t) as string,
            AtcId = Step("atcId", t) as string,
            AtcAirline = Step("atcAirline", t) as string,
            AtcFlightNumber = Step("atcFlightNumber", t) as string,
            Latitude = Interpolate("lat", t),
            Longitude = Interpolate("lon", t),
            AltitudeFt = Interpolate("altitudeFt", t),
            PressureAltitudeFt = Interpolate("pressureAltitudeFt", t),
            HeightAboveGroundFt = Interpolate("heightAboveGroundFt", t),
            IndicatedSpeedKt = Interpolate("indicatedSpeedKt", t),
            GroundSpeedKt = Interpolate("groundSpeedKt", t),
            VerticalSpeedFpm = Interpolate("verticalSpeedFpm", t),
            HeadingMagneticDeg = Interpolate("headingMagneticDeg", t),
            WindFromDeg = Interpolate("windFromDeg", t),
            WindSpeedKt = Interpolate("windSpeedKt", t),
            FuelKg = Interpolate("fuelKg", t),
            TemperatureC = Interpolate("temperatureC", t),
            VisibilityM = Interpolate("visibilityM", t),
            SeaLevelPressureHpa = Interpolate("seaLevelPressureHpa", t),
            // Stepped: a knob is turned, not moved between two values for minutes.
            AltimeterHpa = Step("altimeterHpa", t) as double?,
            PitchDeg = Interpolate("pitchDeg", t),
            SimTimeUtc = SimTimeAt(t),
            OnGround = Step("onGround", t) as bool?,
            ParkingBrakeSet = Step("parkingBrake", t) is true ? true : null,
            Declared = _own.Select(o => (o.Value, Read: Step(o.Key, t) as double?)).Where(o => o.Read is not null).ToDictionary(o => o.Value, o => o.Read!.Value),
            // Stepped: the sim holds them until the next contact.
            TouchdownVelocityFps = Step("touchdownVelocityFps", t) as double?,
            TouchdownPitchDeg = Step("touchdownPitchDeg", t) as double?,
            TouchdownBankDeg = Step("touchdownBankDeg", t) as double?,
            EnginesRunning = Enumerable.Range(0, 4).Select(i => i < engines.Length ? engines[i] : null).ToArray(),
            PeakG = Step("peakG", t) as double?,
            FlapsIndex = (int?)(Step("flapsIndex", t) as double?),
            FlapPositions = (int?)(Step("flapPositions", t) as double?),
            Mach = Interpolate("mach", t),
            AutopilotMaster = Step("autopilot", t) as bool?,
            GearDown = Step("gearDown", t) as bool?,
            SimRate = Step("simRate", t) as double?,
            Slew = Step("slew", t) as bool?,
            HasGlideSlope = Step("hasGlideSlope", t) as bool?,
            LocaliserNeedle = Interpolate("localiser", t),
            GlideSlopeNeedle = Interpolate("glideSlope", t),
        };
    }

    /// <summary>
    /// The whole flight as signals. <paramref name="from"/> counts from <see cref="StartUtc"/> (pauses included);
    /// with it, the state as of that moment comes first.
    /// </summary>
    public IEnumerable<SimSignal> Signals(TimeSpan from = default)
    {
        var start = StartUtc + from;
        var connected = false;
        bool? mainMenu = null, running = null;
        uint pause = 0;
        var caughtUp = from <= TimeSpan.Zero;

        foreach (var signal in All())
        {
            if (!caughtUp && signal.At < start)
            {
                switch (signal)
                {
                    case SimConnected: connected = true; break;
                    case SimClosed: connected = false; mainMenu = null; running = null; pause = 0; break;
                    case SimFlightLoaded l: mainMenu = l.IsMainMenu; break;
                    case SimRunning r: running = r.Running; break;
                    case SimPaused p: pause = p.Flags; break;
                }
                continue;
            }
            if (!caughtUp)
            {
                caughtUp = true;
                if (connected)
                {
                    yield return new SimConnected(start, SimName);
                    if (mainMenu is { } m) yield return new SimFlightLoaded(start, m, Initial: true);
                    if (running is { } r) yield return new SimRunning(start, r);
                    if (pause != 0) yield return new SimPaused(start, pause);
                }
            }
            yield return signal;
        }
    }

    private IEnumerable<SimSignal> All()
    {
        if (_lines.Count == 0) yield break;
        var end = _lines.Max(l => l.T + (l.Type == "silence" ? l.Seconds : 0));
        var next = 0;
        var offset = 0;
        var silentUntil = 0;
        var connected = false;
        var hasState = false;

        for (var t = _lines[0].T; t <= end; t++)
        {
            var at = StartUtc.AddSeconds(t + offset);
            var pauses = new List<Line>();
            for (; next < _lines.Count && _lines[next].T == t; next++)
            {
                var line = _lines[next];
                switch (line.Type)
                {
                    case "connected": connected = true; yield return new SimConnected(at, SimName); break;
                    case "closed": connected = false; yield return new SimClosed(at); break;
                    case "flightLoaded": yield return new SimFlightLoaded(at, line.Flag, Initial: false); break;
                    case "running": yield return new SimRunning(at, line.Flag); break;
                    case "silence": silentUntil = t + line.Seconds; break;
                    case "pause": pauses.Add(line); break;
                    case "state": hasState = true; break;
                }
            }

            var sample = connected && hasState && t >= silentUntil ? SampleAt(t) : null;
            if (sample is not null) yield return new SimSampled(at, sample);

            // Flight time stands still while paused: the same sample repeats and the timeline moves on.
            foreach (var pause in pauses)
            {
                var began = StartUtc.AddSeconds(t + offset);
                yield return new SimPaused(began, pause.Flags);
                for (var i = 1; i <= pause.Seconds && sample is not null; i++)
                    yield return new SimSampled(began.AddSeconds(i), sample);
                offset += pause.Seconds;
                yield return new SimPaused(began.AddSeconds(pause.Seconds), 0);
            }
        }
    }
}
