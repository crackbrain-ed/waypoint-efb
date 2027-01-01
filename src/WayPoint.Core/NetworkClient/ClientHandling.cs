using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.NetworkClient;

/// <summary>What is known at one look.</summary>
/// <param name="On">"Connect for me", on an online scenario.</param>
/// <param name="FilingAgrees">The filing on the network matches the plan and carries no other callsign.</param>
/// <param name="ScreenSeen">A connected page that is not locked: somebody could stop a countdown.</param>
/// <param name="OnStand">The flight is completed and not Done, and the client is to be disconnected at the stand.</param>
/// <param name="Use">Who has the callsign on the network.</param>
public sealed record ClientFacts(
    bool On, ClientState Link, bool FilingAgrees, string? Callsign, string? Type, bool OnlineInFeed, bool SimRunning,
    bool AtOrigin, bool OnGround, bool BeforeOffBlocks, bool OnStand, bool ParkedEnginesOff, bool ScreenSeen,
    bool ConnectSkipped, bool DisconnectSkipped = false, CallsignUse Use = CallsignUse.Free)
{
    /// <summary>The sim is there and paused.</summary>
    public bool SimPaused { get; init; }
    /// <summary>The flight in the sim was replaced, or the aircraft was out of sight and not seen to have stayed.</summary>
    public bool LostSight { get; init; }
}

/// <summary>A countdown that can be stopped.</summary>
public sealed record ClientCountdown(bool Connect, int Round, int SecondsLeft, string Callsign);

/// <summary>Where the connect or the disconnect stands: the countdown, the command, what came of it, or what stopped it.</summary>
public enum ClientAt { Counting, Sent, Connected, Disconnected, Stopped, AlreadyConnected, SimNotReady, Failed, NoAnswer, NoEvent, NoFeed, NotRecorded }

/// <summary>What the two asks say instead of their own lines; null keeps them.</summary>
public sealed record ClientWords(string? Connect, string? Disconnect)
{
    /// <summary>Instead of the connect ask's own title, which would tell the pilot to do what wayPoint is about to.</summary>
    public string? ConnectTitle { get; init; }
    /// <summary>wayPoint is at the connect: the pilot has nothing to do in the client.</summary>
    public bool ConnectWorks { get; init; }
    /// <summary>Whose each line leaves its ask; null without a line of its own.</summary>
    public LeftTo? ConnectLeftTo { get; init; }
    public LeftTo? DisconnectLeftTo { get; init; }
}

/// <summary>
/// wayPoint's connect and disconnect of a flight: a countdown the pilot can stop, then one command. A step is used once it
/// is sent or stopped. Only a connect that the client itself refused is asked for again: no answer may have been a connect.
/// </summary>
public sealed class ClientHandling(string flightId, bool connectUsed, bool disconnectUsed, ClientNames names)
{
    private string Client => names.Client;
    private string Network => names.Network;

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
    private ClientFacts? _facts;
    private TimeSpan _lookedAt;
    /// <summary>The connects sent in this run of the program.</summary>
    private int _asks;
    /// <summary>The first look after the client refused.</summary>
    private TimeSpan? _refusedAt;
    /// <summary>The pilot pressed "Try again" after a refusal.</summary>
    private bool _again;
    /// <summary>A connect countdown was cut by a condition that no longer holds.</summary>
    private bool _cut;

    public string FlightId => flightId;

    public ClientCountdown? Counting => _counting is { } c
        ? new(c.Connect, _round, (int)Math.Ceiling((Countdown - c.Counted).TotalSeconds), c.Callsign) : null;

    /// <summary>Where that step stands; null while it is not under way.</summary>
    public ClientAt? At(bool connect) => _counting is { } c && c.Connect == connect ? ClientAt.Counting
        : (connect ? _connect : _disconnect).End switch
        {
            End.None => connect ? null : Disconnected ? ClientAt.Disconnected : _facts is { } f && StillOn(f) ? ClientAt.NoEvent : null,
            End.Sent => ClientAt.Sent,
            End.Connected => ClientAt.Connected,
            End.Stopped => ClientAt.Stopped,
            End.AlreadyConnected => ClientAt.AlreadyConnected,
            End.SimNotReady => ClientAt.SimNotReady,
            End.Failed => ClientAt.Failed,
            End.NoAnswer => ClientAt.NoAnswer,
            End.NoEvent => ClientAt.NoEvent,
            End.NoFeed => ClientAt.NoFeed,
            End.NotRecorded => ClientAt.NotRecorded,
            _ => null,
        };

