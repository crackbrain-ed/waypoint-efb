using System.Globalization;
using System.Text.RegularExpressions;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Stages;
using WayPoint.Core.Weather;

namespace WayPoint.Core.Network;

/// <summary>
/// Tells between take-off and landing that a new ATIS of the destination has another runway or QNH. It holds values of a fixed
/// form only, never the words of an ATIS: a person writes those. In memory only: a restart tells nothing old.
/// </summary>
public sealed partial class ArrivalWatch(FlightAlerts alerts)
{
    /// <summary>From so much on another QNH is told, against the one last told or first known.</summary>
    public const int StepHpa = 2, StepHundredthsInHg = 6;

    /// <summary>What the next is compared with, and the letter it was looked at under: the runways as last read, the QNH as last told or first known.</summary>
    private sealed record Kept<T>(T Value, string Letter);
    /// <param name="Value">In whole hPa, or whole hundredths of an inch.</param>
    private sealed record Qnh(int Value, bool Inches)
    {
        public string Text => Inches ? (Value / 100m).ToString("0.00", CultureInfo.InvariantCulture) : Value.ToString(CultureInfo.InvariantCulture);
        public bool IsAStepFrom(Qnh other) => Inches == other.Inches && Math.Abs(Value - other.Value) >= (Inches ? StepHundredthsInHg : StepHpa);
    }
    /// <param name="Was">Null: it is said as it is now, and not called changed.</param>
    /// <param name="Shown">An alert with it was shown: the next one says only that it is still so.</param>
    private sealed record Change<T>(T? Was, T Now, bool Shown = false) where T : class;

    private string? _icao, _station;
    private DateTimeOffset? _seenAt;
    private Kept<IReadOnlyList<string>>? _runways;
    private Kept<Qnh>? _qnh;
    /// <summary>The one alert held.</summary>
    private (string Id, Change<IReadOnlyList<string>>? Runways, Change<Qnh>? Qnh)? _told;

    [GeneratedRegex(@"\A[A-Z0-9]{4}\z")]
    private static partial Regex Code();
    [GeneratedRegex(@"\A[A-Z]\z")]
    private static partial Regex OneLetter();
    [GeneratedRegex(@"\A(?:0[1-9]|[12][0-9]|3[0-6])[LCR]?\z")]
    private static partial Regex Runway();

    private const string Word = @"(?:RUNWAYS?|RWYS?)";
    private const string Spelled = @"(?:ZERO|ONE|TWO|THREE|TREE|FOUR|FIVE|FIFE|SIX|SEVEN|EIGHT|NINE|NINER)(?![A-Z])";
    private const string Number = @"(?:0[1-9]|[12][0-9]|3[0-6])[LCR]?(?![0-9A-Z])";
    /// <summary>A place where a runway is named, or landing is said with a number and no word for a runway.</summary>
    [GeneratedRegex($@"\b{Word}(?![A-Z])[^0-9A-Z]*(?:IN\s+USE\b[^0-9A-Z]*)?(?:(?:IS|ARE)\b[^0-9A-Z]*)?(?:[0-9]|{Spelled})|\b(?:LANDING|LDG|ARRIVALS?|ARR)[^0-9A-Z]+[0-9]{{1,2}}[LCR]?(?![0-9A-Z])")]
    private static partial Regex Named();
    /// <summary>One that is read to its end, in the form <see cref="AtisRunway"/> reads.</summary>
    [GeneratedRegex($@"\G{Word}\s+(?:IN USE\s+(?:IS\s+|ARE\s+)?)?{Number}(?:\s*(?:,|AND|&)\s*(?:{Word}\s+)?{Number})*")]
    private static partial Regex ReadWhole();
    /// <summary>More of a runway behind it: another number, or a side.</summary>
    [GeneratedRegex($@"\G[^0-9A-Z]*(?:(?:AND|OR|PLUS)\b[^0-9A-Z]*)*(?:{Word}[^0-9A-Z]*)?(?:[0-9]{{1,2}}[LCR]?(?![0-9A-Z])|(?:LEFT|RIGHT|CENTER|CENTRE|[LCR])(?![0-9A-Z])|{Spelled})")]
    private static partial Regex More();

