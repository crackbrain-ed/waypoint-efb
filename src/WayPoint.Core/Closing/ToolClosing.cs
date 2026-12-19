using System.Text.Json;
using WayPoint.Core.Pegasus;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Closing;

/// <summary>What the next step must be given.</summary>
public enum ClosingNeeds { Nothing, Msfs, MsfsAndTools, MsfsToolsAndPegasus }

/// <summary>One look at the world. A fact that was not read is null and is never taken as "no".</summary>
/// <param name="ToClose">The found and ticked tools; empty while the setting is off.</param>
/// <param name="OffBlocks">Is a flight under way.</param>
public sealed record ClosingFacts(
    IReadOnlyList<ToolId> ToClose, bool On, bool? Msfs, bool? OffBlocks,
    IReadOnlyDictionary<ToolId, bool?> Running, PegasusVerdict? Pegasus)
{
    /// <summary>The sim link is up.</summary>
    public bool SimLinked { get; init; }

    /// <summary>wayPoint's own Submit is proven, and no line since says that a report may still be open.</summary>
    public bool ReportProven { get; init; }

    /// <summary>The pilot's apps to close: those wayPoint started, with "close after the flight".</summary>
    public IReadOnlyList<string> AppsToClose { get; init; } = [];

    /// <summary>Whether the very run wayPoint started is still there; null means can't tell.</summary>
    public IReadOnlyDictionary<string, bool?> AppsRunning { get; init; } = new Dictionary<string, bool?>();
}

/// <summary>
/// Decides when the tools are asked to close, once per exit of the sim. Single-threaded, with no clock and no IO of
/// its own.
/// </summary>
public sealed class ToolClosing
{
    private enum Phase { Unseen, Running, Counting, Closing, Blocked, Used }

    /// <summary>A turn is about a second apart, so a pace is met a little early rather than a turn late.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromMilliseconds(500);

    private Phase _phase;
    /// <summary>Start was pressed while the sim was on its way out.</summary>
    private bool _spent;
    private int _round;
    private TimeSpan _counted;
    private TimeSpan? _lastGone;
    private TimeSpan? _lastRead;
    private TimeSpan? _lastReportRead;
    /// <summary>The sim could not be told at the last look.</summary>
    private bool _held;
    private bool _flightCantTell;
    private bool _pegasusCandidate;
    private PegasusVerdict? _verdict;
    private bool _reportProven;
    private string? _waitingWhy;
    private readonly List<ToolId> _pending = [];
    private readonly List<(ToolId Tool, LeftOpen Why)> _left = [];
    private readonly List<string> _pendingApps = [];
    private readonly List<(string App, LeftOpen Why)> _leftApps = [];
    private readonly List<string> _askApps = [];

    private bool Shown => _phase == Phase.Closing || (_phase == Phase.Used && _left.Count + _leftApps.Count > 0);

    public ClosingNeeds Needs(bool on, TimeSpan at)
    {
        if (!on)
        {
            Reset(Phase.Unseen);
            return ClosingNeeds.Nothing;
        }
        if (_phase is Phase.Unseen or Phase.Running && _lastRead is { } read && at - read < ClosingRules.RunningEvery - Slack)
            return ClosingNeeds.Nothing;
        _lastRead = at;
        if (_phase == Phase.Running) return ClosingNeeds.MsfsAndTools;
        if (_phase == Phase.Counting) return _pegasusCandidate ? ClosingNeeds.MsfsToolsAndPegasus : ClosingNeeds.MsfsAndTools;
        if (!Shown) return ClosingNeeds.Msfs;
        if (_waitingWhy is null || (_lastReportRead is { } last && at - last < ClosingRules.RunningEvery - Slack))
            return ClosingNeeds.MsfsAndTools;
        _lastReportRead = at;
        return ClosingNeeds.MsfsToolsAndPegasus;
    }

