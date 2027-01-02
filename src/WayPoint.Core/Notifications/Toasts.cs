using System.Globalization;
using WayPoint.Core.Lock;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Notifications;

/// <summary>The kinds of <see cref="FlightAlert"/> stand last, in the order they are told when several come at once.</summary>
public enum ToastKind { NeedsYou, Countdown, FlightDone, Update, Tray, Test, AtcMessage, [System.Text.Json.Serialization.JsonStringEnumMemberName(OldNames.OffNetwork)] OffNetwork, WrongAltimeter, Away, PilotMessage, AtcAhead, AtcOnline, Landing, TopOfDescent, ArrivalChanged, StandReady }

/// <param name="Action">What the press does, as <see cref="ToastPress.Parse"/> reads it.</param>
public sealed record ToastButton(string Label, string Action);

/// <summary>One Windows notification. The tag names it, so it can be taken away again.</summary>
public sealed record Toast(string Tag, ToastKind Kind, string Title, string Body, IReadOnlyList<ToastButton> Buttons)
{
    /// <summary>What a press on the notification itself does.</summary>
    public string Launch => Buttons.LastOrDefault()?.Action ?? ToastPress.OpenAction;
    /// <summary>Shown without Windows' sound.</summary>
    public bool Silent { get; init; }
    /// <summary>The title on a card in the sim, where it is another: a card is not drawn anew every second.</summary>
    public string? CardTitle { get; init; }
    /// <summary>Only the tracker's word that it started sending: what is told may be taken back.</summary>
    public bool Unproven { get; init; }
    /// <summary>As the alert says it: on the network again.</summary>
    public bool Connected { get; init; }
    /// <summary>It takes the place of the one with its tag, without a sound, and is told only where that one shows.</summary>
    public bool Changes { get; init; }
    /// <summary>Title and body may hold a controller's words: not even by accident in a log.</summary>
    public override string ToString() => $"{Kind} {Tag}";
}

/// <summary>Shows and takes away Windows notifications. Tests use a fake; the app's own draws them in Windows.</summary>
public interface IToastSender
{
    /// <returns>False when it could not be shown.</returns>
    bool Show(Toast toast);
    void Hide(string tag);
    /// <summary>Whether Windows shows wayPoint's notifications, by its own settings. Null: it could not be read.</summary>
    bool? Shows() => null;
}

public abstract record ToastChange
{
    public sealed record Show(Toast Toast, Place Place) : ToastChange;
    /// <summary>Goes to both places: the one that does not hold it does nothing.</summary>
    public sealed record Hide(string Tag) : ToastChange;
}

/// <summary>A press on a notification, as its arguments carry it.</summary>
public abstract record ToastPress
{
    public const string OpenAction = "open";

    /// <summary>Open wayPoint at the flight, where the ask is in the bar.</summary>
    public sealed record Open : ToastPress;
    public sealed record Debrief(string FlightId) : ToastPress;
    /// <summary>The same as Stop in the bar: the countdown of that round ends and nothing is sent.</summary>
    public sealed record Stop(string FlightId, int Round) : ToastPress;

    /// <summary>"Stay connected" at the warning before the disconnect after parking.</summary>
    public sealed record Stay(string FlightId) : ToastPress;

    public static string StayAction(string flightId) => $"stay:{flightId}";
    public static string StopAction(string flightId, int round) => $"stop:{round.ToString(CultureInfo.InvariantCulture)}:{flightId}";
    public static string DebriefAction(string flightId) => $"debrief:{flightId}";

    /// <summary>Null for arguments wayPoint did not write.</summary>
    public static ToastPress? Parse(string? arguments)
    {
        if (arguments == OpenAction) return new Open();
        if (arguments?.StartsWith("debrief:", StringComparison.Ordinal) == true && arguments.Length > 8) return new Debrief(arguments[8..]);
        if (arguments?.StartsWith("stay:", StringComparison.Ordinal) == true && arguments.Length > 5) return new Stay(arguments[5..]);
        if (arguments?.StartsWith("stop:", StringComparison.Ordinal) == true)
        {
            var parts = arguments.Split(':', 3);
            if (parts.Length == 3 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var round) && parts[2].Length > 0)
                return new Stop(parts[2], round);
        }
        return null;
    }
}

