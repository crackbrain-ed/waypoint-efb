using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Aircraft;

/// <summary>Every aircraft is one file of this folder, built in with the plugins. A new one needs nothing else.</summary>
public static class Profiles
{
    public static IReadOnlyList<Func<IPlugin>> All { get; } = AircraftFiles.In(typeof(Profiles));
}
