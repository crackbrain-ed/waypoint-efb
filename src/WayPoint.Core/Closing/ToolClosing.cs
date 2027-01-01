using System.Text.Json;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Closing;

/// <summary>What the next step must be given.</summary>
public enum ClosingNeeds { Nothing, Msfs, MsfsAndTools, MsfsToolsAndGuards }

/// <summary>One look at the world. A fact that was not read is null and is never taken as "no".</summary>
/// <param name="ToClose">The found and ticked tools; empty while the setting is off.</param>
/// <param name="OffBlocks">Is a flight under way.</param>
/// <param name="Guards">Each program whose plugin may hold it back, with what the plugin said in this very look; null where it was not asked, or has not said it yet.</param>
public sealed record ClosingFacts(
    IReadOnlyList<string> ToClose, bool On, bool? Msfs, bool? OffBlocks,
    IReadOnlyDictionary<string, bool?> Running, IReadOnlyDictionary<string, ClosingWait?> Guards)
{
    /// <summary>The sim link is up.</summary>
    public bool SimLinked { get; init; }

    /// <summary>The flight did not end as planned, and the pilot is still asked about it.</summary>
    public bool EndWaits { get; init; }

    /// <summary>A dispatched flight has not left the blocks: the sim going closes nothing.</summary>
    public bool AtGate { get; init; }

    /// <summary>The client is still being asked to disconnect.</summary>
    public bool Disconnecting { get; init; }

    /// <summary>The pilot's apps to close: those wayPoint started, with "close after the flight".</summary>
    public IReadOnlyList<string> AppsToClose { get; init; } = [];

    /// <summary>Whether the very run wayPoint started is still there; null means can't tell.</summary>
    public IReadOnlyDictionary<string, bool?> AppsRunning { get; init; } = new Dictionary<string, bool?>();

    /// <summary>The tools and the apps this look saw to run as administrator, for the countdown.</summary>
    public IReadOnlyList<string> Administrators { get; init; } = [];
    public IReadOnlyList<string> AdministratorApps { get; init; } = [];
}

/// <summary>What the flight's file is to say of the round: null in <paramref name="Is"/> while the sim runs.</summary>
/// <param name="Asked">The tools asked to close since the sim went.</param>
public sealed record ClosingKept(Session.AppsAt? Is, IReadOnlyList<string> Asked)
{
    /// <summary>What still runs after the round.</summary>
    public IReadOnlyList<Session.LeftKept> Left { get; init; } = [];
}

/// <summary>
/// Decides when the tools are asked to close, once per exit of the sim. Single-threaded, with no clock and no IO of
/// its own.
/// </summary>
public sealed class ToolClosing
{
    private enum Phase { Unseen, Running, EndWaits, AtGate, Counting, Asking, Closing, Blocked, Used }

    /// <summary>A turn is about a second apart, so a pace is met a little early rather than a turn late.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromMilliseconds(500);

    private Phase _phase;
    /// <summary>Start was pressed while the sim was on its way out.</summary>
    private bool _spent;
    private int _round;
    private TimeSpan _counted;
    private TimeSpan? _lastGone;
    private TimeSpan? _lastRead;
    private TimeSpan? _lastAsked;
    /// <summary>The sim could not be told at the last look.</summary>
    private bool _held;
    private bool _flightCantTell;
    /// <summary>A program that may be held back was to be closed at the last look.</summary>
    private bool _guarded;
    private readonly List<(string Tool, string Why)> _waiting = [];
    private readonly List<string> _pending = [];
    /// <summary>Since when the programs that wait do, without the pilot being asked.</summary>
    private TimeSpan _waitsSince;
    private readonly List<(string Tool, string Why, bool Administrator)> _left = [];
    private readonly List<string> _pendingApps = [];
    private readonly List<(string App, string Why, bool Administrator)> _leftApps = [];
    private List<AdministratorView> _administrators = [];
    private readonly List<string> _askApps = [];