/// <summary>
/// Which notifications the snapshots call for: an ask only the pilot can answer, a countdown before
/// wayPoint acts by itself, the flight done once its report went out, and the flight's own alerts. Each is told once; it shows only with its switch on
/// and the wayPoint window not in front (the warning before the disconnect after parking shows there too), and goes again once it no longer holds, or when an emergency begins, which lets only a controller who calls through. The flight's own alerts are a toast on
/// every page of a window in front; on the lock screen they are not, so there the notification tells them. What is already there at the first
/// look is never told: a restart says nothing old.
/// </summary>
public sealed class ToastRules
{
    public const int TitleLength = 40, BodyLength = 90;
    /// <summary>A card in the sim has no buttons, so there it says where that Stop is.</summary>
    internal const string PressStop = "Press Stop";
    private const string NotRecorded = "not recorded", GoesOn = "wayPoint goes on after that.";

    private readonly HashSet<string> _told = [];
    private readonly HashSet<string> _shown = [];
    /// <summary>The asks a restart found open with nobody at them, by their tags. Until wayPoint takes one on it is an old one.</summary>
    private readonly HashSet<string> _foundOpen = [];
    /// <summary>What was told on the tracker's word alone, and what of that was taken back: once it is proven, that is told.</summary>
    private readonly HashSet<string> _unproven = [], _takenBack = [];
    private const string Parked = "parked-";
    public const string LockedMessages = "alert-messages";
    /// <summary>The flight last seen, and whether its report was the pilot's before this run: an old ask until wayPoint is at it again.</summary>
    private (string? Flight, bool ReportBefore) _held;
    private bool _looked;

    /// <param name="locked">A PIN is set and no screen is unlocked: of the messages only their number is told.</param>
    /// <param name="facts">What decides the place beside <paramref name="inFront"/>, which is the one that counts. Left out: only Windows.</param>
    public IReadOnlyList<ToastChange> Look(Snapshot snapshot, NotificationSettings on, bool inFront, bool locked = false, PlaceFacts facts = default)
    {
        facts = facts with { OursInFront = inFront };
        // Which page is in front is not known here, and no disconnect may come with its warning unseen.
        Place PlaceOf(Toast t) => Places.Of(t.Kind, on.Where, t.Tag.StartsWith(Parked, StringComparison.Ordinal) ? facts with { OursInFront = false } : facts, locked);
        // Only a controller who calls is told, and what else shows goes. After it, what was not told yet and still holds is.
        var emergency = _looked && snapshot.Flight?.Emergency is not null;
        var now = Wanted(snapshot).Where(t => !emergency || t.Kind == ToastKind.AtcMessage).ToList();
        var changes = new List<ToastChange>();
        if (locked && now.Where(t => Waits(t.Kind, t.Body) && Allowed(t.Kind, on)).ToList() is { Count: > 0 } messages)
        {
            var count = new Toast(LockedMessages, messages[0].Kind, OpenAsks.MessagesWaiting(messages.Count), messages.Count == 1 ? "Unlock wayPoint to read it." : "Unlock wayPoint to read them.",
                [new("Open wayPoint", ToastPress.OpenAction)]);
            now.Insert(0, count);
            // Told again for each new message, and a controller's not once more after the unlock: the page has it. A pilot's comes again with its words.
            if (messages.Count(m => _told.Add(m.Tag)) > 0) _told.Remove(LockedMessages);
            else _told.Add(LockedMessages);
        }
        now.RemoveAll(t => locked ? HasWords(t.Kind, t.Tag) : t.Kind == ToastKind.PilotMessage && Waits(t.Kind, t.Body));
        var idle = snapshot.Flight is not { } flight ? [] : flight.Asks.Where(a => _looked ? Rests(a) : a.State == "current" && Rests(a)).Select(a => NeedsTag(flight, a)).ToList();
        if (emergency) { }
        else if (_looked) _foundOpen.IntersectWith(idle);
        else _foundOpen.UnionWith(idle);
        // Gone: the ask answered, the countdown over or stopped.
        foreach (var tag in _shown.Where(t => now.All(w => w.Tag != t)).ToList())
        {
            // The disconnect is on its way: the notification changes once it was made.
            if (!emergency && snapshot.DisconnectGoes && tag.StartsWith(Parked, StringComparison.Ordinal)) continue;
            _shown.Remove(tag);
            // Hidden by an emergency it still holds, and is not told a second time.
            if (!emergency && _unproven.Remove(tag)) _takenBack.Add(tag);
            changes.Add(new ToastChange.Hide(tag));
        }
        // A warning that was taken back and comes again is a new one.
        if (!emergency) _told.RemoveWhere(t => t.StartsWith(Parked, StringComparison.Ordinal) && now.All(w => !t.StartsWith(w.Tag, StringComparison.Ordinal)));
        var old = emergency ? null : OldReport(snapshot.Flight);
        foreach (var toast in now)
        {
            if (toast.Tag == old) continue;
            if (toast.Changes)
            {
                if (!_shown.Contains(toast.Tag) || !_told.Add($"{toast.Tag} changed")) continue;
                if (PlaceOf(toast) is { Any: true } there) changes.Add(new ToastChange.Show(toast, there));
                else if (_shown.Remove(toast.Tag)) changes.Add(new ToastChange.Hide(toast.Tag));
                continue;
            }
            if (!toast.Unproven)
            {
                _unproven.Remove(toast.Tag);
                if (_takenBack.Remove(toast.Tag)) _told.Remove(toast.Tag);
            }
            // It waits for the end of the critical phase. A countdown would go on unseen, so it never does.
            if (_looked && snapshot.Flight is { Quiet: true } && toast.Kind == ToastKind.NeedsYou && !_told.Contains(toast.Tag)) continue;
            if (!_told.Add(toast.Tag) || !_looked || _foundOpen.Contains(toast.Tag) || !Allowed(toast.Kind, on)) continue;
            var place = PlaceOf(toast);
            if (!place.Any) continue;
            _shown.Add(toast.Tag);
            if (toast.Unproven) _unproven.Add(toast.Tag);
            changes.Add(new ToastChange.Show(toast, place));
        }
        _looked = true;
        return changes;
    }

