using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WayPoint.App;

/// <summary>One program for the helper: the very process, by its id, its start and Windows' own device path of its file.</summary>
internal readonly record struct ToClose(int Id, long MadeAt, string Path);

/// <summary>
/// wayPoint's helper as a file, looked at right before Windows is asked to give it administrator rights. The pilot's own
/// programs can write where it lies, so only the bytes this build made count.
/// </summary>
internal sealed class CloseHelperFile : IDisposable
{
    public const string Name = "WayPoint.CloseHelper.exe";
    private readonly FileStream _held;

    /// <summary>Where the held file really lies: a link in its folder's path, turned elsewhere since, leads nowhere else.</summary>
    public string Path { get; }

    private CloseHelperFile(FileStream held, string path) => (_held, Path) = (held, path);

    /// <summary>The helper beside this program, and no other.</summary>
    public static CloseHelperFile? Own() => Held(System.IO.Path.Combine(AppContext.BaseDirectory, Name), Digest);

    /// <summary>The digest of the helper this program was built with; null in a build without one.</summary>
    internal static string? Digest { get; } = BuiltIn();

    /// <summary>The file, or null when it is missing or not this build's. Until disposed, nobody can write, replace or delete it.</summary>
    internal static CloseHelperFile? Held(string path, string? digest)
    {
        FileStream? file = null;
        try
        {
            file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (digest is { Length: 64 } && Convert.ToHexStringLower(SHA256.HashData(file)) == digest && RealPath(file.SafeFileHandle) is { } real)
            {
                var held = new CloseHelperFile(file, real);
                file = null;
                return held;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        finally { file?.Dispose(); }
        return null;
    }

    /// <summary>The process as the helper will find it, or null. Its id can't pass on meanwhile: the batch holds it.</summary>
    internal static ToClose? Named(int id)
    {
        using var handle = ToolProcess.Open(id, out _);
        // No file name holds a quote; one that did would end its place in the list.
        return !handle.IsInvalid && ToolProcess.MadeAt(handle) is { } made && ToolProcess.DevicePathOf(handle) is { } path && !path.Contains('"')
            ? new(id, made, path) : null;
    }

    /// <summary>What the helper reads: this wayPoint, then each program with its path in quotes.</summary>
    internal static string Words(ToClose self, IReadOnlyList<ToClose> programs) => string.Create(CultureInfo.InvariantCulture, $"{self.Id}:{self.MadeAt}")
        + string.Concat(programs.Select(p => string.Create(CultureInfo.InvariantCulture, $" {p.Id}:{p.MadeAt}:\"{p.Path}\"")));

    public void Dispose() => _held.Dispose();

    private static string? RealPath(SafeFileHandle file)
    {
        var text = new StringBuilder(32 * 1024);
        var length = GetFinalPathNameByHandle(file, text, text.Capacity, 0);
        // A drive of this PC only: never a share.
        return length > 6 && length < text.Capacity && text.ToString() is [_, _, _, _, _, ':', '\\', ..] real && real.StartsWith(@"\\?\", StringComparison.Ordinal) ? real[4..] : null;
    }

    private static string? BuiltIn()
    {
        using var stream = typeof(CloseHelperFile).Assembly.GetManifestResourceStream("close-helper.sha256");
        if (stream is null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    }

    [DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, int length, uint flags);
}
