using WayPoint.Core.Network;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plans;
using WayPoint.Core.Replay;
using WayPoint.Core.NetworkClient;

namespace WayPoint.Tests;

/// <summary>
/// What wayPoint works itself, on the stand-ins the program has: Pegasus's scripted window and log, a filing page without a
/// browser and a scripted vPilot. No real program or page is reached.
/// </summary>
/// <param name="script">The file of <c>tests/fixtures/pegasus</c>.</param>
/// <param name="freeBytes">The room on the disk the backup sees; null when it can't be told.</param>
internal sealed class PinnedHands(string script, long? freeBytes = null)
{
    private int _presses, _pages, _clicks, _sent;
    private FilingWindow _filing = null!;

    public long? FreeBytes => freeBytes;
    public ScriptedTracker Pegasus { get; private set; } = null!;
    public IFilingHandOver Filing => _filing;
    public ScriptedPages Pages { get; } = new();
    /// <summary>It takes a command and says nothing by itself: the run answers for it, on the flight's clock.</summary>
    public ScriptedVPilot VPilot { get; } = new() { Silent = true };

    public void TakeOver(ManualClock clock, FixtureFlight flight, OutsideCalls calls, SiteSessions sessions, Action<string> log, Core.Plugins.PluginRegistry plugins)
    {
        Pegasus = new(Path.Combine(AppContext.BaseDirectory, "fixtures", "pegasus", script + ".jsonl"), () => clock.GetUtcNow() - flight.StartUtc,
            clock);
        var windows = new OutsidePages(Pages, calls, clock);
        var pages = new Core.Plugins.PluginPages(windows, () => plugins);
        _filing = new(windows, new ByHand(clock), job => pages.Filing(job.On, job.Address), log, (_, s) => sessions.Seen(SessionSite.Vatsim, s));
    }

    public Task LookAsync() => _filing.LookAsync();

    /// <summary>VATSIM's side of what wayPoint did: a step of the script comes once it was done, whatever the time.</summary>
    public bool Reached(string step) => step switch
    {
        "filed" => Pages.Windows.Any(w => w.Clicks > 0),
        "connected" => VPilot.Sent.Any(c => c.Connect),
        "disconnected" => VPilot.Sent.Any(c => !c.Connect),
        _ => throw new InvalidOperationException($"The script has no such step: {step}"),
    };

    /// <summary>What was asked of a program or a page since the last time, in the order of one second's turns.</summary>
    public IReadOnlyList<string> Asked()
    {
        var pages = Pages.Windows;
        List<string> said = [.. VPilot.Sent.Skip(_sent).Select(c => c.Connect ? $"vPilot: connect as {c.Callsign}, type {c.Type}, SELCAL {c.Selcal ?? "none"}" : "vPilot: disconnect"),
            .. Pegasus.Presses.Skip(_presses).Select(s => $"Pegasus: press {(s == TrackerStep.Complete ? "CompleteFlight" : s == TrackerStep.Forward ? "Ok" : s)}"),
            .. pages.Skip(_pages).Select(w => $"myVATSIM: open {w.Request.Start}")];
        var clicks = pages.Sum(w => w.Clicks);
        said.AddRange(Enumerable.Repeat("myVATSIM: press the filing button", clicks - _clicks));
        (_sent, _presses, _pages, _clicks) = (VPilot.Sent.Count, Pegasus.Presses.Count, pages.Count, clicks);
        return said;
    }

    /// <summary>The flight's time, on which no timer ever comes due: each look is made by the run.</summary>
    private sealed class ByHand(TimeProvider clock) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();
        public override long GetTimestamp() => clock.GetTimestamp();
        public override long TimestampFrequency => clock.TimestampFrequency;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Never();

        private sealed class Never : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
