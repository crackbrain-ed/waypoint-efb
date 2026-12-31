using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Pegasus;

/// <summary>The phrases of Pegasus's log, as reported (integrations 15.1).</summary>
internal static class LogLine
{
    private const string Phase = "Flight Phase:";

    /// <summary>Pegasus itself started: what it held before is gone.</summary>
    public static bool Started(string line) => line.Contains("Starting Pegasus", StringComparison.Ordinal);

    public static TrackerSign? Sign(string line)
    {
        if (Started(line)) return TrackerSign.ProgramStarted;
        if (line.Contains("Telemetry recording started", StringComparison.Ordinal)) return TrackerSign.TrackingStarted;
        if (line.Contains("Sending PIREP", StringComparison.Ordinal)) return TrackerSign.ReportSending;
        if (line.Contains("Flight could not be started", StringComparison.Ordinal)) return TrackerSign.StartFailed;
        var at = line.IndexOf(Phase, StringComparison.Ordinal);
        if (at < 0) return null;
        return line[(at + Phase.Length)..].Trim().Replace(" ", "", StringComparison.Ordinal) switch
        {
            "CockpitPreparation" or "Pushback" or "TaxiOut" => TrackerSign.OnGround,
            "Takeoff" or "Climb" or "Cruise" or "Descent" or "Approach" or "FinalApproach" or "Landing" or "TaxiIn" => TrackerSign.Flying,
            "Completed" => TrackerSign.Completed,
            _ => null,
        };
    }
}

/// <summary>What Pegasus holds since it last started, from its lines, the newest first.</summary>
internal sealed class HeldFlight
{
    private const string NotReported = "notReported", Unproven = "reportUnproven", CantTell = "pegasusCantTell";

    private bool _phaseSince, _sent;
    private string? _because = CantTell;

    /// <summary>True once <paramref name="line"/> decides whether a flight is still held.</summary>
    public bool Take(string line)
    {
        if (LogLine.Started(line)) return Held(null, sent: false);
        switch (LogLine.Sign(line))
        {
            case TrackerSign.TrackingStarted:
                _because = NotReported;
                return true;
            case TrackerSign.ReportSending: return Held(Unproven, sent: true);
            case TrackerSign.OnGround or TrackerSign.Flying: _phaseSince = true; return false;
            default: return false;
        }
    }

    /// <summary>A flight seen after that with no tracking line: something was missed.</summary>
    private bool Held(string? because, bool sent)
    {
        (_because, _sent) = _phaseSince ? (CantTell, false) : (because, sent);
        return true;
    }

    /// <summary>The report was being sent, and no line shows that it went through: only the core's proof lets Pegasus go.</summary>
    public ClosingWait Wait(bool reportProven) => new(_sent && reportProven ? null : _because);
}
