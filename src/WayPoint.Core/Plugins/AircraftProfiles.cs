using System.Collections.Immutable;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Plugins;

/// <summary>What the profiles say of one aircraft. One built in comes before the pilot's own; a fact two of them give equally well is given by none.</summary>
/// <param name="Matched">Each with whether its title matched too, or its type alone.</param>
/// <param name="FlapNames">Null when no profile names them.</param>
/// <param name="Readings">By the reading's name, with the key its variable is read under, and whether it is from the pilot's own file.</param>
/// <param name="Tied">What was given by several, and so is not used.</param>
public sealed record AircraftFacts(ImmutableList<(AircraftProfile Profile, bool ByTitle)> Matched, ImmutableList<string>? FlapNames,
    ImmutableDictionary<string, (string Key, AircraftReading Reading, bool Pilots)> Readings, ImmutableList<string> Tied);

/// <summary>The profiles in use, and which of them are for the loaded aircraft.</summary>
public sealed class AircraftProfiles(IEnumerable<AircraftProfile> profiles)
{
    public static AircraftProfiles None { get; } = new([]);

    public ImmutableList<AircraftProfile> All { get; } = [.. profiles];

    /// <summary>The sim's text for the model, or the type a profile says this whole text stands for where the core can't read one.</summary>
    public string? Model(string? text)
    {
        if (text is null || AircraftText.AircraftType(text).Value is not null) return text;
        var types = All.Select(p => p.Match.AtcModelEquals.GetValueOrDefault(text.Trim())).OfType<string>().Distinct().ToList();
        return types is [var one] ? one : text;
    }

    public AircraftFacts Facts(string? model, string? title)
    {
        var type = AircraftText.AircraftType(Model(model)).Value;
        var matched = type is null ? [] : All.Where(p => p.Match.IcaoTypes.Contains(type)
                && (p.Match.TitleContains.IsEmpty || p.Match.TitleContains.Any(t => title?.Contains(t, StringComparison.OrdinalIgnoreCase) == true)))
            .Select(p => (Profile: p, ByTitle: !p.Match.TitleContains.IsEmpty)).ToImmutableList();
        List<string> tied = [];
        // What the title found too is nearer to this aircraft than what the type found alone.
        AircraftProfile? The(string fact, Func<AircraftProfile, bool> has, Func<AircraftProfile, bool> gives)
        {
            var giving = matched.Where(m => gives(m.Profile)).ToList();
            if (matched.Any(m => m.Profile.Own is null && has(m.Profile))) giving.RemoveAll(m => m.Profile.Own is not null);
            var nearest = giving.Where(m => m.ByTitle == giving.Any(g => g.ByTitle)).ToList();
            if (nearest.Count > 1) tied.Add(fact);
            return nearest is [var one] ? one.Profile : null;
        }
        var flaps = The("flapNames", p => !p.FlapNames.IsEmpty, p => !p.FlapNames.IsEmpty)?.FlapNames;
        // What counts on every aircraft was counted with the sample.
        var readings = AircraftReading.Known.Select(r => (Name: r, By: The(r, p => p.Readings.ContainsKey(r), p => p.Readings.TryGetValue(r, out var reading) && !reading.OnEveryAircraft)))
            .Where(r => r.By is not null).ToImmutableDictionary(r => r.Name, r => (r.By!.KeyOf(r.By.Readings[r.Name].From), r.By.Readings[r.Name], r.By.Own is not null));
        return new(matched, flaps, readings, [.. tied]);
    }
}