    /// <summary>Looked at since "Stop for tonight": something runs that could be closed.</summary>
    private bool _asked;
    private bool _closeNow;
    private TimeSpan? _closeSince;
    /// <summary>The pilot's press closes, and not the sim's exit: a sim that still runs ends nothing.</summary>
    private bool _byPress;
    private bool _simRuns;
    /// <summary>The pilot kept them open while the sim still ran: its next exit closes nothing either.</summary>
    private bool _kept;

    /// <summary>The tools asked since the sim went, also before a restart: none is asked again.</summary>
    private readonly List<string> _went = [];

    /// <summary>Null: the round says nothing of the flight before it.</summary>
    public ClosingKept? Kept => _phase switch
    {
        Phase.Running when _simRuns => new(null, []),
        Phase.Counting or Phase.EndWaits or Phase.Closing => new(Session.AppsAt.Open, [.. _went]),
        Phase.Used when !_flightSince && _over is { } over => new(over == Session.StepCase.LeftOut ? Session.AppsAt.KeptOpen : Session.AppsAt.Closed, [.. _went])
            { Left = [.. _left.Select(l => new Session.LeftKept(l.Tool, l.Why, l.Administrator)), .. _leftApps.Select(l => new Session.LeftKept(l.App, l.Why, l.Administrator, App: true))] },
        _ => null,
    };

    /// <summary>A round is not over: it counts down, asks a program to close, or waits to ask it.</summary>
    public bool Works => _phase is Phase.Counting or Phase.Closing || (_phase == Phase.Asking && _closeNow);

    /// <summary>After a restart: what the round left open is told again, and nothing of it is asked to close.</summary>
    public void StillOpen(IReadOnlyList<Session.LeftKept> left)
    {
        if (_phase != Phase.Unseen) return;
        Reset(Phase.Used);
        _over = Session.StepCase.Made;
        _left.AddRange(left.Where(l => !l.App).Select(l => (l.Id, l.Why, l.Administrator)));
        _leftApps.AddRange(left.Where(l => l.App).Select(l => (l.Id, l.Why, l.Administrator)));
    }

    /// <summary>After a restart in a round that was not over: the sim is looked for first, and the countdown begins in full.</summary>
    public void GoOn(IReadOnlyList<string> asked)
    {
        if (_phase != Phase.Unseen) return;
        Reset(Phase.Running);
        _went.AddRange(asked);
    }

    /// <summary>How the round ended where <see cref="View"/> says nothing more; null while it runs, and before one.</summary>
    public Session.StepCase? Over => _phase switch
    {
        Phase.Blocked when !_flightCantTell => Session.StepCase.FlightNotFinished,
        Phase.Used when !_flightSince => _over,
        _ => null,
    };
    private Session.StepCase? _over;
    /// <summary>A flight was started since: the round is not that one's.</summary>
    private bool _flightSince;

    /// <summary>The sim is gone, and nothing is closed before the pilot answered.</summary>
    public bool Holds => _phase is Phase.EndWaits or Phase.AtGate;

    /// <summary>The page names what runs as administrator: in the countdown, and beside the question after "Stop for tonight".</summary>
    public bool Names => _phase == Phase.Counting || (_phase == Phase.Asking && !_closeNow);
    private IReadOnlyList<AdministratorView>? Named => _administrators.Count > 0 ? _administrators : null;

    private bool Shown => _phase == Phase.Closing || (_phase == Phase.Used && _left.Count + _leftApps.Count > 0);

