using System.Globalization;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.NetworkClient;

/// <summary>
/// What other pilots wrote and was not told yet, the newest text of each, and how often one may be told: a chat or a flood must
/// not fill the sim. In memory only, and gone with the flight.
/// </summary>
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

    /// <summary>The one to tell now, the longest waiting first. <c>Before</c> is the id of what was told of the same pilot.</summary>
    public (string Id, string Title, string Body, DateTimeOffset At, string? Before)? Next(DateTimeOffset now)
    {
        if (_told.Count >= Most || _told.Exists(t => now - t.At < OfAny)) return null;
        var place = _waiting.FindIndex(w => !_told.Exists(t => t.From == w.From && now - t.At < OfOne));
        if (place < 0) return null;
        var (from, text, at) = _waiting[place];
        _waiting.RemoveAt(place);
        var before = _told.FindLast(t => t.From == from).Id;
        var id = $"pilot:{++_last}";
        _told.Add((id, from, now));
        return (id, now - at < Late ? from : $"{from} at {FlightBrief.Clock(at)}", text, at, before);
    }

    /// <summary>The ids of those told too long ago, taken out.</summary>
    public IReadOnlyList<string> Prune(DateTimeOffset now)
    {
        List<string> gone = [.. _told.Where(t => now - t.At >= AtcMessages.KeptFor).Select(t => t.Id)];
        _told.RemoveAll(t => gone.Contains(t.Id));
        return gone;
    }

    public void Clear()
    {
        _waiting.Clear();
        _told.Clear();
    }

    /// <summary>On one line, and without the signs nobody sees: some turn the direction of writing, so a text reads as another one.</summary>
    private static string Words(string? text) => string.Join(' ',
        string.Concat((text ?? "").Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format).Select(c => char.IsControl(c) ? ' ' : c))
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
