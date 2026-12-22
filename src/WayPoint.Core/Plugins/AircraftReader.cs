using System.Globalization;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Plugins;

/// <summary>Puts what the loaded aircraft's profiles read into each sample. It knows what a variable said in this flight, in memory only.</summary>
public sealed class AircraftReader(Action<string>? log)
{
    public const int MostLines = 200;

    private AircraftProfiles _profiles = AircraftProfiles.None;
    private (string? Model, string? Title, AircraftFacts Facts)? _last;
    private string _said = "";
    /// <summary>The variables that said "on" in this flight: only then does a 0 of theirs say "off".</summary>
    private readonly HashSet<string> _on = [];
    /// <summary>What the log was told last in this flight, and how many lines it got.</summary>
    private readonly Dictionary<string, string> _noted = [];
    private int _lines;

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
    }

    /// <summary>Null when no profile names this aircraft's.</summary>
    public IReadOnlyList<string>? FlapNames(SimSample? sample) => FactsOf(sample?.AtcModel, sample?.AircraftTitle).FlapNames;

    private AircraftFacts FactsOf(string? model, string? title)
    {
        if (_last is not { } last || last.Model != model || last.Title != title) _last = last = (model, title, _profiles.Facts(model, title));
        return last.Facts;
    }

    /// <summary>The sample with this aircraft's own readings, and without what the profiles of other aircraft had read.</summary>
    public SimSample Read(SimSample sample)
    {
        var facts = FactsOf(sample.AtcModel, sample.AircraftTitle);
        Say(facts);
        if (sample.Declared.Count > 0)
        {
            var others = _profiles.All.Except(facts.Matched.Select(m => m.Profile)).SelectMany(p => p.Variables.Select(v => DeclaredVariable.KeyOf(p.Id, v.Key))).ToHashSet();
            if (sample.Declared.Keys.Any(others.Contains)) sample = sample with { Declared = sample.Declared.Where(d => !others.Contains(d.Key)).ToDictionary() };
        }
        foreach (var (profile, _) in facts.Matched) if (profile.NoteChanges) Note(profile, sample);
        // The sim's own 1 counts beside the aircraft's, as on every aircraft.
        var (brake, autopilot) = (One(AircraftReading.ParkingBrake), One(AircraftReading.Autopilot));
        return brake is null && autopilot is null ? sample : sample with
        {
            ParkingBrakeSet = brake == true ? true : sample.ParkingBrakeSet ?? brake, AutopilotMaster = autopilot == true ? true : sample.AutopilotMaster ?? autopilot,
        };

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

    /// <summary>Which profiles are used, and which could not be told apart: said once per change.</summary>
    private void Say(AircraftFacts facts)
    {
        var says = facts.Matched.IsEmpty ? "" : $"Aircraft profiles: {string.Join(", ", facts.Matched.Select(m => $"{m.Profile.Id} (by type{(m.ByTitle ? " and title" : " only")})"))}."
            + (facts.Tied.IsEmpty ? "" : $" Not used, as two match equally: {string.Join(", ", facts.Tied)}.");
        if (says == _said) return;
        _said = says;
        if (says.Length > 0) Write(says);
    }

    /// <summary>For wayPoint's log alone, which has the time. No value goes by it. A name the sim refuses is logged where it is refused.</summary>
    private void Note(AircraftProfile profile, SimSample sample)
    {
        // While the profile matches, this is one of the few texts it matches by.
        Changed("ATC MODEL", $"\"{sample.AtcModel?.Trim()}\"");
        foreach (var variable in profile.Variables)
            if (sample.Declared.TryGetValue(DeclaredVariable.KeyOf(profile.Id, variable.Key), out var value)) Changed(variable.Name, value.ToString(CultureInfo.InvariantCulture));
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