    /// <summary>The longest a state is waited on; null where nothing is waited for, and for the countdown, which says its seconds itself.</summary>
    public static TimeSpan? Longest(ClientAt at) => at switch { ClientAt.Sent => EventLimit, ClientAt.Connected => FeedLimit, _ => null };

    /// <summary>The connects asked for in this run of the program.</summary>
    public int Asks => _asks;

    public bool ConnectUsed => _connect.Used;
    public bool DisconnectUsed => _disconnect.Used;

    /// <summary>While its countdown runs or its command waits, the plugin's word decides, not the feed.</summary>
    public bool HoldsDisconnect => _counting is { Connect: false } || _disconnect.End == End.Sent;

    /// <summary>The pilot pressed "Connect anyway": the callsign's use holds nothing back any more.</summary>
    public bool Anyway { get; private set; }

    /// <summary>Only another pilot's use of the callsign keeps the countdown from starting.</summary>
    public bool Held => _facts is { Use: CallsignUse.Taken } f && !Anyway && _counting is null && Ready(f with { Use = CallsignUse.Free }, true);

    /// <summary>A connect is out, or may be: the client may still say that it connected.</summary>
    public bool MayStillConnect => _connect.End is End.Sent or End.NoAnswer or End.NoEvent;

    private bool Refused => _connect.End is End.SimNotReady or End.Failed;

    /// <summary>wayPoint asks the client once more, now or after its wait.</summary>
    public bool AsksAgain => _again || (_connect.End == End.SimNotReady && _asks < MaxAsks);

    private int RetryIn => _again || _refusedAt is not { } since ? 0
        : Math.Max(0, (int)Math.Ceiling((RetryAfter - (_lookedAt - since)).TotalSeconds));

    /// <summary>A command is left: the first, one that is due after a refusal, or the one the pilot pressed for.</summary>
    private bool MayAsk => !_connect.Used || _again || (AsksAgain && _refusedAt is not null && RetryIn == 0);

    /// <summary>It was asked before a restart, and this run does not know what came of it.</summary>
    private bool AskedBefore => connectUsed && _asks == 0 && _connect.End == End.None;

    /// <summary>The disconnect was asked before a restart, and nobody saw what came of it.</summary>
    public bool AskedOffBefore { private get; init; }

    private bool StillOn(ClientFacts f) => AskedOffBefore && _disconnect.End == End.None && !Disconnected && Ours(f.Link, f.Callsign);

    /// <summary>"Try again", or after a restart "Connect now", would ask the client once more.</summary>
    public bool CanAgain => (Refused || AskedBefore) && !AsksAgain && _counting is null && _facts is { } f && MayConnect(f);

    /// <summary>What no waiting brings back holds: nobody is connected, and the flight has not left its stand.</summary>
    private static bool MayConnect(ClientFacts f) =>
        f is { On: true, Link: ClientState.Disconnected, OnlineInFeed: false, BeforeOffBlocks: true, ConnectSkipped: false };

    /// <summary>The pilot's press after a refusal or a restart: one more command, after the same countdown.</summary>
    public bool Again() => CanAgain && (_again = true);

    /// <summary>The countdown was cut, and wayPoint connects once what cut it is over.</summary>
    public bool Waits => _cut && _counting is null && MayAsk && _facts is { } f && MayConnect(f) && WaitLine(f) is not null;

    /// <summary>What cut the countdown, in the order <see cref="WaitLine"/> says it; null while it does not wait.</summary>
    public Session.StepCase? CutBy => !Waits || _facts is not { } f ? null
        : f.SimPaused || !f.SimRunning || !f.AtOrigin || !f.OnGround ? Session.StepCase.CutBySim
        : !f.FilingAgrees ? Session.StepCase.CutByFiling : Session.StepCase.CutByScreen;

