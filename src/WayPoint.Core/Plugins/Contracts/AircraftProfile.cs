using System.Collections.Immutable;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What wayPoint knows of an aircraft, whole from a data file. It names values to read and says what they mean; it runs nothing.</summary>
public sealed record AircraftProfile(string Id, string Name, int Contract, AircraftMatch Match)
{
    /// <summary>The flap lever's names, position 0 first.</summary>
    public ImmutableList<string> FlapNames { get; init; } = [];
    /// <summary>Read from the sim, and used only while this profile matches.</summary>
    public ImmutableList<PluginVariable> Variables { get; init; } = [];
    /// <summary>By the reading's name, one of <see cref="AircraftReading.Known"/>.</summary>
    public ImmutableDictionary<string, AircraftReading> Readings { get; init; } = ImmutableDictionary<string, AircraftReading>.Empty;
    /// <summary>The sim's own variables this aircraft does not move. Recorded only: no value goes by it.</summary>
    public ImmutableList<string> NotDriven { get; init; } = [];
    /// <summary>For an aircraft not seen in the sim yet: wayPoint's log on this PC gets a line at each change of its variables and of the flap lever.</summary>
    public bool NoteChanges { get; init; }
    /// <summary>Where each entry was read: by the entry's name, a variable's as "variables.key".</summary>
    public ImmutableDictionary<string, string> Sources { get; init; } = ImmutableDictionary<string, string>.Empty;

    /// <summary>The SHA-256 of the pilot's own file it was read from; null for one built in. No file can say it: the reading of one knows public names only.</summary>
    internal string? Own { get; init; }

    /// <summary>
    /// What a sample carries a variable's value by. A pilot's own has the file's hash in it: what the sim still sends for a
    /// file as it was before is never read as the changed one's.
    /// </summary>
    public string KeyOf(string variable) => DeclaredVariable.KeyOf(Own is null ? Id : $"{Id}.{Own}", variable);
}

/// <summary>Which aircraft a profile is for: one of the types and, where titles are given, a title that holds one of them.</summary>
public sealed record AircraftMatch(ImmutableList<string> IcaoTypes)
{
    public ImmutableList<string> TitleContains { get; init; } = [];
    /// <summary>Whole texts the sim gives as the model where no type can be read from it, each with the type it stands for.</summary>
    public ImmutableDictionary<string, string> AtcModelEquals { get; init; } = ImmutableDictionary<string, string>.Empty;
}

/// <summary>A reading of the core's from a variable of the profile. A 0 by itself says nothing.</summary>
/// <param name="From">The variable's key.</param>
/// <param name="OnWhen">The one value that says "on" or "set".</param>
public sealed record AircraftReading(string From, double OnWhen)
{
    public const string ParkingBrake = "parkingBrake", Autopilot = "autopilot";

    /// <summary>All a profile can fill.</summary>
    public static ImmutableList<string> Known { get; } = [ParkingBrake, Autopilot];

    /// <summary>A 0 says "off" once this variable said "on" in the flight.</summary>
    public bool ZeroCountsAfterOne { get; init; }
    /// <summary>For the parking brake alone: "set" counts whichever aircraft is loaded, and nothing else it reads counts at all.</summary>
    public bool OnEveryAircraft { get; init; }
}
