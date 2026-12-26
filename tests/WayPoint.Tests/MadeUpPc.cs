using WayPoint.App;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>Stands in for the registry, keeps what was asked, and can refuse a key as Windows does.</summary>
internal sealed class MadeUpRegistry : IPcRegistry
{
    private readonly List<(RegistryRoot Root, string Key, Dictionary<string, object> Values)> _keys = [];
    public List<(RegistryRoot Root, string Key, string? Name)> Asked { get; } = [];
    public HashSet<string> Barred { get; } = new(StringComparer.OrdinalIgnoreCase);

    private static bool Same(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);

    private Dictionary<string, object>? Find(RegistryRoot root, string key, string? name)
    {
        Asked.Add((root, key, name));
        if (Barred.Contains(key)) throw new System.Security.SecurityException($"No access to {key}");
        return _keys.Where(k => k.Root == root && Same(k.Key, key)).Select(k => k.Values).FirstOrDefault();
    }

    public void Add(RegistryRoot root, string key, params (string Name, object Value)[] values) => _keys.Add((root, key, values.ToDictionary(v => v.Name, v => v.Value)));

    public void Set(string key, string name, object? value)
    {
        var values = _keys.Single(k => Same(k.Key, key)).Values;
        if (value is null) values.Remove(name);
        else values[name] = value;
    }

    public void Remove(string key) => _keys.RemoveAll(k => Same(k.Key, key));

    public bool Has(RegistryRoot root, string key) => Find(root, key, null) is not null;
    public object? Value(RegistryRoot root, string key, string name) => Find(root, key, name)?.GetValueOrDefault(name);

    public IReadOnlyList<string> Below(RegistryRoot root, string key)
    {
        Find(root, key, null);
        return _keys.Where(k => k.Root == root && k.Key.StartsWith(key + @"\", StringComparison.OrdinalIgnoreCase))
            .Select(k => k.Key[(key.Length + 1)..].Split('\\')[0]).Distinct().ToList();
    }
}

/// <summary>A PC with a registry and folders of its own, for the programs the plugins declare. Every file it makes is empty.</summary>
internal sealed class MadeUpPc : IDisposable
{
    /// <summary>Stands for the Windows user name: it is in every path.</summary>
    public const string User = "MarkedPilot";

    public const string UserList = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    public static readonly string[] MachineLists =
        [@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"];
    public const string SteamKey = @"Software\Valve\Steam\Apps\2537590", PegasusKey = $@"{UserList}\vAMSYS-Pegasus", VPilotKey = $@"{UserList}\vPilot",
        GsxKey = @"SOFTWARE\WOW6432Node\Fsdreamteam\GSX Pro";
    public static string SkyKey => $@"{MachineLists[1]}\Example-Sky";
    public static string GsxRecord => $@"{MachineLists[1]}\Example-Installer";

    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    public MadeUpRegistry Registry { get; } = new();
    public ProgramFinder Finder { get; }
    /// <summary>What a program file says of its version: what is in the file, unless a test says otherwise.</summary>
    public Func<string, (string? Product, string? File)> Versions { get; set; } = ProgramFinder.VersionsOf;
    public string Outside => _folder.Path;
    public string Home => Path.Combine(_folder.Path, User);
    public string Roaming => Path.Combine(Home, "Roaming");
    public string Local => Path.Combine(Home, "Local");
    public Dictionary<string, string> InstallFolders { get; } = [];

    public MadeUpPc()
    {
        foreach (var folder in new[] { Roaming, Local }) Directory.CreateDirectory(folder);
        Finder = new(Registry, Named, file => Versions(file));
    }

    private string Named(Environment.SpecialFolder folder) => folder switch
    {
        Environment.SpecialFolder.ApplicationData => Roaming,
        Environment.SpecialFolder.LocalApplicationData => Local,
        _ => throw new InvalidOperationException($"{folder} is no folder a program is looked for in."),
    };

    public WindowsProgramDetector Detector(PluginRegistry plugins) => new(plugins, Finder, () => WindowsProgramDetector.Sim(Registry, Named));

    public string Folder(params string[] parts) => Directory.CreateDirectory(Path.Combine(parts)).FullName;

    public string File(params string[] parts)
    {
        var path = Path.Combine(parts);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, "");
        return path;
    }

    /// <summary>Everything wayPoint looks for. Each program file is where its folder says; only vPilot's record has an icon that is one.</summary>
    public void InstallAll()
    {
        string Install(string tool, params string[] below)
        {
            var folder = InstallFolders[tool] = Folder(Home, "Programs", tool);
            File([folder, .. below, Support.Programs.ProcessName(tool) + ".exe"]);
            return folder;
        }
        Registry.Add(RegistryRoot.User, SteamKey, ("Installed", 1));
        Registry.Add(RegistryRoot.Machine, GsxKey);
        Registry.Add(RegistryRoot.Machine, $@"{MachineLists[0]}\Example-Other", ("DisplayName", "Example Other"), ("DisplayIcon", @"C:\Example\other.ico"));
        Registry.Add(RegistryRoot.Machine, $@"{MachineLists[1]}\Example-Nameless");
        Registry.Add(RegistryRoot.Machine, GsxRecord, ("DisplayName", "FSDreamTeam Universal Installer 1.0"), ("InstallLocation", Install(ProgramId.Gsx, "couatl64")));
        Registry.Add(RegistryRoot.Machine, SkyKey, ("DisplayName", "Active Sky FS"), ("DisplayIcon", @"C:\Example\sky.ico"), ("InstallLocation", Install(ProgramId.ActiveSky)));
        Registry.Add(RegistryRoot.User, VPilotKey, ("DisplayIcon", Path.Combine(Install(ProgramId.VPilot), "vPilot.exe") + ",0"));
        Registry.Add(RegistryRoot.User, PegasusKey, ("InstallLocation", Install(ProgramId.Pegasus, "current")));
        Folder(InstallFolders[ProgramId.Pegasus], "Logs");
        InstallFolders[ProgramId.Any2Gsx] = Path.Combine(Roaming, "Any2GSX");
        File(Roaming, "Any2GSX", "bin", "Any2GSX.exe");
    }
}
