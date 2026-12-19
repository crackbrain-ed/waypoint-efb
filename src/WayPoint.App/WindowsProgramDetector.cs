using Microsoft.Win32;
using WayPoint.Core.Setup;

namespace WayPoint.App;

internal enum SimCopy { None, Steam, Store }

/// <summary>Looks in the registry and two folders, read-only.</summary>
public sealed class WindowsProgramDetector : IProgramDetector
{
    public IReadOnlyList<DetectedTool> Detect()
    {
        var (steam, store) = Sim() switch { SimCopy.Steam => (true, false), SimCopy.Store => (false, true), _ => (false, false) };
        var gsx = Exists(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Fsdreamteam\GSX Pro");
        var any2 = Directory.Exists(Path.Combine(Local(Environment.SpecialFolder.ApplicationData), "Any2GSX"));
        return
        [
            new(ToolId.Msfs2024, steam || store, steam ? "Steam" : store ? "Microsoft Store" : null),
            new(ToolId.Gsx, gsx, gsx ? "starts with the sim" : null),
            new(ToolId.Any2Gsx, any2, null),
            new(ToolId.ActiveSky, Installed("Active Sky FS"), null),
            new(ToolId.VPilot, Exists(RegistryHive.CurrentUser, VPilotKey), null),
            new(ToolId.Pegasus, Exists(RegistryHive.CurrentUser, PegasusKey), null),
        ];
    }

    /// <summary>Which copy of MSFS 2024 is on this PC: Steam first. The one rule for first run and for starting it.</summary>
    internal static SimCopy Sim()
    {
        if (Value(RegistryHive.CurrentUser, @"Software\Valve\Steam\Apps\2537590", "Installed") is 1) return SimCopy.Steam;
        return Any(Path.Combine(Local(Environment.SpecialFolder.LocalApplicationData), "Packages"), "Microsoft.Limitless*")
            ? SimCopy.Store : SimCopy.None;
    }

    private const string PegasusKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\vAMSYS-Pegasus";
    private const string VPilotKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\vPilot";
    private static readonly string[] MachineUninstall =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
    ];

    /// <summary>The log folder of an installed Pegasus: its install folder's Logs, else the documented place.</summary>
    public string? PegasusLogs()
    {
        if (!Exists(RegistryHive.CurrentUser, PegasusKey)) return null;
        if (Value(RegistryHive.CurrentUser, PegasusKey, "InstallLocation") is string install
            && install.Length > 3 && Path.IsPathFullyQualified(install) && !install.StartsWith(@"\\", StringComparison.Ordinal)
            && Path.GetPathRoot(install) is { Length: 3 } root && root[1] == ':')
        {
            var logs = Path.Combine(install, "Logs");
            if (Directory.Exists(logs)) return logs;
        }
        return Path.Combine(Local(Environment.SpecialFolder.LocalApplicationData), "vAMSYS-Pegasus", "Logs");
    }

    /// <summary>From the tool's install record or known install folder, only reading. Null when that gives no such file.</summary>
    public string? Executable(ToolId tool)
    {
        if (Tools.ProcessName(tool) is not { } name) return null;
        return ToolExecutable.Pick(name, Candidates(tool, name), File.Exists);
    }

    private static IEnumerable<string?> Candidates(ToolId tool, string name)
    {
        var file = name + ".exe";
        switch (tool)
        {
            case ToolId.VPilot:
                return [Value(RegistryHive.CurrentUser, VPilotKey, "DisplayIcon") as string];
            case ToolId.Pegasus:
                // Never the file of the same name in the install root: that one is only a launcher.
                return [Value(RegistryHive.CurrentUser, PegasusKey, "DisplayIcon") as string,
                    Under(Value(RegistryHive.CurrentUser, PegasusKey, "InstallLocation") as string, "current", file)];
            case ToolId.ActiveSky:
                var sky = Record(display => display == "Active Sky FS");
                return [sky.Icon, Under(sky.Folder, file)];
            case ToolId.Gsx:
                var installer = Record(display => display.StartsWith("FSDreamTeam Universal Installer", StringComparison.Ordinal));
                return [Under(installer.Folder, "couatl64", file)];
            case ToolId.Any2Gsx:
                return [Under(Local(Environment.SpecialFolder.ApplicationData), "Any2GSX", "bin", file)];
            default:
                return [];
        }
    }

    private static string? Under(string? folder, params string[] parts) =>
        folder?.Trim('"') is { Length: > 0 } root ? Path.Combine([root, .. parts]) : null;

    /// <summary>The first uninstall record of this PC whose name matches: its icon and its folder.</summary>
    private static (string? Icon, string? Folder) Record(Func<string, bool> named) => MachineUninstall
        .Select(path => Read<(string?, string?)>(RegistryHive.LocalMachine, path, key =>
        {
            foreach (var name in key.GetSubKeyNames())
            {
                using var entry = key.OpenSubKey(name, writable: false);
                if (entry?.GetValue("DisplayName") is string display && named(display))
                    return (entry.GetValue("DisplayIcon") as string, entry.GetValue("InstallLocation") as string);
            }
            return (null, null);
        }, (null, null)))
        .FirstOrDefault(r => r != (null, null));

    private static string Local(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder);

    private static bool Any(string folder, string pattern)
    {
        try { return Directory.Exists(folder) && Directory.EnumerateDirectories(folder, pattern).Any(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static T Read<T>(RegistryHive hive, string path, Func<RegistryKey, T> read, T absent)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = root.OpenSubKey(path, writable: false);
            return key is null ? absent : read(key);
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return absent; }
    }

    private static bool Exists(RegistryHive hive, string path) => Read(hive, path, _ => true, false);

    private static object? Value(RegistryHive hive, string path, string name) => Read(hive, path, k => k.GetValue(name), null);

    private static bool Installed(string displayName) => MachineUninstall.Any(path => Read(RegistryHive.LocalMachine, path, key => key.GetSubKeyNames().Any(name =>
    {
        using var entry = key.OpenSubKey(name, writable: false);
        return entry?.GetValue("DisplayName") as string == displayName;
    }), false));
}