    /// <summary>Takes one look at the world and gives the tools to ask now, each at most once per exit.</summary>
    public IReadOnlyList<ToolId> Step(ClosingFacts facts, TimeSpan at)
    {
        if (!facts.On)
        {
            Reset(Phase.Unseen);
            return [];
        }
        _held = facts.Msfs is null;
        _reportProven = facts.ReportProven;
        if (facts.Msfs is not { } running)
        {
            // It breaks the run of "gone" readings, and nothing is asked on it.
            _lastGone = null;
            return [];
        }
        if (running)
        {
            if (facts.SimLinked) _spent = false;
            Reset(Phase.Running);
            return [];
        }
        _pegasusCandidate = facts.ToClose.Contains(ToolId.Pegasus) && facts.Running.GetValueOrDefault(ToolId.Pegasus) != false;
        switch (_phase)
        {
            case Phase.Running:
                if (_spent || (facts.ToClose.All(t => facts.Running.GetValueOrDefault(t) == false)
                    && facts.AppsToClose.All(a => facts.AppsRunning.GetValueOrDefault(a) == false)))
                    (_phase, _spent) = (Phase.Used, false);
                else if (facts.OffBlocks != false) Block(facts.OffBlocks);
                else Count(at);
                return [];
            case Phase.Counting:
                if (facts.OffBlocks != false)
                {
                    Block(facts.OffBlocks);
                    return [];
                }
                ReadReport(facts.Pegasus);
                if (_lastGone is { } last)
                {
                    var step = at - last;
                    _counted += step < ClosingRules.MaxStep ? step : ClosingRules.MaxStep;
                }
                _lastGone = at;
                return _counted < ClosingRules.Gone ? [] : Commit(facts, at);
            case Phase.Closing:
                if (facts.OffBlocks != false)
                {
                    Block(facts.OffBlocks);
                    return [];
                }
                ReadReport(facts.Pegasus);
                Gone(facts);
                return Waited(facts, at);
            case Phase.Used:
                Gone(facts);
                return [];
            default:
                return [];
        }
    }

    /// <summary>
    /// An accepted Start ends the round, so programs just started are not closed again.
    /// </summary>
    /// <param name="simLinked">Without a link, a sim still running is on its way out: that exit is spent too.</param>
    public void FlightStarted(bool simLinked)
    {
        switch (_phase)
        {
            case Phase.Counting:
                _phase = Phase.Used;
                break;
            // Still closing while tools are pending, or their answers would be ignored.
            case Phase.Closing:
                _waitingWhy = null;
                Settle();
                break;
            case Phase.Running:
                _spent = !simLinked;
                break;
        }
    }

    /// <summary>"Keep them open". False: that countdown is over.</summary>
    public bool Keep(int round)
    {
        if (_phase != Phase.Counting || round != _round) return false;
        _phase = Phase.Used;
        return true;
    }

    /// <summary>What became of an asked tool. A late round's answer is ignored.</summary>
    public void Answered(int round, ToolId tool, ToolClosed answer)
    {
        if (_phase != Phase.Closing || round != _round || !_pending.Remove(tool)) return;
        if (answer.Result == CloseResult.LeftOpen) _left.Add((tool, answer.Why ?? LeftOpen.CantTell));
        Settle();
    }

    /// <summary>The apps the last step said to ask, each at most once per exit.</summary>
    public IReadOnlyList<string> TakeApps()
    {
        var ask = _askApps.ToList();
        _askApps.Clear();
        return ask;
    }

    /// <summary>What became of an asked app. A late round's answer is ignored.</summary>
    public void AnsweredApp(int round, string id, ToolClosed answer)
    {
        if (_phase != Phase.Closing || round != _round || !_pendingApps.Remove(id)) return;
        if (answer.Result == CloseResult.LeftOpen) _leftApps.Add((id, answer.Why ?? LeftOpen.CantTell));
        Settle();
    }

    public ClosingView? View()
    {
        switch (_phase)
        {
            case Phase.Counting:
                var left = (int)Math.Ceiling((ClosingRules.Gone - _counted).TotalSeconds);
                return new(_held ? "held" : "countdown", _round, left, []);
            case Phase.Blocked:
                return _flightCantTell ? new("flightCantTell", _round, null, []) : null;
            case Phase.Closing:
            case Phase.Used:
                List<ClosingToolView> tools = [.. _pending.Select(t => new ClosingToolView(Tools.Id(t), "closing", null))];
                if (_waitingWhy is not null) tools.Add(new(Tools.Id(ToolId.Pegasus), "waiting", _waitingWhy));
                tools.AddRange(_pendingApps.Select(a => new ClosingToolView(a, "closing", null) { App = true }));
                tools.AddRange(_left.Select(l => new ClosingToolView(Tools.Id(l.Tool), "leftOpen", JsonNamingPolicy.CamelCase.ConvertName(l.Why.ToString()))));
                tools.AddRange(_leftApps.Select(l => new ClosingToolView(l.App, "leftOpen", JsonNamingPolicy.CamelCase.ConvertName(l.Why.ToString())) { App = true }));
                return tools.Count == 0 ? null : new(_pending.Count + _pendingApps.Count > 0 ? "closing" : "left", _round, null, tools);
            default:
                return null;
        }
    }

