using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Plugins;

/// <summary>One file of the pilot's folder, as it was last read.</summary>
/// <param name="Id">The profile's own; for one that is not used its place in the list, of a shape no id has.</param>
/// <param name="File">Its name in the folder, and never where that is.</param>
/// <param name="Profile">With the hash of the very bytes it was read from; null when it is not used.</param>
/// <param name="Refused">Why it is not used, in words that hold nothing of the file.</param>
public sealed record OwnProfile(string Id, string Name, string File, AircraftProfile? Profile, string? Refused)
{
    /// <summary>Of the file as it was read; null for one that is not used.</summary>
    public string? Sha256 => Profile?.Own;
}

/// <summary>
/// The aircraft profiles the pilot put into wayPoint's own folder for them. Only files that stand in that folder themselves are
/// read, each once: what is checked, hashed and used are the same bytes. None counts until the pilot switched it on as it is.
/// </summary>
public sealed partial class OwnProfiles(string dataFolder, PluginRegistry builtIn)
{
    public const string FolderName = "profiles";
    public const int MostFiles = 20, LongestFileName = 64;
    /// <summary>What is looked at of a folder that holds far more than belongs there.</summary>
    public const int MostListed = 200;

    private volatile IReadOnlyList<OwnProfile> _files = [];
    private volatile IReadOnlyList<AircraftProfile> _inUse = [];

    /// <summary>Never shown, sent or logged: it holds the Windows user name.</summary>
    public string Folder { get; } = Path.Combine(dataFolder, FolderName);

    public IReadOnlyList<OwnProfile> Files => _files;

    /// <summary>Those that count now, by <see cref="Use"/>.</summary>
    public IReadOnlyList<AircraftProfile> InUse => _inUse;

    /// <summary>What those are read from. The sim is asked for it when it connects.</summary>
    public IReadOnlyList<DeclaredVariable> Variables => InUse.SelectMany(p => p.Variables.Select(v => new DeclaredVariable(p.KeyOf(v.Key), v) { OfAircraft = true })).ToList();

    /// <summary>What may still be asked of the sim beside what is built in: together no more than one plugin may declare.</summary>
    private int Room => ManifestCheck.MostVariables - builtIn.Variables.Count;

    /// <summary>Takes those into use that are switched on and are still the file they were then.</summary>
    /// <returns>Whether anything changed by it.</returns>
    public bool Use(IReadOnlyList<OwnProfileOn>? on)
    {
        List<AircraftProfile> next = [];
        var room = Room;
        foreach (var file in Files)
            if (file.Profile is { } p && on?.Contains(new(file.File, p.Own!)) == true && p.Variables.Count <= room)
            {
                next.Add(p);
                room -= p.Variables.Count;
            }
        if (next.Select(p => p.Own).SequenceEqual(InUse.Select(p => p.Own))) return false;
        _inUse = next;
        return true;
    }

    /// <summary>Whether this one is in use, as it stands.</summary>
    public bool Uses(OwnProfile file) => file.Profile is { } p && InUse.Any(u => u.Own == p.Own);

    /// <summary>Whether this one can be asked of the sim beside those in use.</summary>
    public bool Fits(AircraftProfile profile) => InUse.Where(p => p.Own != profile.Own).Sum(p => p.Variables.Count) + profile.Variables.Count <= Room;

    /// <summary>Makes the folder where there is none. False when what stands there is a link: nothing is opened through it.</summary>
    public bool Make() => !IsLink(Directory.CreateDirectory(Folder));

    /// <summary>Reads the folder anew. It makes and changes nothing there.</summary>
    public void Read() => _files = ReadAll();

    private List<OwnProfile> ReadAll()
    {
        List<OwnProfile> read = [];
        void NotUsed(string name, string why) => read.Add(new($"yours.{read.Count + 1}", name, name, null, why));
        List<FileInfo> files;
        bool full;
        try
        {
            var folder = new DirectoryInfo(Folder);
            if (!folder.Exists) return read;
            if (IsLink(folder))
            {
                NotUsed("Your profiles folder", "it is a link, which wayPoint doesn't follow");
                return read;
            }
            var listed = folder.EnumerateFileSystemInfos().Take(MostListed + 1).ToList();
            full = listed.Count > MostListed;
            files = listed.Take(MostListed).OfType<FileInfo>().Where(f => f.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            NotUsed("Your profiles folder", "it can't be read now");
            return read;
        }
        var ids = builtIn.All.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = builtIn.All.Select(p => Plain(p.Name)).ToHashSet();
        var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files.Take(MostFiles))
        {
            if (file.Name.Length > LongestFileName || !FileShape().IsMatch(file.Name))
            {
                NotUsed("A file with an odd name", "its file name is too long or has signs wayPoint doesn't take");
                continue;
            }
            var (profile, why) = One(file);
            if (profile is not null)
                why = ids.Contains(profile.Id) ? "it has the id of one of wayPoint's own"
                    : names.Contains(Plain(profile.Name)) ? "it has the name of one of wayPoint's own"
                    : !own.Add(profile.Id) ? "another file of yours has its id" : null;
            if (why is null) read.Add(new(profile!.Id, profile.Name, file.Name, profile, null));
            else NotUsed(file.Name, why);
        }
        if (full) NotUsed("Many more files", $"wayPoint looks at no more than {MostListed} files in the folder and reads at most {MostFiles} profiles");
        else if (files.Count - MostFiles is > 0 and var more)
            NotUsed(more == 1 ? "1 more file" : $"{more} more files", $"wayPoint reads at most {MostFiles} profiles, the first ones by name");
        return read;
    }

    private static (AircraftProfile? Profile, string? Refused) One(FileInfo file)
    {
        try
        {
            if (IsLink(file)) return (null, "it is a link, which wayPoint doesn't follow");
            if (file.Length > AircraftCheck.LargestFile) return (null, "it is too large");
            // Not while a program still writes it.
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            var held = new byte[AircraftCheck.LargestFile + 1];
            var bytes = held.AsSpan(0, stream.ReadAtLeast(held, held.Length, throwOnEndOfStream: false));
            var (profile, refused) = AircraftCheck.Read(bytes, own: true);
            return (profile is null ? null : profile with { Own = Convert.ToHexString(SHA256.HashData(bytes)) }, refused);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (null, "it can't be read now"); }
    }

    private static bool IsLink(FileSystemInfo at) => at.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <summary>A name by its letters and digits, however they are written: "Example  A320" reads as "Example A320" does.</summary>
    private static string Plain(string name) => string.Concat(name.Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit)).ToUpperInvariant();

    /// <summary>A plain name: no two dots, and none of the names Windows keeps for its devices.</summary>
    [GeneratedRegex(@"^(?!(con|prn|aux|nul|com[0-9]|lpt[0-9]) *\.)(?!.*\.\.)[a-z0-9_(][a-z0-9_ .()-]*\.json\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileShape();
}
