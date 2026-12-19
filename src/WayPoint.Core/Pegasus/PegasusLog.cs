using System.Text.Json;

namespace WayPoint.Core.Pegasus;

/// <summary>What a line of Pegasus's log says about the flight. Only the kind is kept, never the text.</summary>
public enum PegasusSign { TrackingStarted, OnGround, Flying, Completed, ReportSending, StartFailed }

/// <param name="Readable">False while the log folder can't be listed or read.</param>
public sealed record PegasusRead(bool Readable, IReadOnlyList<PegasusSign> Signs)
{
    public static PegasusRead Unreadable { get; } = new(false, []);
    public static PegasusRead Nothing { get; } = new(true, []);
}

public interface IPegasusLog
{
    /// <summary>
    /// What was written since the last call. A new <paramref name="watch"/> (the flight id) starts at the end of the log, so
    /// lines from before the flight never count. Never throws.
    /// </summary>
    PegasusRead Read(string watch);
}

/// <summary>The phrases of Pegasus's log, as reported (integrations 15.1).</summary>
public static class PegasusLines
{
    private const string Phase = "Flight Phase:";

    /// <summary>Pegasus itself started: what it held before is gone.</summary>
    public static bool Started(string line) => line.Contains("Starting Pegasus", StringComparison.Ordinal);

    public static PegasusSign? Sign(string line)
    {
        if (line.Contains("Telemetry recording started", StringComparison.Ordinal)) return PegasusSign.TrackingStarted;
        if (line.Contains("Sending PIREP", StringComparison.Ordinal)) return PegasusSign.ReportSending;
        if (line.Contains("Flight could not be started", StringComparison.Ordinal)) return PegasusSign.StartFailed;
        var at = line.IndexOf(Phase, StringComparison.Ordinal);
        if (at < 0) return null;
        return line[(at + Phase.Length)..].Trim().Replace(" ", "", StringComparison.Ordinal) switch
        {
            "CockpitPreparation" or "Pushback" or "TaxiOut" => PegasusSign.OnGround,
            "Takeoff" or "Climb" or "Cruise" or "Descent" or "Approach" or "FinalApproach" or "Landing" or "TaxiIn" => PegasusSign.Flying,
            "Completed" => PegasusSign.Completed,
            _ => null,
        };
    }
}

/// <summary>For a replay: lines written by a script, on the replay's own clock.</summary>
public sealed class FixturePegasusLog(string path, Func<TimeSpan> elapsed) : IPegasusLog
{
    private readonly object _gate = new();
    private string? _watch;
    private double _cursor;

    /// <summary>A line with "on" is written by a press, which this log never sees.</summary>
    private sealed record Entry(double At, string? Line, string? On = null);

    public PegasusRead Read(string watch)
    {
        lock (_gate)
        {
            try
            {
                var now = elapsed().TotalSeconds;
                if (watch != _watch)
                {
                    (_watch, _cursor) = (watch, now);
                    return PegasusRead.Nothing;
                }
                var from = _cursor;
                _cursor = Math.Max(_cursor, now);
                List<PegasusSign> signs = [];
                foreach (var text in File.ReadLines(path))
                {
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    var entry = JsonSerializer.Deserialize<Entry>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                    if (entry is { Line: { } line, On: null } e && e.At > from && e.At <= now && PegasusLines.Sign(line) is { } sign) signs.Add(sign);
                }
                return new(true, signs);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return PegasusRead.Unreadable;
            }
        }
    }
}
