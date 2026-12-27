using System.Diagnostics;
using System.Text.Json;
using WayPoint.Core.Apps;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>
/// Reads the version that stands in a program's file or in the app's own small file, on a fixed drive of this PC only. Which file
/// and which field is the table's to say. Files are opened for reading, and others may write them meanwhile.
/// </summary>
public sealed class WindowsAppVersions : IAppVersions
{
    /// <summary>An app's own file with more than this is not read.</summary>
    public const int MaxBytes = 4 * 1024;

    /// <summary>So many links in a path are followed at most, or two that lead to each other would never end.</summary>
    private const int MostLinks = 8;

    private readonly Func<string, bool> _fixedDrive;
    private readonly Func<string, bool> _isLink;

    public WindowsAppVersions(SimSourceKind kind) : this(WindowsAppSources.OnFixedDrive)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may look for programs.");
    }

    /// <param name="fixedDrive">Whether a path is on a fixed drive of this PC.</param>
    /// <param name="isLink">Whether a file or folder is a link; a test stands in for one that needs a right to make.</param>
    internal WindowsAppVersions(Func<string, bool> fixedDrive, Func<string, bool>? isLink = null) =>
        (_fixedDrive, _isLink) = (fixedDrive, isLink ?? (path => File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)));

    public AppVersionFile? Find(AppVersionWay? way, string program)
    {
        try
        {
            if ((way is { Read: AppVersionRead.OwnFile } ? OwnFile(way, program) : Real(program)) is not { } path) return null;
            var file = new FileInfo(path);
            return file.Exists && (way?.Read != AppVersionRead.OwnFile || file.Length <= MaxBytes) ? new(path, file.Length, file.LastWriteTimeUtc) : null;
        }
        catch (Exception e) when (NotThere(e)) { return null; }
    }

    public string? Read(AppVersionWay? way, AppVersionFile file)
    {
        try
        {
            // Held while it is read: Windows would say "no version" of a program that an update has locked, and this says it is locked.
            using var stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return (way?.Read ?? AppVersionRead.FileVersion) switch
            {
                AppVersionRead.FileVersion => FileVersionInfo.GetVersionInfo(file.Path).FileVersion,
                AppVersionRead.ProductVersion => FileVersionInfo.GetVersionInfo(file.Path).ProductVersion,
                AppVersionRead.OwnFile => Field(stream, way!.Field!),
                _ => null,
            };
        }
        catch (Exception e) when (e is not IOException && NotThere(e)) { return null; }
    }

    private static bool NotThere(Exception e) =>
        e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException or JsonException
            // A text in the file that is no text: half a sign, or broken bytes.
            or InvalidOperationException;

    /// <summary>
    /// The app's own file, in the folder the table counts from the program's. That folder may be reached over a link, but in it
    /// neither the file nor the way to the program is one: a planted link would lead out of the app's own place.
    /// </summary>
    private string? OwnFile(AppVersionWay way, string program)
    {
        if (way.File is not { Length: > 0 } name || way.Field is null || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        var folder = Path.GetDirectoryName(program);
        for (var i = 0; i < way.Above; i++) folder = Path.GetDirectoryName(folder);
        // The drive itself is no app's folder.
        if (Path.GetDirectoryName(folder) is null || Real(folder!) is not { } own || !Same(Real(program), Path.Combine(own, Path.GetRelativePath(folder!, program)))) return null;
        var file = Path.Combine(own, name);
        return Same(Real(file), file) ? file : null;
    }

    private static bool Same(string? one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The path with its links followed, or null when one of them leaves the fixed drives of this PC. It is walked from the drive on,
    /// and where a link leads is looked at before anything behind it is. No "." and no ".." is taken.
    /// </summary>
    private string? Real(string path, int links = 0)
    {
        if (links > MostLinks || !_fixedDrive(path)) return null;
        var parts = path[3..].Split('\\', '/');
        if (parts.Any(p => p is "" or "." or "..")) return null;
        var at = path[..2] + '\\';
        for (var i = 0; i < parts.Length; i++)
        {
            var next = Path.Combine(at, parts[i]);
            if (_isLink(next))
                return new FileInfo(next).LinkTarget is { } target ? Real(Path.Combine([Path.GetFullPath(target, at), .. parts[(i + 1)..]]), links + 1) : null;
            at = next;
        }
        return at;
    }

    private static string? Field(FileStream stream, string field)
    {
        var bytes = new byte[MaxBytes + 1];
        var read = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        if (read > MaxBytes) return null;
        var text = bytes.AsMemory(0, read);
        if (text.Span.StartsWith("\uFEFF"u8)) text = text[3..];
        using var json = JsonDocument.Parse(text);
        return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
