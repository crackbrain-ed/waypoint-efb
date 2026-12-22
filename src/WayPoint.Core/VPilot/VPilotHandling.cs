using WayPoint.Core.Network;

namespace WayPoint.Core.VPilot;

/// <summary>What is known at one look.</summary>
/// <param name="On">"Connect vPilot for me", on an online scenario.</param>
/// <param name="FilingAgrees">The filing on VATSIM matches the plan and carries no other callsign.</param>
/// <param name="ScreenSeen">A connected page that is not locked: somebody could stop a countdown.</param>
/// <param name="OnStand">The flight is completed and not Done.</param>
/// <param name="Use">Who has the callsign on VATSIM.</param>
public sealed record VPilotFacts(
    bool On, VPilotState Link, bool FilingAgrees, string? Callsign, string? Type, bool OnlineInFeed, bool SimRunning,
    bool AtOrigin, bool OnGround, bool BeforeOffBlocks, bool OnStand, bool ParkedEnginesOff, bool ScreenSeen,
    bool ConnectSkipped, bool DisconnectSkipped = false, CallsignUse Use = CallsignUse.Free)
{
    /// <summary>The sim is there and paused.</summary>
    public bool SimPaused { get; init; }
    /// <summary>The flight in the sim was replaced, or the aircraft was out of sight and not seen to have stayed.</summary>
    public bool LostSight { get; init; }
}

/// <summary>A countdown that can be stopped.</summary>
public sealed record VPilotCountdown(bool Connect, int Round, int SecondsLeft, string Callsign);

/// <summary>What the two asks say instead of their own lines; null keeps them.</summary>
public sealed record VPilotWords(string? Connect, string? Disconnect)
{
    /// <summary>Instead of the connect ask's own title, which would tell the pilot to do what wayPoint is about to.</summary>
    public string? ConnectTitle { get; init; }
    /// <summary>wayPoint is at the connect: the pilot has nothing to do in vPilot.</summary>
    public bool ConnectWorks { get; init; }
}

/// <summary>
/// wayPoint's connect and disconnect of a flight: a countdown the pilot can stop, then one command. A step is used once it
/// is sent or stopped. Only a connect that vPilot itself refused is asked for again: no answer may have been a connect.
/// </summary>
public sealed class VPilotHandling(string flightId, bool connectUsed, bool disconnectUsed)
{
    public static readonly TimeSpan Countdown = TimeSpan.FromSeconds(10);
    /// <summary>What one look adds at most, so a stall or a sleeping PC is not a countdown seen.</summary>
    private static readonly TimeSpan LongestLook = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan EventLimit = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan FeedLimit = TimeSpan.FromMinutes(3);
    /// <summary>From "the sim isn't ready" to the next countdown.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);
    /// <summary>How often wayPoint asks by itself while the sim isn't ready.</summary>
    public const int MaxAsks = 4;

    private enum End { None, Sent, Connected, Stopped, AlreadyConnected, SimNotReady, Failed, NoAnswer, NoEvent, NoFeed, NotRecorded }

    private sealed class Step_(bool used)
    {
        public bool Used = used;
        public End End;
    }

    private readonly Step_ _connect = new(connectUsed), _disconnect = new(disconnectUsed);
    private (bool Connect, TimeSpan Counted, TimeSpan LookedAt, string Callsign)? _counting;
    private TimeSpan _sentAt;
    private int _round;
    private VPilotFacts? _facts;
    private TimeSpan _lookedAt;
    /// <summary>The connects sent in this run of the program.</summary>
    private int _asks;
    /// <summary>The first look after vPilot refused.</summary>
    private TimeSpan? _refusedAt;
    /// <summary>The pilot pressed "Try again" after a refusal.</summary>
    private bool _again;
    /// <summary>A connect countdown was cut by a condition that no longer holds.</summary>
    private bool _cut;

    public string FlightId => flightId;

    public VPilotCountdown? Counting => _counting is { } c
        ? new(c.Connect, _round, (int)Math.Ceiling((Countdown - c.Counted).TotalSeconds), c.Callsign) : null;

    public bool ConnectUsed => _connect.Used;
    public bool DisconnectUsed => _disconnect.Used;

    /// <summary>While its countdown runs or its command waits, the plugin's word decides, not the feed.</summary>
    public bool HoldsDisconnect => _counting is { Connect: false } || _disconnect.End == End.Sent;

    /// <summary>The pilot pressed "Connect anyway": the callsign's use holds nothing back any more.</summary>
    public bool Anyway { get; private set; }

    /// <summary>Only another pilot's use of the callsign keeps the countdown from starting.</summary>
    public bool Held => _facts is { Use: CallsignUse.Taken } f && !Anyway && _counting is null && Ready(f with { Use = CallsignUse.Free }, true);

