using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using WayPoint.Core.Apps;

namespace WayPoint.Core.Setup;

public interface ISettingsStore
{
    /// <summary>Empty when there is none; null when there is one that can't be read right now.</summary>
    SetupSettings? Load();
    /// <summary>False when it could not be written; nothing was changed then.</summary>
    bool Save(SetupSettings settings);
    /// <summary>Saves settings these apps were taken out of, and leaves nothing of them in the store's other files either.</summary>
    /// <returns>False when that could not be done; the settings are then as they were.</returns>
    bool SaveWithout(SetupSettings settings, IReadOnlyList<PilotApp> forgotten) => Save(settings);
}

/// <summary>settings.json in the data folder, replaced whole.</summary>
/// <param name="fits">Whether a saved value, by its name, has the form its plugin declares. Without it every form counts.</param>
public sealed partial class JsonSettingsStore(string folder, Action<string> log, Func<string, string, bool>? fits = null) : ISettingsStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private string File_ => Path.Combine(folder, "settings.json");

    /// <summary>The file set aside as unreadable. Nothing reads it again but <see cref="SaveWithout"/>.</summary>
    private string Aside => Path.Combine(folder, "settings.unreadable.json");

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
                && (read.Vatsim is null || MemberId.Parse(read.Vatsim.Value) == read.Vatsim && fits?.Invoke(Tools.Vatsim, read.Vatsim.Value) != false)) return read;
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
        try { File.Move(File_, Aside, true); }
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

    public bool SaveWithout(SetupSettings settings, IReadOnlyList<PilotApp> forgotten)
    {
        // The file set aside goes first. One that can't be looked at or deleted refuses the whole; and should the save fail
        // after it is gone, the settings still hold the app.
        try
        {
            if (forgotten.Any(new Text(File.ReadAllText(Aside)).Holds)) File.Delete(Aside);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The settings file set aside can't be looked at or deleted: {e.GetType().Name}");
            return false;
        }
        return Save(settings);
    }

    /// <summary>A file that is no JSON any more, as it stands and with its escapes read.</summary>
    private sealed class Text(string raw)
    {
        private readonly string[] _read =
        [
            Slashes(raw),
            Slashes(Escape().Replace(raw, m => m.Groups[1].Success ? ((char)Convert.ToUInt16(m.Groups[1].Value, 16)).ToString() : m.Groups[2].Value)),
        ];

        private static string Slashes(string text) => text.Replace('/', '\\');

        /// <summary>Options this short stand in other words too: they count only as a whole quoted value.</summary>
        private const int TellsAlone = 6;

        /// <summary>The app's path, hash or start options are in it. Options there are none of are in no file.</summary>
        public bool Holds(PilotApp app) => Has(app.Path) || Has(app.Sha256)
            || (app.Options.Length > 0 && Has(app.Options.Length < TellsAlone ? $"\"{app.Options}\"" : app.Options));

        private bool Has(string value) => _read.Any(t => t.Contains(Slashes(value), StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"\\(?:u([0-9a-fA-F]{4})|(.))", RegexOptions.Singleline)]
    private static partial Regex Escape();
}
