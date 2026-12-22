namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// A variable of the sim a plugin wants read. It is data: the core asks for it, once a second, and never waits for it. It can
/// only be read; nothing here writes one or runs code in the sim.
/// </summary>
/// <param name="Key">The plugin's own name for it. The core knows it as "plugin.key".</param>
/// <param name="Name">As the sim has it: "L:", then letters, digits, _ and single spaces, at most 64 characters in all.</param>
/// <param name="Min">With <paramref name="Max"/> what it can be; a value outside is not read.</param>
public sealed record PluginVariable(string Key, string Name, string Unit, double Min, double Max)
{
    /// <summary>The field that holds it in a flight written down for a replay; null when none does.</summary>
    public string? FixtureField { get; init; }

    /// <summary>For an aircraft: a 1 says the parking brake is set. Any other value says nothing.</summary>
    public bool SetsParkingBrake { get; init; }
}
