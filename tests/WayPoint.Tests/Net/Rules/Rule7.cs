using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.Tests.Net;

/// <summary>Every page tells the same state.</summary>
internal static class Rule7
{
    public static IEnumerable<Break> Breaks(Evening evening)
    {
        HashSet<string> told = [];
        foreach (var m in evening.Moments)
            foreach (var b in m.State is { } state ? [.. Twice(m), .. Pairs(m, state), .. Counted(m, state)] : m.Down ? Array.Empty<Break>() : [new("7a", m.Step, "state", "a core runs, and tells no state")])
                if (told.Add($"{m.Core} {b.Rule} {b.At} {b.Says}")) yield return b;
        foreach (var e in evening.Cores.Where(e => e.Act is Act.Notify or Act.Card))
            if (Unsaid(evening, e) is { } says) yield return new("7d", evening.Step(e.At), $"notification {Kind(e)}", says);
    }

    /// <summary>The kind of a notification or a card, the first word of what the ledger has of it.</summary>
    public static ToastKind? Kind(Entry e) => Enum.TryParse<ToastKind>(e.What.Split(' ')[0], out var kind) ? kind : null;

    private static IEnumerable<Break> Twice(Moment m)
    {
        if (m.Page is null) yield return new("7a", m.Step, "state", "a page that asks for the state is given none");
        else if (m.Other.Count > 0) yield return new("7a", m.Step, $"state {string.Join(", ", m.Other)}", "a page that asks for it is given another one than those that listen");
    }

    /// <summary>Two fields that tell the same thing.</summary>
    private static IEnumerable<Break> Pairs(Moment m, Snapshot s)
    {
        Break Differ(string at, string says) => new("7b", m.Step, at, says);
        if (s is { Closing.State: "countdown" or "held" or "closing", Flight.Status: FlightStatus.Open or FlightStatus.Interrupted }) yield return Differ("closing", "the programs are being closed, and the flight is still open");
        if (s.Flight is not { } flight) yield break;

        foreach (var t in flight.Starting?.Tools ?? [])
            if (s.Tools.FirstOrDefault(x => x.Id == t.Id) is { } beside && t.State != "left" && Runs(t.State) != Runs(beside.State))
                yield return Differ($"tool {t.Id}", $"it is \"{beside.State}\" among the programs and \"{t.State}\" where they are started");
        if (s.Stage.Id is { } stage && flight.Stages.LastOrDefault()?.Id is var last && stage != last) yield return Differ("stage", $"the stage is {stage}, and the last of the flight's is {last?.ToString() ?? "none"}");
        if (flight.Network is { State: "online" } network && Waits.Questions(s).Any(q => q.At == "ask connect") && (network.Callsign is null || network.Callsign == network.Connect?.Callsign))
            yield return Differ("ask connect", "the pilot is asked to connect, and is online");
        if (flight.Network is { State: "notConnected" } && Waits.Questions(s).Any(q => q.At == "ask disconnect")) yield return Differ("ask disconnect", "the pilot is asked to disconnect, and is not connected");
        if (flight is { Status: FlightStatus.Completed, EndOpen: false })
        {
            // Not only those a page shows: the word "completed" is what hides the others.
            foreach (var ask in flight.Asks.Where(a => a.State is "current" or "waiting" && Trackers.Contains(a.Id))) yield return Differ("status", $"the flight is completed, and ask {ask.Id} is open");
            if (flight.Report is { MayBeSent: true }) yield return Differ("status", "the flight is completed, and whether its report was sent is not known");
        }
        if (flight is { AllOver: true } and not { Status: FlightStatus.Completed, EndOpen: false, Report: null, EndQuestion: null }) yield return Differ("put away", "the flight is put away, and something of it is open");
        if (s.UnsentReportFlight == flight.Id && flight.Report is null) yield return Differ("report", "its report is said to be not sent, and the flight itself says nothing of it");
        if (s.UnsentReportFlight != flight.Id && flight is { Closed: true, Report: not null }) yield return Differ("report", "the flight says that its report was not seen as sent, and nothing beside it does");
    }

