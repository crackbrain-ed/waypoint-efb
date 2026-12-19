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
    private bool PegasusWorks(AskId id) => Handling is { On: true } words && IsOpen(id)
        && (id == AskId.RefreshPegasus ? words.Refresh : id == AskId.StartPegasus ? words.Start : null) is { Works: true };

    /// <summary>Only what is no longer true leaves the lines.</summary>
    private static (string Title, string Line, string? Note) Handled(PegasusWords words, AskId id, bool open, string title, string line)
    {
        line = line.Replace(" wayPoint can't press this for you: Pegasus has no way in.", "", StringComparison.Ordinal)
            .Replace(" wayPoint never files it for you.", "", StringComparison.Ordinal);
        // Off blocks the start is the pilot's: by then wayPoint's own words are gone.
        if (open && (id == AskId.RefreshPegasus ? words.Refresh : id == AskId.StartPegasus ? words.Start : null) is { } own)
            return (own.Title, own.Line, own.Note);
        if (!open || words.Ask != id) return (title, line, null);
        return words.Title is { } send ? (send, "The summary is open in Pegasus: press Submit there.", words.Note)
            : (title, words.Line ?? line, words.Note);
    }
}