    public static bool IsMessage(ToastKind kind) => kind is ToastKind.AtcMessage or ToastKind.PilotMessage;

    /// <summary>On the lock: each of a controller, and of pilots those without words, which came while locked.</summary>
    public static bool Waits(ToastKind kind, string body) => kind == ToastKind.AtcMessage || kind == ToastKind.PilotMessage && body.Length == 0;

    /// <summary>A controller's or a pilot's own words, which nobody gets while wayPoint is locked. The number of messages is none.</summary>
    public static bool HasWords(ToastKind kind, string tag) => IsMessage(kind) && tag != LockedMessages;

    public static bool Allowed(ToastKind kind, NotificationSettings on) => kind switch
    {
        ToastKind.NeedsYou => on.NeedsYou,
        ToastKind.Countdown => on.Countdown,
        ToastKind.Update => on.Updates,
        ToastKind.AtcAhead => on.AtcAhead,
        ToastKind.AtcOnline => on.AtcOnline,
        ToastKind.AtcMessage => on.AtcMessages,
        ToastKind.PilotMessage => on.PilotMessages,
        ToastKind.OffNetwork => on.OffNetwork,
        ToastKind.WrongAltimeter => on.WrongAltimeter,
        ToastKind.Away => on.Away,
        ToastKind.Landing => on.Landing,
        ToastKind.TopOfDescent => on.TopOfDescent,
        ToastKind.ArrivalChanged => on.ArrivalChanged,
        ToastKind.StandReady => on.StandReady,
        _ => on.FlightDone,
    };

    /// <summary>The tag of the ask for a report that was left to the pilot before this run.</summary>
    private string? OldReport(FlightView? flight)
    {
        var ask = flight?.Asks.FirstOrDefault(a => a.Id == OldNames.TrackerComplete);
        // One that comes to its end only now has no report yet when it is first seen.
        if (flight?.Id != _held.Flight) _held = (flight?.Id, flight?.Report is { AfterRestart: true });
        if (ask?.Activity?.At is "counting" or "pressed") _held.ReportBefore = false;
        return _held.ReportBefore && ask is not null ? NeedsTag(flight!, ask) : null;
    }

    /// <summary>Nobody is at it. A start in the tracker of before a restart may well have been made: only a new press for it is work.</summary>
    private static bool Rests(AskView ask) => ask is { State: "current" or "waiting", Countdown: null } && (ask.Id == AskIds.Shown(AskId.TrackerStart)
        ? ask.Activity?.At is not ("counting" or "pressed") : ask.Activity is null && ask.Window != "working");

    private static string NeedsTag(FlightView flight, AskView ask) => $"needs-{flight.Id}-{ask.Id}-{ask.RaisedAt.ToUnixTimeSeconds()}";

