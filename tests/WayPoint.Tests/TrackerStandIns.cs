using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;

namespace WayPoint.Tests;

/// <summary>What Pegasus's log can say of its flight, for the tests.</summary>
public enum PegasusVerdict { NoFlight, SendUnproven, NotReported, CantTell }

/// <summary>The program's own Pegasus plugin on a log of the test's.</summary>
internal static class PegasusOn
{
    public static PluginRegistry Registry(IProgramLog log, PluginLimits? limits = null, Action<string>? said = null) =>
        Registry(() => new PegasusPlugin(), log, limits, said);

    public static PluginRegistry Registry(Func<IPlugin> plugin, IProgramLog log, PluginLimits? limits = null, Action<string>? said = null) =>
        PluginRegistry.Start([plugin], said ?? (_ => { }), PluginPc.Invented("none", _ => null, logs: _ => log).For, limits);

    public static IReadOnlyList<Filled<IClosingGuard>> Guards(IProgramLog log) => Registry(log).Filling<IClosingGuard>();

    /// <summary>What the plugin answers on this log.</summary>
    public static ClosingWait? Wait(IProgramLog log, bool proven = false) =>
        Guards(log).Single().AskAsync((p, ct) => p.WaitAsync(proven, ct), default).Result.Is(out var wait) ? wait : null;

    /// <summary>The same in one word. Only the proof of the core tells a report under way from one that went through.</summary>
    public static PegasusVerdict Verdict(IProgramLog log) => (Wait(log), Wait(log, proven: true)) switch
    {
        ({ Because: null }, { Because: null }) => PegasusVerdict.NoFlight,
        ({ Because: "reportUnproven" }, { Because: null }) => PegasusVerdict.SendUnproven,
        ({ Because: "notReported" }, { Because: "notReported" }) => PegasusVerdict.NotReported,
        (null or { Because: "pegasusCantTell" }, null or { Because: "pegasusCantTell" }) => PegasusVerdict.CantTell,
        var other => throw new InvalidOperationException(other.ToString()),
    };
}

/// <summary>A log that holds the lines of a verdict, and counts how often it was read back.</summary>
internal sealed class SaidReport : IProgramLog
{
    public PegasusVerdict Verdict = PegasusVerdict.NoFlight;
    public int Reads;

    public LogLines Since(string watch) => LogLines.Nothing;

    public bool? Back(Func<string, bool> found, CancellationToken ct = default)
    {
        Interlocked.Increment(ref Reads);
        return Verdict == PegasusVerdict.CantTell ? null
            : (Verdict switch { PegasusVerdict.NoFlight => new[] { "Starting Pegasus 0.0" }, PegasusVerdict.SendUnproven => ["Sending PIREP"], _ => ["Telemetry recording started"] }).Any(found);
    }
}

/// <summary>The tracker's log read and understood, as the worker does it.</summary>
internal sealed class PegasusReader(IProgramLog log)
{
    private readonly FlightTracking _tracking = new(log, PegasusOn.Registry(log).Filler<IFlightTracker>()!);

    public TrackerRead Read(string watch) => _tracking.ReadAsync(watch, default).Result;
}
