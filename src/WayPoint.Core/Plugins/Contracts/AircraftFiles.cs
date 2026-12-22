using System.Reflection;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>An aircraft: its profile and nothing beside it.</summary>
public sealed class AircraftPlugin : IPlugin
{
    /// <param name="file">The profile as written. One that is not in order throws, and the aircraft is left out.</param>
    public AircraftPlugin(byte[] file)
    {
        var (profile, refused) = AircraftCheck.Read(file);
        Manifest = AircraftCheck.ManifestOf(profile ?? throw new FormatException(refused));
    }

    public PluginManifest Manifest { get; }
}

/// <summary>The profiles built into the plugins' own file. None is ever read from a file beside the program.</summary>
public static class AircraftFiles
{
    /// <summary>One aircraft for each profile in the file <paramref name="beside"/> is built into, by name.</summary>
    public static IReadOnlyList<Func<IPlugin>> In(Type beside) => beside.Assembly.GetManifestResourceNames().Where(n => n.StartsWith("Aircraft/", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal).Select(name => (Func<IPlugin>)(() => new AircraftPlugin(Bytes(beside.Assembly, name)))).ToList();

    private static byte[] Bytes(Assembly file, string name)
    {
        using var stream = file.GetManifestResourceStream(name)!;
        using var held = new MemoryStream();
        stream.CopyTo(held);
        return held.ToArray();
    }
}
