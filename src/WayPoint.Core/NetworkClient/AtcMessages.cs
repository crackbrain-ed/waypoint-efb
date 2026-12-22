using System.Globalization;
using System.Text.Json.Serialization;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.NetworkClient;

/// <summary>One row of "ATC is calling you".</summary>
/// <param name="Frequency">As "120.805"; null for a private message, and when it can't be read.</param>
public sealed record AtcMessageView(
    int N, MessageKind Kind, string From, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Frequency,
    DateTimeOffset At, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text)
{
    public override string ToString() => $"{nameof(AtcMessageView)} {N}";
}

/// <summary>What controllers sent the pilot of the flight on screen. In memory only, and gone with the flight.</summary>
public sealed class AtcMessages
{
    public const int Most = 5;
    /// <summary>Placeholder value.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(10);

    private sealed class Row(AtcMessageView view)
    {
        public AtcMessageView View => view;
        public bool Shown;
    }

    private readonly List<Row> _rows = [];
    /// <summary>Counts on over flights, so no two messages of a run share a number.</summary>
    private int _last;

    public AtcMessageView Add(AtcSaid said, DateTimeOffset now)
    {
        var view = new AtcMessageView(++_last, said.Kind, said.From, Words(said.Frequency), now, said.Text);
        _rows.Insert(0, new(view));
        return view;
    }

    /// <summary>The rows too old or too many, taken out: their numbers.</summary>
    public IReadOnlyList<int> Prune(DateTimeOffset now)
    {
        var gone = _rows.Where((r, i) => i >= Most || now - r.View.At >= KeptFor).ToList();
        foreach (var row in gone) _rows.Remove(row);
        return gone.Select(r => r.View.N).ToList();
    }

    public void Clear() => _rows.Clear();

    /// <summary>The newest first. Null without any.</summary>
    /// <param name="quiet">A critical phase: only what was shown before it.</param>
    public IReadOnlyList<AtcMessageView>? View(bool quiet)
    {
        if (!quiet) _rows.ForEach(r => r.Shown = true);
        var shown = _rows.Where(r => r.Shown).Select(r => r.View).ToList();
        return shown.Count > 0 ? shown : null;
    }

    /// <summary>The client's number as it is tuned: 20805 is 120.805. Null for what is no VHF air band frequency.</summary>
    public static string? Words(int? frequency) =>
        frequency is >= 18000 and <= 36975 and var f ? string.Create(CultureInfo.InvariantCulture, $"1{f / 1000:00}.{f % 1000:000}") : null;

    /// <summary>Title and body of the Windows notification.</summary>
    public static (string Title, string Body) Told(AtcMessageView m) => m switch
    {
        { Kind: MessageKind.Selcal } => ($"SELCAL from {m.From}", (m.Frequency is null ? "" : $"On {m.Frequency}. ") + "Answer on the radio."),
        { Kind: MessageKind.Radio, Frequency: not null } => ($"{m.From} on {m.Frequency}", m.Text!),
        _ => ($"{m.From} is calling you", m.Text!),
    };
}
