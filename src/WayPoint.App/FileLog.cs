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
}