    private bool EndsByItself(ClientFacts f) => Wait(f) is not { EndsByItself: false };

    private (string, LeftTo)? WaitLine(ClientFacts f) => Wait(f) is { } wait ? (wait.Line, wait.EndsByItself ? LeftTo.WayPoint : LeftTo.Pilot) : null;

    /// <summary>What the connect waits for, and whether that ends without the pilot.</summary>
    private (string Line, bool EndsByItself)? Wait(ClientFacts f) =>
        f.SimPaused ? ($"Waiting for the sim to be unpaused. Then wayPoint connects {Client}.", false)
        : !f.SimRunning ? ($"Waiting for MSFS. Then wayPoint connects {Client}.", true)
        : !f.AtOrigin || !f.OnGround ? ($"Waiting for the aircraft at its departure airport. Then wayPoint connects {Client}.", false)
        : !f.FilingAgrees ? ($"Waiting for a matching flight plan on {Network}. Then wayPoint connects {Client}.", false)
        : !f.ScreenSeen ? ($"Waiting for an open, unlocked screen. Then wayPoint connects {Client}.", false) : null;

    /// <summary>False when nothing is held back, and no countdown began meanwhile.</summary>
    public bool ConnectAnyway()
    {
        if (!Held) return _counting is { Connect: true };
        return Anyway = true;
    }

    /// <summary>The plugin said it disconnected after wayPoint asked.</summary>
    public bool Disconnected { get; private set; }

    public static bool Ours(ClientState link, string? callsign) =>
        link is ClientState.Connected { Type: not null } c && c.Callsign.Equals(callsign, StringComparison.OrdinalIgnoreCase);

    private bool Ready(ClientFacts f, bool connect)
    {
        if (!f.On || !f.ScreenSeen || !FlightNetwork.IsCallsign(f.Callsign)) return false;
        if (!connect) return !_disconnect.Used && !f.DisconnectSkipped && f.OnStand && f.ParkedEnginesOff && Ours(f.Link, f.Callsign);
        return MayAsk && f.Link is ClientState.Disconnected && !f.ConnectSkipped && f.FilingAgrees && FlightNetwork.IsType(f.Type)
            && (f.Use != CallsignUse.Taken || Anyway) && !f.OnlineInFeed && f.SimRunning && f.AtOrigin && f.OnGround && f.BeforeOffBlocks;
    }

    /// <summary>One look. A command comes back once, at a countdown's end: the caller saves it, then sends it.</summary>
    public ClientCommand? Step(ClientFacts facts, TimeSpan at)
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
    private void Follow(ClientFacts f, TimeSpan at)
    {
        if (_connect.Used && _connect.End is End.Sent or End.NoEvent or End.NoAnswer && Ours(f.Link, f.Callsign))
            (_connect.End, _sentAt) = (End.Connected, at);
        if (Refused)
        {
            _refusedAt ??= at;
            if (Ours(f.Link, f.Callsign)) (_connect.End, _sentAt, _again) = (End.Connected, at, false);
            // The pilot connected, answered the ask or left the stand: wayPoint never asks again, whatever comes after.
            else if (f.Link is ClientState.Connected || f.OnlineInFeed || f.ConnectSkipped || !f.BeforeOffBlocks) (_connect.End, _again) = (End.None, false);
        }
        else if (f.Link is ClientState.Connected || f.OnlineInFeed || f.ConnectSkipped || !f.BeforeOffBlocks) _again = false;
        if (_disconnect.Used && (_disconnect.End is End.Sent or End.NoEvent or End.NoAnswer || (AskedOffBefore && _disconnect.End == End.None)) && f.Link is ClientState.Disconnected)
        {
            _disconnect.End = End.None;
            Disconnected = true;
        }
        if (_connect.End == End.Sent && at - _sentAt >= EventLimit) _connect.End = End.NoEvent;
        if (_disconnect.End == End.Sent && at - _sentAt >= EventLimit) _disconnect.End = End.NoEvent;
        if (_connect.End == End.Connected && !f.OnlineInFeed && at - _sentAt >= FeedLimit) _connect.End = End.NoFeed;
    }

