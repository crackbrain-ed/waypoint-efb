using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using WayPoint.Core.Setup;

namespace WayPoint.App;

public enum WallpaperAdd { Ok, NotAPicture, TooLarge, BadName, Full, Unavailable }

/// <summary>
/// The pilot's own pictures, in <c>wallpapers</c> in the data folder. The folder is the only record of which exist:
/// a picture is one that has both its files. No name or path from a request reaches the disk.
/// </summary>
public sealed partial class WallpaperStore
{
    public const int MaxPictureBytes = 20 * 1024 * 1024, MaxThumbBytes = 1024 * 1024, MaxWidth = 2560, MaxHeight = 8192;

    private readonly string _folder;
    private readonly Action<string>? _log;
    private readonly Lock _writing = new();

    public WallpaperStore(string dataFolder, Action<string>? log)
    {
        (_folder, _log) = (Path.Combine(dataFolder, "wallpapers"), log);
        Sweep();
    }

    [GeneratedRegex(@"^([0-9a-f]{32})(\.thumb)?\.jpg(\.tmp)?\z")]
    private static partial Regex Own();

    private string PictureFile(string id) => Path.Combine(_folder, id + ".jpg");
    private string ThumbFile(string id) => Path.Combine(_folder, id + ".thumb.jpg");

    private IEnumerable<string> Names() =>
        Directory.Exists(_folder) ? Directory.EnumerateFiles(_folder).Select(f => Path.GetFileName(f)!) : [];

    /// <summary>The ids that have both files, oldest first.</summary>
    public IReadOnlyList<string> Ids
    {
        get
        {
            lock (_writing)
            {
                try
                {
                    var names = Names().ToHashSet(StringComparer.Ordinal);
                    return names.Select(n => Own().Match(n))
                        .Where(m => m.Success && !m.Groups[2].Success && !m.Groups[3].Success)
                        .Select(m => m.Groups[1].Value)
                        .Where(id => names.Contains(id + ".thumb.jpg"))
                        .Order(StringComparer.Ordinal).ToList();
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Note("read", e);
                    return [];
                }
            }
        }
    }

    public (WallpaperAdd Result, string? Id) Add(byte[] picture, byte[] thumb)
    {
        if (Check(picture, MaxPictureBytes) is var first && first != WallpaperAdd.Ok) return (first, null);
        if (Check(thumb, MaxThumbBytes) is var second && second != WallpaperAdd.Ok) return (second, null);
        lock (_writing)
        {
            if (Ids.Count >= Wallpapers.MaxOwn) return (WallpaperAdd.Full, null);
            var id = Guid.CreateVersion7().ToString("N");
            var (full, small) = (PictureFile(id), ThumbFile(id));
            try
            {
                Directory.CreateDirectory(_folder);
                File.WriteAllBytes(full + ".tmp", picture);
                File.WriteAllBytes(small + ".tmp", thumb);
                File.Move(full + ".tmp", full);
                // Last: until it is there the picture is not listed.
                File.Move(small + ".tmp", small);
                return (WallpaperAdd.Ok, id);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Note("written", e);
                foreach (var file in new[] { small, small + ".tmp", full, full + ".tmp" }) Delete(file);
                return (WallpaperAdd.Unavailable, null);
            }
        }
    }

    public byte[]? Picture(string id) => Read(id, PictureFile);
    public byte[]? Thumb(string id) => Read(id, ThumbFile);

    private byte[]? Read(string id, Func<string, string> file)
    {
        // Looked up in the list: the request's text never becomes a path.
        if (Ids.FirstOrDefault(i => i == id) is not { } known) return null;
        try { return File.ReadAllBytes(file(known)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Note("read", e);
            return null;
        }
    }

    /// <summary>False when a file could not be deleted. The picture goes first, so that one stays listed.</summary>
    public bool Remove(string id)
    {
        lock (_writing)
        {
            if (Ids.FirstOrDefault(i => i == id) is not { } known) return true;
            return Delete(PictureFile(known)) && Delete(ThumbFile(known));
        }
    }

    /// <summary>What a crash in mid-add or mid-removal left: of wayPoint's own naming only.</summary>
    private void Sweep()
    {
        try
        {
            var names = Names().ToHashSet(StringComparer.Ordinal);
            foreach (var name in names)
            {
                var m = Own().Match(name);
                if (!m.Success) continue;
                var pair = m.Groups[1].Value + (m.Groups[2].Success ? ".jpg" : ".thumb.jpg");
                if (m.Groups[3].Success || !names.Contains(pair)) Delete(Path.Combine(_folder, name));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Note("read", e); }
    }

    private bool Delete(string file)
    {
        try { File.Delete(file); return true; }
        catch (DirectoryNotFoundException) { return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Note("deleted", e);
            return false;
        }
    }

    /// <summary>Only the kind of the error: a message would name the file.</summary>
    private void Note(string what, Exception e) => _log?.Invoke($"A wallpaper file can't be {what}: {e.GetType().Name}");

    private static WallpaperAdd Check(byte[] bytes, int most)
    {
        if (bytes.Length > most) return WallpaperAdd.TooLarge;
        if (bytes is not [0xFF, 0xD8, 0xFF, ..]) return WallpaperAdd.NotAPicture;
        try
        {
            // The header alone first, so a small file can't unpack into a huge picture.
            using (var stream = new MemoryStream(bytes, writable: false))
            using (var header = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false))
            {
                if (!header.RawFormat.Equals(ImageFormat.Jpeg) || header.Width > MaxWidth || header.Height > MaxHeight)
                    return WallpaperAdd.NotAPicture;
            }
            using (var stream = new MemoryStream(bytes, writable: false))
            using (var whole = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true))
                return WallpaperAdd.Ok;
        }
        // GDI+ says "not a picture" with any of these.
        catch (Exception e) when (e is ArgumentException or ExternalException or OutOfMemoryException)
        {
            return WallpaperAdd.NotAPicture;
        }
    }
}
