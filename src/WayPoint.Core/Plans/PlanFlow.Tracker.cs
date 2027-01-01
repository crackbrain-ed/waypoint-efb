using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Tracking;

namespace WayPoint.Core.Plans;

/// <summary>What the flow knows for "wayPoint handles it": the log's facts, the presses and the words.</summary>
public sealed partial class PlanFlow
{
    private readonly HashSet<TrackerStep> _trackerPresses = [];
    private bool _completed;
    private int _trackedLines, _sentLines, _startsFailed;

    /// <summary>What the pages say of the handling; null with the setting off. Set on the way out, as <see cref="Making"/> is.</summary>
    public TrackerWords? Handling { get; set; }

    public TrackerLogFacts Log => new(_readable, _completed, _trackedLines, _sentLines, _startsFailed);

    /// <summary>The log has said, since this flight moved, that its report was being sent.</summary>
    public bool ReportSending => _sending;

    /// <summary>What the log's line alone says: not that the report went through.</summary>
    public static string StartedSending(string tracker) => $"{tracker} started sending your report";

    private bool _looksAgain, _otherTracked, _flownInLog, _seenRunning;
    /// <summary>When the start was asked for again: one time for one restart, so it is told once.</summary>
    private DateTimeOffset? _askedAgainAt;

    /// <summary>The flight was started in the tracker before wayPoint was closed, and nothing has shown since that it is still recorded.</summary>
    public bool LooksAgain => _looksAgain;
    /// <summary>While the look is on only the line that tracking started counts: a phase names no flight, and may be another's.</summary>
    public bool LogTracks => _tracking && (!_looksAgain || (_trackedLines > 0 && !_otherTracked));

    /// <summary>In flight an ask of before the restart is not held against a flight the log shows flown. The look goes on, and asks again when it finds nothing.</summary>
    private bool RestsInFlight => _looksAgain && _tracking && _flownInLog && !_otherTracked && _askedAgainAt is null;

    /// <summary>What a look after the restart showed: a flight that is not recorded is asked for again, one that is goes on without a word.</summary>
    public PlanEffects LookedAgain(StillTracks seen, DateTimeOffset now)
    {
        if (!_looksAgain) return PlanEffects.None;
        // Any other look says nothing of whose flight the log speaks of.
        if (seen == StillTracks.OtherFlight) _otherTracked = true;
        else if (seen is StillTracks.Yes or StillTracks.Nothing) _otherTracked = false;
        if (seen == StillTracks.CantTell) return PlanEffects.None;
        List<PlanEvent> events = [];
        if (seen == StillTracks.Yes)
        {
            _looksAgain = false;
            if (IsOpen(AskId.TrackerRefresh)) Close(events, AskId.TrackerRefresh, "seen", $"Your booking shows in {TheTracker}", now);
            if (IsOpen(AskId.TrackerStart)) Close(events, AskId.TrackerStart, "seen", $"Tracking started in {TheTracker}", now);
        }
        else if (_asks.TryGetValue(AskId.TrackerStart, out var start))
        {
            (start.Done, start.Close, start.ClosedAt, start.Fact) = (false, "seen", null, null);
            start.RaisedAt = _askedAgainAt ??= now;
        }
        Advance(now, events);
        return new(events);
    }

    /// <summary>The window shows this flight under way, whoever started it and whenever: there is nothing left to refresh or start.</summary>
    public PlanEffects TrackerRuns(DateTimeOffset now)
    {
        if (_seenRunning) return PlanEffects.None;
        _seenRunning = true;
        List<PlanEvent> events = [];
        Advance(now, events);
        return new(events);
    }

    /// <summary>wayPoint pressed on the way to the start before it was closed, and what became of that is still to be read.</summary>
    private bool _pressedBefore;
    private bool? _nothingHeld;
    private DateTimeOffset _startPressedAt;

    /// <summary>The log is to be read back for whether the tracker holds a flight at all.</summary>
    public bool AsksHeld => _pressedBefore && _nothingHeld is null;