    /// <summary>The pilot's press that says it disconnects: the one disconnect, without a countdown.</summary>
    public ClientCommand DisconnectNow(TimeSpan at)
    {
        _counting = null;
        (_disconnect.Used, _disconnect.End, _sentAt) = (true, End.Sent, at);
        return new(false);
    }

    /// <summary>The plugin's answer to the command.</summary>
    public void Answered(bool connect, ClientAnswer answer)
    {
        var state = connect ? _connect : _disconnect;
        if (state.End != End.Sent) return;
        state.End = answer switch
        {
            ClientAnswer.Taken => End.Sent,
            ClientAnswer.AlreadyConnected => End.AlreadyConnected,
            ClientAnswer.SimNotReady => End.SimNotReady,
            ClientAnswer.NoAnswer => End.NoAnswer,
            // Asked to disconnect while not connected: that is what was wanted.
            ClientAnswer.NotConnected when !connect => End.None,
            _ => End.Failed,
        };
    }

    /// <summary>The pilot switched it off while a connect was out: nobody hears any more what comes of it.</summary>
    public bool Unfollowed { get; private set; }

    /// <summary>The connect was answered with the switch off. That the client took it does not say that it connected.</summary>
    public void Unfollow()
    {
        Unfollowed = true;
        if (_connect.End == End.Sent) _connect.End = End.NoEvent;
    }

    /// <summary>The command was not saved: nothing is sent, and it stays used.</summary>
    public void NotRecorded(bool connect) => (connect ? _connect : _disconnect).End = End.NotRecorded;

    /// <summary>No look can be taken (the switch is off): a countdown is dropped, and starts again in full.</summary>
    public void Drop() => _counting = null;

    public bool StoppedByPilot { get; private set; }

    /// <summary>The pilot's Stop, for the countdown the page showed. It is final.</summary>
    public bool Stop(int round)
    {
        if (_counting is not { } c || round != _round) return false;
        (_counting, StoppedByPilot) = (null, true);
        var state = c.Connect ? _connect : _disconnect;
        (state.Used, state.End) = (true, End.Stopped);
        if (c.Connect) (_cut, _again) = (false, false);
        return true;
    }

    /// <summary>A command that was due and is not sent after all: the step is the pilot's, as after Stop.</summary>
    public void NotSent(bool connect) => ((connect ? _connect : _disconnect).End, StoppedByPilot) = (End.Stopped, false);

    /// <summary>
    /// The client's tick was taken away: what counts down, waits to, or would ask again by itself is the pilot's, for good.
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

    /// <summary>Why the disconnect that was asked for did not come; null where none is out, or it did.</summary>
    public string? NotDisconnected => _disconnect.End is End.None or End.Sent or End.Stopped ? null : DisconnectLine()?.Line;

    public ClientWords Words => _facts is { On: true } f ? new(ConnectLine(f)?.Line, DisconnectLine()?.Line)
        {
            ConnectLeftTo = ConnectLine(f)?.LeftTo, DisconnectLeftTo = DisconnectLine()?.LeftTo,
            ConnectTitle = _counting is null && (Waits || ((Refused || _again) && AsksAgain && MayConnect(f))) ? $"wayPoint connects {Client}" : null,
            ConnectWorks = _counting is { Connect: true } || _connect.End is End.Sent or End.Connected || (Waits && EndsByItself(f))
                || ((Refused || _again) && AsksAgain && MayConnect(f) && (RetryIn > 0 || EndsByItself(f))),
        } : new(null, null);