    private static readonly HashSet<string> Trackers = [.. new[] { AskId.TrackerRefresh, AskId.TrackerStart, AskId.TrackerComplete }.Select(AskIds.Shown)];

    /// <summary>Null where the word says that it can't be told: against any other word that is another state.</summary>
    private static bool? Runs(string state) => state switch { "running" or "wasRunning" => true, "cantTell" => null, _ => false };

    /// <summary>All that is the pilot's to do. A sign-in that is waited for is that as well, and wayPoint's own limit once its time has passed.</summary>
    public static int Asking(Snapshot state) => Waits.Questions(state).Count(q => !q.Begins) + Waits.All(state).Count(w => w.Pilot || (w.On == "limited" && w.End <= state.Now));

    private static IEnumerable<Break> Counted(Moment m, Snapshot state)
    {
        var asks = Asking(state);
        if (m.Lock != asks) yield return new("7c", m.Step, "lock screen", $"it counts {(m.Lock > asks ? "more" : "less")} than what asks the pilot");
    }

    /// <summary>What is told must stand in the state of that step, or of the one before it.</summary>
    private static string? Unsaid(Evening evening, Entry e)
    {
        var kind = Kind(e);
        if (kind is ToastKind.Tray or ToastKind.Test) return null;
        var states = new[] { evening.Told(e), evening.During(e.At, e.Who) }.Select(m => m?.State).OfType<Snapshot>().ToList();
        return states.Any(s => Said(s, kind, e.What[(e.What.IndexOf(' ') + 1)..])) ? null
            : kind switch { ToastKind.NeedsYou => "it says that the pilot is needed, and nothing asks", ToastKind.FlightDone => "it says that the flight is done, and its report is not sent", null => "it is of a kind nobody knows", _ => "nothing in the state says so" };
    }

    private static bool Said(Snapshot s, ToastKind? kind, string tag)
    {
        if (kind == ToastKind.Update) return s.Update is { State: Core.Updates.UpdateState.Newer } update && tag == $"update-{update.Version}-{update.Build}";
        if (tag == $"parked-{s.ParkedDisconnect?.FlightId}") return kind == (s.ParkedDisconnect!.At is null ? ToastKind.FlightDone : ToastKind.Countdown);
        if (s.Flight is not { } flight) return false;
        return kind switch
        {
            ToastKind.NeedsYou => flight.Alerts?.Any(a => a.Kind == kind && tag == $"alert-{flight.Id}-{a.Id}") == true || (flight.EndQuestion is { SendItAt: null, Later: false } && tag == $"needs-{flight.Id}-end") || flight.Asks.Any(a => tag == $"needs-{flight.Id}-{a.Id}-{a.RaisedAt.ToUnixTimeSeconds()}"
                && (Waits.Questions(s).Any(q => q.At == $"ask {a.Id}") || Waits.All(s).Any(w => w.Pilot && w.At == $"ask {a.Id}"))),
            ToastKind.Countdown => flight.Asks.Any(a => a.Countdown is { } count && tag == $"countdown-{flight.Id}-{a.Id}-{count.Round}"),
            ToastKind.FlightDone => tag == $"done-{flight.Id}" && flight is { Report: null, ReportValue: { Open: false, Is: ReportIs.Sent or ReportIs.MayBeSent } } && s.UnsentReportFlight != flight.Id && flight.Asks.Any(a => a.Id == AskIds.Shown(AskId.TrackerComplete) && a.State == "seen"),
            null => false,
            _ => (ToastRules.IsMessage(kind.Value) && tag == ToastRules.LockedMessages && flight.Alerts?.Any(a => a.Kind == kind) == true) || flight.Alerts?.Any(a => a.Kind == kind && tag == $"alert-{flight.Id}-{a.Id}") == true,
        };
    }
}