    /// <summary>
    /// The presses of before the restart are lost: the tracker started anew or never took them, and its log would show it by now. A start
    /// of the pilot's own is never made wayPoint's.
    /// </summary>
    public bool PressesLost(DateTimeOffset now) => _pressedBefore && _readable && _nothingHeld == true && _trackedLines == 0 && now - _startPressedAt >= TrackerRules.TrackingWait;

    /// <summary>The way to the start begins again, as at a first one. The file keeps the old presses, so another restart reads the log again.</summary>
    public PlanEffects PrepareAnew(DateTimeOffset now)
    {
        _trackerPresses.ExceptWith(TrackerHandling.Prepares);
        (_pressedBefore, _looksAgain, _otherTracked) = (false, false, false);
        foreach (var id in new[] { AskId.TrackerRefresh, AskId.TrackerStart })
            if (_asks.TryGetValue(id, out var ask) && ask.Close == "seen") (ask.Done, ask.ClosedAt, ask.Fact) = (false, null, null);
        List<PlanEvent> events = [];
        Advance(now, events);
        return new(events);
    }

    /// <summary>The refresh's ask is open once more, unless the pilot answered it.</summary>
    public PlanEffects RefreshAgain(DateTimeOffset now)
    {
        if (_asks.TryGetValue(AskId.TrackerRefresh, out var ask) && ask is { Done: true, Close: "seen" }) (ask.Done, ask.ClosedAt, ask.Fact) = (false, null, null);
        List<PlanEvent> events = [];
        Advance(now, events);
        return new(events);
    }

    private void Count(TrackerSign sign, bool moved)
    {
        if (sign == TrackerSign.ProgramStarted) _nothingHeld = true;
        else if (sign != TrackerSign.StartFailed) _nothingHeld = false;
        switch (sign)
        {
            case TrackerSign.TrackingStarted:
                _trackedLines++;
                _completed = false;
                break;
            case TrackerSign.OnGround or TrackerSign.Flying:
                _completed = false;
                _flownInLog |= moved && sign == TrackerSign.Flying;
                break;
            // Before the flight has moved, it is the flight before's.
            case TrackerSign.Completed when moved: _completed = true; break;
            case TrackerSign.ReportSending: _sentLines++; break;
            case TrackerSign.StartFailed: _startsFailed++; break;
        }
    }

    public bool TrackerPressed(TrackerStep step) => _trackerPresses.Contains(step);

    /// <summary>Written down before the press is made.</summary>
    public PlanEffects PressTracker(TrackerStep step, DateTimeOffset now)
    {
        List<PlanEvent> events = [];
        _trackerPresses.Add(step);
        Add(events, now, EventKind.TrackerPressed, new { step = JsonNamingPolicy.CamelCase.ConvertName(step.ToString()), at = now });
        return new(events);
    }

