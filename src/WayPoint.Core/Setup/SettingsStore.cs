using System.Text.Json;
using System.Text.Json.Serialization;

namespace WayPoint.Core.Setup;

public interface ISettingsStore
{
    /// <summary>Empty when there is none; null when there is one that can't be read right now.</summary>
    SetupSettings? Load();
    /// <summary>False when it could not be written; nothing was changed then.</summary>
    bool Save(SetupSettings settings);
}

/// <summary>settings.json in the data folder, replaced whole.</summary>
public sealed class JsonSettingsStore(string folder, Action<string> log) : ISettingsStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private string File_ => Path.Combine(folder, "settings.json");

    public SetupSettings? Load()
    {
        try
        {
            // Not File.Exists: it answers "no" for a file it may not look at.
            string text;
            try { text = File.ReadAllText(File_); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return SetupSettings.Empty; }
            var read = JsonSerializer.Deserialize<SetupSettings>(text, Json);
            // An address string that no longer parses reads as none; it must not set the whole file aside
            // (a value of the wrong type is damage and does).
            if (read?.Airline is { } saved) read = read with { Airline = AirlineSite.Parse(saved.Address) };
            if (read?.Wallpaper is { } wallpaper) read = read with { Wallpaper = Wallpapers.Clean(wallpaper) };
            // An app without what is needed to start the approved file is dropped; the rest of the file stands.
            if (read?.Apps is { } apps)
                read = read with
                {
                    Apps = apps.Where(a => a is { Id.Length: > 0, Name: not null, Path.Length: > 0, Sha256.Length: > 0 })
                        .Select(a => a.Options is null ? a with { Options = "" } : a).ToList(),
                };
            if (read is { Scenarios: not null, Tools: not null }
                && (read.SimBrief is null || !string.IsNullOrEmpty(read.SimBrief.Value))
                && (read.Vatsim is null || VatsimId.Parse(read.Vatsim.Value) == read.Vatsim)) return read;
            SetAside("it is incomplete");
        }
        catch (JsonException e) { SetAside(e.GetType().Name); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The settings file can't be read: {e.GetType().Name}");
            return null;
        }
        return SetupSettings.Empty;
    }

    /// <summary>The reason never quotes the file: it may hold the identifier.</summary>
    private void SetAside(string why)
    {
        log($"The settings file is unreadable ({why}); it was renamed and setup starts over.");
        try { File.Move(File_, Path.Combine(folder, "settings.unreadable.json"), true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The settings file can't be renamed: {e.GetType().Name}");
        }
    }

    public bool Save(SetupSettings settings)
    {
        var temp = File_ + ".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Json));
            File.Move(temp, File_, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The settings file can't be written: {e.GetType().Name}");
            return false;
        }
    }
}
