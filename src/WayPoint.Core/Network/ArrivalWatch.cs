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
    /// <param name="ReadAt">When the station was last seen with a letter.</param>
    private sealed record Said(string Station, string Letter, IReadOnlyList<string> Runways, int? Hpa, double? InHg, DateTimeOffset ReadAt);

    private string? _icao;
    private Said? _said;
    /// <summary>The alerts held, and what each tells.</summary>
    private readonly List<(string Id, bool Runway, bool Qnh)> _told = [];

    [GeneratedRegex(@"\A[A-Z0-9]{4}\z")]
    private static partial Regex Code();
    [GeneratedRegex(@"\A[A-Z]\z")]
    private static partial Regex OneLetter();
    [GeneratedRegex(@"\A(?:0[1-9]|[12][0-9]|3[0-6])[LCR]?\z")]
    private static partial Regex Runway();

    /// <summary>Once a second.</summary>
    /// <param name="station">Whose ATIS <paramref name="found"/> is. Two stations of one airport are not compared.</param>
    /// <param name="report">What was read from that ATIS; null when the report at hand is from elsewhere.</param>
    /// <param name="quiet">A critical phase: it waits, and is then compared with the letter from before that phase.</param>
    /// <param name="freshFor">After a longer gap it starts anew.</param>
    public void Look(string? icao, string? station, AtisFound? found, WeatherReport? report, FlightStage? stage, bool quiet, TimeSpan freshFor, DateTimeOffset now)
    {
        if (icao != _icao)
        {
            DropAll();
            (_icao, _said) = (icao, null);
        }
        if (stage is FlightStage.TaxiIn or FlightStage.OnStand) DropAll();
        if (icao is null || !Code().IsMatch(icao) || station is null
            || found is not { Read: true, Letter: { } letter, Text: { } text, ReadAt: { } at } || !OneLetter().IsMatch(letter)) return;
        var next = new Said(station, letter, Runways(text), report?.QnhHpa, report?.QnhInHg, at);
        if (_said is { } was && was.Station.Equals(station, StringComparison.OrdinalIgnoreCase) && at - was.ReadAt <= freshFor && was.Letter != letter)
        {
            if (quiet || stage is null)
            {
                _said = was with { ReadAt = at };
                return;
            }
            if (stage is FlightStage.Climb or FlightStage.Cruise or FlightStage.Descent or FlightStage.Approach) Tell(icao, was, next, now);
        }
        _said = next;
    }

    private static IReadOnlyList<string> Runways(string text)
    {
        var named = AtisRunway.Read(text).Landing.Distinct().ToList();
        return named.All(r => Runway().IsMatch(r)) ? named : [];
    }

    private void Tell(string icao, Said was, Said next, DateTimeOffset now)
    {
        var runway = was.Runways.Count > 0 && next.Runways.Count > 0 && !was.Runways.ToHashSet().SetEquals(next.Runways)
            ? $"runway{(next.Runways.Count > 1 ? "s" : "")} {Join(next.Runways)}, was {Join(was.Runways)}" : null;
        var qnh = Qnh(was, next);
        if (runway is null && qnh is null) return;
        var id = $"arrival:{icao}:{next.Letter}";
        // The older ones that tell nothing more than this one are over.
        foreach (var old in _told.Where(t => t.Id == id || (runway is not null || !t.Runway) && (qnh is not null || !t.Qnh)).ToList())
        {
            _told.Remove(old);
            alerts.Drop(old.Id);
        }
        _told.Add((id, runway is not null, qnh is not null));
        alerts.Raise(new(id, ToastKind.ArrivalChanged, $"Arrival changed · {icao}",
            $"Information {next.Letter}: {string.Join(". ", new[] { runway, qnh }.OfType<string>())}.", now));
    }

    /// <summary>Null when it is the same, or not in the same unit on both sides.</summary>
    private static string? Qnh(Said was, Said next)
    {
        var (before, after) = (was.InHg, next.InHg) switch
        {
            ({ } a, { } b) => (a.ToString("0.00", CultureInfo.InvariantCulture), b.ToString("0.00", CultureInfo.InvariantCulture)),
            (null, null) => (was.Hpa?.ToString(CultureInfo.InvariantCulture), next.Hpa?.ToString(CultureInfo.InvariantCulture)),
            _ => (null, null),
        };
        return before is null || after is null || before == after ? null : $"QNH {after}, was {before}";
    }

    private static string Join(IReadOnlyList<string> runways) =>
        runways.Count == 1 ? runways[0] : $"{string.Join(", ", runways.SkipLast(1))} and {runways[^1]}";

    private void DropAll()
    {
        alerts.DropAll(ToastKind.ArrivalChanged);
        _told.Clear();
    }
}