    private void Reset(Phase phase)
    {
        _phase = phase;
        _pending.Clear();
        _left.Clear();
        _pendingApps.Clear();
        _leftApps.Clear();
        _askApps.Clear();
        _waitingWhy = null;
        _held = false;
        // The first look after the setting goes on, or the sim comes back, is made at once.
        if (phase == Phase.Unseen) (_lastRead, _spent) = (null, false);
    }

    private void Block(bool? offBlocks)
    {
        Reset(Phase.Blocked);
        _flightCantTell = offBlocks is null;
    }

    private void Count(TimeSpan at)
    {
        _phase = Phase.Counting;
        _round++;
        (_counted, _lastGone) = (TimeSpan.Zero, at);
        (_verdict, _lastReportRead) = (null, null);
    }

    private void ReadReport(PegasusVerdict? verdict)
    {
        if (verdict is { } read) _verdict = read;
    }

    /// <summary>Why Pegasus may not close on what has been read, or null when it may.</summary>
    private string? Waits() => _verdict switch
    {
        PegasusVerdict.NoFlight => null,
        PegasusVerdict.SendUnproven => _reportProven ? null : "reportUnproven",
        PegasusVerdict.NotReported => "notReported",
        _ => "pegasusCantTell",
    };

    private List<ToolId> Commit(ClosingFacts facts, TimeSpan at)
    {
        _phase = Phase.Closing;
        _lastReportRead = at;
        List<ToolId> ask = [];
        foreach (var tool in facts.ToClose)
        {
            var running = facts.Running.GetValueOrDefault(tool);
            if (running == false) continue;
            if (running is null) _left.Add((tool, LeftOpen.CantTell));
            // Only on a verdict read in this very look.
            else if (tool == ToolId.Pegasus && (facts.Pegasus is null || Waits() is not null))
                _waitingWhy = facts.Pegasus is null ? "pegasusCantTell" : Waits();
            else ask.Add(tool);
        }
        _pending.AddRange(ask);
        // Pegasus's wait never holds an app back.
        foreach (var app in facts.AppsToClose)
        {
            var running = facts.AppsRunning.GetValueOrDefault(app);
            if (running == false) continue;
            if (running is null) _leftApps.Add((app, LeftOpen.CantTell));
            else
            {
                _pendingApps.Add(app);
                _askApps.Add(app);
            }
        }
        Settle();
        return ask;
    }

    private List<ToolId> Waited(ClosingFacts facts, TimeSpan at)
    {
        List<ToolId> ask = [];
        if (_waitingWhy is null) return ask;
        var running = facts.Running.GetValueOrDefault(ToolId.Pegasus);
        if (!facts.ToClose.Contains(ToolId.Pegasus) || running == false) _waitingWhy = null;
        else if (facts.Pegasus is not null)
        {
            _waitingWhy = Waits();
            if (_waitingWhy is null)
            {
                if (running == true)
                {
                    ask.Add(ToolId.Pegasus);
                    _pending.Add(ToolId.Pegasus);
                }
                // Clear to close, but whether it runs can't be told: it is looked at again.
                else _waitingWhy = "pegasusCantTell";
            }
        }
        Settle();
        return ask;
    }

    /// <summary>A tool that ended by itself leaves the page.</summary>
    private void Gone(ClosingFacts facts)
    {
        _left.RemoveAll(l => facts.Running.GetValueOrDefault(l.Tool) == false);
        _leftApps.RemoveAll(l => facts.AppsRunning.GetValueOrDefault(l.App) == false);
    }

    private void Settle()
    {
        if (_phase == Phase.Closing && _pending.Count == 0 && _pendingApps.Count == 0 && _waitingWhy is null) _phase = Phase.Used;
    }
}
