using System.Text;

namespace WayPoint.Core.Weather;

/// <summary>What Active Sky wrote last: one METAR for each airport asked for that it has.</summary>
/// <param name="Asked">The airports this read looked for; null: all it holds.</param>
public sealed record ActiveSkyWeather(DateTimeOffset WrittenAt, IReadOnlyDictionary<string, string> Metars, IReadOnlyCollection<string>? Asked = null);

public interface IActiveSkyFile
{
    /// <summary>Null when there is no file, or it can't be read.</summary>
    ActiveSkyWeather? Read(IReadOnlyCollection<string> airports);
}

/// <summary>
/// Active Sky's own file of the weather it flies, one line an airport: code, METAR, forecast and winds, with "::" between.
/// It is opened for reading only and shared, so Active Sky can write it at any time. Nothing is written or sent out.
/// </summary>
/// <param name="written">When the file was written, in place of its own time; for the example flight.</param>
public sealed class ActiveSkyFile(string path, Func<DateTimeOffset>? written = null, Action<string>? log = null) : IActiveSkyFile
{
    /// <summary>The real one has 1.5 MB and 5,600 lines.</summary>
    private const int MostBytes = 16 * 1024 * 1024;

    private string? _said;

    /// <summary>The one place it is looked for.</summary>
    public static string Address { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HiFi", "AS_FS", "Weather", "current_wx_snapshot.txt");

    public ActiveSkyWeather? Read(IReadOnlyCollection<string> airports)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > MostBytes) { Say("it is too long"); return null; }
            var at = written?.Invoke() ?? new DateTimeOffset(File.GetLastWriteTimeUtc(file.SafeFileHandle), TimeSpan.Zero);
            var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using var reader = new StreamReader(file, Encoding.Latin1);
            while (found.Count < airports.Count && reader.ReadLine() is { } line)
            {
                if (line.Length < 8 || line.AsSpan(4, 2) is not "::") continue;
                var code = line[..4];
                if (!airports.Contains(code, StringComparer.OrdinalIgnoreCase)) continue;
                var end = line.IndexOf("::", 6, StringComparison.Ordinal);
                // Without its end the line is still being written.
                if (end < 0) continue;
                var metar = line[6..end];
                // A line that isn't its airport's own report is skipped.
                if (metar.StartsWith(code + " ", StringComparison.OrdinalIgnoreCase)) found.TryAdd(code, WeatherReader.Clean(metar));
            }
            _said = null;
            return new(at, found, airports);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (e is not (FileNotFoundException or DirectoryNotFoundException)) Say(e.GetType().Name);
            return null;
        }
    }

    private void Say(string why)
    {
        if (_said == why) return;
        _said = why;
        log?.Invoke($"Active Sky's weather file was not read: {why}");
    }
}
