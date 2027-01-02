using System.Globalization;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.NetworkClient;

/// <summary>What other pilots wrote and was not told yet, the newest text of each, and how often one may be told: a flood must not
/// fill the sim. In memory only, and gone with the flight.</summary>
public sealed class PilotMessages
{
    /// <summary>Told in <see cref="AtcMessages.KeptFor"/>, of all pilots; as many wait, and beyond them the oldest goes.</summary>
    public const int Most = 10;
    /// <summary>Between two of one pilot, and between two of any.</summary>
    public static readonly TimeSpan OfOne = TimeSpan.FromMinutes(1), OfAny = TimeSpan.FromSeconds(20);
    /// <summary>Told later than this, it says when it came.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromMinutes(1);

    private readonly List<(string From, string Text, DateTimeOffset At)> _waiting = [];
    private readonly List<(string Id, string From, DateTimeOffset At)> _told = [];
    /// <summary>Counted on the lock and not read, the newest text of each pilot. After the unlock they wait again, however old.</summary>
    private readonly List<(string Id, string From, string Text, DateTimeOffset At)> _unread = [];
    private int _last;

    /// <summary>False for a text without a word.</summary>
    public bool Add(AtcSaid said, DateTimeOffset now)
    {
        if (Words(said.Text) is not { Length: > 0 } text) return false;
        var place = _waiting.FindIndex(w => w.From == said.From);
        if (place >= 0) _waiting[place] = (said.From, text, now);
        else _waiting.Add((said.From, text, now));
        if (_waiting.Count > Most) _waiting.RemoveAt(0);
        return true;
    }

    /// <summary>The one to tell now, the longest waiting first. Locked it has no words. <c>Before</c> is the id of what was told of the same pilot.</summary>
    public (string Id, string Title, string Body, DateTimeOffset At, string? Before)? Next(DateTimeOffset now, bool locked)
    {
        if (_told.Count >= Most || _told.Exists(t => now - t.At < OfAny)) return null;
        var place = _waiting.FindIndex(w => !_told.Exists(t => t.From == w.From && now - t.At < OfOne));
        if (place < 0) return null;
        var (from, text, at) = _waiting[place];
        _waiting.RemoveAt(place);
        var before = _told.FindLast(t => t.From == from).Id;
        var id = $"pilot:{++_last}";
        _told.Add((id, from, now));
        if (locked)
        {
            before = _unread.Find(u => u.From == from).Id ?? before;
            _unread.RemoveAll(u => u.From == from);
            _unread.Add((id, from, text, at));
            return (id, "", "", at, before);
        }
        return (id, now - at < Late ? from : $"{from} at {FlightBrief.Clock(at)}", text, at, before);
    }

    /// <summary>The ids of those told too long ago, taken out. Locked, the unread stand; after it they wait to be told, the oldest first.</summary>
    public IReadOnlyList<string> Prune(DateTimeOffset now, bool locked)
    {
        var back = _unread.Take(locked ? _unread.Count - Most : _unread.Count).ToList();
        _unread.RemoveRange(0, back.Count);
        if (!locked && back.Count > 0)
        {
            _told.RemoveAll(t => back.Exists(u => u.Id == t.Id));
            _waiting.AddRange(back.Where(u => !_waiting.Exists(w => w.From == u.From)).Select(u => (u.From, u.Text, u.At)));
            _waiting.Sort((a, b) => a.At.CompareTo(b.At));
            if (_waiting.Count > Most) _waiting.RemoveRange(0, _waiting.Count - Most);
        }
        List<string> old = [.. _told.Where(t => now - t.At >= AtcMessages.KeptFor).Select(t => t.Id)];
        _told.RemoveAll(t => old.Contains(t.Id));
        return [.. old.Where(id => !_unread.Exists(u => u.Id == id)), .. back.Select(u => u.Id)];
    }

    public void Clear()
    {
        _waiting.Clear();
        _told.Clear();
        _unread.Clear();
    }

    /// <summary>On one line, and without the signs nobody sees: some turn the direction of writing, so a text reads as another one.</summary>
    private static string Words(string? text) => string.Join(' ',
        string.Concat((text ?? "").Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format).Select(c => char.IsControl(c) ? ' ' : c))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