    public ClosingNeeds Needs(bool on, TimeSpan at)
    {
        if (!on)
        {
            Reset(Phase.Unseen);
            return ClosingNeeds.Nothing;
        }
        var paced = _phase is Phase.Unseen or Phase.Running or Phase.EndWaits or Phase.AtGate || (_phase == Phase.Asking && _asked && !_closeNow);
        if (paced && _lastRead is { } read && at - read < ClosingRules.RunningEvery - Slack)
            return ClosingNeeds.Nothing;
        _lastRead = at;
        if (_phase is Phase.Running or Phase.EndWaits or Phase.AtGate) return ClosingNeeds.MsfsAndTools;
        // Beside the question too: what a plugin holds back is not named there.
        if (_phase == Phase.Asking) return ClosingNeeds.MsfsToolsAndGuards;
        if (_phase == Phase.Counting) return _guarded ? ClosingNeeds.MsfsToolsAndGuards : ClosingNeeds.MsfsAndTools;
        if (!Shown) return ClosingNeeds.Msfs;
        if (_waiting.Count == 0 || (_lastAsked is { } last && at - last < ClosingRules.RunningEvery - Slack))
            return ClosingNeeds.MsfsAndTools;
        _lastAsked = at;
        return ClosingNeeds.MsfsToolsAndGuards;
    }

    /// <summary>Takes one look at the world and gives the tools to ask now, each at most once per exit.</summary>
    public IReadOnlyList<string> Step(ClosingFacts facts, TimeSpan at)
    {
        if (!facts.On)
        {
            Reset(Phase.Unseen);
            return [];
        }
        _simRuns = facts.Msfs == true;
        _administrators = [.. facts.Administrators.Where(t => facts.ToClose.Contains(t) && HeldBack(facts, t) is null).Select(t => new AdministratorView(t)),
            .. facts.AdministratorApps.Where(facts.AppsToClose.Contains).Select(a => new AdministratorView(a) { App = true })];
        if (_phase == Phase.Asking) return Answer(facts, at);
        if (facts.Msfs == false) _byPress = false;
        if (_byPress && Shown)
        {
            Gone(facts);
            if (_phase == Phase.Closing && facts.OffBlocks == true) Block(true);
            // Not known only for a moment beside a sim that runs: what waits, waits on.
            return _phase == Phase.Closing && facts.OffBlocks == false ? Waited(facts, at) : [];
        }
        _held = facts.Msfs is null;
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
        _guarded = facts.Guards.Keys.Any(g => facts.ToClose.Contains(g) && facts.Running.GetValueOrDefault(g) != false);
        switch (_phase)
        {
            case Phase.Running or Phase.EndWaits or Phase.AtGate:
                if (_spent || _kept || (facts.ToClose.All(t => facts.Running.GetValueOrDefault(t) == false)
                    && facts.AppsToClose.All(a => facts.AppsRunning.GetValueOrDefault(a) == false)))
                    (_phase, _over, _spent, _kept) = (Phase.Used, _spent ? null : _kept ? Session.StepCase.LeftOut : Session.StepCase.SeenDone, false, false);
                else if (facts.AtGate) _phase = Phase.AtGate;
                // The flight that held it is gone without a word about the apps: they stay open.
                else if (_phase == Phase.AtGate && facts.OffBlocks == false) (_phase, _over) = (Phase.Used, Session.StepCase.LeftOut);
                else if (facts.EndWaits) _phase = Phase.EndWaits;
                else if (facts.OffBlocks != false) Block(facts.OffBlocks);
                else Count(at);
                return [];
            case Phase.Counting:
                if (facts.OffBlocks != false)
                {
                    Block(facts.OffBlocks);
                    return [];
                }
                if (facts.EndWaits || facts.AtGate)
                {
                    Reset(facts.AtGate ? Phase.AtGate : Phase.EndWaits);
                    return [];
                }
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
                Gone(facts);
                return Waited(facts, at);
            case Phase.Used:
                Gone(facts);
                return [];
            default:
                return [];
        }
    }

    /// <summary>After "Stop for tonight": a program is closed only on <see cref="CloseNow"/>.</summary>
    public void Stopped()
    {
        Reset(Phase.Asking);
        (_asked, _closeNow, _closeSince, _lastRead, _kept) = (false, false, null, null, false);
        _round++;
    }