    /// <summary>A connect is out, or may be: vPilot may still say that it connected.</summary>
    public bool MayStillConnect => _connect.End is End.Sent or End.NoAnswer or End.NoEvent;

    private bool Refused => _connect.End is End.SimNotReady or End.Failed;

    /// <summary>wayPoint asks vPilot once more, now or after its wait.</summary>
    public bool AsksAgain => _again || (_connect.End == End.SimNotReady && _asks < MaxAsks);

    private int RetryIn => _again || _refusedAt is not { } since ? 0
        : Math.Max(0, (int)Math.Ceiling((RetryAfter - (_lookedAt - since)).TotalSeconds));

    /// <summary>A command is left: the first, one that is due after a refusal, or the one the pilot pressed for.</summary>
    private bool MayAsk => !_connect.Used || _again || (AsksAgain && _refusedAt is not null && RetryIn == 0);

    /// <summary>"Try again" would ask vPilot once more.</summary>
    public bool CanAgain => Refused && !AsksAgain && _counting is null && _facts is { } f && MayConnect(f);

    /// <summary>What no waiting brings back holds: nobody is connected, and the flight has not left its stand.</summary>
    private static bool MayConnect(VPilotFacts f) =>
        f is { On: true, Link: VPilotState.Disconnected, OnlineInFeed: false, BeforeOffBlocks: true, ConnectSkipped: false };

    /// <summary>The pilot's press after a refusal: one more command, after the same countdown.</summary>
    public bool Again() => CanAgain && (_again = true);

    /// <summary>The countdown was cut, and wayPoint connects once what cut it is over.</summary>
    public bool Waits => _cut && _counting is null && MayAsk && _facts is { } f && MayConnect(f) && WaitLine(f) is not null;

    /// <summary>What ends without the pilot says so.</summary>
    private static bool EndsByItself(VPilotFacts f) => WaitLine(f)?.EndsWith(NothingToPress, StringComparison.Ordinal) != false;

    private const string NothingToPress = " Nothing to press.";

    private static string? WaitLine(VPilotFacts f) =>
        f.SimPaused ? "Waiting for the sim to be unpaused. Then wayPoint connects vPilot."
        : !f.SimRunning ? "Waiting for MSFS. Then wayPoint connects vPilot. Nothing to press."
        : !f.AtOrigin || !f.OnGround ? "Waiting for the aircraft to stand at its departure airport. Then wayPoint connects vPilot."
        : !f.FilingAgrees ? "VATSIM doesn't show a filing that matches your plan. wayPoint connects vPilot once it does."
        : !f.ScreenSeen ? "wayPoint waits for an open, unlocked screen before it connects." : null;

    /// <summary>False when nothing is held back, and no countdown began meanwhile.</summary>
    public bool ConnectAnyway()
    {
        if (!Held) return _counting is { Connect: true };
        return Anyway = true;
    }

    /// <summary>The plugin said it disconnected after wayPoint asked.</summary>
    public bool Disconnected { get; private set; }

    public static bool Ours(VPilotState link, string? callsign) =>
        link is VPilotState.Connected { Type: not null } c && c.Callsign.Equals(callsign, StringComparison.OrdinalIgnoreCase);

    private bool Ready(VPilotFacts f, bool connect)
    {
        if (!f.On || !f.ScreenSeen || !VPilotProtocol.IsCallsign(f.Callsign)) return false;
        if (!connect) return !_disconnect.Used && !f.DisconnectSkipped && f.OnStand && f.ParkedEnginesOff && Ours(f.Link, f.Callsign);
        return MayAsk && f.Link is VPilotState.Disconnected && !f.ConnectSkipped && f.FilingAgrees && VPilotProtocol.IsType(f.Type)
            && (f.Use != CallsignUse.Taken || Anyway) && !f.OnlineInFeed && f.SimRunning && f.AtOrigin && f.OnGround && f.BeforeOffBlocks;
    }

    /// <summary>One look. A command comes back once, at a countdown's end: the caller saves it, then sends it.</summary>
    public VPilotCommand? Step(VPilotFacts facts, TimeSpan at)
    {
        (_facts, _lookedAt) = (facts, at);
        Follow(facts, at);
        if (_counting is { } c)
        {
            // Lost while counting: nothing is sent, and it starts again in full.
            if (!Ready(facts, c.Connect)) { (_counting, _cut) = (null, c.Connect); return null; }
            var step = at - c.LookedAt;
            var counted = c.Counted + (step < TimeSpan.Zero ? TimeSpan.Zero : step > LongestLook ? LongestLook : step);
            if (counted < Countdown) { _counting = c with { Counted = counted, LookedAt = at }; return null; }
            _counting = null;
            var state = c.Connect ? _connect : _disconnect;
            (state.Used, state.End, _sentAt) = (true, End.Sent, at);
            if (c.Connect) (_asks, _refusedAt, _again) = (_asks + 1, null, false);
            return new(c.Connect, c.Connect ? c.Callsign : null, c.Connect ? facts.Type : null);
        }
        bool? next = Ready(facts, true) ? true : Ready(facts, false) ? false : null;
        if (next is not { } connect) return null;
        _round++;
        if (connect) _cut = false;
        _counting = (connect, TimeSpan.Zero, at, facts.Callsign!.ToUpperInvariant());
        return null;
    }

