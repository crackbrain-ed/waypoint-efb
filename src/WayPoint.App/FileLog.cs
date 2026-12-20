using System.Text;

namespace WayPoint.App;

/// <summary>A plain text log beside the database. Losing a line is better than stopping the program.</summary>
public sealed class FileLog(string folder)
{
    private const long MaxBytes = 5_000_000;
    private readonly object _gate = new();
    private readonly string _path = Path.Combine(folder, "logs", "waypoint.log");

    public void Write(string line)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                if (File.Exists(_path) && new FileInfo(_path).Length > MaxBytes) File.Move(_path, _path + ".old", true);
                File.AppendAllText(_path, $"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ} {line}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The end of the log, from its first whole line on; empty when there is none to read. A rotated log begins anew.</summary>
    public string Tail(int maxBytes = 400_000)
    {
        lock (_gate)
        {
            try
            {
                using var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var cut = file.Length > maxBytes;
                if (cut) file.Seek(-maxBytes, SeekOrigin.End);
                var bytes = new byte[cut ? maxBytes : file.Length];
                var read = file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
                // Behind the first line end, which no character of several bytes holds.
                var from = cut ? Array.IndexOf(bytes, (byte)'\n', 0, read) + 1 : 0;
                return Encoding.UTF8.GetString(bytes, from, read - from);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
        }
    }
}