    /// <summary>"Close the apps". False: that question is over.</summary>
    public bool CloseNow(int round) => _phase == Phase.Asking && _asked && round == _round && (_closeNow = true);

    private List<string> Answer(ClosingFacts facts, TimeSpan at)
    {
        // Another flight left the blocks, also without a Dispatch.
        if (facts.OffBlocks == true)
        {
            Block(true);
            return [];
        }
        if (facts.ToClose.All(t => facts.Running.GetValueOrDefault(t) == false) && facts.AppsToClose.All(a => facts.AppsRunning.GetValueOrDefault(a) == false))
        {
            (_phase, _over) = (Phase.Used, Session.StepCase.SeenDone);
            return [];
        }
        _asked = true;
        if (!_closeNow || facts.OffBlocks is null) return [];
        _closeSince ??= at;
        // A client that closes while connected may ask the pilot first.
        if (facts.Disconnecting && at - _closeSince < ClosingRules.AnswerWait) return [];
        _byPress = true;
        return Commit(facts, at);
    }

    /// <summary>
    /// An accepted Start ends the round, so programs just started are not closed again.
    /// </summary>
    /// <param name="simLinked">Without a link, a sim still running is on its way out: that exit is spent too.</param>
    public void FlightStarted(bool simLinked)
    {
        (_flightSince, _byPress, _kept) = (true, false, false);
        switch (_phase)
        {
            case Phase.Counting or Phase.EndWaits or Phase.AtGate or Phase.Asking:
                _phase = Phase.Used;
                break;
            // Still closing while tools are pending, or their answers would be ignored.
            case Phase.Closing:
                _waiting.Clear();
                Settle();
                break;
            case Phase.Running:
                _spent = !simLinked;
                break;
        }
    }

    /// <summary>"Keep them open". False: that countdown or question is over.</summary>
    public bool Keep(int round)
    {
        if (!(_phase == Phase.Counting || (_phase == Phase.Asking && !_closeNow)) || round != _round) return false;
        _kept = _phase == Phase.Asking && _simRuns;
        (_phase, _over) = (Phase.Used, Session.StepCase.LeftOut);
        return true;
    }

    /// <summary>What became of an asked tool. A late round's answer is ignored.</summary>
    public void Answered(int round, string tool, ToolClosed answer)
    {
        if (_phase != Phase.Closing || round != _round || !_pending.Remove(tool)) return;
        if (answer.Result == CloseResult.LeftOpen) _left.Add((tool, Word(answer.Why ?? LeftOpen.CantTell), answer.Administrator));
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
        if (answer.Result == CloseResult.LeftOpen) _leftApps.Add((id, Word(answer.Why ?? LeftOpen.CantTell), answer.Administrator));
        Settle();
    }

    public ClosingView? View()
    {
        switch (_phase)
        {
            case Phase.Counting:
                var left = (int)Math.Ceiling((ClosingRules.Gone - _counted).TotalSeconds);
                return new(_held ? "held" : "countdown", _round, left, []) { Administrator = Named };
            case Phase.Asking:
                return !_asked ? null : _closeNow ? new("closing", _round, null, []) : new("asks", _round, null, []) { Administrator = Named };
            case Phase.Blocked:
                return _flightCantTell ? new("flightCantTell", _round, null, []) : null;
            case Phase.Closing:
            case Phase.Used:
                List<ClosingToolView> tools = [.. _pending.Select(t => new ClosingToolView(t, "closing", null))];
                tools.AddRange(_waiting.Select(w => new ClosingToolView(w.Tool, "waiting", w.Why)));
                tools.AddRange(_pendingApps.Select(a => new ClosingToolView(a, "closing", null) { App = true }));
                tools.AddRange(_left.Select(l => new ClosingToolView(l.Tool, "leftOpen", l.Why) { Administrator = l.Administrator }));
                tools.AddRange(_leftApps.Select(l => new ClosingToolView(l.App, "leftOpen", l.Why) { App = true, Administrator = l.Administrator }));
                return tools.Count == 0 ? null : new(_pending.Count + _pendingApps.Count > 0 ? "closing" : "left", _round, null, tools);
            default:
                return null;
        }
    }