    /// <summary>What became of a command already sent.</summary>
    private void Follow(VPilotFacts f, TimeSpan at)
    {
        if (_connect.Used && _connect.End is End.Sent or End.NoEvent or End.NoAnswer && Ours(f.Link, f.Callsign))
            (_connect.End, _sentAt) = (End.Connected, at);
        if (Refused)
        {
            _refusedAt ??= at;
            if (Ours(f.Link, f.Callsign)) (_connect.End, _sentAt, _again) = (End.Connected, at, false);
            // The pilot connected, answered the ask or left the stand: wayPoint never asks again, whatever comes after.
            else if (f.Link is VPilotState.Connected || f.OnlineInFeed || f.ConnectSkipped || !f.BeforeOffBlocks) (_connect.End, _again) = (End.None, false);
        }
        if (_disconnect.Used && _disconnect.End is End.Sent or End.NoEvent or End.NoAnswer && f.Link is VPilotState.Disconnected)
        {
            _disconnect.End = End.None;
            Disconnected = true;
        }
        if (_connect.End == End.Sent && at - _sentAt >= EventLimit) _connect.End = End.NoEvent;
        if (_disconnect.End == End.Sent && at - _sentAt >= EventLimit) _disconnect.End = End.NoEvent;
        if (_connect.End == End.Connected && !f.OnlineInFeed && at - _sentAt >= FeedLimit) _connect.End = End.NoFeed;
    }

    /// <summary>The pilot's press that says it disconnects: the one disconnect, without a countdown.</summary>
    public VPilotCommand DisconnectNow(TimeSpan at)
    {
        _counting = null;
        (_disconnect.Used, _disconnect.End, _sentAt) = (true, End.Sent, at);
        return new(false);
    }

    /// <summary>The plugin's answer to the command.</summary>
    public void Answered(bool connect, VPilotAnswer answer)
    {
        var state = connect ? _connect : _disconnect;
        if (state.End != End.Sent) return;
        state.End = answer switch
        {
            VPilotAnswer.Taken => End.Sent,
            VPilotAnswer.AlreadyConnected => End.AlreadyConnected,
            VPilotAnswer.SimNotReady => End.SimNotReady,
            VPilotAnswer.NoAnswer => End.NoAnswer,
            // Asked to disconnect while not connected: that is what was wanted.
            VPilotAnswer.NotConnected when !connect => End.None,
            _ => End.Failed,
        };
    }

    /// <summary>The command was not saved: nothing is sent, and it stays used.</summary>
    public void NotRecorded(bool connect) => (connect ? _connect : _disconnect).End = End.NotRecorded;

    /// <summary>No look can be taken (the switch is off): a countdown is dropped, and starts again in full.</summary>
    public void Drop() => _counting = null;

    /// <summary>The pilot's Stop, for the countdown the page showed. It is final.</summary>
    public bool Stop(int round)
    {
        if (_counting is not { } c || round != _round) return false;
        _counting = null;
        var state = c.Connect ? _connect : _disconnect;
        (state.Used, state.End) = (true, End.Stopped);
        if (c.Connect) (_cut, _again) = (false, false);
        return true;
    }

    /// <summary>A command that was due and is not sent after all: the step is the pilot's, as after Stop.</summary>
    public void NotSent(bool connect) => (connect ? _connect : _disconnect).End = End.Stopped;

    /// <summary>
    /// vPilot's tick was taken away: what counts down, waits to, or would ask again by itself is the pilot's, for good.
    /// </summary>
    /// <returns>Whether it was the connect; null when there was nothing to give up.</returns>
    public bool? GiveUp()
    {
        if (_counting is { } c) return Stop(_round) ? c.Connect : null;
        // Off the stand no connect starts by itself any more, so there is nothing to ask the pilot for.
        if (_facts is not { BeforeOffBlocks: true } || (!_cut && !AsksAgain && !Held)) return null;
        (_connect.Used, _connect.End, _cut, _again) = (true, End.Stopped, false, false);
        return true;
    }