    /// <summary>Once a second.</summary>
    /// <param name="station">Whose ATIS <paramref name="found"/> is. Two stations of one airport are not compared.</param>
    /// <param name="report">What was read from that ATIS; null when the report at hand is from elsewhere.</param>
    /// <param name="quiet">A critical phase: on the way up it waits, and is then compared with what was read before that phase. On the way down nothing comes after it, so the page alone says it at once.</param>
    /// <param name="freshFor">After a longer gap of the station it starts anew. While it is seen, a value that can't be read stays the last one read.</param>
    public void Look(string? icao, string? station, AtisFound? found, WeatherReport? report, FlightStage? stage, bool quiet, TimeSpan freshFor, DateTimeOffset now)
    {
        if (icao != _icao)
        {
            Drop();
            (_icao, _runways, _qnh) = (icao, null, null);
        }
        if (stage is FlightStage.TaxiIn or FlightStage.OnStand) Drop();
        if (icao is null || !Code().IsMatch(icao) || station is null
            || found is not { Read: true, Letter: { } letter, Text: { } text, ReadAt: { } at } || !OneLetter().IsMatch(letter)) return;
        if (!station.Equals(_station, StringComparison.OrdinalIgnoreCase) || at - _seenAt > freshFor) (_station, _runways, _qnh) = (station, null, null);
        _seenAt = at;

        var (runways, qnh) = (RunwaysOf(text), QnhOf(report));
        // It is not to be told yet: what was stays what the next is compared with.
        var onPage = quiet && stage is FlightStage.Descent or FlightStage.Approach;
        if ((quiet && !onPage) || stage is null)
        {
            if (runways is not null && (_runways is null || _runways.Letter == letter)) _runways = new(runways, letter);
            if (_qnh is null && qnh is not null) _qnh = new(qnh, letter);
            return;
        }
        // A side left out, not another runway: as if it had not been read.
        if (runways is not null && _runways is { } held && held.Letter != letter && SideMissing(runways, held.Value)) runways = null;
        if (!onPage && stage is not (FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent))
        {
            if (runways is not null) _runways = new(runways, letter);
            if (qnh is not null) _qnh = new(qnh, letter);
            return;
        }
        var turned = runways is not null && _runways is { } r && r.Letter != letter && !Same(r.Value, runways) && !SideAdded(r.Value, runways)
            ? new Change<IReadOnlyList<string>>(r.Value, runways) : null;
        if (runways is not null) _runways = new(runways, letter);
        Change<Qnh>? pressed = null;
        if (qnh is not null)
        {
            var known = _qnh?.Value is { } k && k.Inches == qnh.Inches ? k : null;
            if (known is not null && qnh.IsAStepFrom(known) && (turned is not null || _qnh!.Letter != letter)) pressed = new(known, qnh);
            else if (known is not null && turned is not null && qnh != known) pressed = new(null, qnh);
            // A smaller change, and other words under the same letter, are not told: what was told stays.
            _qnh = new(pressed?.Now ?? known ?? qnh, letter);
        }
        if (turned is not null || pressed is not null) Tell(icao, letter, turned, pressed, runways, qnh, at, now, onPage);
    }

    /// <summary>Null when none was read, or when the words name more than was read: half of it would be a change that is none.</summary>
    private static IReadOnlyList<string>? RunwaysOf(string text)
    {
        var named = AtisRunway.Read(text).Landing.Distinct().ToList();
        // A mark that is not drawn can stand inside a number.
        if (text.Any(c => char.GetUnicodeCategory(c) == UnicodeCategory.Format)) return null;
        if (named.Count == 0 || !named.All(r => Runway().IsMatch(r))) return null;
        foreach (var sentence in text.ToUpperInvariant().Split('.', ';'))
            foreach (Match m in Named().Matches(sentence))
                if (ReadWhole().Match(sentence, m.Index) is not { Success: true } whole || More().IsMatch(sentence, whole.Index + whole.Length)) return null;
        return named;
    }