    private (string Line, LeftTo LeftTo)? ConnectLine(ClientFacts f)
    {
        if (_counting is { Connect: true } counting)
            return ((f.Use == CallsignUse.CantTell ? $"Not known if {counting.Callsign} is free. " : "") + "Press Stop to connect yourself.", LeftTo.WayPoint);
        switch (_connect.End)
        {
            case End.Sent: return ($"wayPoint asked {Client} to connect.", LeftTo.WayPoint);
            case End.Connected: return ($"{Client} is connected: waiting for {Network} to show you.", LeftTo.WayPoint);
            case End.Stopped: return (names.StoppedLine, LeftTo.Pilot);
            case End.AlreadyConnected: return (names.AnswerLine(ClientAnswer.AlreadyConnected), LeftTo.Pilot);
            case End.SimNotReady or End.Failed when f.Link is ClientState.None or ClientState.Old: return (names.LinkLine(f.Link)!, LeftTo.Pilot);
            case End.SimNotReady or End.Failed when AsksAgain:
                return _again || RetryIn == 0 ? WaitLine(f) ?? ($"wayPoint asks {Client} again.", LeftTo.WayPoint)
                    : ($"{Client} says the sim isn't ready yet. wayPoint keeps asking.", LeftTo.WayPoint);
            case End.SimNotReady: return ($"{Client} says the sim isn't ready, so wayPoint stopped asking. Connect there, or press Try again.", LeftTo.Pilot);
            case End.Failed: return ($"{Client} did not connect. Connect there, or press Try again.", LeftTo.Pilot);
            case End.NotRecorded: return ($"wayPoint can't save the flight, so it did not connect. Connect in {Client}.", LeftTo.Pilot);
            case End.NoAnswer: return ($"{Client} didn't answer. If it isn't connected, connect there.", LeftTo.Pilot);
            case End.NoEvent: return (names.NoEventLine, LeftTo.Pilot);
            case End.NoFeed: return ($"Not known if you are on {Network}: look in {Client}.", LeftTo.Pilot);
        }
        return f.Link switch
        {
            ClientState.None or ClientState.Old => (names.LinkLine(f.Link)!, LeftTo.Pilot),
            ClientState.Connected { Type: null } c when c.Callsign.Equals(f.Callsign, StringComparison.OrdinalIgnoreCase) =>
                ($"{Client} is connected as an observer: look in {Client}.", LeftTo.Pilot),
            ClientState.Connected c when !Ours(c, f.Callsign) && f.Callsign is not null =>
                ($"{Client} is connected as {c.Callsign}, not {f.Callsign}: look in {Client}.", LeftTo.Pilot),
            _ when _again => WaitLine(f) ?? ($"wayPoint asks {Client} again.", LeftTo.WayPoint),
            _ when AskedBefore && MayConnect(f) => ($"{Client} is not connected.", LeftTo.Pilot),
            _ when _connect.Used => ($"wayPoint has already asked once: connect in {Client}.", LeftTo.Pilot),
            ClientState.Disconnected when !f.BeforeOffBlocks => f.LostSight
                ? ($"wayPoint does not connect for you: connect in {Client}. MSFS loaded the flight again, or wayPoint lost sight of the aircraft.", LeftTo.Pilot)
                : ($"The flight has left its stand, so wayPoint does not connect for you. Connect in {Client}.", LeftTo.Pilot),
            _ => Waits ? WaitLine(f) : null,
        };
    }

    private (string, LeftTo) NotSeenOff => ($"Not known if {Client} disconnected. Look there.", LeftTo.Pilot);

    private (string Line, LeftTo LeftTo)? DisconnectLine()
    {
        if (_counting is { Connect: false }) return ($"wayPoint disconnects you from {Network}. Press Stop to stay online.", LeftTo.WayPoint);
        return _disconnect.End switch
        {
            End.Sent => ($"wayPoint asked {Client} to disconnect.", LeftTo.WayPoint),
            End.Stopped => ($"Stopped. Disconnect in {Client} when you like.", LeftTo.Pilot),
            End.SimNotReady or End.Failed or End.AlreadyConnected => ($"{Client} did not disconnect. Disconnect there.", LeftTo.Pilot),
            End.NotRecorded => ($"wayPoint can't save the flight, so it did not disconnect. Disconnect in {Client}.", LeftTo.Pilot),
            End.NoAnswer => ($"{Client} didn't answer. Look there.", LeftTo.Pilot),
            End.NoEvent => NotSeenOff,
            End.None when _facts is { } f && StillOn(f) => NotSeenOff,
            _ => null,
        };
    }
}
