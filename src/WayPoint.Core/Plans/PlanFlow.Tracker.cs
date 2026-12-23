using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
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

    private void Count(TrackerSign sign, bool moved)
    {
        switch (sign)
        {
            case TrackerSign.TrackingStarted:
                _trackedLines++;
                _completed = false;
                break;
            case TrackerSign.OnGround or TrackerSign.Flying: _completed = false; break;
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

    private void RestorePress(string? detail)
    {
        try
        {
            using var doc = JsonDocument.Parse(detail ?? "{}");
            if (doc.RootElement.TryGetProperty("step", out var step) && Enum.TryParse<TrackerStep>(step.GetString(), true, out var parsed))
                _trackerPresses.Add(parsed);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { }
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
            : (title, line.Replace(" wayPoint never files it for you.", "", StringComparison.Ordinal));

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
        if (!WithTracker || Handling is not { On: true } || !_readable || _tracking || start == "seen"
            || StateOf(AskId.MakePlan) != "seen" || StateOf(AskIds.Of(TrackerStep.Complete)) is not null) return null;
        // Off blocks the start goes before a refresh still open.
        var open = asks.Where(a => (a.Id == AskIds.Shown(AskIds.Of(TrackerStep.Refresh)) || a.Id == AskIds.Shown(AskIds.Of(TrackerStep.Start))) && a.State is "current" or "waiting").OrderByDescending(a => a.Amber).FirstOrDefault();
        var line = open is not null ? open.Line
            // Not raised yet: the aircraft is still to be loaded, which has an ask of its own.
            : start is null ? "" : TrackerPressed(TrackerStep.Start) ? $"Look in {TheTracker} first." : $"wayPoint needs you: start the flight in {TheTracker}.";
        return line.StartsWith(NotStarted, StringComparison.Ordinal) ? line : $"{NotStarted} {line}".TrimEnd();
    }
}