    private static Qnh? QnhOf(WeatherReport? report) =>
        report?.QnhInHg is { } inches ? new((int)Math.Round(inches * 100), true)
            : report?.QnhHpa is { } hpa ? new(hpa, false) : null;

    private static bool Same(IReadOnlyList<string> one, IReadOnlyList<string> other) => one.ToHashSet().SetEquals(other);

    /// <summary>"24" beside "24L" or "06R": where that runway has a side, this one has one too.</summary>
    private static bool SideMissing(IReadOnlyList<string> these, IReadOnlyList<string> beside)
    {
        return these.Where(r => r.Length == 2).Any(r => beside.Any(o => o.Length == 3 && (Of(o) - Of(r)) % 18 == 0));

        static int Of(string runway) => int.Parse(runway.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>As many runways as before, and each is the same one or has only got its side.</summary>
    private static bool SideAdded(IReadOnlyList<string> was, IReadOnlyList<string> now) =>
        was.Count == now.Count && was.All(w => w.Length == 3 ? now.Contains(w) : now.Any(n => n.StartsWith(w, StringComparison.Ordinal)));

    /// <summary>One alert at a time: what the one before told and still holds goes into the new one.</summary>
    private void Tell(string icao, string letter, Change<IReadOnlyList<string>>? turned, Change<Qnh>? pressed, IReadOnlyList<string>? runways, Qnh? qnh, DateTimeOffset at, DateTimeOffset now, bool onPage)
    {
        var shown = _told is { } told && alerts.Told(told.Id);
        if (runways is not null && _told?.Runways is { } before && Same(before.Now, runways)) turned ??= before with { Shown = before.Shown || shown };
        if (qnh is not null && _told?.Qnh is { } last && last.Now == qnh) pressed ??= last with { Shown = last.Shown || shown };
        Drop();
        // With the time: a letter comes back, and a notification is shown once for each id.
        var id = $"arrival:{icao}:{letter}:{at.ToUnixTimeMilliseconds()}";
        _told = (id, turned, pressed);
        alerts.Raise(new(id, ToastKind.ArrivalChanged, $"Arrival changed · {icao}", Body(letter, turned, pressed), now) { OnPage = onPage });
    }

    /// <summary>In the length a notification has: the runways are counted before the QNH would be cut.</summary>
    private static string Body(string letter, Change<IReadOnlyList<string>>? turned, Change<Qnh>? pressed)
    {
        var qnh = pressed is null ? null : pressed.Shown ? $"QNH still {pressed.Now.Text}"
            : $"QNH {pressed.Now.Text}{(pressed.Was is { } before ? $", was {before.Text}" : "")}";
        string With(string? runways) => $"Information {letter}: {string.Join(". ", new[] { runways, qnh }.OfType<string>())}.";
        if (turned is null) return With(null);
        var word = turned.Now.Count > 1 ? "runways" : "runway";
        var now = $"{word} {Join(turned.Now)}";
        string[] ways = turned.Shown ? [$"{word} still {Join(turned.Now)}", $"still {Few(turned.Now)}"]
            : [$"{now}, was {Join(turned.Was!)}", $"{now}, was {Few(turned.Was!)}", $"{(turned.Now.Count > 1 ? "" : "runway ")}{Few(turned.Now)}, was {Few(turned.Was!)}"];
        return ways.Select(With).FirstOrDefault(b => b.Length <= ToastRules.BodyLength) ?? With(ways[^1]);
    }

    private static string Few(IReadOnlyList<string> runways) => runways.Count == 1 ? runways[0] : $"{runways.Count} runways";

    private static string Join(IReadOnlyList<string> runways) =>
        runways.Count == 1 ? runways[0] : $"{string.Join(", ", runways.SkipLast(1))} and {runways[^1]}";

    private void Drop()
    {
        if (_told is { } told) alerts.Drop(told.Id);
        _told = null;
    }
}
