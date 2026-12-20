using System.Text.Json;
using WayPoint.Core.Pegasus;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Plans;

/// <summary>What the flow knows for "wayPoint handles Pegasus": the log's facts, the presses and the words.</summary>
public sealed partial class PlanFlow
{
    private readonly HashSet<PegasusStep> _pegasusPresses = [];
    private bool _completed;
    private int _trackedLines, _sentLines, _startsFailed;

    /// <summary>What the pages say of the handling; null with the setting off. Set on the way out, as <see cref="Making"/> is.</summary>
    public PegasusWords? Handling { get; set; }

    public PegasusLogFacts Log => new(_readable, _completed, _trackedLines, _sentLines, _startsFailed);

    private void Count(PegasusSign sign, bool moved)
    {
        switch (sign)
        {
            case PegasusSign.TrackingStarted:
                _trackedLines++;
                _completed = false;
                break;
            case PegasusSign.OnGround or PegasusSign.Flying: _completed = false; break;
            // Before the flight has moved, it is the flight before's.
            case PegasusSign.Completed when moved: _completed = true; break;
            case PegasusSign.ReportSending: _sentLines++; break;
            case PegasusSign.StartFailed: _startsFailed++; break;
        }
    }

    public bool PegasusPressed(PegasusStep step) => _pegasusPresses.Contains(step);

    /// <summary>Written down before the press is made.</summary>
    public PlanEffects PressPegasus(PegasusStep step, DateTimeOffset now)
    {
        List<PlanEvent> events = [];
        _pegasusPresses.Add(step);
        Add(events, now, EventKind.PegasusPressed, new { step = JsonNamingPolicy.CamelCase.ConvertName(step.ToString()), at = now });
        return new(events);
    }

    private void RestorePress(string? detail)
    {
        try
        {
            using var doc = JsonDocument.Parse(detail ?? "{}");
            if (doc.RootElement.TryGetProperty("step", out var step) && Enum.TryParse<PegasusStep>(step.GetString(), true, out var parsed))
                _pegasusPresses.Add(parsed);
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

    /// <summary>wayPoint is at this Pegasus ask, and nothing of it is the pilot's to do.</summary>
    private bool PegasusWorks(AskId id) => Handling is { On: true } words && IsOpen(id) && words.Of(id) is { Works: true };

    /// <summary>wayPoint's own words for an open ask; without them only what is no longer true leaves the line.</summary>
    private static (string Title, string Line) Handled(PegasusWords words, AskId id, bool open, string title, string line) =>
        open && words.Of(id) is { } own ? (own.Title ?? title, own.Line)
            : (title, line.Replace(" wayPoint never files it for you.", "", StringComparison.Ordinal));

    private const string NotStarted = "Pegasus hasn't started the flight.";
    private const string DoubtedLine = NotStarted + " Start it there, or tap Done again to close this.";

    /// <summary>Said in place of "every step is done" while the log shows no tracking, with what there is to do; else null.</summary>
    public string? PegasusNotStarted(IReadOnlyList<AskView> asks)
    {
        var start = StateOf(AskId.StartPegasus);
        if (!WithPegasus || Handling is not { On: true } || !_readable || _tracking || start == "seen"
            || StateOf(AskId.MakePlan) != "seen" || StateOf(AskId.CompletePegasus) is not null) return null;
        // Off blocks the start goes before a refresh still open.
        var open = asks.Where(a => a.Id is "refreshPegasus" or "startPegasus" && a.State is "current" or "waiting").OrderByDescending(a => a.Amber).FirstOrDefault();
        var line = open is not null ? open.Line
            // Not raised yet: the aircraft is still to be loaded, which has an ask of its own.
            : start is null ? "" : PegasusPressed(PegasusStep.Start) ? "Look in Pegasus first." : "wayPoint needs you: start the flight in Pegasus.";
        return line.StartsWith(NotStarted, StringComparison.Ordinal) ? line : $"{NotStarted} {line}".TrimEnd();
    }
}
