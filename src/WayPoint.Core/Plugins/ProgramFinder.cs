using System.Diagnostics;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Plugins;

/// <summary>Windows' registry, only read. What may not be read throws; <see cref="PcRegistry.Read"/> makes it "not there".</summary>
public interface IPcRegistry
{
    bool Has(RegistryRoot root, string key);

    /// <summary>Null when the key or the value is not there.</summary>
    object? Value(RegistryRoot root, string key, string name);

    /// <summary>The names of the keys right below. Asked for the PC's lists of installed programs only.</summary>
    IReadOnlyList<string> Below(RegistryRoot root, string key);
}

public static class PcRegistry
{
    public static T Read<T>(this IPcRegistry registry, Func<IPcRegistry, T> read, T absent)
    {
        try { return read(registry); }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return absent; }
    }
}

/// <summary>
/// Finds the program a plugin declared: read only, afresh each time, and nowhere but at the places declared. Every path from
/// here can hold the Windows user name, so none is put in a view, an answer or a log.
/// </summary>
/// <param name="folders">Stands in for Windows' folders in a test.</param>
/// <param name="versions">Stands in for <see cref="VersionsOf"/> in a test.</param>
public sealed class ProgramFinder(IPcRegistry registry, Func<Environment.SpecialFolder, string>? folders = null, Func<string, (string? Product, string? File)>? versions = null)
{
    private const string UserList = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private static readonly string[] MachineLists =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
    ];

    public bool Found(ProgramAccess program) =>
        program.Key is { } key ? registry.Read(r => r.Has(key.Root, key.Key), false)
        : program.Folder is { } folder ? Directory.Exists(Under(Named(folder.Root), folder.Parts))
        : program.Record is { } record && Recorded(record);

    /// <summary>The full path of its program file, or null when what is declared gives no such file.</summary>
    public string? ProgramFile(ProgramAccess program)
    {
        var (icon, install) = Entry(program.Record);
        return ToolExecutable.Pick(program.Process,
            [program.IconIsFile ? icon : null, .. program.Files.Select(f => Under(f.Root == FolderRoot.Install ? install : Named(f.Root), [.. f.Parts, program.Process + ".exe"]))],
            File.Exists);
    }

    /// <summary>
    /// The product version in the program's own file, else its file version, read here and asked of nobody. Null when there is no
    /// such file, it can't be read or says neither: a program without a version is still found.
    /// </summary>
    public string? Version(ProgramAccess program)
    {
        try
        {
            if (ProgramFile(program) is not { } file) return null;
            var (product, own) = (versions ?? VersionsOf)(file);
            return VersionText.Of(product, own);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException) { return null; }
    }

    internal static (string? Product, string? File) VersionsOf(string file)
    {
        var info = FileVersionInfo.GetVersionInfo(file);
        return (info.ProductVersion, info.FileVersion);
    }

    /// <summary>The folder of <see cref="ProgramAccess.Reads"/>, which need not be there; null when the program is not, unless it is read as it stands.</summary>
    public string? ReadFolder(ProgramAccess program) => ReadPlace(program)?.Folder;

    /// <summary>No link below the root is followed.</summary>
    internal (string Root, string Folder)? ReadPlace(ProgramAccess program)
    {
        if (program.Reads.Count == 0 || !(program.ReadsAsItStands || Found(program))) return null;
        // A folder of the pilot's data needs no look at what is installed.
        var install = program.Reads.Any(r => r.Root == FolderRoot.Install) ? Entry(program.Record).Folder : null;
        foreach (var place in program.Reads)
        {
            var root = place.Root != FolderRoot.Install ? Named(place.Root) : OnDrive(install) ? install : null;
            if (root is not { Length: > 0 }) continue;
            var folder = Path.Combine([root, .. place.Parts]);
            if (place == program.Reads[^1] || Directory.Exists(folder)) return (program.ReadsAsItStands ? folder : root, folder);
        }
        return null;
    }

    /// <summary>A full path on a drive of this PC: no network, no device, nothing relative, no quotes.</summary>
    private static bool OnDrive(string? path) => path is { Length: > 3 } && Path.IsPathFullyQualified(path)
        && !path.StartsWith(@"\\", StringComparison.Ordinal) && Path.GetPathRoot(path) is { Length: 3 } root && root[1] == ':';

    private static string? Under(string? root, IEnumerable<string> parts) => root?.Trim('"') is { Length: > 0 } from ? Path.Combine([from, .. parts]) : null;

    private string Named(FolderRoot root) => (folders ?? Environment.GetFolderPath)(
        root == FolderRoot.RoamingData ? Environment.SpecialFolder.ApplicationData : Environment.SpecialFolder.LocalApplicationData);

    private static bool Is(InstallRecord record, object? name) => name is string shown
        && (record.By == RecordBy.Name ? shown == record.Text : shown.StartsWith(record.Text, StringComparison.Ordinal));

    private bool Recorded(InstallRecord record) => record.By == RecordBy.UserKey
        ? registry.Read(r => r.Has(RegistryRoot.User, $@"{UserList}\{record.Text}"), false)
        : MachineLists.Any(list => registry.Read(r => r.Below(RegistryRoot.Machine, list)
            .Any(name => Is(record, r.Value(RegistryRoot.Machine, $@"{list}\{name}", "DisplayName"))), false));

    /// <summary>What the first record that fits says of its icon and its folder.</summary>
    private (string? Icon, string? Folder) Entry(InstallRecord? record)
    {
        if (record is null) return default;
        (string?, string?) At(RegistryRoot root, string key)
        {
            string? Text(string name) => registry.Read(r => r.Value(root, key, name), null) as string;
            return (Text("DisplayIcon"), Text("InstallLocation"));
        }
        if (record.By == RecordBy.UserKey) return At(RegistryRoot.User, $@"{UserList}\{record.Text}");
        return MachineLists.Select(list => registry.Read(r => r.Below(RegistryRoot.Machine, list).Select(name => $@"{list}\{name}")
                .FirstOrDefault(key => Is(record, r.Value(RegistryRoot.Machine, key, "DisplayName"))), null) is { } found ? At(RegistryRoot.Machine, found) : default)
            .FirstOrDefault(e => e != (null, null));
    }
}
