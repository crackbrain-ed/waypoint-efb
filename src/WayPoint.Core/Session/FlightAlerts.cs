using WayPoint.Core.Notifications;

namespace WayPoint.Core.Session;

/// <summary>One thing the pilot is told once: a Windows notification, and a toast on an open page.</summary>
/// <param name="Id">The same for the same event, so raising it again tells nothing new.</param>
/// <param name="Loud">Shown in a critical phase too: afterwards it would be too late.</param>
public sealed record FlightAlert(string Id, ToastKind Kind, string Title, string Body, DateTimeOffset At,
    [property: System.Text.Json.Serialization.JsonIgnore] bool Loud = false)
{
    /// <summary>Of <see cref="ToastKind.OffNetwork"/>: the flight is on the network again. Its card in the sim is not the red one.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Connected { get; init; }
    /// <summary>An open page says it, in a critical phase too, and no notification does.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool OnPage { get; init; }
    /// <summary>A controller's private message: told in an emergency too.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Private { get; init; }
    /// <summary>Title and body may hold a controller's words: not even by accident in a log.</summary>
    public override string ToString() => Id;
}

/// <summary>What the flight on screen has to tell. In memory only: a restart tells nothing old.</summary>
public sealed class FlightAlerts
{
    private readonly List<FlightAlert> _held = [];
    /// <summary>Told already: a critical phase that begins later takes nothing away.</summary>
    private readonly HashSet<string> _told = [];
    private readonly HashSet<string> _waited = [];

    public void Raise(FlightAlert alert)
    {
        if (_held.All(a => a.Id != alert.Id)) _held.Add(alert);
    }

    /// <summary>It is held, and was shown.</summary>
    public bool Told(string id) => _told.Contains(id);

    /// <summary>No longer true: its notification goes too.</summary>
    public void Drop(string id) => Forget(a => a.Id == id);

    public void DropAll(ToastKind kind) => Forget(a => a.Kind == kind);

    public void Clear() => Forget(_ => true);

    private void Forget(Predicate<FlightAlert> which)
    {
        foreach (var alert in _held.FindAll(which)) _told.Remove(alert.Id);
        _held.RemoveAll(which);
    }

    /// <summary>In the order they are told, by kind and the newest first. Null without any.</summary>
    /// <param name="quiet">A critical phase: the others wait. Of those still held afterwards the newest of each kind is told, and the older ones go.</param>
    /// <param name="all">An emergency: also those wait that a critical phase lets through, but for a private message, and each of them is told after it.</param>
    public IReadOnlyList<FlightAlert>? View(bool quiet, bool all = false)
    {
        if (quiet) _waited.UnionWith(_held.Where(a => !a.Loud && !a.OnPage && !_told.Contains(a.Id)).Select(a => a.Id));
        else if (_waited.Count > 0)
        {
            var older = _held.Where(a => _waited.Contains(a.Id)).Reverse().GroupBy(a => a.Kind).SelectMany(k => k.OrderByDescending(a => a.At).Skip(1)).ToHashSet();
            _held.RemoveAll(older.Contains);
            _waited.Clear();
        }
        var now = _held.Where(a => all ? a.Private : a.Loud || a.OnPage || !quiet || _told.Contains(a.Id)).OrderBy(a => a.Kind).ThenByDescending(a => a.At).ToList();
        _told.UnionWith(now.Select(a => a.Id));
        return now.Count > 0 ? now : null;
    }
}