    public VPilotWords Words => _facts is { On: true } f ? new(ConnectLine(f), DisconnectLine(f))
        {
            ConnectTitle = _counting is null && (Waits || (Refused && AsksAgain && MayConnect(f))) ? "wayPoint connects vPilot" : null,
            ConnectWorks = _counting is { Connect: true } || _connect.End is End.Sent or End.Connected || (Waits && EndsByItself(f))
                || (Refused && AsksAgain && MayConnect(f) && (RetryIn > 0 || EndsByItself(f))),
        } : new(null, null);

    public const string NoEventLine = "vPilot did not say it connected: look in vPilot.";

    /// <summary>Why a connect did not happen, by vPilot's answer.</summary>
    public static string AnswerLine(VPilotAnswer answer) => answer switch
    {
        VPilotAnswer.AlreadyConnected => "vPilot says it is already connected: look in vPilot.",
        VPilotAnswer.SimNotReady => "vPilot says the sim isn't ready: connect in vPilot.",
        VPilotAnswer.NoAnswer => "vPilot did not answer: look in vPilot.",
        _ => "vPilot could not connect: connect in vPilot.",
    };

    /// <summary>Why nothing can be asked of vPilot; null while a plugin is there.</summary>
    public static string? LinkLine(VPilotState link) => link switch
    {
        VPilotState.None => "wayPoint's plugin isn't in vPilot: connect in vPilot, and see Connections.",
        VPilotState.Old => "vPilot has an older wayPoint plugin: connect in vPilot, then start it again.",
        _ => null,
    };

    private string? ConnectLine(VPilotFacts f)
    {
        if (_counting is { Connect: true } counting)
            return (f.Use == CallsignUse.CantTell ? $"Can't tell if {counting.Callsign} is free: VATSIM's data can't be read. " : "") + "Press Stop to connect yourself.";
        switch (_connect.End)
        {
            case End.Sent: return "wayPoint asked vPilot to connect.";
            case End.Connected: return "vPilot is connected: waiting for VATSIM to show you.";
            case End.Stopped: return "Stopped. Connect in vPilot with this callsign and type.";
            case End.AlreadyConnected: return AnswerLine(VPilotAnswer.AlreadyConnected);
            case End.SimNotReady or End.Failed when f.Link is VPilotState.None or VPilotState.Old: return LinkLine(f.Link);
            case End.SimNotReady or End.Failed when AsksAgain:
                return _again || RetryIn == 0 ? WaitLine(f) ?? "wayPoint asks vPilot again. Nothing to press."
                    : "vPilot says the sim isn't ready yet. wayPoint keeps asking. Nothing to press.";
            case End.SimNotReady: return "vPilot says the sim still isn't ready. wayPoint has stopped asking. Connect in vPilot, or press Try again.";
            case End.Failed: return "vPilot could not connect. Connect in vPilot, or press Try again.";
            case End.NotRecorded: return "wayPoint can't save that it asked, so it did not ask: connect in vPilot.";
            case End.NoAnswer: return "vPilot did not answer, so wayPoint can't tell if it connects. Look in vPilot, and connect there if it does not.";
            case End.NoEvent: return NoEventLine;
            case End.NoFeed: return "Can't tell if you are on VATSIM: look in vPilot.";
        }
        return f.Link switch
        {
            VPilotState.None or VPilotState.Old => LinkLine(f.Link),
            VPilotState.Connected { Type: null } c when c.Callsign.Equals(f.Callsign, StringComparison.OrdinalIgnoreCase) =>
                "vPilot is connected as an observer: look in vPilot.",
            VPilotState.Connected c when !Ours(c, f.Callsign) && f.Callsign is not null =>
                $"vPilot is connected as {c.Callsign}, not {f.Callsign}: look in vPilot.",
            _ when _connect.Used => "wayPoint has already asked once: connect in vPilot.",
            VPilotState.Disconnected when !f.BeforeOffBlocks => f.LostSight
                ? "MSFS loaded the flight again or wayPoint lost sight of the aircraft, so it does not connect for you. Connect in vPilot."
                : "The flight has left its stand, so wayPoint does not connect for you. Connect in vPilot.",
            _ => Waits ? WaitLine(f) : null,
        };
    }

    private string? DisconnectLine(VPilotFacts f)
    {
        if (_counting is { Connect: false }) return "You are parked with the engines off. Press Stop to stay connected.";
        return _disconnect.End switch
        {
            End.Sent => "wayPoint asked vPilot to disconnect.",
            End.Stopped => "Stopped. Disconnect in vPilot when you like.",
            End.SimNotReady or End.Failed or End.AlreadyConnected => "vPilot could not disconnect: disconnect in vPilot.",
            End.NotRecorded => "wayPoint can't save that it asked, so it did not ask: disconnect in vPilot.",
            End.NoAnswer => "vPilot did not answer: look in vPilot.",
            End.NoEvent => "vPilot did not say it disconnected: look in vPilot.",
            _ => null,
        };
    }
}
