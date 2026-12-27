using WayPoint.Core.Recording;

namespace WayPoint.Core.Insights;

/// <summary>
/// The flight's time without its pauses, and what spoils a stretch of it: a silence that no pause explains, a
/// raised sim rate or slew. Rows in seq order.
/// </summary>
internal sealed class Timeline
{
    private const double GapSeconds = 10;
    private readonly IReadOnlyList<TrackRow> _rows;
    private readonly List<(DateTimeOffset From, DateTimeOffset To)> _pauses = [];
    /// <summary>Unpaused seconds from the first row to each row.</summary>
    private readonly double[] _at;

    public Timeline(IReadOnlyList<TrackRow> rows, IReadOnlyList<EventRow> events)
    {
        _rows = rows;
        DateTimeOffset? on = null;
        foreach (var e in events)
        {
            if (e.Kind == EventKind.PauseOn) on ??= e.At;
            else if (e.Kind == EventKind.PauseOff && on is { } from) { _pauses.Add((from, e.At)); on = null; }
        }
        // A pause that was never ended lasts until the aircraft is seen unpaused again.
        if (on is { } open) _pauses.Add((open, rows.FirstOrDefault(r => r.At > open && !r.Paused)?.At ?? DateTimeOffset.MaxValue));

        _at = new double[rows.Count];
        for (var i = 1; i < rows.Count; i++) _at[i] = _at[i - 1] + Running(rows[i - 1], rows[i]);
    }

    private double Running(TrackRow a, TrackRow b) => a.Paused || b.Paused ? 0 : Outside(a.At, b.At);

    /// <summary>Seconds between two moments that no pause event covers.</summary>
    private double Outside(DateTimeOffset from, DateTimeOffset to)
    {
        var seconds = (to - from).TotalSeconds;
        foreach (var pause in _pauses)
        {
            var (a, b) = (pause.From > from ? pause.From : from, pause.To < to ? pause.To : to);
            if (b > a) seconds -= (b - a).TotalSeconds;
        }
        return Math.Max(0, seconds);
    }

    private double At(DateTimeOffset time)
    {
        if (_rows.Count == 0) return 0;
        // The last row at or before the moment.
        var (i, last) = (0, _rows.Count - 1);
        while (i < last)
        {
            var middle = (i + last + 1) / 2;
            if (_rows[middle].At <= time) i = middle;
            else last = middle - 1;
        }
        var after = _rows[i].Paused || time <= _rows[i].At ? 0 : Outside(_rows[i].At, time);
        return _at[i] + Math.Min(after, i + 1 < _rows.Count ? _at[i + 1] - _at[i] : after);
    }

    public double Seconds(DateTimeOffset from, DateTimeOffset to) => Math.Max(0, At(to) - At(from));

    /// <summary>A silence that no pause explains, between a row at or after <paramref name="from"/> and one at or before <paramref name="to"/>.</summary>
    public bool Silent(DateTimeOffset from, DateTimeOffset to)
    {
        for (var i = 1; i < _rows.Count && _rows[i].At <= to; i++)
            if (_rows[i - 1].At >= from && Silence(i)) return true;
        return false;
    }

    /// <summary>The row comes after a silence.</summary>
    private bool Silence(int i) => Outside(_rows[i - 1].At, _rows[i].At) > GapSeconds && !(_rows[i].Paused && _rows[i - 1].Paused);

    /// <returns>The reason nothing of this stretch can be told (gap, simRate or slew), or null.</returns>
    public string? Fault(DateTimeOffset from, DateTimeOffset to)
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            // A silence that ends on the first row counts: that row is only the first one seen of what starts there.
            if (i > 0 && row.At >= from && _rows[i - 1].At < to && Silence(i)) return Reasons.Gap;
            if (row.At < from || row.At > to) continue;
            if (row.Sample.SimRate > 1) return Reasons.SimRate;
            if (row.Sample.Slew == true) return Reasons.Slew;
        }
        return null;
    }
}
