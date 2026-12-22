using System.Globalization;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Plugins;

/// <summary>Puts what the loaded aircraft's profiles read into each sample. It knows what a variable said in this flight, in memory only.</summary>
public sealed class AircraftReader(Action<string>? log)
{
    public const int MostLines = 200;

    private AircraftProfiles _profiles = AircraftProfiles.None;
    private Loaded? _last;
    private string _said = "";
    /// <summary>The variables that said "on" in this flight: only then does a 0 of theirs say "off".</summary>
    private readonly HashSet<string> _on = [];
    /// <summary>What the log was told last in this flight, and how many lines it got.</summary>
    private readonly Dictionary<string, string> _noted = [];
    private int _lines;

    /// <summary>What goes by the loaded aircraft alone, made once for it.</summary>
    /// <param name="Others">The keys of what the other aircraft's profiles read.</param>
    /// <param name="Says">The log's line on which profiles are used; empty when none is.</param>
    private sealed record Loaded(string? Model, string? Title, AircraftFacts Facts, HashSet<string> Others, string Says);

    public AircraftProfiles Profiles
    {
        get => _profiles;
        set => (_profiles, _last) = (value, null);
    }

    /// <summary>Another flight: what was read in the one before says nothing about it.</summary>
    public void Forget()
    {
        _on.Clear();
        _noted.Clear();
        _lines = 0;
        _said = "";
    }

    /// <summary>Null when no profile names this aircraft's.</summary>
    public IReadOnlyList<string>? FlapNames(SimSample? sample) => Of(sample?.AtcModel, sample?.AircraftTitle).Facts.FlapNames;

    private Loaded Of(string? model, string? title)
    {
        if (_last is { } last && last.Model == model && last.Title == title) return last;
        var facts = _profiles.Facts(model, title);
        var others = _profiles.All.Except(facts.Matched.Select(m => m.Profile)).SelectMany(p => p.Variables.Select(v => p.KeyOf(v.Key))).ToHashSet();
        var says = facts.Matched.IsEmpty ? "" : $"Aircraft profiles: {string.Join(", ", facts.Matched.Select(m => $"{m.Profile.Id} (by type{(m.ByTitle ? " and title" : " only")})"))}."
            + (facts.Tied.IsEmpty ? "" : $" Not used, as two match equally: {string.Join(", ", facts.Tied)}.");
        return _last = new(model, title, facts, others, says);
    }

    /// <summary>The sample with this aircraft's own readings, and without what the profiles of other aircraft had read.</summary>
    public SimSample Read(SimSample sample)
    {
        var (_, _, facts, others, says) = Of(sample.AtcModel, sample.AircraftTitle);
        Say(says);
        if (sample.Declared.Keys.Any(others.Contains)) sample = sample with { Declared = sample.Declared.Where(d => !others.Contains(d.Key)).ToDictionary() };
        foreach (var (profile, _) in facts.Matched) if (profile.NoteChanges) Note(profile, sample);
        var (brake, autopilot) = (One(AircraftReading.ParkingBrake), One(AircraftReading.Autopilot));
        // No step of wayPoint's may go by a file of the pilot's: what that reads stands apart.
        if (Pilots(AircraftReading.ParkingBrake) && brake is not null) (sample, brake) = (sample with { PilotsFile = sample.PilotsFile with { ParkingBrakeSet = brake } }, null);
        if (Pilots(AircraftReading.Autopilot) && autopilot is not null) (sample, autopilot) = (sample with { PilotsFile = sample.PilotsFile with { AutopilotMaster = autopilot } }, null);
        // The sim's own 1 counts beside the aircraft's, as on every aircraft.
        return brake is null && autopilot is null ? sample : sample with
        {
            ParkingBrakeSet = brake == true ? true : sample.ParkingBrakeSet ?? brake, AutopilotMaster = autopilot == true ? true : sample.AutopilotMaster ?? autopilot,
        };

        bool Pilots(string name) => facts.Readings.TryGetValue(name, out var from) && from.Pilots;

        bool? One(string name)
        {
            if (!facts.Readings.TryGetValue(name, out var from) || !sample.Declared.TryGetValue(from.Key, out var value)) return null;
            if (value == from.Reading.OnWhen)
            {
                _on.Add(from.Key);
                return true;
            }
            return value == 0 && from.Reading.ZeroCountsAfterOne && _on.Contains(from.Key) ? false : null;
        }
    }

    /// <summary>Which profiles are used, and which could not be told apart: said once per change in a flight.</summary>
    private void Say(string says)
    {
        if (says == _said) return;
        _said = says;
        if (says.Length > 0) Write(says);
    }

    /// <summary>For wayPoint's log alone, which has the time. No value goes by it. A name the sim refuses is logged where it is refused.</summary>
    private void Note(AircraftProfile profile, SimSample sample)
    {
        // While the profile matches, this is one of the few texts it matches by: a type as the core reads it, or a whole text of the profile's own, short and in one line.
        Changed("ATC MODEL", $"\"{sample.AtcModel?.Trim()}\"");
        foreach (var variable in profile.Variables)
            if (sample.Declared.TryGetValue(profile.KeyOf(variable.Key), out var value)) Changed(variable.Name, value.ToString(CultureInfo.InvariantCulture));
        if (sample.FlapsIndex is { } flaps) Changed(SimVariables.Get(SimField.FlapsIndex).Name, flaps.ToString(CultureInfo.InvariantCulture));

        void Changed(string name, string value)
        {
            if (_noted.GetValueOrDefault(name) == value) return;
            _noted[name] = value;
            Write($"{profile.Id}: {name} is {value}");
        }
    }

    private void Write(string line)
    {
        if (_lines++ < MostLines) log?.Invoke(line);
    }
}