    /// <summary>What the snapshot calls for now, each with its own tag.</summary>
    public static IEnumerable<Toast> Wanted(Snapshot snapshot)
    {
        // Told once per version and build, and never while a flight is open: the update waits for the flight anyway.
        if (snapshot is { Update: { State: Updates.UpdateState.Newer, Prompt: true } update, FlightOpen: false })
            yield return new($"update-{update.Version}-{update.Build}", ToastKind.Update,
                Clip($"wayPoint {update.Version}{(update.NewBuild ? $" build {update.Build}" : "")} is out", TitleLength),
                "Open wayPoint to update. Your flights and settings stay.", [new("Open wayPoint", ToastPress.OpenAction)]);
        // A locked screen shows it, so it names no callsign. It stands also where the pilot has ended the flight.
        if (snapshot.ParkedDisconnect is { } parked)
        {
            var open = new ToastButton("Open wayPoint", ToastPress.OpenAction);
            if (parked.At is { } at)
                yield return new($"{Parked}{parked.FlightId}", ToastKind.Countdown, "Still connected", Clip($"wayPoint disconnects {parked.Client} at {FlightBrief.Clock(at)}.", BodyLength),
                    [new("Stay connected", ToastPress.StayAction(parked.FlightId)), open]);
            else if (parked.DoneAt is { } done)
                yield return new($"{Parked}{parked.FlightId}", ToastKind.FlightDone, "Disconnected", Clip($"wayPoint disconnected {parked.Client} at {FlightBrief.Clock(done)}.", BodyLength), [open])
                    { Changes = true, Silent = true };
        }
        if (snapshot.Flight is not { } flight) yield break;
        var callsign = flight.Values?.Callsign?.Value is { Length: > 0 } c ? c : flight.Plan?.Callsign;
        var forPilot = OpenAsks.ForPilot(snapshot).ToList();
        foreach (var ask in flight.Asks)
        {
            if (ask.State != "current") continue;
            if (ask.Countdown is { } count)
            {
                var connect = ask.Id != "disconnect";
                var who = callsign ?? "Your flight";
                yield return new($"countdown-{flight.Id}-{ask.Id}-{count.Round}", ToastKind.Countdown,
                    Clip($"{(connect ? "Connecting" : "Disconnecting")} {count.Names.Client} in {count.SecondsLeft} s", TitleLength),
                    Clip(connect ? $"{who} goes on {count.Names.Network} unless you stop it." : $"wayPoint disconnects you from {count.Names.Network}. {PressStop} to stay online.", BodyLength),
                    [new("Stop", ToastPress.StopAction(flight.Id, count.Round)), new("Open wayPoint", ToastPress.OpenAction)])
                    { CardTitle = Clip($"{(connect ? "Connecting" : "Disconnecting")} {count.Names.Client} shortly", TitleLength) };
            }
            // The question at the end speaks for the report and the connection.
            else if (forPilot.Contains(ask) && !ask.StoppedByPilot && (flight.EndQuestion is null || !AskIds.OnStand(ask.Id)))
            {
                yield return new(NeedsTag(flight, ask), ToastKind.NeedsYou, Clip(ask.Title, TitleLength),
                    NeedsBody(ask), [new("Open wayPoint", ToastPress.OpenAction)]);
            }
        }
        if (flight.TrackerGone is { } gone)
            yield return new($"needs-{flight.Id}-tracker-{gone.Since.ToUnixTimeSeconds()}", ToastKind.NeedsYou, Clip($"{flight.TrackedIn ?? "Your tracker"} is not running", TitleLength),
                $"Since {FlightBrief.Clock(gone.Since)}.", [new("Open wayPoint", ToastPress.OpenAction)]);
        if (flight.EndQuestion is { SendItAt: null, Later: false } end)
            yield return new($"needs-{flight.Id}-end", ToastKind.NeedsYou, end.AsksReport ? "Send the report?" : "End this flight?", EndBody(end), [new("Open wayPoint", ToastPress.OpenAction)]);
        if (flight is { Report: null, ReportValue: { Open: false, Is: ReportIs.Sent or ReportIs.MayBeSent } became } && flight.Asks.Any(a => a.Id == OldNames.TrackerComplete && a.State == "seen"))
        {
            var report = became.Is == ReportIs.Sent ? $"Report sent through {flight.TrackedIn ?? "your tracker"}" : PlanFlow.StartedSending(flight.TrackedIn ?? "Your tracker");
            yield return new($"done-{flight.Id}", ToastKind.FlightDone, Clip(callsign is null ? "Flight done" : $"Flight done · {callsign}", TitleLength),
                Clip($"{report}. Landing {Landing(flight)}, air time {FlightTime(flight)}.", BodyLength),
                [new("Open debrief", ToastPress.DebriefAction(flight.Id))]) { Unproven = became.Is != ReportIs.Sent };
        }
        foreach (var alert in (flight.Alerts ?? []).Where(a => !a.OnPage))
            yield return new($"alert-{flight.Id}-{alert.Id}", alert.Kind, Clip(alert.Title, TitleLength), Clip(alert.Body, BodyLength),
                [new("Open wayPoint", ToastPress.OpenAction)]) { Connected = alert.Connected };
    }