    /// <summary>Why its plugin holds the program back, by what was said in this very look; null when nothing does.</summary>
    private static string? HeldBack(ClosingFacts facts, string tool) =>
        facts.Guards.TryGetValue(tool, out var said) ? ClosingRules.Because(tool, said) : null;

    private static string Word(LeftOpen why) => JsonNamingPolicy.CamelCase.ConvertName(why.ToString());

    private void Reset(Phase phase)
    {
        _phase = phase;
        _pending.Clear();
        _left.Clear();
        _pendingApps.Clear();
        _leftApps.Clear();
        _askApps.Clear();
        _waiting.Clear();
        if (phase is Phase.Unseen or Phase.Running or Phase.Asking) _went.Clear();
        _held = false;
        (_over, _flightSince, _byPress) = (null, false, false);
        // The first look after the setting goes on, or the sim comes back, is made at once.
        if (phase == Phase.Unseen) (_lastRead, _spent, _kept) = (null, false, false);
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
        _lastAsked = null;
    }

    private List<string> Commit(ClosingFacts facts, TimeSpan at)
    {
        _phase = Phase.Closing;
        _lastAsked = _waitsSince = at;
        List<string> ask = [];
        foreach (var tool in facts.ToClose)
        {
            var running = facts.Running.GetValueOrDefault(tool);
            if (running == false) continue;
            // Asked before a restart, and it still runs: it is not asked twice.
            if (running is null || _went.Contains(tool)) _left.Add((tool, Word(running is null ? LeftOpen.CantTell : LeftOpen.StillOpen), false));
            // Only on what was said in this very look.
            else if (HeldBack(facts, tool) is { } why) _waiting.Add((tool, why));
            else ask.Add(tool);
        }
        _pending.AddRange(ask);
        _went.AddRange(ask);
        // A program that waits never holds an app back.
        foreach (var app in facts.AppsToClose)
        {
            var running = facts.AppsRunning.GetValueOrDefault(app);
            if (running == false) continue;
            if (running is null) _leftApps.Add((app, Word(LeftOpen.CantTell), false));
            else
            {
                _pendingApps.Add(app);
                _askApps.Add(app);
            }
        }
        Settle();
        return ask;
    }

    private List<string> Waited(ClosingFacts facts, TimeSpan at)
    {
        List<string> ask = [];
        if (_waiting.Count == 0) return ask;
        var waited = _waiting.ToList();
        _waiting.Clear();
        foreach (var (tool, before) in waited)
        {
            var running = facts.Running.GetValueOrDefault(tool);
            if (!facts.ToClose.Contains(tool) || running == false) continue;
            var said = facts.Guards.GetValueOrDefault(tool);
            // Not asked in this look: it waits on.
            var why = said is null ? before : ClosingRules.Because(tool, said);
            if (why is not null) _waiting.Add((tool, why));
            else if (running == true) ask.Add(tool);
            // Clear to close, but whether it runs can't be told: it is looked at again.
            else _waiting.Add((tool, ClosingRules.Because(tool, null)!));
        }
        if (facts.EndWaits) _waitsSince = at;
        else if (at - _waitsSince >= ClosingRules.ReportWait)
        {
            _left.AddRange(_waiting.Select(w => (w.Tool, w.Why, false)));
            _waiting.Clear();
        }
        _pending.AddRange(ask);
        _went.AddRange(ask);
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
        if (_phase == Phase.Closing && _pending.Count == 0 && _pendingApps.Count == 0 && _waiting.Count == 0) (_phase, _over) = (Phase.Used, Session.StepCase.Made);
    }
}
