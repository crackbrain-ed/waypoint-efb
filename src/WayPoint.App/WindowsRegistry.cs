using Microsoft.Win32;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.App;

/// <summary>This PC's registry, opened for reading only.</summary>
public sealed class WindowsRegistry : IPcRegistry
{
    internal static RegistryHive HiveOf(RegistryRoot root) => root == RegistryRoot.User ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;

    private static T Open<T>(RegistryRoot root, string key, Func<RegistryKey, T> read, T absent)
    {
        using var hive = RegistryKey.OpenBaseKey(HiveOf(root), RegistryView.Registry64);
        using var at = hive.OpenSubKey(key, writable: false);
        return at is null ? absent : read(at);
    }

    public bool Has(RegistryRoot root, string key) => Open(root, key, _ => true, false);

    public object? Value(RegistryRoot root, string key, string name) => Open(root, key, k => k.GetValue(name), null);

    public IReadOnlyList<string> Below(RegistryRoot root, string key) => Open<string[]>(root, key, k => k.GetSubKeyNames(), []);
}