    /// <summary>Where it landed, and what waits. A locked screen shows it, so it names no flight.</summary>
    private static string EndBody(EndQuestionView end)
    {
        var where = end switch
        {
            { Why: EndWhy.Returned, Landed: { } at } => $"You turned back to {at}. ",
            { Why: EndWhy.Diverted, Landed: { } at, Planned: { } to } => $"You landed at {at}, not at {to}. ",
            { Why: EndWhy.AwayFromAirport } => "You landed away from any airport. ",
            _ => "",
        };
        // Beside a place there is no room for all three.
        var holds = (end.AsksReport, end.DisconnectsFirst, where) switch
        {
            (false, true, _) => "closed", (false, _, _) => "closed or disconnected",
            (_, true, "") => "sent or closed", (_, _, "") => "sent, closed or disconnected", _ => "sent",
        };
        return $"{where}Until you answer, nothing is {holds}.";
    }

    /// <summary>The ask's line, without the title where that is its first whole sentence: it is the notification's own title.</summary>
    public static string NeedsBody(AskView ask)
    {
        const string needs = "wayPoint needs you: ";
        var (title, line) = (ask.Title.TrimEnd('.'), ask.Line.Trim());
        var from = line.StartsWith(needs, StringComparison.Ordinal) ? needs.Length : 0;
        if (line.AsSpan(from).StartsWith(title, StringComparison.OrdinalIgnoreCase) && line.Skip(from + title.Length).FirstOrDefault('.') == '.') from += title.Length;
        if (from == 0) return line.Length == 0 ? GoesOn : Fit(line, BodyLength);
        line = line[from..].TrimStart('.', ' ');
        return line.Length == 0 ? GoesOn : Fit(char.ToUpperInvariant(line[0]) + line[1..], BodyLength);
    }

    /// <summary>The whole sentences that have room, from the first that fits: half a sentence can say the opposite. Cut at a word only where none fits.</summary>
    public static string Fit(string text, int length)
    {
        if (text.Length <= length) return text;
        var fits = "";
        foreach (var sentence in text.Replace(". ", ".\n").Replace("? ", "?\n").Split('\n'))
        {
            var more = fits.Length == 0 ? sentence : $"{fits} {sentence}";
            if (more.Length <= length) fits = more;
            else if (fits.Length > 0) break;
        }
        return fits.Length > 0 ? fits : Clip(text, length);
    }

    public static string Landing(FlightView flight) =>
        flight.Figures.Touchdown?.RateFpm is { } rate ? Rate(rate) : NotRecorded;

    public static string Rate(double fpm) => $"{Math.Round(fpm).ToString("N0", CultureInfo.InvariantCulture)} ft/min";

    public static string FlightTime(FlightView flight)
    {
        if (flight.Figures is not { TakeOffAt: { } up, LandedAt: { } down } || down < up) return NotRecorded;
        var minutes = (int)Math.Round((down - up).TotalMinutes);
        return minutes >= 60 ? $"{minutes / 60} h {minutes % 60:00} min" : $"{minutes} min";
    }

    /// <summary>Windows cuts what is longer; wayPoint cuts it first, at a word and never inside a character.</summary>
    public static string Clip(string text, int length)
    {
        if (text.Length <= length) return text;
        var cut = text[..(char.IsHighSurrogate(text[length - 2]) ? length - 2 : length - 1)];
        var space = cut.LastIndexOf(' ');
        return (space > length / 2 ? cut[..space] : cut).TrimEnd(' ', ',', '.') + "…";
    }
}