    private void RestorePress(string? detail, DateTimeOffset at)
    {
        try
        {
            using var doc = JsonDocument.Parse(detail ?? "{}");
            if (doc.RootElement.TryGetProperty("step", out var step) && Enum.TryParse<TrackerStep>(step.GetString(), true, out var parsed))
            {
                _trackerPresses.Add(parsed);
                if (parsed == TrackerStep.Start) _startPressedAt = at;
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { }
    }

    /// <summary>The pilot left out the start in the tracker. A tracking that its log shows later closes that ask as seen, and this stays.</summary>
    public bool StartLeftOut { get; private set; }

    /// <summary>The tracker does not run and the pilot goes on without it: its refresh and its start are left out, also one not raised yet.</summary>
    public (CommandResult Result, PlanEffects Effects) WithoutTracker(AskId id, DateTimeOffset now)
    {
        if (!_asks.TryGetValue(id, out var ask)) return (CommandResult.NoAsk, PlanEffects.None);
        if (ask.Done) return (CommandResult.AskClosed, PlanEffects.None);
        List<PlanEvent> events = [];
        if (!_asks.ContainsKey(AskId.TrackerStart)) _asks[AskId.TrackerStart] = new() { RaisedAt = now };
        foreach (var both in new[] { AskId.TrackerRefresh, AskId.TrackerStart })
            if (IsOpen(both)) Close(events, both, "skipped", null, now);
        Advance(now, events);
        return (CommandResult.Ok, new(events));
    }

    /// <summary>Closes an ask on what wayPoint saw its own press come to.</summary>
    public PlanEffects CloseHandled(AskId id, string fact, DateTimeOffset now)
    {
        if (!IsOpen(id)) return PlanEffects.None;
        List<PlanEvent> events = [];
        Close(events, id, "seen", fact, now);
        Advance(now, events);
        return new(events);
    }

    /// <summary>wayPoint is at this ask of the tracker's, and nothing of it is the pilot's to do.</summary>
    private bool TrackerWorks(AskId id) => Handling is { On: true } words && IsOpen(id) && words.Of(id) is { Works: true };

    /// <summary>wayPoint's own words for an open ask; without them only what is no longer true leaves the line.</summary>
    private static (string Title, string Line) Handled(TrackerWords words, AskId id, bool open, string title, string line) =>
        open && words.Of(id) is { } own ? (own.Title ?? title, own.Line)
            : (title, line.Replace(NeverSends, "", StringComparison.Ordinal));

    /// <summary>The flight tracker of this flow; null when it has none.</summary>
    private readonly PluginEntry? _tracker;

    private string TrackerName => _tracker?.Called ?? "Your tracker";
    /// <summary>The same inside a sentence.</summary>
    private string TheTracker => _tracker?.Called ?? "your tracker";

    private string NotStarted => $"{TrackerName} hasn't started the flight.";

    /// <summary>The tracker's own part of the flight on the page, under its key: what <see cref="TrackerNotStarted"/> says; null when that is nothing.</summary>
    public Dictionary<string, object>? OfTracker(IReadOnlyList<AskView> asks) =>
        _tracker is { Id: var id } && TrackerNotStarted(asks) is { } line ? new() { [$"{id}NotStarted"] = line } : null;

    /// <summary>Said in place of "every step is done" while the log shows no tracking, with what there is to do; else null.</summary>
    public string? TrackerNotStarted(IReadOnlyList<AskView> asks)
    {
        var start = StateOf(AskIds.Of(TrackerStep.Start));
        // Nobody can tell yet, or the tracker asks: that it has not started the flight is not known.
        if (_looksAgain && !LogTracks && Handling is { On: true, Still: null or StillTracks.CantTell or StillTracks.Asks } again)
            return again.Still == StillTracks.Asks ? again.Start?.Line : again.Unsure;
        if (!WithTracker || Handling is not { On: true } || !_readable || LogTracks || _seenRunning || start == "seen" || StartLeftOut
            || StateOf(AskId.MakePlan) != "seen" || StateOf(AskIds.Of(TrackerStep.Complete)) is not null) return null;
        // Off blocks the start goes before a refresh still open.
        var open = asks.Where(a => (a.Id == AskIds.Shown(AskIds.Of(TrackerStep.Refresh)) || a.Id == AskIds.Shown(AskIds.Of(TrackerStep.Start))) && a.State is "current" or "waiting").OrderByDescending(a => a.Amber).FirstOrDefault();
        var line = open is not null ? open.Line switch { "" => $"{open.Title}.", BookingReady => $"{open.Title}: your booking is ready.", var said => said }
            // Not raised yet: the aircraft is still to be loaded, which has an ask of its own.
            : start is null ? "" : TrackerPressed(TrackerStep.Start) ? $"Look in {TheTracker} first." : $"wayPoint needs you: start the flight in {TheTracker}.";
        return line.StartsWith(NotStarted, StringComparison.Ordinal) ? line : $"{NotStarted} {line}".TrimEnd();
    }
}
